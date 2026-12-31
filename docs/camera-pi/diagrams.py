"""Draw the Pi camera architecture, transmission and registration diagrams as PNG."""
import sys
from pathlib import Path

import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt
from matplotlib.patches import FancyBboxPatch, FancyArrowPatch

OUT = Path(sys.argv[1])
SCALE = float(sys.argv[2]) if len(sys.argv) > 2 else 1.0
OUT.mkdir(parents=True, exist_ok=True)
plt.rcParams["font.family"] = "Segoe UI"

INK = "#1F2937"
MUTED = "#6B7280"
PI = ("#FDF2F8", "#BE185D")        # container fill, accent
PC = ("#EFF6FF", "#1D4ED8")
BACK = ("#ECFDF5", "#047857")
STATION = ("#F5F3FF", "#6D28D9")
DB = ("#FFFBEB", "#B45309")
NET = ("#F3F4F6", "#4B5563")
VIDEO = "#DC2626"
CONTROL = "#2563EB"


def canvas(w, h, xmax, ymax):
    fig, ax = plt.subplots(figsize=(w * SCALE, h * SCALE), dpi=round(200 / SCALE))
    ax.set_xlim(0, xmax)
    ax.set_ylim(0, ymax)
    ax.axis("off")
    return fig, ax


def container(ax, x, y, w, h, title, colors, dashed=False):
    fill, accent = colors
    ax.add_patch(FancyBboxPatch((x, y), w, h, boxstyle="round,pad=0,rounding_size=2",
                                fc=fill, ec=accent, lw=1.6, ls="--" if dashed else "-"))
    ax.text(x + 1.6, y + h - 2.2, title, fontsize=10.5, fontweight="bold", color=accent, va="top")


def box(ax, x, y, w, h, title, lines=(), colors=BACK, title_size=9, line_size=7.6):
    fill, accent = colors
    ax.add_patch(FancyBboxPatch((x, y), w, h, boxstyle="round,pad=0,rounding_size=1.2",
                                fc="white", ec=accent, lw=1.2))
    ax.add_patch(FancyBboxPatch((x, y + h - 0.9), w, 0.9, boxstyle="square,pad=0",
                                fc=accent, ec=accent, lw=0))
    ax.text(x + w / 2, y + h - 1.9, title, fontsize=title_size, fontweight="bold",
            color=INK, ha="center", va="top")
    for i, line in enumerate(lines):
        ax.text(x + w / 2, y + h - 5.0 - i * 3.0, line, fontsize=line_size,
                color=MUTED, ha="center", va="top")


def arrow(ax, p1, p2, color=INK, label=None, lpos=0.5, loff=(0, 1.2), ls="-", lw=1.5,
          rad=0.0, lsize=7.4, both=False):
    style = "<|-|>" if both else "-|>"
    ax.add_patch(FancyArrowPatch(p1, p2, arrowstyle=style, mutation_scale=11, color=color,
                                 lw=lw, ls=ls, connectionstyle=f"arc3,rad={rad}",
                                 shrinkA=0, shrinkB=0))
    if label:
        lx = p1[0] + (p2[0] - p1[0]) * lpos + loff[0]
        ly = p1[1] + (p2[1] - p1[1]) * lpos + loff[1]
        ax.text(lx, ly, label, fontsize=lsize, color=color, ha="center", va="bottom",
                bbox=dict(fc="white", ec="none", pad=0.6, alpha=0.9))


def legend(ax, x, y, items):
    for i, (color, ls, text) in enumerate(items):
        yy = y - i * 3.2
        ax.add_patch(FancyArrowPatch((x, yy), (x + 6, yy), arrowstyle="-|>", mutation_scale=9,
                                     color=color, lw=1.5, ls=ls))
        ax.text(x + 7.5, yy, text, fontsize=7.6, color=INK, va="center")


