"""Draw the Pi -> Station data path diagrams (architecture, channels, frame layouts, join sequence) as PNG.

Usage: python diagrams.py <output-dir>
"""
import sys
from pathlib import Path

import matplotlib

matplotlib.use("Agg")
import matplotlib.pyplot as plt  # noqa: E402
from matplotlib.patches import FancyArrowPatch, FancyBboxPatch, Rectangle  # noqa: E402

OUT = Path(sys.argv[1])
OUT.mkdir(parents=True, exist_ok=True)
plt.rcParams["font.family"] = "Segoe UI"

INK = "#1F2937"
MUTED = "#6B7280"
PI = ("#FDF2F8", "#BE185D")
NM = ("#FFF7ED", "#C2410C")
PC = ("#EFF6FF", "#1D4ED8")
BACK = ("#ECFDF5", "#047857")
STATION = ("#F5F3FF", "#6D28D9")
DB = ("#FFFBEB", "#B45309")
NET = ("#F3F4F6", "#4B5563")
VIDEO = "#DC2626"
DATA = "#2563EB"
CTRL = "#7C3AED"


# ---------- primitives ----------
def canvas(w, h, xmax, ymax):
    fig, ax = plt.subplots(figsize=(w, h), dpi=200)
    ax.set_xlim(0, xmax)
    ax.set_ylim(0, ymax)
    ax.axis("off")
    return fig, ax


def title(ax, x, y, text):
    ax.text(x, y, text, fontsize=14, fontweight="bold", color=INK, ha="center", va="top")


def container(ax, x, y, w, h, label, colors, dashed=False):
    fill, accent = colors
    ax.add_patch(FancyBboxPatch((x, y), w, h, boxstyle="round,pad=0,rounding_size=1.6",
                                fc=fill, ec=accent, lw=1.6, ls="--" if dashed else "-"))
    ax.text(x + 1.4, y + h - 1.4, label, fontsize=10, fontweight="bold", color=accent, va="top")


def box(ax, x, y, w, h, label, lines=(), colors=BACK, label_size=8.6, line_size=7.2):
    _, accent = colors
    ax.add_patch(FancyBboxPatch((x, y), w, h, boxstyle="round,pad=0,rounding_size=0.9",
                                fc="white", ec=accent, lw=1.2))
    ax.add_patch(Rectangle((x, y + h - 0.8), w, 0.8, fc=accent, ec=accent, lw=0))
    ax.text(x + w / 2, y + h - 1.6, label, fontsize=label_size, fontweight="bold", color=INK,
            ha="center", va="top")
    for i, line in enumerate(lines):
        ax.text(x + w / 2, y + h - 4.3 - i * 2.5, line, fontsize=line_size, color=MUTED,
                ha="center", va="top")


def arrow(ax, p1, p2, color=INK, label=None, lpos=0.5, loff=(0, 0.6), ls="-", lw=1.5, rad=0.0,
          lsize=7.0, both=False, va="bottom"):
    ax.add_patch(FancyArrowPatch(p1, p2, arrowstyle="<|-|>" if both else "-|>", mutation_scale=11,
                                 color=color, lw=lw, ls=ls, connectionstyle=f"arc3,rad={rad}",
                                 shrinkA=0, shrinkB=0))
    if label:
        lx = p1[0] + (p2[0] - p1[0]) * lpos + loff[0]
        ly = p1[1] + (p2[1] - p1[1]) * lpos + loff[1]
        ax.text(lx, ly, label, fontsize=lsize, color=color, ha="center", va=va,
                bbox=dict(fc="white", ec="none", pad=0.5, alpha=0.92))


def legend_item(ax, x, y, color, text):
    ax.add_patch(FancyArrowPatch((x, y), (x + 5, y), arrowstyle="-|>", mutation_scale=9, color=color, lw=1.6))
    ax.text(x + 6.2, y, text, fontsize=7.6, color=INK, va="center")


def save(fig, name):
    fig.savefig(OUT / name, bbox_inches="tight", facecolor="white")
    plt.close(fig)


