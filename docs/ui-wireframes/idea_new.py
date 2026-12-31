"""Alternative ideas, groups 5-7: Devices (V1-V2), Configuration (K1), new screens (N1-N4)."""
from idea_common import ACC, FILL, FILL3, INK, LINE, MAPBG, MUTED, WARN_BG, WHITE, header, idea, make, phone, spark
from wf_draw import FILL2, RED

G_DEV = "Thiết bị"
G_CFG = "Cấu hình"
G_NEW = "Màn hình mới đề xuất"


def topology():
    def b(c):
        header(c, "Thiết bị · Sơ đồ kết nối", "Từ máy chủ trạm đến từng node, kèm chất lượng đường truyền")
        c.region(1, "Máy chủ trạm", (40, 420, 170, 90), "Một khối gốc ở trái: máy chủ trạm và trạng thái dịch vụ.",
                 "Mọi thứ khác phụ thuộc khối này, nên đặt ở gốc cây.", fill=FILL2)
        gws = [(330, 200), (330, 380), (330, 560), (330, 740)]
        for i, (x, y) in enumerate(gws):
            c.line(210, 465, x, y + 35, LINE, 3)
            c.rect(x, y, 180, 70, fill=WHITE if i != 3 else WARN_BG, outline=INK if i == 3 else LINE, radius=6)
            c.text(x + 12, y + 8, f"Gateway {['DC', 'PDP', 'HHT', 'LG'][i]}", 15, True)
            c.text(x + 12, y + 38, "RS485 · 12 ms" if i != 3 else "Mất gói 18 %", 12, True, RED if i == 3 else MUTED)
        for k in range(4):
            c.line(510, 235, 640, 150 + k * 40, LINE, 2)
            c.rect(640, 134 + k * 40, 170, 32, fill=WHITE, radius=5)
            c.text(656, 140 + k * 40, f"DC-{k + 1:02d}", 13, True)
        c.region(2, "Gateway tuyến", (318, 188, 204, 634), "Mỗi tuyến một gateway, ghi giao thức và độ trễ hoặc tỉ lệ mất gói.",
                 "Khi cả tuyến mất kết nối, nhìn là biết lỗi ở gateway chứ không phải ở từng node.", fill=None, dashed=True, label=False, badge=(204, 0))
        for k in range(5):
            y = 640 + k * 46
            c.line(510, 775, 640, y + 18, INK if k == 2 else LINE, 4 if k == 2 else 2)
            c.rect(640, y, 170, 38, fill=WHITE, outline=INK if k == 2 else LINE, dashed=k == 2, radius=5)
            c.glyph(660, y + 19, "ring" if k == 2 else "circle", 7)
            c.text(678, y + 8, f"LG-{k + 6:02d}", 14, True)
        c.region(3, "Node của gateway", (640, 640, 170, 230), "Các node của gateway đang mở, mỗi node một hộp, đường nối dày mỏng theo cường độ tín hiệu.",
                 "Thấy node nào có tín hiệu yếu trước khi nó mất hẳn.", fill=None, label=False, badge=(170, 0))
        c.region(4, "Node mất kết nối", (630, 726, 190, 56), "Hộp viền nét đứt, vòng rỗng, đường nối đậm.",
                 "Chỉ ra đúng đoạn đường truyền có vấn đề.", fill=None, dashed=True, label=False, badge=(190, 28))
        c.region(5, "Ngăn chi tiết thiết bị", (1100, 126, 476, 750), "Thông tin thiết bị đang chọn: loại, firmware, pin, RSSI, lần gửi cuối, lịch sử 7 ngày, nút Khởi động lại và Gửi lệnh kiểm tra.",
                 "Từ sơ đồ đi thẳng tới hành động sửa chữa.", fill=WHITE)
        for i, (k, v) in enumerate([("Thiết bị", "LG-08 · Node cảm biến"), ("Firmware", "2.3.1"), ("Pin", "34 %"), ("RSSI", "-91 dBm"), ("Gửi cuối", "08:12 (22 phút trước)")]):
            c.text(1120, 170 + i * 40, k, 15, False, MUTED)
            c.text(1260, 170 + i * 40, v, 15, True)
        c.rect(1120, 380, 436, 200, fill=FILL, radius=5)
        c.text(1134, 388, "RSSI 7 ngày", 13, True, MUTED)
        spark(c, 1140, 414, 396, 146, 4)
        c.btn(1120, 800, 210, 44, "Khởi động lại", False, 14)
        c.btn(1346, 800, 210, 44, "Gửi lệnh kiểm tra", True, 14)
    return make("V1_topology.png", "Ý TƯỞNG V1 · Thiết bị dạng sơ đồ kết nối", "Màn hình 2", b)


