"""Wireframe pages, part B: sensors, camera, gallery, devices, configuration, users."""
from wf_draw import ACC, FILL, FILL2, FILL3, INK, LINE, MUTED, RED, WHITE, Canvas
from wf_pages_a import make

DARK = (20, 24, 32)
LIGHT = (180, 188, 200)


# --------------------------------------------------------------------------
def sensors():
    def b(c):
        c.region(1, "Tiêu đề và thanh công cụ", (24, 56, 1552, 60), "Tên trang, số ô đang hiển thị và số bất thường, chọn bố cục (2x2, 3x3, 4x3), chọn khoảng thời gian (5 phút, 1 giờ, 24 giờ), nút Lấp đầy bằng cảm biến bất thường.",
                 "Chọn cách xem. Nút Lấp đầy tự đưa cảm biến bất thường lên bảng thay vì để người trực tự dò trong hàng trăm cảm biến.", label=False)
        c.text(40, 66, "Giám sát cảm biến", 24, True)
        c.seg(760, 66, ["2x2", "3x3", "4x3"], 1, 36, 14, 13)
        c.seg(960, 66, ["5 phút", "1 giờ", "24 giờ"], 1, 36, 14, 13)
        c.btn(1230, 66, 320, 36, "Lấp đầy bằng cảm biến bất thường", False, 13)
        c.region(2, "Danh sách cảm biến theo node", (24, 126, 330, 750), "Ô tìm kiếm và danh sách gom theo node, mỗi cảm biến có ô tick, nhãn loại, trạng thái. Node có cảm biến bất thường tự mở sẵn.",
                 "Chọn cảm biến nào lên bảng. Gom theo node để biết cảm biến nào cùng một vị trí.", fill=WHITE, label=False)
        c.field(36, 138, 306, 36, "Tìm node, cảm biến...", 13)
        c.rows(36, 190, 306, 560, 12, cols=(0.12, 0.2, 0.4, 0.2))
        c.region(3, "Lưới thẻ cảm biến", (370, 126, 1206, 750), "Lưới các thẻ biểu đồ theo bố cục đã chọn. Cảm biến bất thường xếp đầu tiên.",
                 "Theo dõi nhiều cảm biến cùng lúc. Mặc định là những cảm biến cần chú ý nhất.", fill=FILL2, label=False)
        for r in range(3):
            for k in range(3):
                x, y = 380 + k * 400, 136 + r * 246
                c.rect(x, y, 392, 238, fill=WHITE, radius=6)
                c.text(x + 14, y + 10, "TEMP  Nhiệt độ", 14, True)
                c.text(x + 14, y + 60, "38.6", 30, True)
                c.poly([(x + 14, y + 190), (x + 100, y + 170), (x + 190, y + 180), (x + 280, y + 150), (x + 378, y + 140)], LINE, 3)
        c.region(4, "Một thẻ cảm biến", (380, 136, 392, 238), "Mỗi thẻ gồm tên cảm biến, node, giá trị lớn, trạng thái và biểu đồ có đường ngưỡng (xem Hình 9).",
                 "Một thẻ đọc được trong một cái nhìn: số hiện tại, đang ở mức nào, xu hướng ra sao.", fill=None, dashed=True, label=False, badge=(8, 0))
        c.region(5, "Ô trống", (1180, 628, 392, 238), "Ô nét đứt ghi Tick chọn cảm biến ở danh sách.", "Cho biết còn chỗ trống và cách điền, không để khoảng trống khó hiểu.", fill=WHITE, dashed=True, label=False)
        c.ctext(1180, 628, 392, 238, "Ô trống: tick chọn cảm biến ở danh sách", 15, False, MUTED)
    return make("07_sensors.png", "MÀN HÌNH 2 · Giám sát cảm biến", "Màn hình 2", b)