# ---------- figure 1: layered architecture ----------
def architecture():
    fig, ax = canvas(17, 10.4, 170, 104)
    title(ax, 85, 103, "Kiến trúc hệ thống: từ node Raspberry Pi tới phần mềm Station")

    container(ax, 1, 4, 42, 92, "TẦNG 0-1  ·  NODE HIỆN TRƯỜNG", PI)
    box(ax, 4, 76, 17, 13, "Radar mmWave", ["IWRL6432", "UART ttyAMA0"], PI)
    box(ax, 23, 76, 17, 13, "Camera", ["CSI imx708", "hoặc USB C270"], PI)
    box(ax, 4, 42, 36, 28, "NodeAgent (Python, systemd)",
        ["radar_loop: RadarCell.poll()", "→ to_radar_tuples (≤ 40 mục tiêu)",
         "camera_loop: CameraCell + YOLO", "→ JPEG q70 + detections",
         "GsanClient: A1/A3, A4, A7", "VideoSender UDP · MetaSender TCP"], PI, line_size=7.0)
    box(ax, 4, 8, 36, 26, "VXL STM32",
        ["USB-CDC, khung 0x53..0x4D + TLV", "SHT31 nhiệt ẩm · BH1750 ánh sáng",
         "ADC mực nước · laser · MLX90640", "còi, đèn, khóa, bơm, PTZ", "RS485 tới VXL lân cận"],
        NET, line_size=7.0)
    arrow(ax, (12.5, 76), (12.5, 70), DATA)
    arrow(ax, (31.5, 76), (31.5, 70), VIDEO)
    arrow(ax, (22, 34), (22, 42), DATA, both=True, label="A7 TLV 0x01..0x03", lsize=6.6, loff=(9.5, -1.6))

    container(ax, 49, 4, 34, 92, "TẦNG 2  ·  NM (GATEWAY TUYẾN)", NM)
    box(ax, 52, 70, 28, 18, "GsanServer + GsanSession",
        ["TCP :9300, 1 phiên / node", "bắt tay A1/A3 → hỏi PC", "kiểm Node ID, gắn giờ NTP",
         "đổi CRC Modbus → CCITT"], NM)
    box(ax, 52, 50, 28, 14, "MqttLineUplink",
        ["client MQTT user line-{k}", "publish ts/{k}/n/{n}/up/*", "subscribe ts/{k}/n/+/down"], NM)
    box(ax, 52, 22, 28, 22, "Video / MetaReceiver",
        ["UDP :6000 ghép mảnh JPEG", "TCP :6002 khung YOLO", "chỉ nhận IP đã xác thực",
         "CameraForwarderPool:", "1 WS / node, hàng đợi 4"], NM)
    box(ax, 52, 8, 28, 9, "chrony client", ["NTP từ PC (giờ chuẩn)"], NET)
    arrow(ax, (66, 70), (66, 64), DATA)

    container(ax, 89, 4, 46, 92, "TẦNG 3  ·  PC TRẠM", PC)
    box(ax, 92, 76, 40, 12, "Mosquitto MQTT broker",
        [":8883 TLS (1883 khi phát triển)", "Dynamic Security: user + ACL theo tuyến"], PC)
    box(ax, 92, 33, 40, 38, "BackendV2 (ASP.NET Core :5080)",
        ["MqttConnectionService → GatewayMessageRouter", "SensorFrameDecoder: TLV → Reading",
         "ReadingWriter: lô 1.000 dòng / 500 ms", "SensorLevelTracker + AlertEngine",
         "DeviceHealthService (A4, Last Will)", "NodeJoinService (HMAC A1)",
         "CameraIngest → CameraRelayRegistry", "SensorHub SignalR /hubs/sensors",
         "REST /api/* (JWT)"], BACK, line_size=7.0)
    box(ax, 92, 8, 19, 19, "TimescaleDB", ["chuỗi thời gian", "Reading theo", "(Line, Node, ts)"], DB)
    box(ax, 113, 8, 19, 19, "SQL Server", ["topology:", "Line, Node, Sensor,", "Camera, Alert"], DB)
    arrow(ax, (112, 76), (112, 71), DATA, both=True)
    arrow(ax, (101.5, 33), (101.5, 27), DATA)
    arrow(ax, (122.5, 33), (122.5, 27), DATA, both=True)

    container(ax, 141, 4, 28, 92, "STATION (WinUI 3)", STATION)
    box(ax, 143.5, 70, 23, 18, "HubClient", ["SignalR NewReading,", "NodeChanged,", "AlertChanged ..."], STATION)
    box(ax, 143.5, 48, 23, 16, "DataService", ["ApiClient REST + JWT", "topology, lịch sử"], STATION)
    box(ax, 143.5, 22, 23, 20, "CameraVideoControl", ["WebView2 + WebSocket", "vẽ JPEG lên canvas", "+ khung YOLO"], STATION)
    box(ax, 143.5, 8, 23, 9, "Các trang", ["Dashboard, Bản đồ, Video"], STATION, line_size=6.8)

    arrow(ax, (40, 62), (52, 79), DATA, label="GSAN TCP :9300\nA1 A3 A4 A7", lsize=6.6, loff=(0, 0.8))
    arrow(ax, (40, 48), (52, 33), VIDEO, label="UDP :6000 JPEG\nTCP :6002 YOLO", lsize=6.6, loff=(0, -1.8), va="top")
    arrow(ax, (80, 58), (92, 81), DATA, label="MQTT/TLS\nkhung nhị phân", lsize=6.6, loff=(-1, 1.2), both=True)
    arrow(ax, (80, 32), (92, 40), VIDEO, label="WS /ingest", lsize=6.6, loff=(0, -2.6), va="top")
    arrow(ax, (132, 66), (143.5, 78), DATA, label="SignalR", lsize=6.6, loff=(-1, 0.4))
    arrow(ax, (132, 56), (143.5, 56), CTRL, label="REST + JWT", lsize=6.6, both=True)
    arrow(ax, (132, 40), (143.5, 32), VIDEO, label="WS /view", lsize=6.6, loff=(0, -2.4), va="top")
    arrow(ax, (80, 12), (92, 12), MUTED, ls="--", lw=1.1, label="NTP", lsize=6.4, both=True)

    legend_item(ax, 4, 1.4, DATA, "dữ liệu cảm biến, trạng thái")
    legend_item(ax, 54, 1.4, VIDEO, "video JPEG + metadata YOLO")
    legend_item(ax, 104, 1.4, CTRL, "REST cấu hình, lệnh, lịch sử")
    save(fig, "kien-truc-tong-the.png")