def health_row(c, r, y):
    bad = r < 3
    if bad:
        c.d.rectangle((24, y - 6, 1576, y + 52), fill=WARN_BG)
    c.line(24, y + 54, 1576, y + 54, FILL3, 1)
    c.text(40, y + 10, f"LG-{r + 1:02d}", 15, True)
    pct = [0.12, 0.18, 0.55, 0.8, 0.9, 0.7, 0.85, 0.95, 0.6, 0.75][r]
    c.rect(240, y + 12, 200, 20, fill=WHITE, radius=3)
    c.d.rectangle((240, y + 12, 240 + 200 * pct, y + 32), fill=INK if pct < 0.2 else FILL3)
    c.text(450, y + 10, f"{int(pct * 100)} %", 13, True)
    for k in range(5):
        h = 8 + k * 6
        c.d.rectangle((520 + k * 14, y + 40 - h, 530 + k * 14, y + 40), fill=INK if k < (2 if r == 2 else 4) else FILL3)
    c.text(720, y + 10, "99.2 %", 14)
    c.text(940, y + 10, "22 phút" if r == 0 else "8 giây", 14, r == 0, RED if r == 0 else INK)
    c.text(1140, y + 10, "2.1.0" if r == 1 else "2.3.1", 14, r == 1)
    c.text(1320, y + 10, "Thay pin" if r < 2 else ("Kiểm tra anten" if r == 2 else "-"), 14, bad)


def health_matrix():
    def b(c):
        header(c, "Thiết bị · Sức khỏe", "40 node, 6 chỉ số, sắp theo mức cần bảo trì")
        c.region(1, "Bộ lọc nhanh", (24, 126, 1552, 50), "Nút: Tất cả, Cần bảo trì (7), Pin dưới 20 %, Tín hiệu yếu, Firmware cũ.",
                 "Mỗi nút là một danh sách việc cho đội kỹ thuật.", label=False)
        c.seg(40, 133, ["Tất cả", "Cần bảo trì (7)", "Pin < 20 %", "Tín hiệu yếu", "Firmware cũ"], 1, 36, 14, 13)
        for t, x in zip(["NODE", "PIN", "TÍN HIỆU", "HOẠT ĐỘNG", "GỬI CUỐI", "FIRMWARE", "VIỆC BẢO TRÌ"], [40, 240, 520, 720, 940, 1140, 1320]):
            c.text(x, 196, t, 13, True, MUTED)
        for r in range(10):
            health_row(c, r, 226 + r * 62)
        c.region(2, "Thanh pin có số", (230, 218, 270, 62), "Thanh ngang kèm phần trăm. Dưới 20 % thì thanh đậm.",
                 "Đọc nhanh bằng độ dài, chính xác bằng số.", fill=None, dashed=True, label=False, badge=(270, 0))
        c.region(3, "Vạch tín hiệu", (510, 218, 130, 62), "Năm vạch như điện thoại, vạch đậm là cường độ, giá trị dBm hiện khi rê chuột.",
                 "Biểu tượng ai cũng đọc được, không cần hiểu dBm.", fill=None, dashed=True, label=False, badge=(130, 0))
        c.region(4, "Cột việc bảo trì", (1310, 218, 266, 186), "Việc cần làm được suy ra từ các chỉ số: Thay pin, Kiểm tra anten, Cập nhật firmware.",
                 "Chuyển dữ liệu thành việc cụ thể cho đội kỹ thuật.", fill=None, dashed=True, label=False, badge=(266, 0))
        c.region(5, "Xuất phiếu bảo trì", (24, 840, 1552, 36), "Nút xuất danh sách đang lọc thành phiếu công việc in được.",
                 "Đội đi hiện trường mang theo đúng danh sách.", fill=FILL, label=False, badge=(0, 18))
        c.text(50, 846, "Xuất phiếu bảo trì (7 node)  ·  In  ·  Gửi cho đội kỹ thuật", 14, True, ACC)
    return make("V2_health.png", "Ý TƯỞNG V2 · Ma trận sức khỏe thiết bị", "Màn hình 2", b)