def sensor_card():
    def b(c):
        c.rect(180, 90, 1240, 740, fill=WHITE, radius=8)
        c.region(1, "Nhãn loại, tên và node", (200, 110, 640, 90), "Nhãn TEMP/HUM/RAD, tên cảm biến, mã node và tên node.",
                 "Biết đang xem cảm biến nào ở đâu.", fill=FILL, label=False)
        c.text(220, 126, "TEMP   Nhiệt độ", 22, True)
        c.text(220, 164, "PDP-05 · Hố ga Phan Đình Phùng 5", 15, False, MUTED)
        c.region(2, "Nút phóng to và bỏ khỏi bảng", (1180, 110, 220, 90), "Hai nút luôn hiện: phóng to toàn màn hình và bỏ thẻ khỏi bảng.",
                 "Không ẩn tới khi rê chuột, để thao tác được cả khi đang gấp. Esc thu nhỏ.", fill=FILL, label=False)
        c.btn(1210, 130, 70, 44, "Phóng", size=14)
        c.btn(1300, 130, 70, 44, "Bỏ", size=14)
        c.region(3, "Giá trị lớn và đơn vị", (200, 214, 480, 110), "Số đo hiện tại cỡ chữ lớn kèm đơn vị.", "Con số quan trọng nhất của thẻ, đọc được từ xa.", fill=FILL, label=False)
        c.text(220, 232, "38.6", 64, True)
        c.text(420, 276, "°C", 24, False, MUTED)
        c.region(4, "Trạng thái bằng hình và chữ", (1000, 214, 400, 110), "Hình mức độ và nhãn chữ (Bình thường, Cao, Nghiêm trọng, Mất kết nối).",
                 "Nói số này tốt hay xấu mà không bắt người trực tự so với ngưỡng.", fill=FILL, label=False)
        c.glyph(1030, 270, "diamond", 12, INK)
        c.text(1056, 252, "Cao", 24, True)
        c.region(5, "Biểu đồ", (200, 340, 1200, 380), "Đường giá trị theo khoảng thời gian đã chọn.", "Cho biết xu hướng đang đi lên, đi xuống hay ổn định.", fill=FILL, label=False)
        c.poly([(230, 640), (420, 620), (600, 630), (800, 600), (1000, 560), (1180, 500), (1380, 450)], INK, 4)
        c.region(6, "Đường ngưỡng cảnh báo", (210, 452, 1180, 50), "Đường đứt ngang ghi giá trị ngưỡng cảnh báo.", "Thấy ngay giá trị còn cách ngưỡng bao xa.", fill=None, dashed=True, label=False, badge=(8, 0))
        c.line_dashed(215, 490, 1385, 490, LINE, 3)
        c.text(232, 460, "ngưỡng cảnh báo 35", 13, True, MUTED)
        c.region(7, "Đường ngưỡng khẩn cấp", (210, 377, 1180, 50), "Đường đứt ngang ghi giá trị ngưỡng khẩn cấp.", "Đo khoảng cách tới mức nguy hiểm nhất.", fill=None, dashed=True, label=False, badge=(8, 0))
        c.line_dashed(215, 415, 1385, 415, LINE, 3)
        c.text(232, 385, "ngưỡng khẩn cấp 45", 13, True, MUTED)
        c.region(8, "Trục thời gian", (200, 730, 1200, 80), "Nhãn mốc đầu (ví dụ -1 giờ) và Hiện tại. Khi mất kết nối thì thay biểu đồ bằng dòng thông báo.",
                 "Biết dữ liệu trải trong bao lâu. Cảm biến mất kết nối không vẽ đường phẳng để khỏi tưởng là ổn định.", fill=FILL, label=False)
        c.text(220, 750, "-1 giờ", 15, False, MUTED)
        c.text(1380, 750, "Hiện tại", 15, False, MUTED, anchor="ra")
        c.text(220, 780, "Mất kết nối: thay biểu đồ bằng 'Không có dữ liệu mới. Mất kết nối từ 08:12.'", 15, False, MUTED)
    return make("08_sensor_card.png", "GIẢI PHẪU MỘT THẺ CẢM BIẾN", "", b)


