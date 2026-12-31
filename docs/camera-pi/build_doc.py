"""Build docs/Kien-truc-truyen-camera-Pi.docx from the diagrams in docs/camera-pi."""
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
IMG = DOCS / "camera-pi"
OUT = DOCS / "Kien-truc-truyen-camera-Pi.docx"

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
    set_font(p.add_run("Tunnel Security  ·  Camera Raspberry Pi  ·  Trang "), FONT, 8.5, color=MUTED)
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


setup(doc.sections[0], landscape=False)
page_number_footer(doc.sections[0])

# ---------- title ----------
t = doc.add_paragraph()
t.paragraph_format.space_before = Pt(24)
set_font(t.add_run("TÀI LIỆU KỸ THUẬT"), FONT, 10, bold=True, color=ACCENT)
t = doc.add_paragraph()
t.paragraph_format.space_after = Pt(4)
t.paragraph_format.line_spacing = 1.05
set_font(t.add_run("Kiến trúc hệ thống và đường truyền camera Raspberry Pi"), FONT, 24, bold=True, color=INK)
t = doc.add_paragraph()
set_font(t.add_run("Dự án Tunnel Security - tích hợp camera Pi vào BackendV2 và phần mềm Station"), FONT, 12, color=MUTED)
t = doc.add_paragraph()
t.paragraph_format.space_after = Pt(18)
set_font(t.add_run("Ngày 06/12/2026  ·  Phiên bản 1.0"), FONT, 9.5, color=MUTED)
rule_below(t)

# ---------- 1. Overview ----------
doc.add_heading("1. Tổng quan", level=1)
para("Tài liệu mô tả cách đưa hình ảnh từ camera gắn trên Raspberry Pi vào hệ thống giám sát Tunnel Security. "
     "Pi thu hình và đẩy luồng, máy chủ BackendV2 nhận rồi phân phối luồng, phần mềm Station hiển thị hình trên trang Xem video.")
para("Ba thành phần nói chuyện với nhau qua mạng LAN bằng hai kênh tách biệt: WebSocket cho hình ảnh, "
     "REST/HTTP có xác thực JWT cho dữ liệu cấu hình thiết bị.")
doc.add_heading("Mục tiêu thiết kế", level=3)
bullets([
    "Truyền hình gần thời gian thực, 15 khung/giây, không giải mã hay nén lại trên Pi.",
    "Đăng ký thiết bị Pi ngay trên giao diện Station, không phải sửa cơ sở dữ liệu bằng tay.",
    "Một luồng từ Pi phục vụ được nhiều màn hình xem cùng lúc.",
    "Giữ API của `camera_cell.py` giống `S_10_Camera_Cell.py` có sẵn để mã cũ dùng lại được.",
])
doc.add_heading("Thành phần chính", level=3)
table(["Thành phần", "Vai trò", "Công nghệ / vị trí"], [
    ["Raspberry Pi 4", "Thu hình và đẩy luồng", "Debian 13, Python 3, thư mục ~/tunnel-cam, IP 192.168.1.8"],
    ["Webcam Logitech C270", "Cảm biến hình ảnh", "USB UVC, MJPEG 640×480"],
    ["BackendV2", "Nhận và chuyển tiếp luồng, lưu cấu hình thiết bị", "ASP.NET Core, cổng 5080"],
    ["SQL Server", "Lưu Node và Camera", ".\\SQLEXPRESS, CSDL TunnelSecurityV2"],
    ["Station", "Đăng ký thiết bị, xem video", "WinUI 3, .NET 8, WebView2"],
], [3.6, 5.2, 7.8])

# ---------- 2. Architecture ----------
new_section(landscape=True)
doc.add_heading("2. Kiến trúc hệ thống", level=1)
figure(IMG / "kien-truc-he-thong.png",
       "Hình 1. Kiến trúc tổng thể: Raspberry Pi, mạng LAN, máy trạm Windows (BackendV2, SQL Server, Station)", 25.0)