def threshold_editor():
    def b(c):
        header(c, "Cấu hình · Ngưỡng cảnh báo", "Chỉnh ngưỡng và xem trước ảnh hưởng trên dữ liệu 7 ngày qua")
        c.region(1, "Chọn cảm biến", (24, 126, 300, 750), "Danh sách loại cảm biến và node, có ô tìm kiếm. Có thể chọn một loại cho mọi node.",
                 "Đặt ngưỡng chung cho cả loại, rồi ghi đè cho từng node đặc biệt.", fill=WHITE, label=False)
        c.field(36, 140, 276, 36, "Tìm cảm biến...", 13)
        c.rows(36, 190, 276, 520, 10, cols=(0.3, 0.6), highlight=(2,))
        c.region(2, "Biểu đồ 7 ngày, ngưỡng kéo được", (336, 126, 860, 500), "Dữ liệu thật 7 ngày qua và hai đường ngưỡng (Cảnh báo, Khẩn cấp) có tay nắm để kéo lên xuống.",
                 "Đặt ngưỡng dựa trên dữ liệu thật, không đoán.", fill=WHITE, label=False)
        pts = []
        for i in range(40):
            v = 0.3 + 0.25 * ((i * 7) % 11) / 11 + (0.35 if i in (17, 18, 31) else 0)
            pts.append((360 + i * 20.5, 590 - v * 360))
        c.poly(pts, INK, 2)
        c.line_dashed(350, 380, 1180, 380, LINE, 3)
        c.line_dashed(350, 280, 1180, 280, RED, 3)
        c.rect(1150, 366, 30, 28, fill=ACC, outline=ACC, radius=4)
        c.rect(1150, 266, 30, 28, fill=RED, outline=RED, radius=4)
        c.text(360, 352, "Cảnh báo 1.2 m", 13, True, MUTED)
        c.text(360, 252, "Khẩn cấp 1.5 m", 13, True, RED)
        c.region(3, "Tay nắm ngưỡng", (1140, 256, 50, 150), "Ô vuông ở đầu đường ngưỡng, kéo để đổi, hoặc gõ số ở ô bên phải.",
                 "Kéo để thử nhanh, gõ số để chính xác.", fill=None, dashed=True, label=False, badge=(50, 0))
        c.region(4, "Ước tính ảnh hưởng", (1208, 126, 368, 500), "Với ngưỡng mới, 7 ngày qua sẽ sinh bao nhiêu cảnh báo, so với ngưỡng hiện tại.",
                 "Thấy trước việc nới hay siết ngưỡng làm tăng hay giảm khối lượng việc cho người trực.", fill=WHITE, label=False)
        c.text(1228, 170, "Ngưỡng hiện tại", 15, False, MUTED)
        c.text(1228, 196, "41 cảnh báo / 7 ngày", 22, True)
        c.text(1228, 260, "Ngưỡng mới", 15, False, MUTED)
        c.text(1228, 286, "23 cảnh báo / 7 ngày", 22, True, ACC)
        c.text(1228, 340, "Không bỏ lỡ sự cố nào đã", 15, True)
        c.text(1228, 362, "được xác nhận là thật", 15, True)
        c.text(1228, 396, "Cảnh báo        Khẩn cấp", 13, True, MUTED)
        c.field(1228, 420, 160, 40, "1.2", 15)
        c.field(1398, 420, 160, 40, "1.5", 15)
        c.region(5, "Lưu có lý do", (336, 640, 1240, 236), "Ô lý do thay đổi bắt buộc, phạm vi áp dụng (một node hay cả loại), nút Lưu. Lịch sử thay đổi ngay bên dưới.",
                 "Ngưỡng ảnh hưởng an toàn nên mọi thay đổi phải có lý do và người chịu trách nhiệm.", fill=WHITE, label=False)
        c.field(356, 680, 700, 40, "Lý do thay đổi (bắt buộc)", 13)
        c.seg(1070, 680, ["Chỉ node này", "Cả loại cảm biến"], 0, 40, 14, 13)
        c.btn(1420, 680, 140, 40, "Lưu", True, 14)
        c.rows(356, 740, 1204, 120, 3, cols=(0.15, 0.2, 0.4, 0.2))
    return make("K1_threshold.png", "Ý TƯỞNG K1 · Chỉnh ngưỡng có xem trước", "Màn hình 2", b)