def architecture():
    fig, ax = canvas(16.6, 10, 168, 100)
    ax.text(84, 98.5, "Kiến trúc hệ thống camera Raspberry Pi - Tunnel Security", fontsize=14,
            fontweight="bold", color=INK, ha="center", va="top")

    # Raspberry Pi
    container(ax, 2, 6, 40, 86, "Raspberry Pi 4", PI)
    box(ax, 6, 74, 32, 11, "Webcam Logitech C270", ["USB UVC  /dev/video0", "MJPEG 640×480 @ 15 fps"], PI)
    box(ax, 6, 55.4, 32, 11, "ffmpeg (tiến trình con)", ["-c:v copy  -bsf:v mjpeg2jpeg", "không giải mã, chỉ chèn bảng Huffman"], PI)
    box(ax, 6, 34.8, 32, 13, "camera_cell.py  (CameraCell)", ["tách JPEG theo dấu FFD8 ... FFD9", "CameraFrame(ts, jpeg, detections, info)",
                                                            "nguồn: webcam, CSI hoặc giả lập"], PI)
    box(ax, 6, 14.2, 32, 13, "camera_publisher.py", ["WebSocket client tới BackendV2", "gửi 1 JPEG / 1 message nhị phân",
                                                   "tự kết nối lại sau 5 s"], PI)
    for y1, y2 in ((74, 66.4), (55.4, 47.8), (34.8, 27.2)):
        arrow(ax, (22, y1), (22, y2), VIDEO)

    # LAN
    ax.add_patch(FancyBboxPatch((45, 6), 20, 86, boxstyle="round,pad=0,rounding_size=2",
                                fc=NET[0], ec=NET[1], lw=1.2, ls=":"))
    ax.text(55, 88, "Mạng Wi-Fi LAN", fontsize=9.5, color=NET[1], ha="center", va="center",
            fontweight="bold")
    ax.text(55, 84.5, "192.168.1.0/24", fontsize=8, color=NET[1], ha="center", va="center")

    # Windows workstation
    container(ax, 68, 6, 98, 86, "Máy trạm Windows", PC)

    container(ax, 71, 36, 50, 52, "BackendV2  (ASP.NET Core, cổng 5080)", BACK)
    box(ax, 74, 66, 44, 11, "CameraIngestMiddleware", ["ws /ws/camera/{id}/ingest", "nhận frame, tối đa 2 MiB / message"], BACK)
    box(ax, 74, 53, 44, 9, "CameraRelayRegistry", ["giữ frame mới nhất, phát tới mọi viewer"], BACK)
    box(ax, 74, 40, 21, 9, "CameraView", ["ws .../{id}/view"], BACK, title_size=8.4, line_size=7.2)
    box(ax, 97, 40, 21, 9, "REST API (JWT)", ["/api/Node  /api/Camera"], BACK, title_size=8.4, line_size=7.2)
    arrow(ax, (96, 66), (96, 62), VIDEO)
    arrow(ax, (84.5, 53), (84.5, 49), VIDEO)

    box(ax, 71, 9, 50, 20, "SQL Server  .\\SQLEXPRESS", ["CSDL TunnelSecurityV2", "bảng Nodes:  PI-01 (IP 192.168.1.8)",
                                                          "bảng Cameras:  CAM-PI-01, Protocol = 2 (WebSocket)",
                                                          "StreamUrl = /ws/camera/CAM-PI-01/view"], DB)
    arrow(ax, (107.5, 40), (107.5, 29), CONTROL, both=True, label="EF Core", loff=(4.2, -4))

    container(ax, 125, 9, 38, 79, "Station  (WinUI 3, .NET 8)", STATION)
    box(ax, 128, 66, 32, 11, "Trang Thiết bị", ["AddPiCameraDialog", "tên + IP, cấp mã PI-NN / CAM-PI-NN"], STATION)
    box(ax, 128, 49, 32, 11, "DataService + ApiClient", ["đăng nhập JWT, gọi REST", "nạp topology, sự kiện TopologyLoaded"], STATION)
    box(ax, 128, 32, 32, 11, "LiveVideoViewModel", ["danh sách camera, ô lưới video"], STATION)
    box(ax, 128, 13, 32, 13, "CameraVideoControl", ["WebView2 + canvas", "mở WebSocket /view,", "vẽ từng JPEG"], STATION)
    arrow(ax, (144, 66), (144, 60), CONTROL)
    arrow(ax, (144, 49), (144, 43), CONTROL)
    arrow(ax, (144, 32), (144, 26), CONTROL)

    # Cross-component flows
    arrow(ax, (38, 20.7), (74, 71.5), VIDEO, lw=2.2, label="WebSocket nhị phân\nJPEG ~7-19 KB", lpos=0.47,
          loff=(0, 0.5))
    ax.plot([84.5, 84.5, 124], [40, 32.5, 32.5], color=VIDEO, lw=2.2, solid_capstyle="butt")
    arrow(ax, (124, 32.5), (128, 21), VIDEO, lw=2.2)
    ax.text(117, 33.1, "ws /view", fontsize=7.4, color=VIDEO, ha="center", va="bottom",
            bbox=dict(fc="white", ec="none", pad=0.6, alpha=0.9))
    arrow(ax, (128, 54.5), (118, 44.5), CONTROL, label="HTTP + JWT", lpos=0.5, loff=(0, 1))

    legend(ax, 3, 3.2, [(VIDEO, "-", "Luồng hình ảnh"), ])
    legend(ax, 32, 3.2, [(CONTROL, "-", "Điều khiển / dữ liệu cấu hình")])
    fig.savefig(OUT / "kien-truc-he-thong.png", bbox_inches="tight", facecolor="white")
    plt.close(fig)