new_section(landscape=False)
para("Hệ thống chia thành ba lớp. Mỗi lớp chỉ phụ thuộc vào giao diện mạng của lớp kế bên, nên có thể thay một lớp "
     "(ví dụ đổi camera USB sang camera CSI) mà không sửa lớp khác.")
doc.add_heading("2.1. Lớp thiết bị - Raspberry Pi", level=2)
bullets([
    ("ffmpeg: ", "đọc MJPEG trực tiếp từ `/dev/video0` với `-c:v copy`, nghĩa là không giải mã. "
                 "Bộ lọc `-bsf:v mjpeg2jpeg` chèn bảng Huffman (DHT) mà C270 bỏ đi, để mỗi frame là một tệp JPEG hợp lệ."),
    ("camera_cell.py (lớp CameraCell): ", "tách dòng byte thành từng ảnh theo dấu `FFD8` (đầu ảnh) và `FFD9` (cuối ảnh), "
                 "đóng gói thành `CameraFrame(ts, jpeg, detections, info)`. Có các phương thức `start`, `poll`, `wait_frame`, `frames`, `on_frame`."),
    ("Nguồn hình: ", "WebcamSource (ffmpeg, camera USB), PiCameraSource (picamera2, camera CSI) và SyntheticSource (khung giả lập khi không có camera). "
                     "Chế độ `auto` thử lần lượt CSI, USB rồi giả lập. Thiết bị libcamera có chữ \"usb\" bị bỏ qua vì picamera2 cho khung đen với webcam USB."),
    ("camera_publisher.py: ", "WebSocket client gửi mỗi frame thành một message nhị phân tới BackendV2, tự kết nối lại sau 5 giây khi mất mạng. "
                              "Kèm máy chủ HTTP xem thử ở cổng 8080 (`/`, `/frame`, `/stream`)."),
])
doc.add_heading("2.2. Lớp máy chủ - BackendV2", level=2)
bullets([
    ("CameraIngestMiddleware: ", "nhận kết nối tại `/ws/camera/{id}/ingest`, ghép các fragment thành một message, "
                                 "từ chối message lớn hơn 2 MiB (đóng với mã MessageTooBig)."),
    ("CameraRelayRegistry: ", "giữ frame mới nhất của từng camera và phát cho mọi viewer. Viewer mới vào nhận ngay frame đang lưu nên không thấy màn hình đen. "
                              "Mỗi viewer có khóa gửi riêng vì WebSocket không cho hai lệnh gửi chạy chồng nhau."),
    ("CameraViewMiddleware: ", "phục vụ `/ws/camera/{id}/view`, chuyển nguyên vẹn message JPEG tới client."),
    ("REST API: ", "`/api/Auth/login`, `/api/Node`, `/api/Camera`, yêu cầu JWT. Dữ liệu lưu trong SQL Server qua EF Core."),
])
doc.add_heading("2.3. Lớp ứng dụng - Station", level=2)
bullets([
    ("AddPiCameraDialog: ", "mở từ Thiết bị > Đăng ký thiết bị > Camera Raspberry Pi. Người dùng nhập tên và IP, phần mềm tự cấp mã `PI-NN` và `CAM-PI-NN`."),
    ("DataService + ApiClient: ", "đăng nhập JWT, gọi REST. Khi nhận 401 thì làm mới token, nếu không được thì đăng nhập lại rồi thử lại một lần. "
                                  "Việc nạp topology được xếp hàng tuần tự để hai lần nạp không ghi đè nhau."),
    ("LiveVideoViewModel: ", "nghe sự kiện `TopologyLoaded`, giữ nguyên các camera đã có (kèm trạng thái cảnh báo) và đưa camera mới vào ô trống."),
    ("CameraVideoControl: ", "WebView2 mở WebSocket tới `/view`, mỗi message nhận được là một ảnh JPEG được vẽ lên canvas. Mất kết nối thì tự nối lại sau 1 giây."),
])

