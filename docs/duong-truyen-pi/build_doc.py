"""Build docs/Kien-truc-duong-truyen-du-lieu-Pi.docx from the diagrams in docs/duong-truyen-pi.

Usage: python build_doc.py <docs-dir>
"""
import sys
from pathlib import Path

from docx import Document
from docx.enum.section import WD_ORIENT, WD_SECTION
from docx.enum.table import WD_TABLE_ALIGNMENT
from docx.enum.text import WD_ALIGN_PARAGRAPH
from docx.oxml import OxmlElement
from docx.oxml.ns import qn
from docx.shared import Cm, Pt, RGBColor

DOCS = Path(sys.argv[1])
IMG = DOCS / "duong-truyen-pi"
OUT = DOCS / "Kien-truc-duong-truyen-du-lieu-Pi.docx"

FONT = "Segoe UI"
MONO = "Consolas"
ACCENT = RGBColor(0x1D, 0x4E, 0xD8)
INK = RGBColor(0x1F, 0x29, 0x37)
MUTED = RGBColor(0x6B, 0x72, 0x80)
CODE_INK = RGBColor(0xBE, 0x18, 0x5D)
WHITE = RGBColor(0xFF, 0xFF, 0xFF)
HEADER_FILL = "1D4ED8"
ZEBRA_FILL = "F3F4F6"
CODE_FILL = "F3F4F6"

doc = Document()


# ---------- styles ----------
def set_font(target, name, size=None, bold=None, color=None):
    font = target.font
    font.name = name
    rpr = target.element.get_or_add_rPr()
    rfonts = rpr.find(qn("w:rFonts"))
    if rfonts is None:
        rfonts = OxmlElement("w:rFonts")
        rpr.append(rfonts)
    for attr in ("w:ascii", "w:hAnsi", "w:cs", "w:eastAsia"):
        rfonts.set(qn(attr), name)
    if size is not None:
        font.size = Pt(size)
    if bold is not None:
        font.bold = bold
    if color is not None:
        font.color.rgb = color


normal = doc.styles["Normal"]
set_font(normal, FONT, 10.5, color=INK)
normal.paragraph_format.space_after = Pt(6)
normal.paragraph_format.line_spacing = 1.2

for name, size, before, after in (("Heading 1", 16, 18, 8), ("Heading 2", 12.5, 14, 6), ("Heading 3", 11, 10, 4)):
    st = doc.styles[name]
    set_font(st, FONT, size, bold=True, color=ACCENT if name != "Heading 3" else INK)
    st.paragraph_format.space_before = Pt(before)
    st.paragraph_format.space_after = Pt(after)
    st.paragraph_format.keep_with_next = True

for name in ("List Bullet", "List Number"):
    set_font(doc.styles[name], FONT)
    doc.styles[name].paragraph_format.space_after = Pt(3)
caption = doc.styles["Caption"]
set_font(caption, FONT, 9, bold=False, color=MUTED)
caption.font.italic = True


# ---------- helpers ----------
def shade(element_pr, fill):
    shd = OxmlElement("w:shd")
    shd.set(qn("w:val"), "clear")
    shd.set(qn("w:color"), "auto")
    shd.set(qn("w:fill"), fill)
    element_pr.append(shd)


def add_inline(p, text, size=None):
    """Render `code` spans in monospace; everything else as plain text."""
    for i, part in enumerate(text.split("`")):
        if not part:
            continue
        run = p.add_run(part)
        if i % 2 == 1:
            set_font(run, MONO, 9.5 if size is None else size - 0.5, color=CODE_INK)
        elif size is not None:
            run.font.size = Pt(size)


def para(text="", style=None, bold_prefix=None):
    p = doc.add_paragraph(style=style)
    if bold_prefix:
        p.add_run(bold_prefix).bold = True
    if text:
        add_inline(p, text)
    return p


def bullets(items, style="List Bullet"):
    for item in items:
        if isinstance(item, tuple):
            para(item[1], style=style, bold_prefix=item[0])
        else:
            para(item, style=style)


def code(lines):
    doc.paragraphs[-1].paragraph_format.keep_with_next = True  # intro line stays with its block
    for i, line in enumerate(lines):
        p = doc.add_paragraph()
        pf = p.paragraph_format
        pf.space_before = Pt(4 if i == 0 else 0)
        pf.space_after = Pt(6 if i == len(lines) - 1 else 0)
        pf.line_spacing = 1.0
        pf.left_indent = Cm(0.3)
        pf.keep_with_next = i < len(lines) - 1
        pf.keep_together = True
        shade(p._p.get_or_add_pPr(), CODE_FILL)
        set_font(p.add_run(line if line else " "), MONO, 9, color=INK)


def table(headers, rows, widths_cm, mono_cols=()):
    t = doc.add_table(rows=1, cols=len(headers))
    t.alignment = WD_TABLE_ALIGNMENT.CENTER
    t.style = doc.styles["Table Grid"]
    t.autofit = False
    for c, h in zip(t.rows[0].cells, headers):
        set_font(c.paragraphs[0].add_run(h), FONT, 9.5, bold=True, color=WHITE)
        shade(c._tc.get_or_add_tcPr(), HEADER_FILL)
    for ri, row in enumerate(rows):
        for ci, (c, val) in enumerate(zip(t.add_row().cells, row)):
            p = c.paragraphs[0]
            if ci in mono_cols:
                set_font(p.add_run(val), MONO, 8.5, color=INK)
            else:
                add_inline(p, val, size=9.5)
            if ri % 2 == 1:
                shade(c._tc.get_or_add_tcPr(), ZEBRA_FILL)
    for row in t.rows:
        for c, w in zip(row.cells, widths_cm):
            c.width = Cm(w)
            pf = c.paragraphs[0].paragraph_format
            pf.space_before = Pt(2)
            pf.space_after = Pt(2)
            pf.line_spacing = 1.1
    for row in t.rows:
        cant = OxmlElement("w:cantSplit")
        cant.set(qn("w:val"), "true")
        row._tr.get_or_add_trPr().append(cant)
    hdr = OxmlElement("w:tblHeader")
    hdr.set(qn("w:val"), "true")
    t.rows[0]._tr.get_or_add_trPr().append(hdr)
    doc.add_paragraph().paragraph_format.space_after = Pt(0)
    return t


def figure(path, caption_text, width_cm):
    p = doc.add_paragraph()
    p.alignment = WD_ALIGN_PARAGRAPH.CENTER
    p.paragraph_format.keep_with_next = True
    p.add_run().add_picture(str(path), width=Cm(width_cm))
    doc.add_paragraph(caption_text, style="Caption").alignment = WD_ALIGN_PARAGRAPH.CENTER