# ---------- figure 2: two channels end to end ----------
def channels():
    fig, ax = canvas(17, 7.8, 170, 78)
    title(ax, 85, 77.5, "Hai kênh truyền từ Pi tới Station và định dạng dữ liệu ở từng chặng")

    def lane(y, label, color, stages, hops):
        ax.add_patch(FancyBboxPatch((1, y), 168, 32, boxstyle="round,pad=0,rounding_size=1.6",
                                    fc="#FAFAFA", ec=color, lw=1.4))
        ax.text(3, y + 30.6, label, fontsize=10.5, fontweight="bold", color=color, va="top")
        w = 22.6 if len(stages) == 6 else 28.0
        gap = (164 - len(stages) * w) / (len(stages) - 1)
        for i, (name, colors, lines) in enumerate(stages):
            x = 3 + i * (w + gap)
            box(ax, x, y + 4.2, w, 21.5, name, lines, colors, label_size=8.2, line_size=6.8)
            if i < len(hops):
                arrow(ax, (x + w, y + 15), (x + w + gap, y + 15), color, lw=1.8)
                ax.text(x + w + gap / 2, y + 1.2, hops[i], fontsize=6.6, color=color, ha="center", va="bottom")

    lane(40, "KÊNH 1  ·  DỮ LIỆU CẢM BIẾN VÀ TRẠNG THÁI", DATA, [
        ("Radar / VXL", PI, ["UART radar", "điểm thô → cụm", "→ mục tiêu", "(RadarCell)"]),
        ("NodeAgent", PI, ["mục tiêu đã xác nhận", "→ 6 × float32", "TLV 0x04 mỗi 400 ms", "A4 mỗi 5 s", "(1 s khi cảnh báo ≥ 2)"]),
        ("LineGateway", NM, ["kiểm phiên + Node ID", "chèn TLV giờ 00 01", "A4 7 B → A4 NM-PC", "CRC CCITT-FALSE"]),
        ("Mosquitto", PC, ["ts/{k}/n/{n}/up/data", "QoS 0 (A7)", "ts/.../up/status", "QoS 1, retained (A4)"]),
        ("BackendV2", BACK, ["giải TLV → Reading", "ghi lô TimescaleDB", "đánh giá ngưỡng", "→ Alert"]),
        ("Station", STATION, ["SignalR NewReading", "(JSON Reading)", "biểu đồ, bản đồ,", "cảnh báo"]),
    ], ["dict targets", "TCP 9300", "MQTT 8883", "MQTT sub", "SignalR"])

    lane(0.5, "KÊNH 2  ·  VIDEO VÀ PHÁT HIỆN ĐỐI TƯỢNG", VIDEO, [
        ("Camera", PI, ["640 × 480", "khoảng 15 fps", "(CameraCell)"]),
        ("NodeAgent", PI, ["YOLO → detections", "JPEG chất lượng 70", "cắt mảnh ≤ 1.400 B", "header 16 B / mảnh"]),
        ("LineGateway", NM, ["ghép frame đang dở", "YOLO 14 + 12n B", "→ JSON detections", "hàng đợi 4, bỏ cũ"]),
        ("BackendV2", BACK, ["/ws/camera/{id}/ingest", "CameraRelayRegistry", "giữ frame mới nhất", "phát cho mọi viewer"]),
        ("Station", STATION, ["/ws/camera/{id}/view", "binary = JPEG", "text = detections", "id = CAM-L{k}-N{n}"]),
    ], ["UDP 6000 + TCP 6002", "WS binary/text", "WS relay", "WebView2"])
    save(fig, "hai-kenh-truyen.png")