def camera():
    def b(c):
        c.region(1, "Tiêu đề và chọn bố cục", (24, 56, 1552, 60), "Tên trang, số camera hoạt động trên tổng, nhóm nút chọn bố cục 1x1, 2x2, 3x3, 4x4 (nút đang chọn được tô).",
                 "Chọn số ô hiển thị. Nút đang chọn luôn rõ ràng để biết đang ở bố cục nào.", label=False)
        c.text(40, 66, "Camera giám sát", 24, True)
        c.text(40, 94, "Hoạt động 15/16 camera", 13, False, MUTED)
        c.seg(1260, 68, ["1x1", "2x2", "3x3", "4x4"], 1, 36, 14, 13)
        c.region(2, "Banner sự cố", (24, 126, 1552, 56), "Dải đỏ: mức, tên sự cố, camera liên quan và nút Xem ngay. Ghi rõ video vẫn phát ở ô đầu tiên.",
                 "Báo sự cố nhưng không làm mất luồng hình. Xem ngay phóng to camera đang cảnh báo.", fill=WHITE, label=False)
        c.glyph(50, 154, "triangle", 10, RED)
        c.text(72, 142, "Phát hiện người xâm nhập - Hố ga Đội Cấn 3 - video vẫn phát ở ô đầu tiên", 15, True)
        c.btn(1450, 134, 110, 38, "Xem ngay", True, 14)
        c.region(3, "Danh sách camera", (24, 194, 300, 682), "Camera xếp theo mức: đang cảnh báo trước, rồi hoạt động, rồi mất kết nối, mỗi camera có hình trạng thái và nhãn đang xem. Thu gọn được.",
                 "Chọn thêm camera vào ô trống. Camera cảnh báo luôn ở đầu danh sách.", fill=WHITE, label=False)
        c.rows(34, 230, 280, 600, 12, cols=(0.15, 0.55, 0.3))
        cells = [(340, 194), (964, 194), (340, 542)]
        for (x, y) in cells:
            c.rect(x, y, 612, 334, fill=DARK, radius=5)
        c.ctext(340, 194, 612, 334, "Video DC-03", 20, True, LIGHT)
        c.ctext(964, 194, 612, 334, "Video HUB", 20, True, LIGHT)
        c.ctext(340, 542, 612, 334, "Video HHT-01", 20, True, LIGHT)
        c.region(4, "Ô camera cảnh báo", (340, 194, 612, 334), "Khung video trực tiếp với viền đỏ, hình tam giác và nhãn CẢNH BÁO. Camera cảnh báo được ghim vào ô đầu và không bao giờ mất hình.",
                 "Đúng lúc có sự cố, hình ảnh được ưu tiên chứ không bị thay bằng chữ.", fill=None, dashed=True, label=False, badge=(8, 8))
        c.region(5, "Thanh điều khiển của ô", (350, 480, 592, 44), "Hàng nút luôn hiện ở chân mỗi ô: Ghi hình, Chụp ảnh, Phóng to, cùng thông số luồng.",
                 "Không ẩn tới khi rê chuột. Chụp ảnh lưu vào Thư viện ảnh. Thông số chỉ hiện khi lấy được từ luồng thật.", fill=WHITE, label=False)
        c.btn(626, 486, 100, 32, "Ghi hình", size=12)
        c.btn(734, 486, 100, 32, "Chụp ảnh", size=12)
        c.btn(842, 486, 92, 32, "Phóng to", size=12)
        c.text(364, 492, "HD - 25 fps", 13, True)
        c.region(6, "Ô camera thường", (964, 194, 612, 334), "Khung video trực tiếp, tên camera, trạng thái Online kèm các nút điều khiển.",
                 "Giám sát bình thường nhiều camera cùng lúc.", fill=None, dashed=True, label=False, badge=(8, 8))
        c.region(7, "Ô trống", (964, 542, 612, 334), "Ô nét đứt ghi Chọn camera ở danh sách bên trái.", "Cho biết còn chỗ và cách điền.", fill=WHITE, dashed=True, label=False)
        c.ctext(964, 542, 612, 334, "Ô trống: chọn camera ở danh sách bên trái", 16, False, MUTED)
    return make("09_camera.png", "MÀN HÌNH 3 · Camera giám sát", "Màn hình 3", b)


def gallery():
    def b(c):
        c.region(1, "Tiêu đề và số lượng", (24, 56, 1552, 60), "Tên trang và số ảnh trong khoảng đã chọn.", "Biết kết quả lọc có bao nhiêu ảnh trước khi duyệt.", label=False)
        c.text(40, 66, "Thư viện ảnh camera", 24, True)
        c.text(40, 94, "53 ảnh trong khoảng đã chọn", 13, False, MUTED)
        c.region(2, "Bộ lọc", (24, 126, 1552, 56), "Chọn camera, Từ ngày, Đến hết ngày (tính cả ngày cuối) và nút Đặt lại.",
                 "Khoanh vùng ảnh cần điều tra. Đến hết ngày bảo đảm không bỏ sót ngày kết thúc.", label=False)
        c.field(36, 136, 280, 36, "Mọi camera", 13)
        c.field(330, 136, 200, 36, "Từ ngày 03/11/2026", 13)
        c.field(546, 136, 230, 36, "Đến hết ngày 06/11/2026", 13)
        c.btn(792, 136, 100, 36, "Đặt lại", size=13)
        c.region(3, "Lưới ảnh", (24, 194, 1552, 600), "Lưới ảnh thu nhỏ co giãn theo màn hình, mỗi ảnh có mã camera, node và thời gian đầy đủ cả năm.",
                 "Duyệt nhiều ảnh cùng lúc. Mật độ tăng theo kích thước màn hình.", fill=WHITE, label=False)
        for r in range(3):
            for k in range(5):
                x, y = 40 + k * 306, 208 + r * 192
                c.rect(x, y, 290, 180, fill=FILL, radius=5)
                c.rect(x, y, 290, 124, fill=DARK, radius=5)
                c.ctext(x, y, 290, 124, "Ảnh", 15, False, LIGHT)
                c.text(x + 10, y + 132, "CAM-DC03 · DC-03", 13, True)
                c.text(x + 10, y + 154, "08:32:10 06/11/2026", 12, False, MUTED)
        c.region(4, "Một ảnh", (40, 208, 290, 180), "Hình thu nhỏ, mã camera, node, giờ chụp. Bấm để mở ảnh gốc.", "Nhận biết ảnh thuộc camera và thời điểm nào mà không phải mở.", fill=None, dashed=True, label=False, badge=(8, 8))
        c.region(5, "Phân trang", (24, 806, 1552, 70), "Nút Trước, các số trang, nút Tiếp. Nút vô hiệu ở đầu và cuối. Đổi bộ lọc thì về trang 1.",
                 "Duyệt tập ảnh lớn có kiểm soát và biết đang ở đâu.", fill=FILL, label=False)
        c.btn(640, 820, 90, 40, "Trước", size=14)
        for i in range(3):
            c.btn(744 + i * 52, 820, 46, 40, str(i + 1), i == 0, 14)
        c.btn(910, 820, 90, 40, "Tiếp", size=14)
    return make("10_gallery.png", "MÀN HÌNH 3 · Thư viện ảnh camera", "Màn hình 3", b)