def setup(sec, landscape):
    portrait_w, portrait_h = Cm(21), Cm(29.7)
    if landscape:
        sec.orientation = WD_ORIENT.LANDSCAPE
        sec.page_width, sec.page_height = portrait_h, portrait_w
        sec.left_margin = sec.right_margin = Cm(1.6)
        sec.top_margin = sec.bottom_margin = Cm(1.4)
    else:
        sec.orientation = WD_ORIENT.PORTRAIT
        sec.page_width, sec.page_height = portrait_w, portrait_h
        sec.left_margin = sec.right_margin = Cm(2.2)
        sec.top_margin = sec.bottom_margin = Cm(2.0)


def new_section(landscape):
    sec = doc.add_section(WD_SECTION.NEW_PAGE)
    setup(sec, landscape)
    sec.footer.is_linked_to_previous = True


def page_number_footer(section):
    p = section.footer.paragraphs[0]
    p.alignment = WD_ALIGN_PARAGRAPH.RIGHT
    set_font(p.add_run("Tunnel Security  ·  Đường truyền dữ liệu Pi → Station  ·  Trang "), FONT, 8.5, color=MUTED)
    run = p.add_run()
    set_font(run, FONT, 8.5, color=MUTED)
    for kind, text in (("begin", None), (None, "PAGE"), ("end", None)):
        if kind:
            fc = OxmlElement("w:fldChar")
            fc.set(qn("w:fldCharType"), kind)
            run._r.append(fc)
        else:
            it = OxmlElement("w:instrText")
            it.set(qn("xml:space"), "preserve")
            it.text = text
            run._r.append(it)


def rule_below(p):
    pbdr = OxmlElement("w:pBdr")
    b = OxmlElement("w:bottom")
    for k, v in (("w:val", "single"), ("w:sz", "8"), ("w:space", "6"), ("w:color", HEADER_FILL)):
        b.set(qn(k), v)
    pbdr.append(b)
    p._p.get_or_add_pPr().append(pbdr)




def hex_rows(data_hex, per_row=16):
    parts = data_hex.split()
    return [" ".join(parts[i:i + per_row]) for i in range(0, len(parts), per_row)]


setup(doc.sections[0], landscape=False)
page_number_footer(doc.sections[0])

# ---------- title ----------
t = doc.add_paragraph()
t.paragraph_format.space_before = Pt(24)
set_font(t.add_run("TÀI LIỆU KỸ THUẬT"), FONT, 10, bold=True, color=ACCENT)
t = doc.add_paragraph()
t.paragraph_format.space_after = Pt(4)
t.paragraph_format.line_spacing = 1.05
set_font(t.add_run("Kiến trúc và cấu trúc đường truyền dữ liệu từ Raspberry Pi tới phần mềm Station"),
         FONT, 22, bold=True, color=INK)
t = doc.add_paragraph()
set_font(t.add_run("Dự án Tunnel Security - radar, cảm biến môi trường và camera từ node hiện trường tới máy trạm"),
         FONT, 12, color=MUTED)
t = doc.add_paragraph()
t.paragraph_format.space_after = Pt(18)
set_font(t.add_run("Ngày 06/12/2026  ·  Phiên bản 1.0"), FONT, 9.5, color=MUTED)
rule_below(t)

# ---------- 1. Overview ----------
doc.add_heading("1. Tổng quan", level=1)
para("Tài liệu mô tả chi tiết đường đi của dữ liệu từ node Raspberry Pi đặt trong hầm tới phần mềm Station trên máy trạm: "
     "các thành phần tham gia, giao thức ở từng chặng, cấu trúc khung ở mức byte, chu kỳ gửi, cơ chế xác thực và cách xử lý lỗi.")
para("Mỗi node gồm một Raspberry Pi nối trực tiếp radar mmWave và camera, cùng một vi xử lý (VXL) STM32 đọc các cảm biến môi trường. "
     "Dữ liệu đi lên theo hai kênh tách biệt:")
bullets([
    ("Kênh 1 - dữ liệu cảm biến và trạng thái: ", "khung nhị phân GSAN `0x53 ... 0x4D` chứa TLV, đi từ Pi qua TCP tới gateway tuyến (NM), "
     "qua MQTT tới BackendV2, rồi qua SignalR tới Station. Dung lượng nhỏ, cần tin cậy và đúng giờ."),
    ("Kênh 2 - video và phát hiện đối tượng: ", "ảnh JPEG cắt mảnh qua UDP và khung YOLO qua TCP tới NM, NM ghép lại và đẩy lên BackendV2 "
     "bằng WebSocket, BackendV2 phát tiếp cho Station. Dung lượng lớn, ưu tiên độ trễ thấp hơn độ đầy đủ."),
])
para("Tách hai kênh giúp luồng video lớn không làm chậm hay làm rơi bản tin cảm biến và cảnh báo, "
     "đồng thời mỗi kênh dùng được giao thức phù hợp nhất với đặc điểm dữ liệu của nó.")

doc.add_heading("Thuật ngữ", level=3)
table(["Thuật ngữ", "Ý nghĩa"], [
    ["Node", "Điểm đặt thiết bị trong hầm: Raspberry Pi + radar + camera + VXL. Định danh toàn cục là cặp (tuyến, Node ID)."],
    ["NM", "Node Master, Raspberry Pi làm gateway của một tuyến, chạy phần mềm `LineGateway`."],
    ["Tuyến (line)", "Một chuỗi node nối với một NM. Mã tuyến 1..254, mỗi tuyến tối đa 254 node."],
    ["VXL", "Vi xử lý STM32 đi kèm mỗi node, đọc cảm biến môi trường và điều khiển ngoại vi, nối Pi qua USB-CDC."],
    ["GSAN-CONG", "Giao thức khung nhị phân giữa node và NM (SDD AIOT-NODE-SDD-001, IF-01)."],
    ["TLV", "Type-Length-Value: mỗi số đo là một mục gồm loại, số thứ tự, độ dài và giá trị."],
    ["A1..A7", "Mã lệnh trong khung: A1 tham gia, A2 đọc cấu hình, A3 ghi cấu hình / cấp ID, A4 trạng thái, A5 reset, A6 điều khiển, A7 dữ liệu."],
    ["Station", "Phần mềm giám sát WinUI 3 trên máy trạm Windows."],
], [3.4, 13.2])

# ---------- 2. Architecture ----------
new_section(landscape=True)
doc.add_heading("2. Kiến trúc hệ thống", level=1)
figure(IMG / "kien-truc-tong-the.png",
       "Hình 1. Kiến trúc phân tầng: node Pi, gateway tuyến NM, PC trạm (Mosquitto, BackendV2, CSDL) và Station", 24.5)

new_section(landscape=False)
para("Hệ thống chia thành bốn tầng. Mỗi tầng chỉ nói chuyện với tầng kế bên qua một giao diện mạng rõ ràng, "
     "nên có thể thay phần cứng hoặc phần mềm ở một tầng mà không sửa các tầng khác.")
