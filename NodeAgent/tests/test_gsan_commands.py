"""Lệnh PC tới Node đã gắn (lỗi 8): A2/A3/A5/A6 được trả lời bằng đúng mã lệnh, giống NodePublisherSim."""
import socket
import struct
import threading

import gsan_protocol as gp
from gsan_client import GsanClient

KEY = bytes(range(32))
NODE = 7
SPEAKER = 0x80


def test_parse_tlvs_mirrors_csharp_codec_and_stops_at_a_truncated_entry():
    payload = gp.tlv(0x00, 0x02, b"\x01") + gp.tlv(0x80, 1, b"\x01") + b"\x81\x00\x05\x00\x01"
    assert gp.parse_tlvs(payload) == [(0x00, 0x02, b"\x01"), (0x80, 1, b"\x01")]


def test_config_payload_matches_csharp_node_config():
    # NodeConfig(7, 1000, NodeType: 1, 10.0.1.7).ToBytes() trong WireProtocol/NodeMessages.cs
    expected = "0010010007" + "00110400e8030000" + "0012010001" + "001304000a000107"
    assert gp.config_payload(7, 1000, 1, "10.0.1.7").hex() == expected


class FakeGateway:
    """Bắt tay xong rồi để test gửi lệnh và đọc phản hồi."""

    def __init__(self):
        self.server = socket.socket()
        self.server.bind(("127.0.0.1", 0))
        self.server.listen(2)
        self.reader = gp.FrameReader()
        self.pending = []
        self.conn = None

    @property
    def port(self):
        return self.server.getsockname()[1]

    def frame(self, cmd):
        """Khung kế tiếp có mã cmd (bỏ qua heartbeat và dữ liệu)."""
        while True:
            while self.pending:
                f = self.pending.pop(0)
                if f[0] == cmd:
                    return f
            data = self.conn.recv(4096)
            assert data, "node closed the connection"
            self.pending += self.reader.feed(data)

    def accept_and_join(self):
        self.conn, _ = self.server.accept()
        self.conn.settimeout(5)
        self.reader, self.pending = gp.FrameReader(), []
        self.frame(gp.CMD_REGISTER)
        challenge = struct.pack("<I", 0xCAFEBABE)
        self.conn.sendall(gp.encode_frame(gp.CMD_REGISTER, 0, challenge))
        self.frame(gp.CMD_REGISTER)
        self.conn.sendall(gp.encode_frame(gp.CMD_WRITE_CONFIG, NODE, bytes([NODE])))
        assert self.frame(gp.CMD_WRITE_CONFIG) == (gp.CMD_WRITE_CONFIG, NODE, gp.ASSIGNMENT_OK)

    def ask(self, cmd, payload, node=NODE):
        self.conn.sendall(gp.encode_frame(cmd, node, payload))
        return self.frame(cmd)


def run_node(gateway, **kwargs):
    stop = threading.Event()
    client = GsanClient(["127.0.0.1"], gateway.port, 0x12345678, KEY,
                        status_fn=lambda: (2, 0, gp.FLAG_RADAR, 45.0, 0),
                        data_fn=lambda: None, data_period=0.4, **kwargs)
    thread = threading.Thread(target=client.run, args=(stop,), daemon=True)
    thread.start()
    return client, stop, thread


def test_read_and_write_config_are_answered_with_the_same_command():
    gw = FakeGateway()
    client, stop, thread = run_node(gw)
    try:
        gw.accept_and_join()

        _, node, payload = gw.ask(gp.CMD_READ_CONFIG, b"")
        entries = {(t, o): v for t, o, v in gp.parse_tlvs(payload)}
        assert node == NODE
        assert entries[(0x00, gp.CFG_NODE_ID)] == bytes([NODE])
        assert struct.unpack("<I", entries[(0x00, gp.CFG_SAMPLE_INTERVAL)])[0] == 400
        assert entries[(0x00, gp.CFG_IP)] == socket.inet_aton("127.0.0.1")

        write = gp.tlv(0x00, gp.CFG_SAMPLE_INTERVAL, struct.pack("<I", 1500))
        assert gw.ask(gp.CMD_WRITE_CONFIG, write) == (gp.CMD_WRITE_CONFIG, NODE, bytes([gp.RESULT_OK]))
        assert client.data_period == 1.5

        zero = gp.tlv(0x00, gp.CFG_SAMPLE_INTERVAL, struct.pack("<I", 0))
        assert gw.ask(gp.CMD_WRITE_CONFIG, zero)[2] == bytes([gp.RESULT_INVALID_PAYLOAD])
        assert client.data_period == 1.5
    finally:
        stop.set()
        thread.join(timeout=5)


def test_control_applies_power_and_actuators_and_rejects_an_empty_payload():
    gw = FakeGateway()
    applied = []
    client, stop, thread = run_node(gw, control_fn=lambda entries: applied.append(entries) or True)
    try:
        gw.accept_and_join()
        control = gp.tlv(0x00, gp.META_POWER_MODE, b"\x01") + gp.tlv(SPEAKER, 0, b"\x01")

        assert gw.ask(gp.CMD_CONTROL, control) == (gp.CMD_CONTROL, NODE, bytes([gp.RESULT_OK]))
        assert applied == [[(0x00, gp.META_POWER_MODE, b"\x01"), (SPEAKER, 0, b"\x01")]]
        assert gw.ask(gp.CMD_CONTROL, b"")[2] == bytes([gp.RESULT_INVALID_PAYLOAD])
    finally:
        stop.set()
        thread.join(timeout=5)


def test_frames_for_another_node_are_not_answered():
    gw = FakeGateway()
    _, stop, thread = run_node(gw)
    try:
        gw.accept_and_join()
        gw.conn.sendall(gp.encode_frame(gp.CMD_CONTROL, NODE + 1, gp.tlv(SPEAKER, 0, b"\x01")))

        # Lệnh hợp lệ gửi sau: phản hồi đầu tiên có mã A6 phải là của lệnh này.
        assert gw.ask(gp.CMD_READ_CONFIG, b"")[1] == NODE
        assert all(f[0] != gp.CMD_CONTROL for f in gw.pending)
    finally:
        stop.set()
        thread.join(timeout=5)


def test_reset_is_acknowledged_then_the_node_rejoins():
    gw = FakeGateway()
    _, stop, thread = run_node(gw)
    try:
        gw.accept_and_join()

        assert gw.ask(gp.CMD_RESET, b"") == (gp.CMD_RESET, NODE, bytes([gp.RESULT_OK]))
        gw.accept_and_join()
    finally:
        stop.set()
        thread.join(timeout=10)