def transmission():
    fig, ax = canvas(16, 8.6, 160, 86)
    ax.text(80, 85, "Cấu trúc đường truyền hình ảnh từ Pi tới Station", fontsize=14, fontweight="bold",
            color=INK, ha="center", va="top")

    stages = [
        ("1. Thu hình", ["C270 qua USB (V4L2)", "MJPEG phần cứng", "640×480, 15 fps"], PI),
        ("2. ffmpeg", ["copy, không nén lại", "mjpeg2jpeg chèn DHT", "đẩy ra stdout"], PI),
        ("3. CameraCell", ["tách frame FFD8..FFD9", "giữ frame mới nhất", "on_frame / wait_frame"], PI),
        ("4. Publisher", ["websockets client", "send(bytes) mỗi frame", "mất kết nối: chờ 5 s"], PI),
        ("5. Ingest", ["/ws/camera/{id}/ingest", "ghép fragment", "giới hạn 2 MiB"], BACK),
        ("6. Relay", ["CameraRelayRegistry", "cache frame mới nhất", "khóa gửi mỗi viewer"], BACK),
        ("7. View", ["/ws/camera/{id}/view", "viewer mới nhận ngay", "frame đang cache"], BACK),
        ("8. Hiển thị", ["CameraVideoControl", "WebView2 canvas", "vẽ JPEG lên canvas"], STATION),
    ]
    w, h, gap, x0, y0 = 16.5, 17, 2.3, 2.5, 50
    for i, (title, lines, colors) in enumerate(stages):
        x = x0 + i * (w + gap)
        box(ax, x, y0, w, h, title, lines, colors, title_size=9, line_size=7.2)
        if i < len(stages) - 1:
            arrow(ax, (x + w + 0.2, y0 + h / 2), (x + w + gap - 0.2, y0 + h / 2), VIDEO, lw=1.8)

    def band(x1, x2, text, colors):
        fill, accent = colors
        ax.add_patch(FancyBboxPatch((x1, 70), x2 - x1, 6, boxstyle="round,pad=0,rounding_size=1",
                                    fc=fill, ec=accent, lw=1))
        ax.text((x1 + x2) / 2, 73, text, fontsize=9, fontweight="bold", color=accent, ha="center", va="center")

    span = w + gap
    band(x0, x0 + 4 * span - gap, "Raspberry Pi  (Python 3, ~/tunnel-cam)", PI)
    band(x0 + 4 * span, x0 + 7 * span - gap, "BackendV2  (ASP.NET Core :5080)", BACK)
    band(x0 + 7 * span, x0 + 8 * span - gap, "Station", STATION)
    ax.text(x0 + 4 * span - gap / 2, y0 - 3, "Wi-Fi LAN", fontsize=8, color=NET[1], ha="center",
            fontweight="bold")

    # Message format strip
    ax.text(2.5, 40, "Định dạng một message WebSocket (opcode 0x2 - binary)", fontsize=10.5,
            fontweight="bold", color=INK)
    segs = [("FF D8", 8, "#FCA5A5"), ("APP0 / DQT / DHT / SOF0 / SOS", 32, "#FDE68A"),
            ("dữ liệu ảnh nén (entropy-coded)", 58, "#BFDBFE"), ("FF D9", 8, "#FCA5A5")]
    x = 2.5
    for text, sw, color in segs:
        ax.add_patch(FancyBboxPatch((x, 28), sw, 7, boxstyle="square,pad=0", fc=color, ec=INK, lw=0.8))
        ax.text(x + sw / 2, 31.5, text, fontsize=8, ha="center", va="center", color=INK)
        x += sw
    ax.text(2.5, 25, "Một message = đúng một ảnh JPEG hoàn chỉnh. Không có header riêng: mã camera nằm trong URL, "
            "thời điểm nhận do backend gán.", fontsize=8, color=MUTED, va="top")

    # Metrics table
    metrics = [("Độ phân giải", "640 × 480"), ("Tốc độ khung", "15 fps (đo được ~15.5 fps)"),
               ("Kích thước frame", "~7 - 19 KB"), ("Băng thông", "~0.1 - 0.3 MB/s  (≈1 - 2.3 Mbit/s)"),
               ("Giới hạn message", "2 MiB"), ("Kết nối lại", "Pi: 5 s;  cầu nối thử nghiệm: 3 s")]
    tx, ty = 112, 40
    ax.text(tx, ty, "Thông số", fontsize=10.5, fontweight="bold", color=INK)
    for i, (k, v) in enumerate(metrics):
        yy = ty - 4.4 - i * 3.6
        ax.text(tx, yy, k, fontsize=8, color=MUTED, va="center")
        ax.text(tx + 16, yy, v, fontsize=8, color=INK, va="center")

    ax.text(2.5, 17, "URL theo mã camera:", fontsize=9, fontweight="bold", color=INK)
    ax.text(2.5, 12.5, "Pi đẩy:      ws://<IP-máy-trạm>:5080/ws/camera/CAM-PI-01/ingest", fontsize=8.6,
            family="Consolas", color=VIDEO)
    ax.text(2.5, 8.5, "Station xem: ws://localhost:5080/ws/camera/CAM-PI-01/view", fontsize=8.6,
            family="Consolas", color=STATION[1])
    ax.text(2.5, 4.5, "Xem thử trên Pi: http://192.168.1.8:8080/stream  (MJPEG qua HTTP)", fontsize=8.6,
            family="Consolas", color=PI[1])
    fig.savefig(OUT / "cau-truc-duong-truyen.png", bbox_inches="tight", facecolor="white")
    plt.close(fig)


