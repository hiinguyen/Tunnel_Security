"""Wireframe pages, part A: overview, login, dashboard, alerts, analytics, severity grammar."""
from wf_draw import ACC, FILL, FILL2, FILL3, INK, LINE, MUTED, RED, WHITE, Canvas

OUT = "img/"
MAPBG = (232, 238, 246)


def make(img, label, tag, build):
    c = Canvas(label, tag)
    build(c)
    return {"img": img, "regions": c.finish(OUT + img)}


def topbar_buttons(c, x, y, names, w=104, h=40, gap=8):
    for i, n in enumerate(names):
        c.btn(x + i * (w + gap), y, w, h, n, size=13)


def tiles(c, x, y, n, w=104, h=48, gap=6, glyphs=("triangle", "diamond", "square"),
          labels=("Nghiêm trọng", "Cao", "Trung bình")):
    for i in range(n):
        tx = x + i * (w + gap)
        c.rect(tx, y, w, h, fill=WHITE, radius=5)
        c.glyph(tx + 14, y + 15, glyphs[i % len(glyphs)], 6)
        c.text(tx + 26, y + 6, labels[i % len(labels)], 11, False, MUTED)
        c.text(tx + 12, y + 22, "0", 20, True)


# --------------------------------------------------------------------------
def overview():
    def b(c):
        mons = [(40, 110, 470, 330, 1, "Màn hình 1: Dashboard"), (565, 110, 470, 330, 2, "Màn hình 2: Trang chi tiết"),
                (1090, 110, 470, 330, 3, "Màn hình 3: Hình ảnh")]
        shows = [
            "Chỉ có bản đồ tuyến, thanh trạng thái phía trên và ô chi tiết node khi click.",
            "Các trang làm việc: Cảnh báo, Thống kê, Giám sát dữ liệu, Thiết bị, Cấu hình, Người dùng.",
            "Các trang cần nhiều diện tích hình: Camera và Thư viện ảnh.",
        ]
        purposes = [
            "Luôn mở, không bị che. Người trực nhìn một chỗ để biết tình hình toàn trạm.",
            "Tách việc xử lý và tra cứu khỏi bản đồ để không làm rối bức tranh chung.",
            "Dành màn hình riêng cho hình ảnh để xem nhiều camera cùng lúc, không tranh chỗ với bảng số liệu.",
        ]
        for (x, y, w, h, n, name), s, p in zip(mons, shows, purposes):
            c.region(n, name, (x, y, w, h), s, p, fill=FILL2)
        c.rect(52, 150, 446, 30, fill=WHITE, radius=4)
        topbar_buttons(c, 60, 154, ["Cảnh báo", "Thống kê", "Dữ liệu", "Camera", "Thiết bị"], 80, 22, 6)
        c.rect(52, 192, 446, 236, fill=MAPBG, radius=4)
        c.poly([(120, 360), (220, 300), (300, 330), (400, 290)], LINE)
        c.poly([(260, 400), (300, 330)], LINE)
        for px, py in [(120, 360), (220, 300), (300, 330), (400, 290), (260, 400)]:
            c.glyph(px, py, "circle", 7, INK)
        names = ["Cảnh báo", "Thống kê", "Giám sát dữ liệu", "Thiết bị", "Cấu hình", "Người dùng"]
        for i, nm in enumerate(names):
            c.btn(585 + (i % 2) * 220, 160 + (i // 2) * 80, 200, 56, nm, size=15)
        c.btn(1110, 170, 200, 70, "Camera", size=17)
        c.btn(1330, 170, 200, 70, "Thư viện ảnh", size=17)
        c.rect(1110, 270, 420, 120, fill=WHITE, dashed=True, radius=4)
        c.ctext(1110, 270, 420, 120, "Lưới camera / lưới ảnh", 15, False, MUTED)
        # Routing lines run above the monitors so they never cross the page buttons.
        c.poly([(275, 144), (275, 94), (800, 94), (800, 108)], ACC, 3)
        c.poly([(800, 94), (1325, 94), (1325, 108)], ACC, 3)
        for ax in (800, 1325):
            c.d.polygon([(ax - 8, 98), (ax + 8, 98), (ax, 110)], fill=ACC)
        c.region(4, "Nút mở trang riêng", (46, 144, 458, 42),
                 "Năm nút trên thanh đầu Dashboard, mỗi nút kèm dấu mở cửa sổ ngoài.",
                 "Một cú bấm mở trang ở màn hình khác. Dấu hiệu và tooltip nói rõ đây là cửa sổ mới, không phải chuyển trang.",
                 fill=None, dashed=True, label=False, badge=(446, 0))
        c.region(5, "Quy tắc chọn màn hình", (40, 480, 1520, 150),
                 "Mỗi trang chi tiết tự mở ở màn hình không phải màn hình Dashboard, ưu tiên màn hình đang có ít cửa sổ nhất.",
                 "Hai màn hình thì trang đi sang màn hình thứ hai. Ba màn hình thì các trang được chia đều. Chỉ có một màn hình thì mở phóng to ngay tại chỗ.")
        c.text(60, 530, "Tự động: màn hình ít cửa sổ nhất, khác màn hình Dashboard.", 20, True)
        c.text(60, 568, "Một màn hình duy nhất: cửa sổ phóng to đè lên, bấm Esc hoặc đóng để quay lại bản đồ.", 17, False, MUTED)
        c.text(60, 596, "Mỗi cửa sổ độc lập: đóng một trang không ảnh hưởng Dashboard.", 17, False, MUTED)
    return make("00_overview.png", "SƠ ĐỒ TỔNG THỂ · Phòng điều hành nhiều màn hình", "3 màn hình", b)


def severity():
    def b(c):
        items = [
            (1, "Nghiêm trọng", "triangle", "Sự cố đang xảy ra, cần xử lý ngay (ví dụ có người xâm nhập).", "Hình tam giác nổi nhất, luôn đứng đầu mọi danh sách và nhấp nháy chậm trên bản đồ."),
            (2, "Cao", "diamond", "Vượt ngưỡng nguy hiểm nhưng chưa phải tình huống khẩn cấp.", "Phân biệt với Nghiêm trọng bằng hình thoi, người nhìn ngoại vi vẫn tách được hai mức."),
            (3, "Trung bình", "square", "Bất thường nhẹ cần theo dõi (độ ẩm cao, pin yếu).", "Hình vuông để không lẫn với hai mức trên dù mất màu."),
            (4, "Thấp / Bình thường", "circle", "Cảnh báo thấp, hoặc node và cảm biến đang hoạt động bình thường.", "Hình tròn đặc, dịu nhất. Với cảm biến và node dùng nhãn Bình thường thay cho Thấp."),
            (5, "Mất kết nối", "ring", "Thiết bị không gửi dữ liệu, giá trị không còn đáng tin.", "Vòng rỗng nghĩa là không có dữ liệu, nên không bao giờ hiển thị đường biểu đồ."),
        ]
        for i, (n, name, g, s, p) in enumerate(items):
            x = 40 + i * 308
            c.region(n, name, (x, 110, 292, 250), s, p, fill=FILL, lsize=17)
            c.glyph(x + 146, 235, g, 40, INK)
            c.ctext(x, 300, 292, 40, name, 20, True)
        c.region(6, "Quy tắc dùng chung", (40, 400, 1520, 170),
                 "Mỗi mức gồm ba thứ cùng lúc: hình dạng riêng, nhãn chữ, màu.",
                 "Người mù màu hoặc nhìn ngoại vi vẫn phân biệt được. Quy tắc áp dụng cho bản đồ, bảng, ô đếm, thẻ cảm biến, camera.")
        c.text(60, 450, "Hình dạng + Nhãn + Màu: không bao giờ chỉ dựa vào màu.", 21, True)
        c.text(60, 492, "Cảnh báo dùng 4 mức (Nghiêm trọng, Cao, Trung bình, Thấp). Node và cảm biến dùng thêm Mất kết nối.", 17, False, MUTED)
        c.text(60, 520, "Tên mức bằng tiếng Việt ở mọi nơi, không trộn CRITICAL / WARNING / OFFLINE.", 17, False, MUTED)
    return make("01_severity.png", "NGỮ PHÁP MỨC ĐỘ NGHIÊM TRỌNG · Dùng chung cho mọi trang", "", b)


def login():
    def b(c):
        c.region(1, "Panel trạng thái trạm", (24, 56, 620, 820),
                 "Tên hệ thống, mô tả ngắn và ba dòng trạng thái: mã trạm, tình trạng máy chủ, phiên bản.",
                 "Người trực biết máy chủ đã sẵn sàng trước khi nhập mật khẩu, tránh nhầm lỗi hệ thống thành sai mật khẩu.", fill=FILL2)
        c.text(60, 130, "TRUNG TÂM ĐIỀU HÀNH", 15, True, MUTED)
        c.text(60, 160, "Hệ thống giám sát", 36, True)
        c.text(60, 208, "cống ngầm", 36, True)
        for i, (k, v) in enumerate([("Trạm", "TRM-HN-001"), ("Máy chủ", "Sẵn sàng"), ("Phiên bản", "2.6.0")]):
            c.text(60, 700 + i * 34, k, 17, False, MUTED)
            c.text(300, 700 + i * 34, v, 17, True)
        c.region(2, "Tiêu đề đăng nhập", (760, 150, 700, 78), "Chữ Đăng nhập hệ thống và một câu hướng dẫn.",
                 "Xác nhận người dùng đang ở đúng màn hình, câu hướng dẫn nói rõ dùng tài khoản được cấp.", label=False)
        c.text(780, 164, "Đăng nhập hệ thống", 28, True)
        c.text(780, 202, "Dùng tài khoản được cấp để vào trung tâm điều hành.", 15, False, MUTED)
        c.region(3, "Thông báo lỗi", (760, 250, 700, 56), "Dòng lỗi tiếng Việt, nêu số lần thử còn lại. Chỉ hiện khi có lỗi.",
                 "Biết chính xác sai ở đâu và còn bao nhiêu lần trước khi bị khóa. Không hiện lỗi kỹ thuật thô.", fill=WHITE, dashed=True, label=False)
        c.text(780, 266, "Sai tài khoản hoặc mật khẩu. Còn 4 lần thử.", 16, True, RED)
        c.region(4, "Ô tài khoản", (760, 330, 700, 70), "Nhãn TÀI KHOẢN và ô nhập.", "Nhập tên đăng nhập. Con trỏ đặt sẵn ở đây khi mở trang.", fill=WHITE, label=False)
        c.text(776, 340, "TÀI KHOẢN", 12, True, MUTED)
        c.text(776, 366, "admin", 18)
        c.region(5, "Ô mật khẩu và nút Hiện", (760, 420, 700, 70), "Nhãn MẬT KHẨU, ô nhập che ký tự và nút Hiện/Ẩn.",
                 "Gõ mật khẩu, bấm Hiện để kiểm tra lại khi gõ khó trên bàn phím phòng điều hành.", fill=WHITE, label=False)
        c.text(776, 430, "MẬT KHẨU", 12, True, MUTED)
        c.text(776, 456, "••••••••", 18)
        c.btn(1370, 436, 76, 38, "Hiện", size=14)
        c.region(6, "Nút Đăng nhập", (760, 515, 700, 62), "Nút chính duy nhất của trang. Nhấn Enter ở bất kỳ ô nào cũng kích hoạt.",
                 "Gửi thông tin đăng nhập. Trong lúc gửi, các ô bị khóa để tránh gửi hai lần.", fill=ACC, label=False)
        c.ctext(760, 515, 700, 62, "Đăng nhập", 20, True, WHITE)
        c.region(7, "Ghi chú khóa tài khoản", (760, 600, 700, 50), "Một dòng nhắc: Enter để đăng nhập, sai 5 lần sẽ khóa 5 phút.",
                 "Quy tắc khóa được nói trước, không để người dùng bất ngờ.", fill=None, label=False)
        c.text(776, 614, "Nhấn Enter để đăng nhập. Sai 5 lần liên tiếp sẽ khóa tài khoản 5 phút.", 15, False, MUTED)
    return make("02_login.png", "ĐĂNG NHẬP · Cửa sổ đầu tiên khi mở ứng dụng", "", b)


def dash_top(c):
    c.region(1, "Tên trạm và kết nối", (24, 56, 420, 64), "Mã trạm TRM-HN-001, tên Trạm Nghĩa Đô và chip trạng thái Đã kết nối.",
             "Xác nhận đang xem đúng trạm và đường truyền về trung tâm còn sống.", label=False)
    c.text(40, 70, "TRM-HN-001", 14, False, MUTED)
    c.text(40, 90, "Trạm Nghĩa Đô", 22, True)
    c.rect(250, 78, 176, 30, fill=WHITE, radius=4)
    c.glyph(268, 93, "circle", 6)
    c.text(282, 80, "Đã kết nối", 15, True)
    c.region(2, "Ô đếm cảnh báo chưa xác nhận", (456, 56, 340, 64), "Ba ô: Nghiêm trọng, Cao, Trung bình, mỗi ô có hình mức độ và số lượng chưa xác nhận.",
             "Người trực luôn thấy áp lực công việc dù đang xem node nào. Bấm vào mở trang Cảnh báo ở màn hình khác.", label=False)
    tiles(c, 466, 64, 3)
    c.region(3, "Nút mở trang riêng", (808, 56, 556, 64), "Năm nút: Cảnh báo, Thống kê, Giám sát dữ liệu, Camera, Thiết bị, mỗi nút có dấu mở cửa sổ ngoài.",
             "Đường vào mọi trang chi tiết. Mở sang màn hình khác để Dashboard không bị che.", label=False)
    topbar_buttons(c, 818, 66, ["Cảnh báo", "Thống kê", "Dữ liệu", "Camera", "Thiết bị"], 102, 44, 6)
    c.region(4, "Đồng hồ và tài khoản", (1376, 56, 200, 64), "Ngày giờ hiện tại và nút tài khoản (tên, vai trò, Đăng xuất).",
             "Giờ trên Dashboard là mốc chung khi đối chiếu với camera và nhật ký.", label=False)
    c.text(1392, 66, "06/11  08:34", 16, True)
    c.text(1392, 92, "Administrator", 14, False, MUTED)


def draw_map(c, ring=None):
    c.region(5, "Bản đồ tuyến", (24, 132, 1552, 744), "Bản đồ toàn trạm: bốn tuyến cống nối về Trạm Trung Tâm, mỗi node là một marker.",
             "Đây là bức tranh chung của tình hình. Mọi thứ khác chỉ hiện khi người trực yêu cầu.", fill=MAPBG, label=False, badge=(14, 14))
    lines = [[(800, 470), (650, 400), (500, 340), (350, 300), (180, 270)], [(800, 470), (640, 500), (480, 530), (330, 570), (180, 600)],
             [(800, 470), (960, 450), (1110, 420), (1260, 400), (1420, 380)], [(800, 470), (770, 600), (740, 700), (710, 800)]]
    for ln in lines:
        c.poly(ln, LINE, 4)
        for px, py in ln[1:]:
            c.glyph(px, py, "circle", 8, INK)
    c.glyph(800, 470, "circle", 17, ACC)
    c.text(800, 430, "Trạm Trung Tâm", 15, True, anchor="ma")
    c.glyph(480, 530, "triangle", 14, INK)
    c.text(480, 556, "DC-03", 13, True, anchor="ma")
    c.glyph(1110, 420, "diamond", 12, INK)
    c.text(1110, 444, "PDP-05", 13, True, anchor="ma")
    c.glyph(500, 340, "square", 11, INK)
    c.text(500, 362, "HHT-07", 13, True, anchor="ma")
    c.glyph(740, 700, "ring", 11, INK)
    if ring:
        c.d.ellipse((ring[0] - 26, ring[1] - 26, ring[0] + 26, ring[1] + 26), outline=ACC, width=4)


def dashboard():
    def b(c):
        dash_top(c)
        draw_map(c)
        c.region(6, "Marker node theo hình mức độ", (424, 486, 112, 90), "Mỗi node là một marker: tròn (bình thường), vuông (trung bình), thoi (cao), tam giác (nghiêm trọng), vòng rỗng (mất kết nối).",
                 "Nhìn bản đồ là biết node nào cần chú ý, kể cả khi mất màu. Node bình thường mờ đi để node lỗi nổi lên.", fill=None, dashed=True, label=False, badge=(8, 0))
        c.region(7, "Chú giải", (40, 826, 520, 38), "Năm mức độ với hình và tên.", "Giải thích marker mà không phải nhớ.", fill=WHITE, label=False)
        for i, (g, t) in enumerate([("circle", "Bình thường"), ("square", "Trung bình"), ("diamond", "Cao"), ("triangle", "Nghiêm trọng"), ("ring", "Mất kết nối")]):
            c.glyph(58 + i * 102, 846, g, 6, INK)
            c.text(70 + i * 102, 836, t, 11)
        c.region(8, "Banner sự cố", (590, 812, 560, 56), "Dải đỏ ở đáy bản đồ: mức, tên sự cố, node, thời gian và hai nút Xem node, Mở cảnh báo.",
                 "Báo ngay sự cố nghiêm trọng chưa xác nhận mà không tự đổi node người trực đang xem.", fill=WHITE, label=False)
        c.glyph(612, 840, "triangle", 9, RED)
        c.text(630, 826, "Phát hiện người xâm nhập - Đội Cấn 3", 13, True)
        c.text(630, 844, "2 phút trước", 11, False, MUTED)
        c.btn(960, 822, 88, 36, "Xem node", True, 13)
        c.btn(1054, 822, 88, 36, "Mở cảnh báo", False, 12)
    return make("03_dashboard.png", "MÀN HÌNH 1 · Dashboard (toàn cảnh)", "Màn hình 1", b)


def dashboard_drawer():
    def b(c):
        c.region(1, "Thanh đầu (như trang toàn cảnh)", (24, 56, 1552, 64), "Tên trạm, ô đếm cảnh báo, nút mở trang riêng, đồng hồ.",
                 "Giữ nguyên khi chọn node để người trực không mất bối cảnh.", label=False)
        c.text(40, 78, "Thanh đầu: tên trạm  |  ô đếm  |  nút mở trang  |  đồng hồ", 18, True, MUTED)
        c.region(2, "Bản đồ (vẫn thao tác được)", (24, 132, 1152, 744), "Bản đồ co lại phía trái, tâm tự dịch để node đang chọn không bị che.",
                 "Người trực vẫn chọn node khác ngay trên bản đồ, panel bên phải đổi theo.", fill=MAPBG, label=False, badge=(14, 14))
        for ln in ([(560, 470), (420, 420), (280, 370)], [(560, 470), (700, 480), (860, 450), (1000, 420)], [(560, 470), (540, 600), (520, 720)]):
            c.poly(ln, LINE, 4)
            for px, py in ln[1:]:
                c.glyph(px, py, "circle", 8, INK)
        c.glyph(560, 470, "circle", 17, ACC)
        c.glyph(700, 480, "triangle", 14, INK)
        c.d.ellipse((700 - 30, 480 - 30, 700 + 30, 480 + 30), outline=ACC, width=4)
        c.region(3, "Vòng chọn node", (660, 436, 80, 90), "Vòng xanh bao quanh node đang xem.", "Cho biết panel bên phải đang nói về node nào.", fill=None, dashed=True, label=False, badge=(8, 0))
        c.region(4, "Tiêu đề node", (1190, 132, 386, 96), "Tên node, mã, tuyến và trạng thái bằng hình + chữ, kèm nút Đóng.",
                 "Xác nhận đúng node. Nút Đóng hoặc phím Esc để quay về bản đồ.", fill=WHITE)
        c.text(1206, 164, "Hố ga Đội Cấn 3", 22, True)
        c.text(1206, 194, "DC-03 · Tuyến Đội Cấn", 14, False, MUTED)
        c.btn(1520, 144, 44, 36, "X", size=14)
        c.region(5, "Danh sách cảm biến", (1190, 240, 386, 330), "Mỗi dòng: nhãn loại (TEMP, HUM, RAD...), tên, trạng thái và giá trị lớn tự cập nhật.",
                 "Đọc nhanh toàn bộ số đo của node. Dòng bất thường có màu và hình mức độ.", fill=WHITE, label=False)
        c.text(1206, 250, "CẢM BIẾN", 12, True, MUTED)
        for i, nm in enumerate(["TEMP  Nhiệt độ", "HUM  Độ ẩm", "LVL  Mực nước", "RAD  Radar", "PIR  Hồng ngoại"]):
            yy = 278 + i * 56
            c.rect(1202, yy, 362, 48, fill=FILL, radius=4)
            c.text(1214, yy + 12, nm, 15, True)
            c.text(1548, yy + 10, "27.8", 22, True, anchor="ra")
        c.region(6, "Camera của node", (1190, 582, 386, 190), "Khung video trực tiếp của camera gắn với node, nhãn Online/Offline và REC. Nếu node không có camera thì hiện thông báo.",
                 "Thấy hiện trường ngay cạnh số đo mà không phải mở trang Camera.", fill=(20, 24, 32), label=False)
        c.ctext(1190, 582, 386, 190, "Video trực tiếp", 18, True, (180, 188, 200))
        c.region(7, "Nút hành động", (1190, 784, 386, 92), "Hai nút: Xem lại camera (playback) và Quản lý thiết bị.",
                 "Từ chi tiết node nhảy sang việc kế tiếp: xem lại đoạn ghi hoặc mở trang Thiết bị đúng node đó.", fill=WHITE, label=False)
        c.btn(1204, 808, 172, 44, "Xem lại camera", False, 14)
        c.btn(1388, 808, 172, 44, "Quản lý thiết bị", True, 14)
    return make("04_dashboard_drawer.png", "MÀN HÌNH 1 · Dashboard khi chọn node", "Màn hình 1", b)


def alerts():
    def b(c):
        c.region(1, "Tiêu đề và xuất CSV", (24, 56, 1552, 60), "Tên trang, một dòng mô tả cách xếp hàng đợi, nút Xuất CSV, chỉ báo cập nhật và đồng hồ.",
                 "Biết đang ở đúng trang và dữ liệu còn sống. Xuất CSV lấy đúng các dòng đang lọc.", label=False)
        c.text(40, 66, "Cảnh báo và sự cố", 24, True)
        c.btn(1230, 64, 120, 38, "Xuất CSV", size=14)
        c.region(2, "Năm ô đếm kiêm bộ lọc", (24, 126, 880, 88), "Chưa xác nhận, rồi Nghiêm trọng, Cao, Trung bình, Thấp (đang mở). Mỗi ô có hình mức độ và số.",
                 "Vừa là số đếm vừa là bộ lọc: một cú bấm để chỉ xem mức đó, bấm lần nữa để bỏ lọc.", label=False)
        for i, (g, lb) in enumerate([("triangle", "Chưa xác nhận"), ("triangle", "Nghiêm trọng"), ("diamond", "Cao"),
                                     ("square", "Trung bình"), ("circle", "Thấp")]):
            tx = 34 + i * 172
            c.rect(tx, 134, 164, 72, fill=WHITE, radius=6)
            c.glyph(tx + 18, 152, g, 7)
            c.text(tx + 34, 144, lb, 13, False, MUTED)
            c.text(tx + 14, 166, "5", 26, True)
        c.region(3, "Thanh lọc", (24, 224, 1552, 52), "Khoảng thời gian (Hôm nay, 7 ngày, 30 ngày, Tất cả), trạng thái, tuyến, ô tìm kiếm, Xóa bộ lọc và nút Xác nhận đã chọn.",
                 "Thu hẹp hàng đợi theo tình huống. Nút xác nhận hàng loạt chỉ bật khi có dòng được chọn.", label=False)
        c.seg(34, 232, ["Hôm nay", "7 ngày", "30 ngày", "Tất cả"], 1, 36, 12, 13)
        c.field(400, 232, 150, 36, "Trạng thái", 13)
        c.field(560, 232, 150, 36, "Tuyến", 13)
        c.field(720, 232, 250, 36, "Tìm sự cố, nút, mã...", 13)
        c.btn(1360, 232, 200, 36, "Xác nhận 3 đã chọn", False, 13)
        c.region(4, "Bảng hàng đợi", (24, 288, 1060, 536), "Mỗi dòng: ô chọn, mức độ, tên sự cố, vị trí (tuyến + node), thời gian kèm số phút trước, trạng thái. Chưa xác nhận luôn nằm trên cùng.",
                 "Là nơi làm việc chính. Xếp theo: chưa xác nhận trước, mức cao trước, mới trước, để sự cố nghiêm trọng không bị đẩy xuống.", label=False)
        for i, t in enumerate(["", "MỨC ĐỘ", "SỰ CỐ", "VỊ TRÍ", "THỜI GIAN", "TRẠNG THÁI"]):
            c.text([34, 60, 190, 480, 700, 860][i], 296, t, 12, True, MUTED)
        c.rows(30, 322, 1048, 496, 9, cols=(0.04, 0.13, 0.26, 0.22, 0.16, 0.13), highlight=(0, 1, 2))
        c.region(5, "Cột thao tác nhanh", (984, 322, 96, 166), "Nút Xác nhận ngay trên dòng chưa xác nhận, kèm vạch đỏ ở mép trái dòng.",
                 "Xác nhận một cảnh báo là việc làm hàng chục lần mỗi ca nên không hỏi lại, không mở hộp thoại.", fill=None, dashed=True, label=False, badge=(8, 0))
        for ry in (336, 391, 446):
            c.btn(992, ry, 82, 28, "Xác nhận", False, 12)
        c.region(6, "Chân bảng", (24, 832, 1060, 44), "Đếm số dòng hiển thị trên tổng, nhắc phím tắt: mũi tên chọn dòng, phím A xác nhận.",
                 "Giúp người trực thao tác bằng bàn phím khi tay đang bận.", label=False)
        c.text(40, 842, "Hiển thị 30/47 cảnh báo  ·  Lên/Xuống chọn dòng  ·  A xác nhận", 14, False, MUTED)
        c.region(7, "Tiến trình và hành động chính", (1100, 288, 476, 170), "Mức, tên sự cố, thanh tiến trình 5 bước (Chưa xác nhận đến Đã đóng) và một nút hành động chính đổi nhãn theo bước.",
                 "Cho biết đang ở bước nào và bước tiếp theo là gì. Chỉ có một nút đúng ở một vị trí cố định.", fill=WHITE)
        for i in range(5):
            c.rect(1116 + i * 88, 352, 82, 8, fill=ACC if i < 1 else FILL3, outline=None, radius=2)
        c.btn(1116, 392, 444, 46, "Xác nhận", True, 17)
        c.region(8, "Camera và cảm biến", (1100, 468, 476, 230), "Đoạn ghi camera tại thời điểm cảnh báo và các số đo của node.",
                 "Đủ bằng chứng để quyết định xử lý mà không phải mở thêm trang.", fill=WHITE)
        c.rect(1116, 502, 444, 110, fill=(20, 24, 32), radius=4)
        c.ctext(1116, 502, 444, 110, "Đoạn ghi camera", 15, True, (180, 188, 200))
        c.rows(1116, 620, 444, 70, 3, cols=(0.2, 0.5, 0.3))
        c.region(9, "Nhật ký và ghi chú", (1100, 708, 476, 168), "Dòng thời gian các lần chuyển trạng thái, người thực hiện, và ô thêm ghi chú.",
                 "Lưu vết ai làm gì lúc nào để bàn giao ca và truy lại sau sự cố.", fill=WHITE)
        c.rows(1116, 740, 444, 70, 3, cols=(0.25, 0.25, 0.5))
        c.field(1116, 828, 340, 36, "Thêm ghi chú...", 13)
        c.btn(1464, 828, 96, 36, "Thêm", False, 13)
    return make("05_alerts.png", "MÀN HÌNH 2 · Cảnh báo và sự cố", "Màn hình 2", b)


def analytics():
    def b(c):
        c.region(1, "Tiêu đề và xuất báo cáo", (24, 56, 1552, 60), "Tên trang, mô tả (chỉ thống kê), nhãn nguồn dữ liệu, nút Xuất Excel và Xuất PDF.",
                 "Nói rõ trang này chỉ để xem số, không có thao tác xử lý. Xuất báo cáo cho cấp trên.", label=False)
        c.text(40, 66, "Phân tích và báo cáo", 24, True)
        c.btn(1330, 64, 110, 38, "Xuất Excel", size=14)
        c.btn(1448, 64, 110, 38, "Xuất PDF", True, 14)
        c.region(2, "Thanh lọc", (24, 126, 1552, 48), "Khoảng thời gian (24 giờ, 7 ngày, 30 ngày), hộp So sánh kỳ trước, lọc tuyến và mức độ, liên kết sang trang Cảnh báo.",
                 "Chọn phạm vi thống kê chỉ với vài lựa chọn. Liên kết đưa người xem về dữ liệu gốc khi cần chi tiết.", label=False)
        c.seg(34, 132, ["24 giờ", "7 ngày", "30 ngày"], 1, 36, 14, 13)
        c.field(330, 132, 150, 36, "Mọi tuyến", 13)
        c.field(490, 132, 150, 36, "Mọi mức độ", 13)
        c.region(3, "Sáu chỉ số chính (KPI)", (24, 184, 1552, 100), "Tổng cảnh báo, Nghiêm trọng (kèm chênh lệch so với kỳ trước bằng hình + chữ), Đang mở, Xác nhận trung bình, Xử lý trung bình, Node trực tuyến.",
                 "Trả lời nhanh: tình hình kỳ này tốt hơn hay tệ hơn, ứng phó nhanh hay chậm. Hai số thời gian đo hiệu quả của đội trực.", label=False)
        for i in range(6):
            tx = 34 + i * 258
            c.rect(tx, 192, 248, 84, fill=WHITE, radius=6)
            c.text(tx + 14, 200, "CHỈ SỐ", 12, True, MUTED)
            c.text(tx + 14, 218, "30", 30, True)
            c.text(tx + 14, 256, "so với kỳ trước", 12, False, MUTED)
        c.region(4, "Xu hướng cảnh báo", (24, 296, 940, 280), "Cột xếp chồng theo ngày (hoặc theo giờ với 24 giờ), chia theo bốn mức độ.",
                 "Thấy cảnh báo tăng giảm theo thời gian và mức nào chiếm nhiều.", fill=WHITE)
        c.bars(40, 336, 900, 220, 7)
        c.region(5, "Top node phát sinh cảnh báo", (976, 296, 600, 280), "Bảy node có nhiều cảnh báo nhất: mã node, thanh ngang, số lượng và hình mức độ cao nhất của node.",
                 "Chỉ ra điểm nóng cần kiểm tra hoặc bảo trì trước.", fill=WHITE)
        for i in range(7):
            c.rect(992, 336 + i * 32, 80, 22, fill=FILL, radius=3)
            c.d.rectangle((1084, 340 + i * 32, 1084 + 380 - i * 40, 354 + i * 32), fill=FILL3)
            c.glyph(1548, 347 + i * 32, ["triangle", "diamond", "square"][i % 3], 7)
        c.region(6, "Nhịp cảnh báo theo giờ và thứ", (24, 588, 940, 288), "Lưới 7 ngày trong tuần nhân 24 giờ. Ô đậm hơn là nhiều cảnh báo hơn, số ghi ngay trong ô.",
                 "Phát hiện giờ cao điểm để bố trí ca trực. Số trong ô để đọc chính xác, không phụ thuộc màu.", fill=WHITE)
        for r in range(7):
            for k in range(24):
                shade = 245 - ((r * 5 + k * 3) % 7) * 18
                c.d.rectangle((60 + k * 36, 626 + r * 32, 60 + k * 36 + 32, 626 + r * 32 + 28), fill=(shade, shade + 4, 255))
        c.region(7, "Cơ cấu mức độ", (976, 588, 600, 288), "Thanh ngang chia tỉ lệ bốn mức độ, kèm bảng số lượng và phần trăm.",
                 "Cho biết cảnh báo chủ yếu nghiêm trọng hay chỉ là nhiễu mức thấp.", fill=WHITE)
        c.d.rectangle((992, 630, 1560, 656), fill=FILL3, outline=LINE)
        c.rows(992, 676, 568, 180, 4, cols=(0.4, 0.3, 0.3))
    return make("06_analytics.png", "MÀN HÌNH 2 · Phân tích và báo cáo", "Màn hình 2", b)


def pages_a():
    return [
        {"id": "overview", "title": "Sơ đồ tổng thể nhiều màn hình", "window": "Toàn hệ thống",
         "intro": ["Phòng điều hành dùng nhiều màn hình. Thiết kế chia việc theo màn hình: Dashboard giữ một màn hình riêng chỉ có bản đồ, các trang còn lại mở thành cửa sổ độc lập sang màn hình khác."],
         "figures": [dict(overview(), caption="Hình 1. Ba màn hình và cách các trang chi tiết được mở ra")],
         "notes": ["Mỗi cửa sổ tự đóng được, không ảnh hưởng Dashboard.", "Nếu một trang đã mở thì bấm nút lần nữa sẽ đưa cửa sổ đó lên phía trước, không mở bản thứ hai."]},
        {"id": "severity", "title": "Ngữ pháp mức độ nghiêm trọng", "window": "Dùng chung",
         "intro": ["Đây là quy tắc nền của toàn bộ giao diện. Mỗi mức độ có hình dạng riêng, nhãn chữ và màu, để phân biệt được ngay cả khi nhìn ngoại vi hoặc người xem bị mù màu."],
         "figures": [dict(severity(), caption="Hình 2. Năm trạng thái và hình dạng đi kèm")],
         "notes": ["Cảnh báo dùng nhãn Thấp. Node và cảm biến khỏe dùng nhãn Bình thường để không bị hiểu nhầm là một cảnh báo mức thấp.", "Mất kết nối khác với mọi mức cảnh báo: thiết bị không còn gửi dữ liệu."]},
        {"id": "login", "title": "Đăng nhập", "window": "Cửa sổ đầu tiên",
         "intro": ["Điểm vào duy nhất của ứng dụng. Ngoài việc nhập tài khoản, trang cho người trực biết máy chủ đã sẵn sàng hay chưa trước khi thao tác."],
         "figures": [dict(login(), caption="Hình 3. Wireframe trang Đăng nhập")],
         "notes": ["Enter ở bất kỳ ô nào đều gửi form.", "Thông báo lỗi luôn bằng tiếng Việt và nêu số lần thử còn lại."]},
        {"id": "dashboard", "title": "Dashboard (Màn hình 1)", "window": "Màn hình 1",
         "intro": ["Dashboard chỉ làm một việc: cho người trực thấy toàn bộ trạm trên một bản đồ. Số liệu và thao tác chi tiết chỉ xuất hiện khi người trực chọn một node hoặc mở một trang riêng."],
         "figures": [dict(dashboard(), caption="Hình 4. Dashboard khi chưa chọn node"),
                     dict(dashboard_drawer(), caption="Hình 5. Dashboard khi click một node: panel chi tiết hiện bên phải")],
         "notes": ["Panel chi tiết phủ lên bản đồ, bản đồ tự dịch tâm để node không bị che.", "Esc hoặc nút Đóng quay lại toàn cảnh.", "Banner sự cố không tự đổi node đang xem, để không làm mất ngữ cảnh khi người trực đang xử lý việc khác."]},
        {"id": "alerts", "title": "Cảnh báo và sự cố", "window": "Màn hình 2",
         "intro": ["Nơi người trực xử lý sự cố từ lúc phát sinh đến lúc đóng. Bố cục là danh sách bên trái và chi tiết bên phải để vừa xử lý vừa không mất hàng đợi."],
         "figures": [dict(alerts(), caption="Hình 6. Wireframe trang Cảnh báo và sự cố")],
         "notes": ["Quy trình 5 bước: Chưa xác nhận, Đã xác nhận, Đang xử lý, Đã giải quyết, Đã đóng.", "Trạng thái rỗng phân biệt hai trường hợp: chưa có cảnh báo nào, và không có cảnh báo khớp bộ lọc."]},
        {"id": "analytics", "title": "Phân tích và báo cáo", "window": "Màn hình 2",
         "intro": ["Trang chỉ để xem số liệu và xuất báo cáo, không có thao tác xử lý. Mọi số đều lấy từ dữ liệu thật của trạm, không trộn dữ liệu mẫu."],
         "figures": [dict(analytics(), caption="Hình 7. Wireframe trang Phân tích và báo cáo")],
         "notes": ["Khi kỳ trước không có dữ liệu, ô so sánh ghi Chưa đủ dữ liệu kỳ trước thay vì so với 0.", "Biểu đồ 12 phút gần nhất và bảng lịch sử đã bỏ khỏi trang này vì thuộc về vận hành (đã có trang Cảnh báo)."]},
    ]