table(["Tầng", "Thành phần", "Trách nhiệm chính"], [
    ["0", "VXL STM32 + cảm biến", "Đo ánh sáng, mực nước, nhiệt ẩm, camera nhiệt, laser; điều khiển còi, đèn, khóa, bơm, PTZ"],
    ["1", "Node Raspberry Pi (NodeAgent)", "Đọc radar và camera, gom TLV từ VXL, đóng khung GSAN, gửi lên NM; phát video"],
    ["2", "NM (LineGateway)", "Quản lý phiên node, chuyển khung lên PC qua MQTT, nhận và chuyển tiếp video, đồng bộ giờ"],
    ["3", "PC trạm", "Broker MQTT, BackendV2 giải mã, lưu trữ, đánh giá ngưỡng, cảnh báo; Station hiển thị"],
], [1.4, 4.6, 10.6])

doc.add_heading("2.1. Tầng node - Raspberry Pi", level=2)
para("Pi chỉ nối trực tiếp hai thiết bị: radar mmWave IWRL6432 qua UART `/dev/ttyAMA0` và camera (CSI imx708 qua picamera2, "
     "hoặc webcam USB). Các cảm biến còn lại nằm sau VXL. Phần mềm trên Pi là `NodeAgent`, chạy thành dịch vụ systemd "
     "`aiot-node-agent`, gồm ba luồng song song:")
table(["Luồng", "Việc làm", "Chi tiết"], [
    ["radar_loop", "Đọc radar", "`RadarCell.poll()` (S_13_Radar_Cell) trả khung đã lọc nhiễu và gom cụm; "
     "`to_radar_tuples` giữ mục tiêu `confirmed`, đổi sang 6 giá trị, tối đa 40 mục tiêu; lưu ảnh chụp mới nhất kèm thời điểm"],
    ["camera_loop", "Đọc camera + YOLO", "`CameraCell.poll()` (S_10_Camera_Cell) trả ảnh và detections; nén JPEG chất lượng 70; "
     "gửi video UDP và metadata TCP tới NM đang hoạt động"],
    ["GsanClient.run", "Giao thức với NM", "Kết nối TCP 9300, bắt tay A1/A3, sau đó gửi A7 mỗi 400 ms và A4 mỗi 5 giây "
     "(1 giây khi mức cảnh báo ≥ 2), trả A4 khi NM hỏi"],
], [2.8, 3.0, 10.8], mono_cols=(0,))
para("Ba luồng chia sẻ trạng thái qua một khóa. Nếu radar hoặc camera im lặng quá 3 giây (`STALE_S`), "
     "cờ tương ứng trong A4 bị tắt và Pi ngừng gửi số liệu radar cũ thay vì lặp lại giá trị đã lỗi thời.")
para("VXL gửi số đo lên Pi bằng khung A7 qua USB-CDC với đúng các TLV dùng ở tầng trên (`0x01..0x03`). "
     "Pi ghép nguyên trạng với TLV radar `0x04`, nên PC không cần phân biệt dữ liệu đến từ Pi hay từ VXL.")

doc.add_heading("2.2. Tầng gateway - NM (LineGateway)", level=2)
bullets([
    ("GsanServer: ", "nghe TCP cổng 9300, mỗi kết nối tạo một `GsanSession`."),
    ("GsanSession: ", "máy trạng thái AwaitingRequest → AwaitingChallenge → AwaitingResponse → AwaitingAssignment → AwaitingAck → Bound. "
                      "NM không giữ khóa thiết bị; nó dịch bắt tay của node sang bắt tay với PC và để PC quyết định. "
                      "Khi đã Bound, khung có Node ID khác ID đã cấp bị bỏ."),
    ("MqttLineUplink: ", "client MQTT dùng tài khoản riêng `line-{k}`, đóng lại khung theo định dạng NM - PC và publish lên topic của tuyến."),
    ("VideoReceiver / MetaReceiver: ", "nhận mảnh JPEG trên UDP 6000 và khung YOLO trên TCP 6002, chỉ từ IP có phiên GSAN đã xác thực."),
    ("CameraForwarderPool: ", "mỗi node một WebSocket tới BackendV2, hàng đợi 4 bản tin, đầy thì bỏ bản cũ nhất, tự đóng sau 30 giây không có dữ liệu."),
])

doc.add_heading("2.3. Tầng PC - Mosquitto, BackendV2, CSDL", level=2)
bullets([
    ("Mosquitto: ", "broker MQTT trên PC, cổng 8883 TLS (1883 chỉ khi phát triển). Plugin Dynamic Security tạo tài khoản và ACL theo tuyến lúc đang chạy."),
    ("BackendV2: ", "ASP.NET Core cổng 5080. `MqttConnectionService` nhận bản tin vào hàng đợi, `GatewayMessageRouter` định tuyến theo topic và mã lệnh, "
                    "`SensorFrameDecoder` giải TLV, `ReadingWriter` ghi theo lô, `SensorLevelTracker` + `AlertEngine` sinh cảnh báo, "
                    "`DeviceHealthService` theo dõi sống/chết, `CameraRelayRegistry` chuyển tiếp video, `SensorHub` phát SignalR."),
    ("TimescaleDB: ", "lưu chuỗi thời gian `Reading`, chỉ mục theo (LineId, NodeByteId, Timestamp)."),
    ("SQL Server: ", "lưu topology và nghiệp vụ: Line, Node, Sensor, Camera, Alert, Incident, DeviceIdentity."),
])

doc.add_heading("2.4. Tầng ứng dụng - Station", level=2)
bullets([
    ("HubClient: ", "kết nối SignalR `/hubs/sensors` kèm JWT, tự kết nối lại sau 1, 3, 5 giây; nhận `NewReading` và các sự kiện trạng thái."),
    ("DataService + ApiClient: ", "gọi REST có JWT để lấy topology, lịch sử số đo, cảnh báo và gửi lệnh."),
    ("CameraVideoControl: ", "WebView2 mở WebSocket `/ws/camera/{id}/view`, vẽ JPEG lên canvas và vẽ khung YOLO từ bản tin text."),
])

doc.add_heading("2.5. Quy hoạch mạng và cổng", level=2)
table(["Thành phần", "Địa chỉ / cổng", "Ghi chú"], [
    ["PC trạm", "10.0.0.10 (dải 10.0.0.0/16)", "Broker, BackendV2, CSDL, NTP"],
    ["NM tuyến k", "10.k.0.1", "VLAN 100 + k cho mỗi tuyến"],
    ["Pi node n tuyến k", "10.k.1.n", "Suy ra trực tiếp từ (tuyến, Node ID)"],
    ["GSAN node → NM", "TCP 9300", "Khung A1..A7"],
    ["Video node → NM", "UDP 6000, TCP 6002", "Mảnh JPEG, metadata YOLO"],
    ["MQTT NM → PC", "TCP 8883 (TLS)", "1883 khi phát triển"],
    ["BackendV2", "TCP 5080 / 7089", "REST, SignalR, WebSocket camera"],
    ["NTP", "UDP 123", "chrony trên PC là nguồn giờ chuẩn"],
], [4.0, 5.2, 7.4])