def registration():
    fig, ax = canvas(16, 10, 160, 100)
    ax.text(80, 99, "Luồng đăng ký camera Pi trên Station", fontsize=14, fontweight="bold", color=INK,
            ha="center", va="top")
    actors = [("Người vận hành", NET), ("AddPiCameraDialog", STATION), ("DataService\n+ ApiClient", STATION),
              ("BackendV2\nREST API", BACK), ("SQL Server", DB), ("LiveVideo\nViewModel", STATION),
              ("Raspberry Pi", PI)]
    xs = [9 + i * 23.5 for i in range(len(actors))]
    top, bottom = 91, 4
    for x, (name, colors) in zip(xs, actors):
        fill, accent = colors
        ax.add_patch(FancyBboxPatch((x - 9, top - 3), 18, 7, boxstyle="round,pad=0,rounding_size=1",
                                    fc=fill, ec=accent, lw=1.3))
        ax.text(x, top + 0.5, name, fontsize=8.4, fontweight="bold", color=accent, ha="center", va="center")
        ax.plot([x, x], [bottom, top - 3], color="#9CA3AF", lw=1, ls=(0, (4, 3)))

    steps = [
        (0, 1, "nhập tên + IP, bấm Thêm thiết bị", CONTROL, "-"),
        (1, 2, "RegisterPiCameraAsync(PI-01, CAM-PI-01)", CONTROL, "-"),
        (2, 3, "POST /api/Node  {Id: PI-01, IpAddress}", CONTROL, "-"),
        (3, 4, "INSERT Nodes", CONTROL, "-"),
        (3, 2, "201 Created", MUTED, "--"),
        (2, 3, "POST /api/Camera  {CAM-PI-01, StreamUrl, Protocol 2}", CONTROL, "-"),
        (3, 4, "INSERT Cameras", CONTROL, "-"),
        (3, 2, "201 Created  (lỗi: DELETE /api/Node để hoàn tác)", MUTED, "--"),
        (2, 3, "GET /api/Node, /api/Sensor, /api/Camera", CONTROL, "-"),
        (2, 5, "sự kiện TopologyLoaded", CONTROL, "-"),
        (2, 1, "kết quả + lệnh khởi chạy cho Pi", MUTED, "--"),
        (1, 0, "hiển thị lệnh, nút Sao chép", MUTED, "--"),
        (0, 6, "chạy lệnh qua SSH: python3 camera_publisher.py ...", CONTROL, "-"),
        (6, 3, "WebSocket /ingest: frame JPEG liên tục", VIDEO, "-"),
    ]
    y = 83
    for i, (a, b, text, color, ls) in enumerate(steps, 1):
        x1, x2 = xs[a], xs[b]
        arrow(ax, (x1, y), (x2, y), color, ls=ls, lw=1.4 if color != VIDEO else 2.0)
        ax.text((x1 + x2) / 2, y + 0.6, f"{i}. {text}", fontsize=7.5, color=color if color != MUTED else INK,
                ha="center", va="bottom", bbox=dict(fc="white", ec="none", pad=0.4, alpha=0.85))
        y -= 5.6
    fig.savefig(OUT / "luong-dang-ky.png", bbox_inches="tight", facecolor="white")
    plt.close(fig)


architecture()
transmission()
registration()
print("ok", sorted(p.name for p in OUT.glob("*.png")))