# ---------- 3. Transmission ----------
new_section(landscape=True)
doc.add_heading("3. Cấu trúc đường truyền", level=1)
figure(IMG / "cau-truc-duong-truyen.png",
       "Hình 2. Tám chặng của một khung hình, định dạng message và các thông số chính", 25.0)

new_section(landscape=False)
doc.add_heading("3.1. Các chặng truyền", level=2)
table(["Chặng", "Giao thức", "Điểm cuối", "Dữ liệu"], [
    ["C270 → ffmpeg", "USB UVC / V4L2", "/dev/video0", "MJPEG 640×480, 15 fps"],
    ["ffmpeg → CameraCell", "pipe stdout", "tiến trình con", "dòng byte MJPEG đã có DHT"],
    ["Pi → BackendV2", "WebSocket (TCP)", "ws://<IP-máy-trạm>:5080/ws/camera/{id}/ingest", "1 JPEG / message nhị phân"],
    ["BackendV2 → Station", "WebSocket (TCP)", "ws://<backend>:5080/ws/camera/{id}/view", "message giữ nguyên"],
    ["Station ↔ BackendV2", "HTTP REST + JWT", "/api/Auth/login, /api/Node, /api/Camera", "JSON"],
    ["Xem thử trên Pi", "HTTP multipart", "http://<IP-Pi>:8080/stream", "multipart/x-mixed-replace"],
], [3.4, 2.9, 6.4, 3.9], mono_cols=(2,))

doc.add_heading("3.2. Định dạng message", level=2)
para("Mỗi message WebSocket (opcode 0x2, nhị phân) chứa đúng một ảnh JPEG hoàn chỉnh, bắt đầu bằng `FF D8` và kết thúc bằng `FF D9`. "
     "Không có header riêng: mã camera nằm trong URL, thời điểm nhận do backend gán.")
para("Nhờ vậy BackendV2 không cần hiểu nội dung ảnh, chỉ chuyển tiếp từng message, "
     "và client hiển thị bất kỳ message nào nó nhận được mà không phải chờ frame khóa như với H.264.")

doc.add_heading("3.3. Vì sao chọn MJPEG qua WebSocket", level=2)
bullets([
    ("Nhẹ cho Pi: ", "camera đã nén MJPEG bằng phần cứng, Pi chỉ sao chép byte nên gần như không tốn CPU."),
    ("Mỗi frame độc lập: ", "mất một frame không làm hỏng các frame sau; viewer vào giữa chừng thấy hình ngay."),
    ("Hiển thị đơn giản: ", "WebView2 giải mã JPEG sẵn có, không cần thư viện video."),
    ("Dùng hạ tầng có sẵn: ", "WebSocket chạy trên cùng cổng HTTP 5080 của BackendV2, không cần máy chủ RTSP riêng."),
    ("Đánh đổi: ", "băng thông lớn hơn H.264, khoảng 1 - 2,3 Mbit/s mỗi camera, vẫn nhỏ so với mạng LAN."),
])

doc.add_heading("3.4. Thông số đo được", level=2)
table(["Thông số", "Giá trị"], [
    ["Độ phân giải", "640 × 480"],
    ["Tốc độ khung", "15 fps cấu hình, đo được khoảng 15,5 fps tại /view"],
    ["Kích thước frame", "khoảng 7 - 19 KB tùy độ sáng và chi tiết khung cảnh"],
    ["Băng thông", "khoảng 0,1 - 0,3 MB/s mỗi camera"],
    ["Giới hạn message", "2 MiB (CameraRelayRegistry.MaxMessageBytes)"],
], [5.0, 11.6])

doc.add_heading("3.5. Xử lý lỗi và kết nối lại", level=2)
bullets([
    "Pi mất kết nối tới BackendV2: publisher chờ 5 giây rồi kết nối lại; camera vẫn chạy và HTTP xem thử vẫn hoạt động.",
    "Station mất kết nối `/view`: control tự nối lại sau 1 giây và nhận ngay frame mới nhất đang lưu.",
    "Message quá 2 MiB: BackendV2 đóng kết nối ingest; publisher tự kết nối lại.",
    "Pi mất điện đột ngột (không bắt tay đóng): BackendV2 coi đó là kết thúc luồng bình thường, không ghi lỗi.",
])