def handover():
    def b(c):
        header(c, "Bàn giao ca · Ca đêm 22:00 - 06:00", "Người giao: Nguyễn A  ·  Người nhận: Trần B")
        c.region(1, "Tóm tắt ca", (24, 126, 1552, 100), "Bốn số: cảnh báo phát sinh, đã đóng, còn mở, thời gian xác nhận trung bình.",
                 "Người nhận ca nắm ngay ca trước bận hay yên.", label=False)
        for i, (k, v) in enumerate([("Phát sinh", "18"), ("Đã đóng", "15"), ("Còn mở", "3"), ("Xác nhận trung bình", "1 phút 40")]):
            c.rect(40 + i * 384, 136, 368, 80, fill=WHITE, radius=6)
            c.text(56 + i * 384, 144, k, 14, False, MUTED)
            c.text(56 + i * 384, 166, v, 30, True)
        c.region(2, "Việc còn mở", (24, 238, 760, 470), "Các sự cố chưa đóng, mỗi dòng có ghi chú của người giao (đang chờ gì, đã gọi ai).",
                 "Không việc nào rơi giữa hai ca. Ghi chú nói rõ bước tiếp theo.", fill=WHITE, label=False)
        notes = ["Đã báo đội thoát nước, hẹn kiểm tra lúc 07:00.", "Đã tạo phiếu thay pin, chờ đội kỹ thuật.", "Đang theo dõi, chưa vượt ngưỡng khẩn cấp."]
        for i in range(3):
            y = 276 + i * 140
            c.rect(40, y, 728, 128, fill=WARN_BG if i == 0 else FILL, radius=6)
            c.glyph(62, y + 22, ["diamond", "square", "square"][i], 8)
            c.text(80, y + 10, ["Mực nước cao PDP-07", "Pin yếu LG-02", "Độ ẩm HHT-03"][i], 16, True)
            c.text(56, y + 44, "Ghi chú: " + notes[i], 14)
            c.text(56, y + 74, "Đang xử lý · 2 giờ 10 phút", 13, False, MUTED)
        c.region(3, "Danh sách kiểm tra bàn giao", (796, 238, 780, 470), "Các mục người nhận phải tick: đã xem việc còn mở, đã xem camera, đã biết thiết bị mất kết nối, đã đọc ghi chú đặc biệt.",
                 "Bàn giao có cấu trúc thay vì nói miệng, giảm việc sót.", fill=WHITE, label=False)
        for i, t in enumerate(["Đã xem 3 việc còn mở", "Đã xem camera cả 4 tuyến", "Đã biết 1 node mất kết nối (LG-09)", "Đã đọc ghi chú đặc biệt của ca"]):
            y = 280 + i * 70
            c.rect(816, y, 26, 26, fill=ACC if i < 2 else WHITE, radius=4)
            c.text(856, y + 2, t, 16, i >= 2)
        c.region(4, "Ghi chú đặc biệt", (816, 570, 740, 120), "Ô chữ tự do cho thông tin ngoài hệ thống (thi công, thời tiết, dặn dò).",
                 "Những điều hệ thống không biết vẫn được truyền lại.", fill=FILL, label=False)
        c.text(832, 600, "Có thi công tại DC-03 đến 10:00, PIR có thể báo giả.", 15)
        c.region(5, "Ký nhận hai bên", (24, 720, 1552, 156), "Hai ô xác nhận của người giao và người nhận. Nút Hoàn tất bàn giao chỉ bật khi đủ tick. Biên bản được lưu và in được.",
                 "Rõ trách nhiệm từ thời điểm nào thuộc về ai.", fill=WHITE, label=False)
        c.rect(40, 750, 600, 100, fill=FILL, radius=6)
        c.text(56, 762, "Người giao: Nguyễn A · đã xác nhận 05:58", 16, True)
        c.rect(660, 750, 600, 100, fill=WHITE, dashed=True, radius=6)
        c.text(676, 762, "Người nhận: Trần B · chờ xác nhận", 16, True, MUTED)
        c.btn(1280, 776, 280, 50, "Hoàn tất bàn giao", True, 16)
    return make("N1_handover.png", "Ý TƯỞNG N1 · Bàn giao ca", "Màn hình 2", b)