# ---------- figure 3: frame layouts ----------
def fields(ax, x, y, items, unit=2.0, h=4.6, minw=9.0):
    for name, size, wu, fill in items:
        w = max(minw, wu * unit)
        ax.add_patch(Rectangle((x, y), w, h, fc=fill, ec=INK, lw=0.9))
        ax.text(x + w / 2, y + h / 2 + 0.6, name, fontsize=7.2, color=INK, ha="center", va="center",
                fontweight="bold")
        ax.text(x + w / 2, y + h / 2 - 1.15, size, fontsize=6.3, color=MUTED, ha="center", va="center")
        x += w


def layouts():
    fig, ax = canvas(10.5, 7.0, 120, 96)
    title(ax, 60, 96, "Cấu trúc khung và bản tin ở mức byte (mọi số nguyên little-endian)")
    S, H, P, C, T, G = "#FCE7F3", "#DBEAFE", "#DCFCE7", "#FEF3C7", "#EDE9FE", "#F3F4F6"

    def row(y, heading, note, items):
        ax.text(2, y + 5.4, heading, fontsize=9.2, fontweight="bold", color=INK, va="bottom")
        ax.text(2, y - 0.8, note, fontsize=7.0, color=MUTED, va="top")
        fields(ax, 2, y, items)

    row(80, "1. Khung GSAN-CONG (node → NM, TCP 9300)", "CRC16-Modbus trên [Mã lệnh .. Payload]", [
        ("Start 0x53", "1 B", 4, S), ("Mã lệnh", "1 B  A1..A7", 4, H), ("Độ dài N", "2 B uint16", 5, H),
        ("Node ID", "1 B  0 / 1..254", 5, H), ("Payload (TLV)", "N B, ≤ 16 KiB", 30, P),
        ("CRC", "2 B", 4, C), ("Stop 0x4D", "1 B", 4, S)])
    row(67, "2. Khung NM → PC (payload MQTT)", "CRC-16/CCITT-FALSE (0x1021, init 0xFFFF) trên [Start .. Payload]", [
        ("Start 0x53", "1 B", 4, S), ("Mã lệnh", "1 B", 4, H), ("Độ dài N", "2 B", 5, H),
        ("Node ID", "1 B", 5, H), ("TLV giờ (NM chèn)", "12 B: 00 01 08 00 + uint64 ms", 16, T),
        ("TLV cảm biến của node", "giữ nguyên", 14, P), ("CRC", "2 B", 4, C), ("Stop 0x4D", "1 B", 4, S)])
    row(54, "3. Một mục TLV", "0x00 meta · 0x01..0x7F cảm biến · 0x80..0xFF ngoại vi", [
        ("Loại", "1 B", 4, T), ("Số thứ tự", "1 B  1..255", 5, T), ("Độ dài L", "2 B uint16", 5, T),
        ("Giá trị", "L B", 24, P)])
    row(41, "4. Giá trị TLV radar 0x04 (L = 1 + 24 × n, n ≤ 40)", "mỗi mục tiêu 24 B = 6 × float32", [
        ("n", "1 B uint8", 3, P), ("x (m)", "f32", 4, P), ("y (m)", "f32", 4, P), ("z (m)", "f32", 4, P),
        ("vận tốc", "f32 m/s", 4, P), ("cự ly (m)", "f32", 4, P), ("false_alarm", "f32", 5, P),
        ("… mục tiêu 2..n", "24 B mỗi mục", 12, G)])
    row(28, "5. Heartbeat A4 của node (7 B, SDD bảng 5.3)", "cờ: bit0 radar · bit1 VXL · bit2 camera", [
        ("Trạng thái", "1 B  2 = ON", 6, H), ("Mã lỗi", "1 B bit", 5, H), ("Cờ cảm biến", "1 B", 6, H),
        ("Nhiệt độ CPU", "4 B float32 °C", 9, H)])
    row(15, "6. Mảnh video UDP 6000 (header '<IdHH' = 16 B)", "≤ 512 mảnh / JPEG", [
        ("seq", "uint32", 4, S), ("timestamp", "float64 (s)", 6, S), ("chỉ số mảnh", "uint16", 5, S),
        ("tổng mảnh", "uint16", 5, S), ("dữ liệu JPEG", "≤ 1.400 B", 26, P)])
    row(2, "7. Metadata YOLO TCP 6002 (header '<IdH' = 14 B, đối tượng '<BBHHHHH' = 12 B)",
        "toạ độ pixel, ≤ 256 đối tượng", [
            ("seq", "uint32", 4, S), ("timestamp", "float64", 6, S), ("số đối tượng n", "uint16", 6, S),
            ("lớp", "u8", 3, T), ("tin cậy", "u8 /255", 3, T), ("x1", "u16", 3, T), ("y1", "u16", 3, T),
            ("x2", "u16", 3, T), ("y2", "u16", 3, T), ("track", "u16", 3, T), ("… × n", "12 B mỗi đối tượng", 9, G)])
    save(fig, "cau-truc-khung.png")