# ---------- 3. Transmission overview ----------
new_section(landscape=True)
doc.add_heading("3. Tổng quan đường truyền", level=1)
figure(IMG / "hai-kenh-truyen.png", "Hình 2. Hai kênh truyền, thành phần xử lý và định dạng dữ liệu ở từng chặng", 25.0)

new_section(landscape=False)
doc.add_heading("3.1. Bảng các chặng", level=2)
table(["Chặng", "Giao thức", "Định dạng", "Tần suất / QoS"], [
    ["Radar → Pi", "UART", "Khung TLV của TI (điểm thô)", "Theo chu kỳ khung radar"],
    ["VXL → Pi", "USB-CDC", "Khung 0x53..0x4D + TLV", "Theo chu kỳ lấy mẫu VXL"],
    ["Pi → NM (dữ liệu)", "TCP 9300", "Khung GSAN, CRC16-Modbus", "A7 mỗi 400 ms, A4 mỗi 5 s (1 s khi cảnh báo)"],
    ["NM → PC (dữ liệu)", "MQTT/TLS 8883", "Khung NM - PC, CRC CCITT-FALSE", "A7 QoS 0; A4 QoS 1 retained"],
    ["Broker → BackendV2", "MQTT subscribe", "Như trên", "Hàng đợi có giới hạn, điều khiển ưu tiên"],
    ["BackendV2 → Station", "SignalR (WebSocket)", "JSON `Reading`", "Theo phạm vi tuyến / node"],
    ["Pi → NM (video)", "UDP 6000 + TCP 6002", "Mảnh JPEG 16 B header; YOLO 14 + 12n B", "Khoảng 15 fps"],
    ["NM → BackendV2 (video)", "WebSocket", "binary = JPEG, text = JSON detections", "Hàng đợi 4, bỏ bản cũ"],
    ["BackendV2 → Station (video)", "WebSocket", "Giữ nguyên bản tin", "Phát cho mọi người xem"],
], [3.8, 3.4, 5.0, 4.4])

doc.add_heading("3.2. Nguyên tắc chung của đường truyền", level=2)
bullets([
    ("Một codec dùng chung: ", "khung `0x53 ... 0x4D` + TLV giống nhau trên USB-CDC (VXL - Pi), TCP (Pi - NM) và MQTT (NM - PC). "
     "NM chuyển tiếp payload nguyên trạng, không dịch sang JSON, nên thêm loại cảm biến không phải sửa NM."),
    ("Little-endian: ", "mọi số nguyên và số thực nhiều byte đều theo thứ tự byte thấp trước, đúng với Pi, STM32 và .NET."),
    ("Định danh suy ra, không tra bảng: ", "IP `10.k.1.n`, mã node `L{k}-N{n}`, mã camera `CAM-L{k}-N{n}`, mã cảm biến `L{k}-N{n}-{loại}-{stt}` "
     "đều tính được từ (tuyến, Node ID)."),
    ("Không cấu hình cứng số lượng: ", "PC không biết trước có bao nhiêu tuyến và node; NM và node tự đăng ký, operator duyệt."),
    ("Bỏ dữ liệu cũ thay vì chặn: ", "mọi hàng đợi trên đường truyền đều có giới hạn và bỏ bản cũ nhất khi đầy, "
     "để dữ liệu mới nhất luôn tới được Station và một chặng chậm không kéo cả hệ thống."),
    ("Kiểm tra ở mọi chặng: ", "CRC và byte Stop ở mỗi khung, Node ID khớp phiên ở NM, Node ID khớp topic ở BackendV2, giá trị hữu hạn trước khi ghi."),
])

# ---------- 4. Channel 1 ----------
new_section(landscape=True)
doc.add_heading("4. Kênh 1 - dữ liệu cảm biến và trạng thái", level=1)
figure(IMG / "cau-truc-khung.png", "Hình 3. Cấu trúc khung GSAN, khung NM - PC, TLV, giá trị radar, heartbeat và bản tin video ở mức byte", 23.0)

new_section(landscape=False)
doc.add_heading("4.1. Thu dữ liệu radar trên Pi", level=2)
para("`RadarCell` đọc byte từ UART, `parse_frame` (S_2) tách khung TI, `RadarNoiseFilter.process_and_cluster` (S_3) lọc nhiễu, "
     "gom cụm và theo dõi mục tiêu. Mỗi lần `poll()` trả về một `RadarFrame` gồm điểm thô và danh sách mục tiêu dạng dict.")
para("`radar_mapping.to_radar_tuples` chỉ giữ mục tiêu có `confirmed = true` rồi đổi sang bộ 6 giá trị theo SDD bảng 4.6:")
table(["Giá trị", "Khóa nguồn", "Đơn vị", "Ghi chú"], [
    ["x, y, z", "x, y, z", "m", "z mặc định 0 nếu radar không có"],
    ["vận tốc", "speed", "m/s", "âm là tiến lại gần radar"],
    ["cự ly", "range_mm", "m", "range_mm / 1000; nếu thiếu thì tính √(x² + y² + z²)"],
    ["false_alarm", "false_alarm", "-", "chỉ số báo nhầm của bộ lọc"],
], [3.0, 3.2, 2.0, 8.4], mono_cols=(1,))
para("Giới hạn 40 mục tiêu mỗi bản tin giữ giá trị TLV radar ở mức 1 + 40 × 24 = 961 byte, đủ nhỏ cho chu kỳ 400 ms.")

doc.add_heading("4.2. Khung GSAN-CONG (node → NM)", level=2)
table(["Byte", "Trường", "Kiểu", "Giá trị"], [
    ["0", "Start", "byte", "0x53"],
    ["1", "Mã lệnh", "byte", "0xA1..0xA7"],
    ["2..3", "Độ dài payload N", "uint16 LE", "0..16384 (NodeAgent giới hạn 16 KiB)"],
    ["4", "Node ID", "byte", "0 = chưa cấp, 1..254 = node, 255 = toàn tuyến"],
    ["5..4+N", "Payload", "TLV", "Xem 4.3"],
    ["5+N..6+N", "CRC", "uint16 LE", "CRC16-Modbus (đa thức 0xA001 đảo, khởi tạo 0xFFFF) trên [Mã lệnh .. Payload]"],
    ["7+N", "Stop", "byte", "0x4D"],
], [2.2, 3.6, 2.4, 8.4])
para("Vì TCP là luồng byte, bên nhận dùng `FrameReader`: tìm byte Start, đọc độ dài, chờ đủ byte, kiểm CRC và Stop. "
     "Khung sai bị bỏ từng byte cho tới byte Start kế tiếp, nên một lỗi đơn lẻ không làm mất đồng bộ toàn luồng.")