def audit_log():
    def b(c):
        header(c, "Nhật ký vận hành", "Mọi thao tác của người dùng và hệ thống, không sửa xóa được")
        c.region(1, "Lọc nhật ký", (24, 126, 1552, 50), "Khoảng thời gian, người thực hiện, loại thao tác (xác nhận, đổi ngưỡng, đăng nhập, gửi lệnh), đối tượng.",
                 "Trả lời nhanh câu hỏi: ai đã làm gì với node này hôm qua.", label=False)
        c.seg(40, 133, ["24 giờ", "7 ngày", "30 ngày"], 0, 36, 14, 13)
        c.field(330, 133, 180, 36, "Người thực hiện", 13)
        c.field(520, 133, 180, 36, "Loại thao tác", 13)
        c.field(710, 133, 260, 36, "Đối tượng (node, cảnh báo)", 13)
        c.region(2, "Dòng thời gian thao tác", (24, 188, 900, 688), "Mỗi dòng: giờ, người, động từ, đối tượng. Thao tác nhạy cảm có dấu riêng.",
                 "Đọc như một câu chuyện theo thời gian, không phải bảng log thô.", fill=WHITE, label=False)
        items = [("08:34", "Trần B", "xác nhận cảnh báo", "Xâm nhập DC-05", False), ("08:20", "Nguyễn A", "đổi ngưỡng mực nước", "PDP-07: 1.2 m thành 1.4 m", True),
                 ("08:12", "Hệ thống", "ghi nhận mất kết nối", "LG-09", False), ("07:58", "Nguyễn A", "gửi lệnh khởi động lại", "LG-09", True),
                 ("07:40", "Trần B", "đăng nhập", "Máy trạm 2", False), ("07:02", "Lê C", "xuất báo cáo", "Tháng 10", False)]
        for i, (t, who, verb, obj, sens) in enumerate(items):
            y = 210 + i * 108
            c.text(44, y + 8, t, 16, True)
            c.line(130, y, 130, y + 108, FILL3, 2)
            c.glyph(130, y + 18, "diamond" if sens else "circle", 7, ACC if sens else LINE)
            c.rect(150, y, 760, 92, fill=WARN_BG if sens else FILL, radius=5)
            c.text(166, y + 12, f"{who} {verb}", 16, True)
            c.text(166, y + 48, obj, 14, False, MUTED)
        c.region(3, "Thao tác nhạy cảm", (150, 318, 760, 92), "Đổi ngưỡng, gửi lệnh tới thiết bị, đổi quyền: nền cam và dấu thoi.",
                 "Thao tác ảnh hưởng an toàn được làm nổi để kiểm tra sau.", fill=None, dashed=True, label=False, badge=(760, 0))
        c.region(4, "Chi tiết trước và sau", (936, 188, 640, 520), "Giá trị trước, giá trị sau, lý do người dùng nhập, máy thực hiện, liên kết tới đối tượng.",
                 "Đủ bằng chứng để giải thích một thay đổi khi có sự cố.", fill=WHITE, label=False)
        for i, (k, v) in enumerate([("Thao tác", "Đổi ngưỡng mực nước"), ("Đối tượng", "PDP-07"), ("Trước", "1.2 m"), ("Sau", "1.4 m"), ("Lý do", "Mùa khô, giảm báo giả"), ("Máy", "Máy trạm 1")]):
            c.text(956, 228 + i * 56, k, 15, False, MUTED)
            c.text(1110, 228 + i * 56, v, 17, True)
        c.region(5, "Xuất và in", (936, 720, 640, 156), "Xuất nhật ký đang lọc ra CSV hoặc PDF.",
                 "Phục vụ thanh tra và báo cáo sự cố.", fill=FILL, label=False)
        c.btn(956, 770, 160, 44, "Xuất CSV", False, 14)
        c.btn(1130, 770, 160, 44, "Xuất PDF", True, 14)
    return make("N2_audit_log.png", "Ý TƯỞNG N2 · Nhật ký vận hành", "Màn hình 2", b)