def lightbox():
    def b(c):
        c.rect(20, 60, 1560, 820, fill=FILL2, radius=6)
        c.region(1, "Thanh thông tin", (40, 76, 1520, 56), "Mã camera, node, thời gian chụp, vị trí ảnh trong tập (ví dụ ảnh 4/53).", "Biết đang xem ảnh nào trong tập kết quả.", fill=WHITE, label=False)
        c.text(56, 90, "CAM-DC03 · DC-03   08:32:10 06/11/2026   ảnh 4/53", 18, True)
        c.region(2, "Nút trước và sau", (40, 150, 1520, 60), "Nút Trước và Sau (phím mũi tên trái phải) ở hai bên khung ảnh.", "Lướt ảnh liên tiếp khi điều tra mà không phải đóng mở.", fill=None, dashed=True, label=False, badge=(8, 8))
        c.d.polygon([(70, 180), (110, 154), (110, 206)], fill=INK)
        c.d.polygon([(1530, 180), (1490, 154), (1490, 206)], fill=INK)
        c.region(3, "Ảnh gốc", (130, 222, 1340, 520), "Ảnh gốc kích thước lớn.", "Quan sát chi tiết hiện trường làm bằng chứng.", fill=DARK, label=False)
        c.ctext(130, 222, 1340, 520, "Ảnh gốc", 30, True, LIGHT)
        c.region(4, "Tải xuống và Đóng", (40, 770, 1520, 90), "Nút Tải xuống và nút Đóng (Esc).", "Lưu ảnh làm tài liệu hoặc quay lại lưới.", fill=WHITE, label=False)
        c.btn(1190, 790, 150, 50, "Tải xuống", size=16)
        c.btn(1360, 790, 150, 50, "Đóng", True, 16)
    return make("11_gallery_lightbox.png", "MÀN HÌNH 3 · Xem ảnh gốc", "Màn hình 3", b)