doc.add_heading("4.3. Payload TLV", level=2)
para("Payload là chuỗi mục TLV nối liền nhau. Mỗi mục gồm loại (1 byte), số thứ tự (1 byte, cho phép tới 255 cảm biến cùng loại trên một node), "
     "độ dài L (uint16 LE) và L byte giá trị.")
table(["Loại", "Nguồn", "Giá trị", "BackendV2 tạo Reading"], [
    ["0x00 / 0x01", "NM chèn", "uint64 LE, Unix ms UTC (8 B)", "Không; dùng làm thời điểm đo"],
    ["0x01", "VXL - BH1750", "float32 lux", "light (lx)"],
    ["0x02", "VXL - mực nước", "float32 m", "water (m)"],
    ["0x03", "VXL - SHT31", "2 × float32: °C, %RH", "temp và hum"],
    ["0x04", "Pi - radar", "u8 n + n × 6 float32", "radar: giá trị = số mục tiêu, chi tiết mục tiêu dạng JSON"],
    ["0x80..0x83", "Ngoại vi", "1 B trạng thái", "Dùng trong lệnh A6 xuống, không phải số đo"],
], [2.6, 3.2, 4.8, 6.0], mono_cols=(0,))
para("Parser gặp loại không biết sẽ bỏ qua và ghi lại mã loại, nên có thể thêm cảm biến mới phía node trước khi PC hỗ trợ mà không làm hỏng các số đo khác.")

doc.add_heading("4.4. Bản tin node gửi lên", level=2)
table(["Lệnh", "Khi nào", "Payload"], [
    ["A7 dữ liệu", "Mỗi 400 ms, chỉ khi radar còn mới (< 3 s)", "TLV `0x04` số thứ tự 1 với các mục tiêu hiện tại"],
    ["A4 trạng thái", "Mỗi 5 s; mỗi 1 s khi mức cảnh báo camera ≥ 2; ngay khi NM hỏi",
     "7 B: trạng thái (2 = ON), mã lỗi (bit), cờ cảm biến (bit0 radar, bit1 VXL, bit2 camera), nhiệt độ CPU float32 °C"],
    ["A1 / A3", "Khi kết nối (bắt tay)", "Xem mục 6"],
], [2.8, 5.8, 8.0])
para("Tăng nhịp heartbeat lên 1 giây khi có cảnh báo giúp PC biết node còn sống với độ trễ thấp đúng lúc cần nhất, "
     "mà lúc bình thường không tốn băng thông.")

doc.add_heading("4.5. Xử lý tại NM", level=2)
bullets([
    ("Kiểm phiên: ", "chỉ chuyển tiếp khung của phiên đã Bound và Node ID đúng với ID đã cấp."),
    ("Gắn thời điểm: ", "nếu payload A7 chưa có TLV giờ, NM chèn TLV `0x00 0x01` (giờ NM, đồng bộ NTP với PC) lên đầu. "
                        "Nhờ đó dữ liệu NM đệm khi mất kết nối vẫn mang đúng giờ đo khi được gửi bù."),
    ("Đổi A4: ", "heartbeat 7 byte của node đổi sang A4 của giao thức NM - PC. Pi không có pin nên trường pin là NaN; "
                 "thiếu cờ radar hoặc camera (hai thiết bị bắt buộc) được báo là lỗi cảm biến (bit 0)."),
    ("Đóng khung lại: ", "khung NM - PC dùng CRC-16/CCITT-FALSE (đa thức 0x1021, khởi tạo 0xFFFF) tính trên [Start .. Payload], "
                         "khác CRC16-Modbus của chặng node - NM. Cả VXL, node, NM và PC dùng chung mã nguồn `WireProtocol` để không lệch thuật toán."),
])

doc.add_heading("4.6. Topic MQTT", level=2)
table(["Topic", "Chiều", "Lệnh", "QoS / retained"], [
    ["ts/{k}/n/{n}/up/data", "NM → PC", "A7", "0 / không"],
    ["ts/{k}/n/{n}/up/status", "NM → PC", "A4", "1 / có"],
    ["ts/{k}/n/{n}/up/config", "NM → PC", "A2, A3", "1 / không"],
    ["ts/{k}/n/{n}/up/ack", "NM → PC", "A5, A6", "1 / không"],
    ["ts/{k}/n/0/up/join", "NM → PC", "A1", "1 / không"],
    ["ts/{k}/n/{n}/down", "PC → NM", "A1..A6", "1 / không"],
    ["ts/{k}/gw/state", "NM → PC", "online / offline (Last Will)", "1 / có"],
    ["ts/{k}/gw/status", "NM → PC", "JSON trạng thái NM", "1 / có"],
], [5.6, 2.4, 4.6, 4.0], mono_cols=(0,))
para("A7 gửi theo chu kỳ nên dùng QoS 0: mất một bản không ảnh hưởng vì bản sau tới ngay sau 400 ms. "
     "Trạng thái và lệnh phải tới nơi nên dùng QoS 1; mọi xử lý ở PC idempotent vì QoS 1 có thể giao trùng. "
     "Wildcard `ts/+/n/+/up/#` giúp BackendV2 nhận dữ liệu của tuyến mới mà không phải subscribe thêm.")

doc.add_heading("4.7. Xử lý tại BackendV2", level=2)
bullets([
    ("Nhận không chặn: ", "callback MQTT chỉ xếp bản tin vào hàng đợi có giới hạn; bản tin điều khiển (trạng thái NM, join, ack) luôn được xử lý trước A7. "
                          "Khi dồn dập, chỉ A7 cũ nhất bị bỏ."),
    ("Định tuyến: ", "`GatewayMessageRouter` kiểm topic, kiểm Node ID trong khung khớp Node ID trong topic, rồi chuyển theo (loại topic, mã lệnh)."),
    ("Giải mã: ", "`SensorFrameDecoder` tách TLV. Thời điểm đo lấy từ TLV giờ nếu hợp lý (không sớm hơn 30 ngày, không muộn hơn giờ nhận quá 1 phút), "
                  "nếu không thì dùng giờ nhận. Giá trị không hữu hạn (NaN, ∞) bị loại."),
    ("Định danh: ", "cảm biến tự đăng ký lần đầu nhận dữ liệu với mã `L{k}-N{n}-{loại}-{số thứ tự}`, ví dụ `L3-N7-radar-1`, ngưỡng mặc định theo loại."),
    ("Lưu trữ: ", "`ReadingWriter` gom tối đa 1.000 dòng hoặc 500 ms rồi ghi TimescaleDB một lần; lỗi CSDL thì thử lại sau 1, 2, 4 giây."),
    ("Cảnh báo: ", "`SensorLevelTracker` so ngưỡng (radar: ≥ 1 mục tiêu là cảnh báo, ≥ 3 là nghiêm trọng), `AlertEngine` tạo / đóng cảnh báo. "
                   "Cảnh báo được đẩy lên Station trước, không phụ thuộc việc ghi CSDL."),
    ("Phát realtime: ", "`RealtimeNotifier` gửi `NewReading` tới group `all`, `line-{k}` và `node-{k}-{n}`; mỗi client chỉ ở một group (do `SetScope` chọn) nên không nhận trùng."),
])