def command_palette():
    def b(c):
        c.d.rectangle((2, 42, 1597, 897), fill=(150, 158, 170))
        c.region(1, "Lớp mờ nền", (24, 56, 1552, 820), "Cửa sổ phía sau bị làm tối khi mở bảng lệnh.", "Tập trung vào ô tìm kiếm. Esc để đóng.",
                 fill=None, label=False)
        c.rect(380, 120, 840, 600, fill=WHITE, outline=INK, width=2, radius=10)
        c.region(2, "Ô tìm kiếm", (400, 140, 800, 60), "Ô gõ, mở bằng Ctrl+K từ bất kỳ cửa sổ nào.",
                 "Đi tới mọi thứ bằng bàn phím trong hai giây: node, cảnh báo, trang, lệnh.", fill=WHITE, label=False)
        c.text(420, 154, "dc-05", 22, True)
        c.text(1180, 158, "Ctrl+K", 13, True, MUTED, anchor="ra")
        groups = [("NODE", ["DC-05 · Hố ga Đội Cấn 5 · Nghiêm trọng"]), ("CẢNH BÁO", ["Xâm nhập DC-05 · 2 phút", "Độ ẩm cao DC-05 · hôm qua"]),
                  ("CAMERA", ["Camera DC-05 · Đang phát"]), ("LỆNH", ["Xác nhận mọi cảnh báo của DC-05", "Mở xem lại camera DC-05"])]
        y = 214
        for gi, (g, items) in enumerate(groups):
            c.text(420, y, g, 12, True, MUTED)
            y += 24
            for it in items:
                sel = gi == 0
                c.rect(400, y, 800, 44, fill=(222, 232, 250) if sel else WHITE, outline=ACC if sel else WHITE, radius=5)
                c.text(420, y + 11, it, 16, sel)
                if sel:
                    c.text(1180, y + 13, "Enter", 13, True, ACC, anchor="ra")
                y += 50
            y += 8
        c.region(3, "Kết quả nhóm theo loại", (400, 208, 800, 296), "Kết quả chia nhóm: Node, Cảnh báo, Camera. Dòng đầu được chọn sẵn.",
                 "Một ô tìm duy nhất cho mọi thứ. Gõ mã node là thấy tất cả những gì liên quan.", fill=None, label=False, badge=(800, 0))
        c.region(4, "Lệnh hành động", (400, 506, 800, 134), "Các lệnh làm được ngay: xác nhận, mở xem lại camera, xuất báo cáo.",
                 "Người dùng quen bàn phím làm việc nhanh hơn chuột nhiều lần.", fill=None, dashed=True, label=False, badge=(800, 0))
        c.region(5, "Gợi ý phím", (400, 656, 800, 40), "Mũi tên chọn, Enter mở, Tab đổi nhóm, Esc đóng.", "Không bắt người dùng phải nhớ.", fill=FILL, label=False)
        c.text(420, 664, "Lên/Xuống chọn  ·  Enter mở  ·  Tab đổi nhóm  ·  Esc đóng", 14, False, MUTED)
    return make("N3_command_palette.png", "Ý TƯỞNG N3 · Bảng lệnh nhanh (Ctrl+K)", "Mọi cửa sổ", b)