def devices():
    def b(c):
        c.region(1, "Tiêu đề, chuyển tab và nút chính", (24, 56, 1552, 60), "Tên trang, hai tab Danh sách node và Yêu cầu tham gia (kèm số lượng), nút Xuất báo cáo, nút Đăng ký thiết bị.",
                 "Hai công việc của quản trị thiết bị: duyệt hạ tầng đang có và tiếp nhận thiết bị mới.", label=False)
        c.text(40, 66, "Quản lý thiết bị", 24, True)
        c.seg(660, 66, ["Danh sách node", "Yêu cầu tham gia (3)"], 0, 36, 14, 13)
        c.btn(1300, 66, 120, 36, "Xuất báo cáo", size=13)
        c.btn(1430, 66, 130, 36, "Đăng ký thiết bị", True, 13)
        c.region(2, "Năm ô đếm trạng thái", (24, 126, 1552, 92), "Tổng node, Hoạt động, Cảnh báo, Lỗi, Ngoại tuyến, mỗi ô có hình mức độ.", "Sức khỏe của hạ tầng trong một cái nhìn.", label=False)
        for i, (g, lb) in enumerate([(None, "Tổng node"), ("circle", "Hoạt động"), ("square", "Cảnh báo"),
                                     ("triangle", "Lỗi"), ("ring", "Ngoại tuyến")]):
            x = 34 + i * 310
            c.rect(x, 134, 300, 76, fill=WHITE, radius=6)
            if g:
                c.glyph(x + 20, 156, g, 8)
            c.text(x + 38 if g else x + 14, 146, lb, 13, False, MUTED)
            c.text(x + 14, 168, "38", 28, True)
        c.region(3, "Thanh lọc", (24, 228, 1552, 50), "Ô tìm kiếm, lọc loại (có camera, chỉ cảm biến), lọc tuyến, nhóm nút trạng thái (Tất cả, Hoạt động, Cảnh báo, Lỗi, Ngoại tuyến).",
                 "Thu hẹp danh sách. Các bộ lọc tác động trực tiếp vào bảng bên dưới.", label=False)
        c.field(34, 236, 280, 34, "Tìm theo mã, tên hoặc vị trí", 13)
        c.field(326, 236, 130, 34, "Mọi loại", 13)
        c.field(468, 236, 150, 34, "Mọi tuyến", 13)
        c.seg(634, 236, ["Tất cả", "Hoạt động", "Cảnh báo", "Lỗi", "Ngoại tuyến"], 0, 34, 12, 13)
        c.region(4, "Bảng node", (24, 288, 1130, 590), "Mỗi dòng một node: tên và mã, tuyến, thiết bị gắn kèm (số cảm biến, camera), trạng thái bằng hình và chữ. Không phân trang, cuộn để xem tiếp.",
                 "Danh sách đầy đủ hạ tầng. Mật độ cao để tận dụng màn hình lớn.", label=False)
        c.rows(30, 322, 1118, 520, 9, cols=(0.3, 0.25, 0.25, 0.2), highlight=(0, 1))
        c.text(40, 296, "NODE", 12, True, MUTED)
        c.region(5, "Node bất thường xếp đầu", (30, 322, 1118, 114), "Node Lỗi, Cảnh báo, Ngoại tuyến được xếp lên đầu bảng.",
                 "Người vào trang này thường để tìm cái gì đang hỏng, không phải để duyệt theo mã.", fill=None, dashed=True, label=False, badge=(10, 10))
        c.text(40, 850, "Hiển thị 38/38 node · cuộn để xem thêm", 14, False, MUTED)
        c.region(6, "Chi tiết node", (1170, 288, 406, 474), "Tên node, mã, tuyến, trạng thái, danh sách cảm biến kèm giá trị và camera gắn kèm.",
                 "Xem đầy đủ một node mà không rời bảng.", fill=WHITE)
        c.rows(1186, 330, 374, 300, 6, cols=(0.2, 0.5, 0.3))
        c.region(7, "Nút Trên bản đồ, Chỉnh sửa, Xóa node", (1170, 774, 406, 104), "Ba nút. Xóa node bắt gõ lại mã node và nêu rõ số cảm biến, camera sẽ bị gỡ.",
                 "Thao tác khó đảo ngược nên cần xác nhận mạnh nhất hệ thống.", fill=WHITE, label=False)
        c.btn(1184, 800, 120, 46, "Trên bản đồ", size=13)
        c.btn(1312, 800, 120, 46, "Chỉnh sửa", size=13)
        c.btn(1440, 800, 124, 46, "Xóa node", size=13)
    return make("12_devices.png", "MÀN HÌNH 2 · Quản lý thiết bị (tab Danh sách node)", "Màn hình 2", b)


def devices_join():
    def b(c):
        c.region(1, "Tab Yêu cầu tham gia có huy hiệu", (24, 56, 1552, 60), "Tab đang chọn kèm số yêu cầu chờ xử lý.", "Báo có thiết bị mới chờ duyệt ngay cả khi người dùng đang ở tab khác.", label=False)
        c.text(40, 66, "Quản lý thiết bị", 24, True)
        c.seg(660, 66, ["Danh sách node", "Yêu cầu tham gia (3)"], 1, 36, 14, 13)
        c.region(2, "Thông báo kết quả", (24, 126, 1552, 52), "Dải thông báo thành công hoặc lỗi (ví dụ Node ID đã được dùng). Viền xanh khi thành công, đỏ khi lỗi.",
                 "Người dùng luôn biết thao tác vừa rồi thành công hay không, không để lỗi im lặng.", fill=WHITE, dashed=True, label=False)
        c.text(40, 142, "Node ID 5 đã được dùng. Chọn ID khác.", 17, True, RED)
        c.region(3, "Bảng yêu cầu", (24, 190, 1552, 500), "Mỗi dòng: mã phần cứng, giờ gửi, ô Node ID, nút Phê duyệt, nút Từ chối.",
                 "Nơi duyệt từng thiết bị mới trước khi cho vào mạng.", label=False)
        c.text(40, 200, "MÃ PHẦN CỨNG", 12, True, MUTED)
        c.rows(30, 226, 1536, 440, 4, cols=(0.3, 0.2, 0.25, 0.25))
        c.region(4, "Ô Node ID có kiểm tra", (700, 232, 330, 100), "Ô nhập số kèm gợi ý ID còn trống. Hệ thống kiểm tra 1 đến 254 và không trùng.",
                 "Node ID trùng làm hai thiết bị ghi đè dữ liệu nhau nên được chặn trước khi phê duyệt.", fill=WHITE, dashed=True, label=False, badge=(8, 8))
        c.field(716, 256, 120, 40, "40", 16)
        c.text(850, 266, "gợi ý: còn trống", 14, False, MUTED)
        c.region(5, "Nút Phê duyệt và Từ chối", (1100, 232, 450, 100), "Phê duyệt (nút chính) và Từ chối (nút cảnh báo).",
                 "Hai quyết định đối lập, tách bạch bằng kiểu nút.", fill=WHITE, dashed=True, label=False, badge=(8, 8))
        c.btn(1120, 258, 150, 44, "Phê duyệt", True, 15)
        c.btn(1290, 258, 150, 44, "Từ chối", size=15)
        c.region(6, "Hộp thoại xác nhận", (500, 560, 600, 300), "Phê duyệt: nêu mã phần cứng sẽ nhận Node ID nào. Từ chối: bắt chọn lý do để ghi vào nhật ký.",
                 "Hai hành động đều ảnh hưởng mạng nên cần xác nhận trước khi thực hiện.", fill=WHITE)
        c.text(520, 610, "Phê duyệt thiết bị?", 22, True)
        c.text(520, 650, "Gán A4:CF:12:9B:07:E1 làm Node ID 40.", 16, False, MUTED)
        c.btn(790, 790, 140, 46, "Hủy", size=15)
        c.btn(940, 790, 140, 46, "Phê duyệt", True, 15)
    return make("13_devices_join.png", "MÀN HÌNH 2 · Quản lý thiết bị (tab Yêu cầu tham gia)", "Màn hình 2", b)