doc.add_heading("4.8. Station nhận dữ liệu", level=2)
para("`HubClient` đăng ký handler `NewReading`, mỗi bản tin ứng với đúng một cảm biến. Đối tượng `Reading` gồm: "
     "`SensorId`, `Timestamp` (UTC), `Value`, `Description`, `NodeId`, `LineId`, `NodeByteId`, `SensorByteId`, `Seq`, `Level` (Normal / Warning / Critical).")
para("Station còn nhận `NodeChanged`, `GatewayChanged`, `AlertChanged`, `IncidentChanged`, `SafetyStatus`, `NodeJoined`, `PendingDevice` để cập nhật trạng thái thiết bị và cảnh báo. "
     "Lịch sử số đo lấy qua `GET /api/Reading?sensorId=&nodeId=&lineId=&from=&to=&limit=` (tối đa 5.000 dòng).")

doc.add_heading("4.9. Ví dụ: một bản tin radar đi từ Pi tới Station", level=2)
para("Node 7 của tuyến 3 thấy một người ở x = 0,52 m, y = 3,10 m, z = 0,20 m, vận tốc -0,40 m/s, cự ly 3,15 m, false_alarm 5,0. "
     "Các byte dưới đây được tính bằng chính mã `gsan_protocol.py` và thuật toán CRC của `WireProtocol`.")
doc.add_heading("Bước 1 - Pi gửi NM: khung GSAN A7, 37 byte", level=3)
para("Hex:")
code(hex_rows("53 A7 1D 00 07 04 01 19 00 01 B8 1E 05 3F 66 66 46 40 CD CC 4C 3E CD CC CC BE 9A 99 49 40 00 00 A0 40 0F A7 4D"))
table(["Byte", "Hex", "Ý nghĩa"], [
    ["0", "53", "Start"],
    ["1", "A7", "Dữ liệu cảm biến"],
    ["2..3", "1D 00", "Payload 29 byte"],
    ["4", "07", "Node ID 7"],
    ["5..8", "04 01 19 00", "TLV loại 0x04 (radar), số thứ tự 1, độ dài 25"],
    ["9", "01", "1 mục tiêu"],
    ["10..33", "B8 1E 05 3F ... 00 00 A0 40", "6 float32: 0,52 · 3,10 · 0,20 · -0,40 · 3,15 · 5,0"],
    ["34..35", "0F A7", "CRC16-Modbus = 0xA70F"],
    ["36", "4D", "Stop"],
], [2.0, 5.2, 9.4], mono_cols=(1,))
doc.add_heading("Bước 2 - NM publish lên ts/3/n/7/up/data: khung NM - PC, 49 byte", level=3)
para("NM chèn TLV giờ `00 01 08 00` + `7B F0 5D 4A A2 01 00 00` (1796544000123 ms = 06/12/2026 08:00:00,123 UTC), "
     "độ dài payload tăng lên 41 (`29 00`), CRC tính lại theo CCITT-FALSE trên cả byte Start:")
code(hex_rows("53 A7 29 00 07 00 01 08 00 7B F0 5D 4A A2 01 00 00 04 01 19 00 01 B8 1E 05 3F 66 66 46 40 CD CC 4C 3E CD CC CC BE 9A 99 49 40 00 00 A0 40 3D D0 4D"))
doc.add_heading("Bước 3 - BackendV2 giải mã và phát cho Station", level=3)
para("BackendV2 ghi một dòng vào TimescaleDB và gửi SignalR `NewReading` với nội dung JSON (rút gọn):")
code(['{',
      '  "sensorId": "L3-N7-radar-1",  "nodeId": "L3-N7",',
      '  "lineId": 3,  "nodeByteId": 7,  "sensorByteId": 4,  "seq": 1,',
      '  "timestamp": "2026-12-06T08:00:00.123Z",',
      '  "value": 1,  "level": "Warning",',
      '  "description": "Radar, số đối tượng phát hiện | [{\\"X\\":0.52,\\"Y\\":3.1,...}]"',
      '}'])
para("Heartbeat A4 của cùng node trên chặng Pi - NM là khung 14 byte: trạng thái ON, không lỗi, cờ `05` (radar + camera), CPU 48,7 °C.")
code(["53 A4 07 00 07 02 00 05 CD CC 42 42 40 28 4D"])

# ---------- 5. Channel 2 ----------
doc.add_heading("5. Kênh 2 - video và phát hiện đối tượng", level=1)
doc.add_heading("5.1. Trên Pi", level=2)
para("`CameraCell` lấy khung từ camera và chạy YOLO, trả ảnh, danh sách detections (box, conf, class_id, track_id) và mức cảnh báo. "
     "`camera_loop` nén JPEG chất lượng 70, gửi ảnh và metadata cùng một số thứ tự `seq` tới NM đang có phiên GSAN. "
     "Khi chưa đăng ký xong với NM, video không được gửi vì NM chưa biết node này.")

doc.add_heading("5.2. Mảnh video UDP 6000", level=2)
table(["Trường", "Kiểu", "Ghi chú"], [
    ["seq", "uint32", "Tăng 1 mỗi frame, quay vòng"],
    ["timestamp", "float64", "Giây Unix lúc chụp"],
    ["chỉ số mảnh", "uint16", "0..tổng - 1"],
    ["tổng số mảnh", "uint16", "ceil(kích thước JPEG / 1.400), tối đa 512"],
    ["dữ liệu", "≤ 1.400 byte", "Một đoạn của JPEG"],
], [3.6, 3.0, 10.0])
para("Mảnh 1.400 byte cộng header 16 byte, UDP và IP vẫn nằm dưới MTU 1.500 của Ethernet nên không bị phân mảnh IP. "
     "NM chỉ giữ một frame đang ghép: mảnh của frame mới hơn bỏ frame dở, mảnh của frame cũ hơn bị bỏ. "
     "Mất một mảnh chỉ làm mất một frame, frame sau hiển thị bình thường.")