def mobile():
    def b(c):
        x1, y1, w1, h1 = phone(c, 80, 60)
        c.region(1, "Danh sách việc hiện trường", (x1, y1, w1, h1), "Việc được giao cho kỹ thuật viên: sự cố, node, khoảng cách, mức độ.",
                 "Kỹ thuật viên ngoài hiện trường biết phải đến đâu trước.", fill=WHITE, label=False)
        c.text(x1 + 12, y1 + 14, "Việc của tôi (3)", 20, True)
        for i in range(3):
            y = y1 + 60 + i * 120
            c.rect(x1 + 10, y, w1 - 20, 108, fill=WARN_BG if i == 0 else FILL, radius=8)
            c.glyph(x1 + 32, y + 24, ["triangle", "diamond", "square"][i], 9, RED if i == 0 else INK)
            c.text(x1 + 50, y + 12, ["Xâm nhập", "Mực nước cao", "Thay pin"][i], 17, True)
            c.text(x1 + 22, y + 46, ["DC-05", "PDP-07", "LG-02"][i] + " · cách 350 m", 14, False, MUTED)
            c.text(x1 + 22, y + 74, "Giao lúc 08:35", 13, False, MUTED)
        x2, y2, w2, _ = phone(c, 520, 60)
        c.text(x2 + 12, y2 + 14, "DC-05 · Hố ga Đội Cấn 5", 17, True)
        c.region(2, "Bản đồ chỉ đường", (x2, y2 + 50, w2, 200), "Bản đồ nhỏ với vị trí hố ga và nút mở ứng dụng chỉ đường.",
                 "Tìm đúng nắp hố ga ngoài đường.", fill=MAPBG, label=False)
        c.glyph(x2 + w2 / 2, y2 + 150, "triangle", 14, RED)
        c.region(3, "Số đo trực tiếp", (x2, y2 + 262, w2, 170), "Các cảm biến của node đang đứng cạnh, cập nhật trực tiếp.",
                 "Sau khi sửa, kỹ thuật viên thấy ngay cảm biến đã về bình thường chưa.", fill=WHITE, label=False)
        c.rows(x2 + 8, y2 + 294, w2 - 16, 130, 4, cols=(0.4, 0.4))
        c.region(4, "Báo cáo tại chỗ", (x2, y2 + 444, w2, 266), "Nút Đã đến hiện trường, Chụp ảnh, Ghi chú giọng nói, Hoàn thành.",
                 "Trạng thái và bằng chứng về trung tâm ngay, người trực không phải gọi điện hỏi.", fill=WHITE, label=False)
        for i, t in enumerate(["Đã đến hiện trường", "Chụp ảnh", "Ghi chú giọng nói"]):
            c.btn(x2 + 12, y2 + 476 + i * 58, w2 - 24, 48, t, False, 15)
        c.btn(x2 + 12, y2 + 650, w2 - 24, 48, "Hoàn thành", True, 15)
        c.region(5, "Đồng bộ với trung tâm", (960, 200, 600, 460), "Mỗi thao tác trên điện thoại hiện ngay trong nhật ký sự cố ở trung tâm, kèm ảnh và vị trí GPS.",
                 "Trung tâm và hiện trường nhìn cùng một sự cố, cùng một dòng thời gian.", fill=FILL)
        c.rows(980, 260, 560, 360, 6, cols=(0.15, 0.25, 0.5))
    return make("N4_mobile.png", "Ý TƯỞNG N4 · Ứng dụng di động cho kỹ thuật viên", "Điện thoại", b)