def config():
    def b(c):
        c.region(1, "Tiêu đề", (24, 56, 1552, 60), "Tên trang và một câu mô tả.", "Nói rõ trang dùng để thiết lập thông tin trạm và kết nối trung tâm.", label=False)
        c.text(40, 66, "Cấu hình trạm", 24, True)
        c.region(2, "Thông tin cơ bản", (24, 130, 900, 230), "Bốn ô: Mã trạm, Tên trạm, Khu vực, Tuyến (đánh dấu bắt buộc).", "Danh tính của trạm trên toàn hệ thống.", fill=WHITE)
        for i, nm in enumerate(["Mã trạm *", "Tên trạm *", "Khu vực *", "Tuyến *"]):
            x, y = 40 + (i % 2) * 440, 176 + (i // 2) * 84
            c.text(x, y, nm, 12, True, MUTED)
            c.field(x, y + 20, 410, 42, "", 14)
        c.region(3, "Thông tin liên hệ", (24, 372, 900, 160), "Hai ô: Người phụ trách, Số điện thoại hoặc Hotline.", "Để trung tâm biết gọi ai khi trạm có sự cố.", fill=WHITE)
        for i, nm in enumerate(["Người phụ trách", "Số điện thoại / Hotline"]):
            x = 40 + i * 440
            c.text(x, 424, nm, 12, True, MUTED)
            c.field(x, 444, 410, 42, "", 14)
        c.region(4, "Kết nối trung tâm", (24, 544, 900, 170), "Một ô URL Trung tâm và nhãn cảnh báo Thay đổi ảnh hưởng toàn trạm.", "Trường nguy hiểm nhất nên được đánh dấu trước, và có xác nhận riêng khi lưu.", fill=WHITE)
        c.text(40, 604, "URL Trung tâm", 12, True, MUTED)
        c.field(40, 624, 868, 42, "https://center...", 14)
        c.region(5, "Báo lỗi ngay dưới ô", (36, 324, 240, 30), "Dòng chữ đỏ dưới ô sai (Bắt buộc, URL phải bắt đầu bằng http...).", "Chỉ đúng ô nào sai, không gộp thành một lỗi chung.", fill=None, dashed=True, label=False, badge=(8, 8))
        c.text(52, 330, "Bắt buộc", 13, True, RED)
        c.region(6, "Thay đổi chưa lưu", (944, 130, 632, 480), "Danh sách từng trường đã sửa với giá trị cũ gạch ngang và giá trị mới.", "Cho thấy chính xác sắp lưu những gì.", fill=WHITE)
        c.rows(960, 176, 600, 300, 4, cols=(0.3, 0.35, 0.35))
        c.region(7, "Nút Hoàn tác và Lưu", (944, 622, 632, 74), "Hoàn tác (bỏ mọi thay đổi) và Lưu cấu hình. Lưu chỉ bật khi có thay đổi và hợp lệ.", "Nút lưu nằm ngay cạnh bảng thay đổi, luôn trong tầm mắt.", fill=WHITE, label=False)
        c.btn(960, 638, 180, 42, "Hoàn tác", size=15)
        c.btn(1160, 638, 400, 42, "Lưu cấu hình", True, 15)
        c.region(8, "Hộp thoại đổi URL trung tâm", (944, 712, 632, 150), "Khi lưu có đổi URL: hộp thoại nêu URL cũ, URL mới và hậu quả ứng dụng sẽ tải lại.", "Chỉ trường này có thể làm trạm mất liên lạc với trung tâm nên chỉ nó cần xác nhận thêm.", fill=WHITE, dashed=True)
        c.text(960, 760, "Đổi URL Trung tâm? Ứng dụng sẽ tải lại.", 16, True)
        c.text(960, 786, "Cũ: https://center.old   Mới: https://center.new", 14, False, MUTED)
        c.btn(1130, 812, 120, 36, "Hủy", size=13)
        c.btn(1260, 812, 300, 36, "Đổi và khởi động lại kết nối", True, 13)
    return make("14_config.png", "MÀN HÌNH 2 · Cấu hình trạm", "Màn hình 2", b)


def users():
    def b(c):
        c.region(1, "Tiêu đề, tab và nút chính", (24, 56, 1552, 60), "Tên trang, hai tab Người dùng và Phân quyền, nút Nhật ký thao tác, nút Thêm người dùng.", "Hai mặt của quản trị: ai có tài khoản và mỗi vai trò làm được gì.", label=False)
        c.text(40, 66, "Quản trị người dùng", 24, True)
        c.seg(660, 66, ["Người dùng", "Phân quyền"], 0, 36, 14, 13)
        c.btn(1230, 66, 160, 36, "Nhật ký thao tác", size=13)
        c.btn(1400, 66, 160, 36, "Thêm người dùng", True, 13)
        c.region(2, "Thanh lọc", (24, 126, 1180, 56), "Ô tìm kiếm tên hoặc tài khoản và chọn vai trò.", "Tìm nhanh một người trong danh sách.", label=False)
        c.field(36, 136, 280, 36, "Tìm tên hoặc tài khoản", 13)
        c.field(330, 136, 190, 36, "Mọi vai trò", 13)
        c.region(3, "Bảng người dùng", (24, 194, 1180, 682), "Mỗi dòng: tên, tài khoản, vai trò, số quyền, lần đăng nhập gần nhất, trạng thái (hình + chữ).", "Danh sách tài khoản đầy đủ để rà soát.", label=False)
        c.rows(30, 232, 1168, 600, 9, cols=(0.25, 0.2, 0.1, 0.18, 0.13))
        c.region(4, "Khóa, Sửa, Xóa ngay trên dòng", (900, 232, 296, 120), "Ba nút trên mỗi dòng. Khóa và Xóa đều có xác nhận. Có chốt chặn: không khóa quản trị viên cuối cùng, không xóa chính mình.",
                 "Khóa tài khoản là việc khẩn cấp nên làm được bằng một cú bấm. Chốt chặn ngăn tự khóa hệ thống.", fill=None, dashed=True, label=False, badge=(8, 8))
        c.btn(912, 244, 80, 36, "Khóa", size=12)
        c.btn(1000, 244, 80, 36, "Sửa", size=12)
        c.btn(1088, 244, 100, 36, "Xóa", size=12)
        c.region(5, "Nhật ký thao tác (drawer)", (1220, 194, 356, 682), "Cột bên phải liệt kê thao tác: giờ, người thực hiện, việc đã làm. Chỉ hiện khi bấm nút Nhật ký thao tác.",
                 "Tra cứu ai làm gì ngay cạnh bảng mà không che bảng.", fill=WHITE)
        c.rows(1232, 236, 332, 400, 6, cols=(0.3, 0.3, 0.4))
    return make("15_users.png", "MÀN HÌNH 2 · Quản trị người dùng", "Màn hình 2", b)


def users_matrix():
    def b(c):
        c.region(1, "Tab Phân quyền", (24, 56, 1552, 60), "Tab đang chọn, ghi chú Vai trò hệ thống không sửa được.", "Phân biệt vai trò gốc của hệ thống với vai trò tự tạo.", label=False)
        c.text(40, 66, "Quản trị người dùng", 24, True)
        c.seg(660, 66, ["Người dùng", "Phân quyền"], 1, 36, 14, 13)
        c.region(2, "Ma trận quyền và vai trò", (24, 130, 1552, 420), "Hàng là quyền (Xem giám sát, Xem chi tiết và điều khiển thiết bị, Báo cáo và thống kê, Quản trị hệ thống), cột là vai trò, ô ghi Có hoặc Không bằng hình + chữ.",
                 "Cho thấy vai trò nào làm được gì trong một cái nhìn, thứ mà con số '3 quyền' không nói được.", label=False)
        for i, t in enumerate(["QUYỀN", "Quản trị hệ thống", "Trực giám sát", "Phân tích báo cáo"]):
            c.text([40, 520, 860, 1200][i], 144, t, 14, True, MUTED)
        for r in range(4):
            y = 190 + r * 84
            c.line(30, y - 14, 1566, y - 14, FILL3, 1)
            c.rect(40, y, 400, 40, fill=FILL, radius=4)
            for k in range(3):
                c.rect(520 + k * 340, y, 240, 40, fill=FILL, radius=4)
                c.glyph(560 + k * 340, y + 20, "circle" if (r + k) % 2 == 0 else "ring", 8)
        c.region(3, "Hàng số người dùng", (24, 570, 1552, 80), "Dòng cuối ghi số người dùng của mỗi vai trò.", "Biết thay đổi quyền của một vai trò sẽ ảnh hưởng bao nhiêu người.", fill=WHITE, label=False)
        c.text(40, 598, "Số người dùng", 18, True)
        c.text(520, 598, "1", 18, True)
        c.text(860, 598, "2", 18, True)
        c.text(1200, 598, "2", 18, True)
    return make("16_users_matrix.png", "MÀN HÌNH 2 · Quản trị người dùng (tab Phân quyền)", "Màn hình 2", b)


def pages_b():
    return [
        {"id": "sensors", "title": "Giám sát cảm biến", "window": "Màn hình 2",
         "intro": ["Bảng nhiều biểu đồ để theo dõi số đo cảm biến theo thời gian thực. Mặc định đưa cảm biến bất thường lên đầu, vì với hàng trăm cảm biến người trực không thể tự dò."],
         "figures": [dict(sensors(), caption="Hình 8. Wireframe trang Giám sát cảm biến"),
                     dict(sensor_card(), caption="Hình 9. Giải phẫu một thẻ cảm biến")],
         "notes": ["Khoảng thời gian chọn theo thời gian thực (5 phút, 1 giờ, 24 giờ), không theo số điểm.", "Mỗi node mất kết nối chỉ chiếm một thẻ, không phải một thẻ cho mỗi cảm biến.", "Esc thu nhỏ thẻ đang phóng to."]},
        {"id": "camera", "title": "Camera giám sát", "window": "Màn hình 3",
         "intro": ["Lưới camera trực tiếp. Nguyên tắc quan trọng nhất: khi có sự cố, hình ảnh được ưu tiên, không bao giờ bị thay bằng chữ."],
         "figures": [dict(camera(), caption="Hình 10. Wireframe trang Camera giám sát (bố cục 2x2)")],
         "notes": ["Toàn màn hình có nút chọn chất lượng SD, VGA, HD với trạng thái chọn rõ, Esc để thu nhỏ.", "Thông số kỹ thuật (độ phân giải, fps) chỉ hiện khi lấy được từ luồng thật, nếu không thì hiện dấu gạch."]},
        {"id": "gallery", "title": "Thư viện ảnh camera", "window": "Màn hình 3",
         "intro": ["Nơi tra cứu ảnh đã chụp, phục vụ điều tra sau sự cố. Hai điều quan trọng nhất: đúng khoảng thời gian và duyệt ảnh nhanh."],
         "figures": [dict(gallery(), caption="Hình 11. Wireframe trang Thư viện ảnh"),
                     dict(lightbox(), caption="Hình 12. Khung xem ảnh gốc khi bấm vào một ảnh")],
         "notes": ["Hai trạng thái rỗng: chưa chọn gì, và không có ảnh trong khoảng đã chọn.", "Duyệt ảnh bằng phím mũi tên, đóng bằng Esc."]},
        {"id": "devices", "title": "Quản lý thiết bị", "window": "Màn hình 2",
         "intro": ["Quản lý toàn bộ hạ tầng: node, cảm biến, camera, và tiếp nhận thiết bị mới xin vào mạng."],
         "figures": [dict(devices(), caption="Hình 13. Wireframe tab Danh sách node"),
                     dict(devices_join(), caption="Hình 14. Wireframe tab Yêu cầu tham gia")],
         "notes": ["Mọi bộ lọc đều tác động vào bảng.", "Chỉ xóa node mới bắt gõ lại mã node, vì thao tác này kéo theo cảm biến và camera."]},
        {"id": "config", "title": "Cấu hình trạm", "window": "Màn hình 2",
         "intro": ["Thiết lập thông tin trạm và kết nối trung tâm. Trang ít được sửa nên cho thấy rõ sắp đổi gì trước khi lưu."],
         "figures": [dict(config(), caption="Hình 15. Wireframe trang Cấu hình trạm")],
         "notes": ["Nút Lưu chỉ bật khi có thay đổi và tất cả ô hợp lệ.", "Thông báo lưu thành công tự tắt sau vài giây."]},
        {"id": "users", "title": "Quản trị người dùng", "window": "Màn hình 2",
         "intro": ["Quản lý tài khoản và phân quyền. Các thao tác khẩn như khóa tài khoản làm được ngay trên dòng, kèm chốt chặn để không tự khóa hệ thống."],
         "figures": [dict(users(), caption="Hình 16. Wireframe tab Người dùng (đang mở nhật ký thao tác)"),
                     dict(users_matrix(), caption="Hình 17. Wireframe tab Phân quyền")],
         "notes": ["Hộp thoại thêm hoặc sửa báo lỗi ngay trong hộp: thiếu họ tên, tài khoản trùng, mật khẩu dưới 6 ký tự (cả khi tạo mới).", "Bảng vai trò hiển thị tập quyền, không chỉ số lượng quyền."]},
    ]