doc.add_heading("5.3. Metadata YOLO TCP 6002", level=2)
para("Header 14 byte (`<IdH`: seq, timestamp, số đối tượng) và 12 byte mỗi đối tượng (`<BBHHHHH`: lớp, độ tin cậy × 255, x1, y1, x2, y2, track id), "
     "tối đa 256 đối tượng. Tọa độ là pixel của ảnh gốc. Metadata đi TCP vì nhỏ và cần đến đủ; video đi UDP vì lớn và frame cũ không còn giá trị.")

doc.add_heading("5.4. Tại NM và BackendV2", level=2)
bullets([
    "NM gắn luồng với node theo IP nguồn của phiên GSAN đã xác thực; gói từ IP khác bị bỏ.",
    "Mã camera suy ra từ node: `CAM-L{k}-N{n}`, ví dụ `CAM-L3-N7`. Bản ghi camera được tạo tự động khi node tham gia.",
    "NM đẩy lên `ws://10.0.0.10:5080/ws/camera/{cameraId}/ingest`: bản tin binary là một JPEG hoàn chỉnh, bản tin text là JSON detections (xem dưới).",
    "`CameraIngestMiddleware` từ chối bản tin lớn hơn 2 MiB; `CameraRelayRegistry` giữ frame mới nhất của từng camera "
    "và phát cho mọi người xem, người xem mới nhận ngay frame đang lưu.",
])

para("Bản tin text detections:")
code(['{ "type": "detections", "seq": 1024, "ts": 1796544000.12,',
      '  "objects": [ { "cls": 0, "conf": 0.91, "box": [212, 140, 318, 402], "track": 5 } ] }'])

doc.add_heading("5.5. Tại Station", level=2)
para("`CameraVideoControl` mở `/ws/camera/{id}/view`. Bản tin binary được vẽ lên canvas, bản tin text cập nhật danh sách khung YOLO. "
     "Khung YOLO cũ hơn 1 giây bị bỏ; mất kết nối thì tự nối lại sau 1 giây.")

doc.add_heading("5.6. Đường thử nghiệm camera trực tiếp", level=2)
para("Khi chưa có NM, `code-pi/pi_cam/camera_publisher.py` đẩy thẳng JPEG từ webcam lên `/ws/camera/CAM-PI-01/ingest` "
     "(chỉ video, đăng ký từ Station). Chi tiết trong `Kien-truc-truyen-camera-Pi.docx`.")

# ---------- 6. Join & security ----------
new_section(landscape=True)
doc.add_heading("6. Node tham gia hệ thống và bảo mật", level=1)
figure(IMG / "dang-ky-node.png", "Hình 4. Bắt tay A1/A3 xác thực bằng HMAC, sau đó node bắt đầu gửi dữ liệu và video", 22.0)

new_section(landscape=False)
doc.add_heading("6.1. Các bước bắt tay", level=2)
bullets([
    "Pi kết nối TCP 9300 tới NM đầu tiên trong `gateway_hosts`, gửi A1 với Node ID 0 và ID vật lý 4 byte (lấy từ số serial CPU hoặc cấu hình).",
    "NM chuyển yêu cầu lên PC qua `ts/{k}/n/0/up/join`. Thiết bị chưa khai báo thì PC phát `PendingDevice` để người vận hành duyệt trên Station.",
    "PC trả thách đố nonce 4 byte; NM chuyển xuống node.",
    "Node trả 4 byte đầu của HMAC-SHA256(khóa thiết bị, nonce). Khóa 32 byte nằm trong `/etc/aiot/device.key` (quyền 600) và không bao giờ đi qua mạng.",
    "PC so khớp HMAC, cấp Node ID nhỏ nhất còn trống trong tuyến, tạo bản ghi Node và Camera, gửi A3 cấp ID.",
    "Node trả A3 với payload ASCII `OK`; phiên chuyển sang Bound và node bắt đầu gửi A7, A4 và video.",
], style="List Number")
para("Nếu bắt tay lỗi hoặc NM ngắt kết nối, Pi chờ 2 giây rồi thử NM kế tiếp trong danh sách (luân phiên gateway), nên một tuyến có thể có NM dự phòng.")

doc.add_heading("6.2. Bảo mật", level=2)
bullets([
    "MQTT dùng TLS cổng 8883. Mỗi NM có tài khoản `line-{k}` chỉ được publish `ts/k/gw/#`, `ts/k/n/+/up/#` và subscribe `ts/k/n/+/down`, "
    "nên một thiết bị bị chiếm quyền không giả mạo được dữ liệu tuyến khác.",
    "Khóa thiết bị riêng từng ID vật lý, dẫn xuất khi sản xuất: khóa = HMAC-SHA256(khóa gốc, ID vật lý). PC lưu khóa đã mã hóa bằng ASP.NET Data Protection.",
    "Xác thực sai 5 lần thì thiết bị bị khóa 5 phút; thu hồi khóa có hiệu lực ngay, node đang chạy bị tách.",
    "NM chỉ nhận video và metadata từ IP có phiên GSAN đã xác thực.",
    "REST và SignalR yêu cầu JWT; API thay đổi thiết bị cần quyền theo nhóm chức năng.",
])

# ---------- 7. Reliability ----------
doc.add_heading("7. Thời gian, độ tin cậy và xử lý lỗi", level=1)
doc.add_heading("7.1. Đồng bộ thời gian", level=2)
para("PC chạy chrony làm máy chủ NTP cho toàn LAN. NM và node đồng bộ giờ với PC. "
     "Thời điểm đo của số liệu cảm biến là giờ NM gắn bằng TLV `0x00 0x01`; BackendV2 chỉ dùng giờ nhận khi không có TLV này hoặc giờ trong TLV không hợp lý.")
doc.add_heading("7.2. Tình huống lỗi", level=2)
table(["Tình huống", "Hành vi của hệ thống"], [
    ["Radar hoặc camera im lặng > 3 s", "Pi tắt cờ tương ứng trong A4; không gửi số liệu radar cũ; PC thấy lỗi cảm biến"],
    ["Pi mất kết nối NM", "Thử lại sau 2 s, luân phiên các NM trong `gateway_hosts`; bắt tay lại từ đầu"],
    ["Node ngừng gửi A4", "PC đánh dấu node offline sau 3 chu kỳ (30 s) và tạo cảnh báo; tự đóng khi node trở lại"],
    ["NM mất kết nối broker", "Broker phát Last Will `offline` trên `gw/state`; node của tuyến chuyển `Unknown` thay vì offline"],
    ["PC mất kết nối broker", "Không tính hạn offline trong lúc đó, cấp hạn mới cho mọi node khi kết nối lại để không báo nhầm"],
    ["Khung sai CRC hoặc sai Node ID", "Bị bỏ; FrameReader dò lại byte Start; NM ghi log khung sai Node ID"],
    ["CSDL lỗi", "Ghi lại sau 1, 2, 4 s; cảnh báo vẫn tới Station và cấp trên"],
    ["Dữ liệu dồn dập", "Hàng đợi BackendV2 bỏ A7 cũ nhất, giữ bản tin điều khiển; NM bỏ frame video cũ nhất"],
    ["Mất mảnh video UDP", "Mất frame đó, frame sau hiển thị bình thường"],
    ["Station mất kết nối", "SignalR tự nối lại sau 1, 3, 5 s; video nối lại sau 1 s và nhận ngay frame mới nhất"],
], [5.2, 11.4])