# ---------- figure 4: node join sequence ----------
def join_sequence():
    fig, ax = canvas(16, 10.0, 160, 100)
    ax.set_ylim(4, 106)
    title(ax, 80, 105, "Trình tự node Pi tham gia hệ thống và bắt đầu gửi dữ liệu")
    actors = [("NodeAgent (Pi)", PI), ("LineGateway (NM)", NM), ("Mosquitto", PC),
              ("BackendV2", BACK), ("Station", STATION)]
    xs = [12 + i * 34 for i in range(len(actors))]
    top, bottom = 96, 6
    for x, (name, (fill, accent)) in zip(xs, actors):
        ax.add_patch(FancyBboxPatch((x - 11, top - 3), 22, 6.5, boxstyle="round,pad=0,rounding_size=1",
                                    fc=fill, ec=accent, lw=1.3))
        ax.text(x, top + 0.2, name, fontsize=8.6, fontweight="bold", color=accent, ha="center", va="center")
        ax.plot([x, x], [bottom, top - 3], color="#9CA3AF", lw=1, ls=(0, (4, 3)))

    steps = [
        (0, 1, "TCP :9300 · A1, NodeID 0, ID vật lý 4 B (CPU serial)", DATA),
        (1, 3, "ts/{k}/n/0/up/join · A1 yêu cầu", DATA),
        (3, 4, "PendingDevice → operator duyệt", CTRL),
        (3, 1, "ts/{k}/n/0/down · A1 thách đố (nonce 4 B)", MUTED),
        (1, 0, "A1 nonce", MUTED),
        (0, 1, "A1 trả lời: HMAC-SHA256(device.key, nonce) lấy 4 B đầu", DATA),
        (1, 3, "up/join · A1 trả lời", DATA),
        (3, 3, "so khớp HMAC, cấp Node ID còn trống, tạo Node + Camera", None),
        (3, 1, "down · A3 cấp Node ID n", MUTED),
        (1, 0, "A3, NodeID = n, payload [n]", MUTED),
        (0, 1, "A3 xác nhận, payload \"OK\" → phiên Bound", DATA),
        (1, 3, "up/config · A3 xác nhận (mã 0 = OK)", DATA),
        (3, 4, "SignalR NodeJoined / NodeChanged", CTRL),
        (0, 1, "A7 mỗi 400 ms · A4 mỗi 5 s · video UDP/TCP liên tục", VIDEO),
        (1, 2, "up/data (QoS 0) · up/status (QoS 1, retained)", VIDEO),
        (2, 3, "subscribe ts/+/n/+/up/#", VIDEO),
        (3, 4, "NewReading theo phạm vi", VIDEO),
    ]
    y = 89
    for i, (a, b, text, color) in enumerate(steps, 1):
        if a == b:
            ax.add_patch(FancyBboxPatch((xs[a] - 19, y - 1.7), 38, 3.8, boxstyle="round,pad=0,rounding_size=0.6",
                                        fc="#ECFDF5", ec=BACK[1], lw=1, zorder=3))
            ax.text(xs[a], y + 0.2, f"{i}. {text}", fontsize=6.8, color=INK, ha="center", va="center", zorder=4)
        else:
            arrow(ax, (xs[a], y), (xs[b], y), color, ls="--" if color == MUTED else "-", lw=1.4)
            ax.text((xs[a] + xs[b]) / 2, y + 0.5, f"{i}. {text}", fontsize=7.0,
                    color=INK if color == MUTED else color, ha="center", va="bottom",
                    bbox=dict(fc="white", ec="none", pad=0.3, alpha=0.88))
        y -= 5.0
    save(fig, "dang-ky-node.png")


architecture()
channels()
layouts()
join_sequence()
print("ok", sorted(p.name for p in OUT.glob("*.png")))