# ---------- 4. Registration ----------
new_section(landscape=True)
doc.add_heading("4. Luồng đăng ký thiết bị", level=1)
figure(IMG / "luong-dang-ky.png",
       "Hình 3. Trình tự đăng ký camera Pi từ Station đến khi hình hiện trên trang Xem video", 23.0)

new_section(landscape=False)
doc.add_heading("4.1. Các bước", level=2)
bullets([
    "Người vận hành mở Thiết bị > Đăng ký thiết bị > Camera Raspberry Pi, nhập tên và IP của Pi.",
    "Station gọi `POST /api/Node` để tạo node `PI-01` kèm IP, rồi `POST /api/Camera` để tạo `CAM-PI-01` "
    "với `StreamUrl = /ws/camera/CAM-PI-01/view` và `Protocol = 2` (WebSocket).",
    "Nếu tạo camera lỗi, Station xóa node vừa tạo để không để lại dữ liệu dở dang.",
    "Station nạp lại topology (`GET /api/Node`, `/api/Sensor`, `/api/Camera`) và phát sự kiện `TopologyLoaded`. "
    "Camera mới xuất hiện ngay trên trang Xem video.",
    "Hộp thoại hiện lệnh khởi chạy cho Pi kèm nút Sao chép. Người vận hành chạy lệnh trên Pi qua SSH; hình hiện lên khi frame đầu tiên tới.",
], style="List Number")
doc.add_heading("4.2. Quy tắc", level=2)
bullets([
    "Mã thiết bị được cấp tự động từ `PI-01` đến `PI-99`, bỏ qua mã đã có node hoặc camera.",
    "IP phải đúng dạng IPv4 a.b.c.d; nút Thêm thiết bị chỉ bật khi tên và IP hợp lệ.",
    "Lệnh cho Pi dùng IP của card mạng máy trạm cùng mạng con với Pi. Nếu không tìm thấy, lệnh chứa `<IP-may-tram>` "
    "và hộp thoại hiện cảnh báo để người dùng tự điền.",
    "Đang đăng ký thì không đóng được hộp thoại, tránh mất lệnh khởi chạy khi thiết bị đã được tạo.",
    "Nếu chỉ bước nạp lại topology lỗi, việc đăng ký vẫn tính là thành công vì dữ liệu đã nằm trong cơ sở dữ liệu.",
])

# ---------- 5. Deployment ----------
doc.add_heading("5. Triển khai và vận hành", level=1)
doc.add_heading("5.1. Trên Raspberry Pi", level=2)
para("Cài gói phụ thuộc một lần, rồi chép `camera_cell.py` và `camera_publisher.py` (thư mục `code-pi/pi_cam`) vào `~/tunnel-cam`:")
code(["sudo apt install -y ffmpeg python3-websockets python3-numpy python3-simplejpeg",
      "mkdir -p ~/tunnel-cam"])
para("Chạy publisher (Station sinh sẵn lệnh này sau khi đăng ký):")
code(["cd ~/tunnel-cam && python3 camera_publisher.py \\",
      "    --backend ws://192.168.1.7:5080/ws/camera \\",
      "    --camera-id CAM-PI-01 --preview-port 8080"])
para("Có thể đặt cấu hình qua biến môi trường `CAMERA_BACKEND_WS`, `CAMERA_ID`, `CAMERA_FPS`, `CAMERA_SOURCE`. "
     "Chỉ xem thử mà không gửi lên máy chủ: thêm `--no-publish` rồi mở `http://192.168.1.8:8080`. Dừng publisher:")
code(['pkill -f "^python3 camera_publisher"'])

doc.add_heading("5.2. Trên máy trạm - BackendV2", level=2)
para("Để Pi đẩy thẳng lên máy trạm, BackendV2 phải nghe trên mọi card mạng và tường lửa phải mở cổng 5080:")
code(["set ASPNETCORE_URLS=http://0.0.0.0:5080",
      "dotnet run --project BackendV2 --launch-profile http",
      "",
      'netsh advfirewall firewall add rule name="BackendV2 5080" dir=in action=allow protocol=TCP localport=5080'])