# ---------- 8. Figures ----------
doc.add_heading("8. Thông số và băng thông", level=1)
table(["Thông số", "Giá trị"], [
    ["Chu kỳ A7 (radar)", "400 ms"],
    ["Chu kỳ A4", "5 s; 1 s khi cảnh báo ≥ 2"],
    ["Ngưỡng offline node", "30 s (3 chu kỳ A4 của NM, mỗi chu kỳ 10 s)"],
    ["Kích thước A7 radar", "13 + 24 × n byte trên chặng node - NM (37 byte với 1 mục tiêu, tối đa 973 byte)"],
    ["Băng thông dữ liệu một node", "dưới 3 KB/s ngay cả khi có 40 mục tiêu"],
    ["Video", "640 × 480, khoảng 15 fps, JPEG chất lượng 70"],
    ["Băng thông video một node", "khoảng 0,2 - 0,75 MB/s (15 - 50 KB/frame)"],
    ["Ghi CSDL", "lô 1.000 dòng hoặc 500 ms; thử tải 900 node đạt 4.457 số đo/s, trễ ghi 0,17 s"],
    ["Giới hạn quy mô", "254 tuyến × 254 node"],
], [5.4, 11.2])
para("Kênh dữ liệu nhỏ hơn kênh video vài trăm lần, nên việc tách kênh bảo đảm cảnh báo không bị video chen lấn. "
     "Băng thông video là điểm nghẽn đầu tiên khi mở rộng, vì vậy thiết kế dự kiến chuyển sang camera theo yêu cầu (mục 9).")

# ---------- 9. Limitations ----------
doc.add_heading("9. Hạn chế hiện tại và hướng phát triển", level=1)
table(["Hạn chế", "Hướng xử lý"], [
    ["Camera phát liên tục khoảng 15 fps ở mọi node", "Chế độ Nghỉ / Xem theo yêu cầu / Sự kiện qua `cam/ctl`, đệm vòng 60 giây trên node, giới hạn số luồng xem"],
    ["WebSocket ingest camera chưa xác thực", "Token riêng cho từng camera cấp trong A3; giảm thiểu tạm bằng VLAN riêng mỗi tuyến"],
    ["Lệnh A2, A5, A6 từ PC chưa đi tới node (NM ghi log và bỏ qua)", "Bổ sung chuyển tiếp lệnh trong GsanSession và xử lý trên NodeAgent"],
    ["Hai CRC khác nhau ở hai chặng (Modbus và CCITT-FALSE)", "Thống nhất một thuật toán trước khi viết firmware VXL (SDD VĐ-07)"],
    ["Radar mất đường truyền khi Ethernet node đứt", "Pi đẩy khung A7 xuống VXL để đi đường dự phòng RS485 (SDD VĐ-09)"],
    ["Station chưa có cây Tuyến → Node và màn hình duyệt thiết bị", "Thêm màn hình theo sự kiện `PendingDevice`, `NodeJoined`"],
], [7.4, 9.2])

# ---------- Appendix ----------
doc.add_heading("Phụ lục A. Tệp mã nguồn theo chặng", level=1)
table(["Tệp", "Vai trò"], [
    ["code-pi/S_13_Radar_Cell.py", "Đọc và xử lý radar trên Pi"],
    ["code-pi/S_10_Camera_Cell.py", "Camera + YOLO trên Pi"],
    ["NodeAgent/node_agent.py", "Agent chính: ba luồng radar, camera, GSAN"],
    ["NodeAgent/gsan_protocol.py, gsan_client.py", "Khung GSAN, CRC16-Modbus, bắt tay và vòng gửi"],
    ["NodeAgent/radar_mapping.py", "Mục tiêu radar → TLV 0x04"],
    ["NodeAgent/camera_stream.py", "Cắt mảnh video UDP, metadata TCP"],
    ["LineGateway/Gsan/GsanSession.cs", "Phiên node trên NM, gắn giờ, đổi A4"],
    ["LineGateway/Mqtt/MqttLineUplink.cs", "MQTT lên PC"],
    ["LineGateway/Video/*.cs", "Nhận video, ghép JPEG, đẩy WebSocket"],
    ["WireProtocol/*.cs", "Codec khung, TLV, CRC dùng chung"],
    ["BackendV2/Gateway/GatewayMessageRouter.cs", "Định tuyến bản tin MQTT"],
    ["BackendV2/Gateway/Ingestion/*.cs", "Giải mã TLV, ghi lô TimescaleDB"],
    ["BackendV2/Gateway/Realtime/RealtimeNotifier.cs", "Phát SignalR theo phạm vi"],
    ["BackendV2/Services/CameraRelayRegistry.cs", "Chuyển tiếp video tới người xem"],
    ["Station/ServicesV2/HubClient.cs", "Nhận SignalR trên Station"],
    ["Station/Controls/CameraVideoControl.xaml.cs", "Hiển thị video và khung YOLO"],
], [8.4, 8.2], mono_cols=(0,))

doc.add_heading("Phụ lục B. Cấu hình node", level=1)
para("Tệp `/etc/aiot/node_config.json` trên Pi:")
code(['{',
      '  "gateway_hosts": ["10.1.0.1"],',
      '  "gsan_port": 9300,',
      '  "video_port": 6000,',
      '  "meta_port": 6002,',
      '  "physical_id": "auto",',
      '  "device_key_file": "/etc/aiot/device.key",',
      '  "radar_source": "serial",',
      '  "camera_source": "picamera2",',
      '  "jpeg_quality": 70,',
      '  "video_fps": 15',
      '}'])
para("Cài đặt: chép các module `S_*.py` vào `/opt/aiot/cells`, `NodeAgent` vào `/opt/aiot/NodeAgent`, tạo `device.key`, rồi:")
code(["sudo cp aiot-node-agent.service /etc/systemd/system/",
      "sudo systemctl daemon-reload",
      "sudo systemctl enable --now aiot-node-agent"])
para("Chạy thử trên máy phát triển với radar và camera giả lập: `python3 node_agent.py --config node_config.example.json --fake`.")

doc.save(OUT)
print("saved", OUT)