def ideas_new():
    return [
        idea("V1", G_DEV, "Sơ đồ kết nối thiết bị", "Màn hình 2",
             ["Thay bảng thiết bị bằng cây kết nối: máy chủ trạm, gateway từng tuyến, node. Đường nối thể hiện chất lượng truyền."],
             topology(), "Hình V1. Cây kết nối với gateway lỗi và node mất kết nối",
             ["Phân biệt lỗi gateway (cả tuyến mất) với lỗi node đơn lẻ.", "Thấy tín hiệu yếu trước khi node mất hẳn.", "Hữu ích khi lắp đặt và chẩn đoán."],
             ["Cây rộng khó đọc khi có hàng trăm node, cần thu gọn theo nhánh.", "Cần dữ liệu chất lượng đường truyền từ gateway."],
             "Chọn làm thẻ thứ hai của trang Thiết bị, cạnh bảng danh sách."),
        idea("V2", G_DEV, "Ma trận sức khỏe thiết bị", "Màn hình 2",
             ["Một bảng tập trung vào bảo trì: pin, tín hiệu, tỉ lệ hoạt động, lần gửi cuối, firmware, và việc cần làm."],
             health_matrix(), "Hình V2. Thanh pin, vạch tín hiệu và cột việc bảo trì",
             ["Biến dữ liệu thiết bị thành danh sách việc cụ thể.", "Xuất phiếu bảo trì cho đội hiện trường.", "Phát hiện sớm node sắp hỏng."],
             ["Cần quy tắc suy ra việc bảo trì.", "Trùng một phần với bảng danh sách thiết bị hiện tại."],
             "Chọn để thay bảng danh sách hiện tại, vì nó trả lời cùng câu hỏi nhưng chỉ ra việc phải làm."),
        idea("K1", G_CFG, "Chỉnh ngưỡng có xem trước", "Màn hình 2",
             ["Màn hình chỉnh ngưỡng vẽ dữ liệu thật 7 ngày qua, cho kéo đường ngưỡng và ước tính trước số cảnh báo sẽ sinh ra."],
             threshold_editor(), "Hình K1. Biểu đồ có tay nắm ngưỡng và ô ước tính ảnh hưởng",
             ["Đặt ngưỡng dựa trên dữ liệu, không đoán.", "Thấy trước hệ quả: ít báo giả hơn nhưng có bỏ lỡ sự cố thật không.", "Bắt buộc lý do, có lịch sử thay đổi."],
             ["Ước tính dựa trên quá khứ, không bảo đảm cho tương lai.", "Cần truy vấn dữ liệu 7 ngày đủ nhanh."],
             "Nên làm, vì ngưỡng là cấu hình có rủi ro an toàn cao nhất của hệ thống."),
        idea("N1", G_NEW, "Bàn giao ca", "Màn hình 2",
             ["Một màn hình có cấu trúc cho lúc đổi ca: tóm tắt ca, việc còn mở kèm ghi chú, danh sách kiểm tra và ký nhận hai bên."],
             handover(), "Hình N1. Tóm tắt, việc còn mở, danh sách kiểm tra và ký nhận",
             ["Không việc nào rơi giữa hai ca.", "Rõ trách nhiệm theo thời điểm.", "Biên bản bàn giao có sẵn cho báo cáo."],
             ["Thêm một bước vào lúc đổi ca, cần quy định thì mới được dùng.", "Cần gắn với lịch ca trực."],
             "Nên có nếu trạm trực 24/7 với nhiều ca."),
        idea("N2", G_NEW, "Nhật ký vận hành", "Màn hình 2",
             ["Một trang đọc nhật ký mọi thao tác: ai làm gì, lúc nào, với đối tượng nào, giá trị trước và sau."],
             audit_log(), "Hình N2. Dòng thời gian thao tác và ngăn chi tiết trước/sau",
             ["Truy được nguyên nhân khi có sự cố do thao tác người.", "Thao tác nhạy cảm được làm nổi.", "Phục vụ thanh tra."],
             ["Cần backend ghi đủ và không cho sửa.", "Phải phân quyền: không phải ai cũng được xem."],
             "Nên có cho quản trị viên và trưởng ca."),
        idea("N3", G_NEW, "Bảng lệnh nhanh (Ctrl+K)", "Mọi cửa sổ",
             ["Một ô tìm kiếm mở bằng Ctrl+K ở mọi cửa sổ, tìm được node, cảnh báo, camera, trang và chạy lệnh."],
             command_palette(), "Hình N3. Bảng lệnh phủ lên cửa sổ, kết quả chia nhóm",
             ["Đi tới bất cứ đâu trong hai giây.", "Người dùng thành thạo làm việc nhanh hơn nhiều.", "Không chiếm chỗ trên giao diện khi không dùng."],
             ["Người mới không biết có tính năng này, cần gợi ý trên thanh đầu.", "Lệnh nguy hiểm vẫn phải qua hộp xác nhận."],
             "Rẻ mà giá trị cao. Nên làm sớm."),
        idea("N4", G_NEW, "Ứng dụng di động cho kỹ thuật viên", "Điện thoại",
             ["Một ứng dụng nhỏ cho người đi hiện trường: nhận việc, chỉ đường tới hố ga, xem số đo trực tiếp, báo cáo kèm ảnh."],
             mobile(), "Hình N4. Danh sách việc, chi tiết hố ga và đồng bộ về trung tâm",
             ["Khép kín vòng xử lý: từ cảnh báo ở trung tâm tới người sửa ở hiện trường.", "Ảnh và vị trí GPS làm bằng chứng.", "Người trực không phải gọi điện hỏi tiến độ."],
             ["Là một sản phẩm mới, ngoài phạm vi ứng dụng WinUI hiện tại.", "Cần mạng di động và bảo mật thiết bị cá nhân."],
             "Để dành cho giai đoạn sau, khi luồng xử lý cảnh báo đã ổn định."),
    ]