para("Hiện tại BackendV2 chỉ nghe `localhost:5080` (theo launchSettings.json). Trong lúc chờ đổi cấu hình, cầu nối thử nghiệm "
     "`forward_pi.py` chạy trên máy trạm: đọc `http://192.168.1.8:8080/stream` rồi đẩy từng JPEG vào "
     "`ws://localhost:5080/ws/camera/CAM-PI-01/ingest`, còn Pi chạy ở chế độ `--no-publish`. "
     "Khi BackendV2 đã nghe 0.0.0.0, bỏ cầu nối và chạy Pi với `--backend` như trên.")

doc.add_heading("5.3. Trên Station", level=2)
bullets([
    "Đăng nhập bằng tài khoản quản trị của BackendV2.",
    "Thiết bị > Đăng ký thiết bị > Camera Raspberry Pi, nhập IP của Pi, bấm Thêm thiết bị.",
    "Sao chép lệnh trong hộp thoại và chạy trên Pi.",
    "Mở trang Xem video: Raspberry Pi Camera có trong danh sách Camera giám sát, kéo vào một ô để xem.",
], style="List Number")

# ---------- 6. Limitations ----------
doc.add_heading("6. Hạn chế và hướng phát triển", level=1)
table(["Hạn chế hiện tại", "Hướng xử lý đề xuất"], [
    ["BackendV2 chỉ nghe localhost nên cần cầu nối forward_pi.py", "Cấu hình nghe 0.0.0.0:5080, mở tường lửa, bỏ cầu nối"],
    ["/ingest và /view chưa xác thực: máy nào trong LAN cũng đẩy hoặc xem được luồng",
     "Cấp khóa riêng cho từng camera khi đăng ký; ingest chỉ nhận camera đã đăng ký; view yêu cầu JWT"],
    ["Publisher phải chạy bằng tay sau mỗi lần khởi động Pi", "Đóng gói thành dịch vụ systemd tự khởi động và tự chạy lại"],
    ["MJPEG tốn băng thông khi có nhiều camera", "Cân nhắc H.264 phần cứng qua WebRTC hoặc RTSP khi số camera lớn"],
    ["Chưa phát hiện đối tượng trên Pi", "Dùng tham số processor của CameraCell để gắn mô hình phát hiện, gửi kết quả trong detections"],
], [7.6, 9.0])

# ---------- Appendix ----------
doc.add_heading("Phụ lục A. Tệp mã nguồn liên quan", level=1).paragraph_format.page_break_before = True
table(["Tệp", "Nội dung"], [
    ["code-pi/pi_cam/camera_cell.py", "CameraCell và các nguồn hình (USB, CSI, giả lập)"],
    ["code-pi/pi_cam/camera_publisher.py", "WebSocket publisher và HTTP xem thử"],
    ["BackendV2/Middlewares/CameraIngestMiddleware.cs", "Nhận luồng /ingest"],
    ["BackendV2/Services/CameraRelayRegistry.cs", "Lưu frame mới nhất, phát tới viewer"],
    ["Station/Dialogs/AddPiCameraDialog.xaml(.cs)", "Hộp thoại đăng ký camera Pi"],
    ["Station/Services/PiCameraSetup.cs", "Sinh lệnh khởi chạy, tìm IP máy trạm cùng mạng với Pi"],
    ["Station/ServicesV2/DataService.cs, ApiClient.cs", "Đăng ký thiết bị qua REST, nạp topology"],
    ["Station/ViewModels/LiveVideoViewModel.cs", "Cập nhật danh sách camera trên trang Xem video"],
    ["Station/Controls/CameraVideoControl.xaml.cs", "Hiển thị luồng WebSocket trong WebView2"],
], [8.6, 8.0], mono_cols=(0,))

doc.save(OUT)
print("saved", OUT)
