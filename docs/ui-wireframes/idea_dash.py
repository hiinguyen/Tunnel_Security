"""Alternative ideas, group 1: Dashboard and window layout (D1-D5)."""
from idea_common import (ACC, DARK, FILL, FILL3, INK, LIGHT, LINE, MAPBG, MUTED, WARN_BG, WHITE, chip, idea, make,
                         video)
from wf_draw import FILL2, RED

GROUP = "Dashboard và bố cục cửa sổ"
LINES = ["Tuyến Đội Cấn", "Tuyến Phan Đình Phùng", "Tuyến Hoàng Hoa Thám", "Tuyến Liễu Giai"]
CODES = ["DC", "PDP", "HHT", "LG"]


def status_of(i, k):
    """Synthetic node status used by D1 and D3 so both show the same situation."""
    return {(0, 4): "triangle", (1, 6): "diamond", (2, 2): "square", (2, 3): "square", (3, 8): "ring"}.get((i, k), "circle")


def topbar(c):
    c.rect(24, 56, 1552, 56, fill=FILL, radius=6)
    c.text(40, 72, "Trạm Nghĩa Đô  ·  Đã kết nối", 17, True)
    x = 560
    for g, t in (("triangle", "Nghiêm trọng 1"), ("diamond", "Cao 1"), ("square", "Trung bình 2")):
        x = chip(c, x, 70, g, t)
    c.text(1560, 72, "06/11  08:34", 17, True, anchor="ra")


# --------------------------------------------------------------------------
def metro():
    def b(c):
        topbar(c)
        c.region(1, "Chuyển Bản đồ / Sơ đồ", (1180, 124, 396, 52), "Hai nút: Bản đồ địa lý và Sơ đồ tuyến.",
                 "Người trực chọn cách xem hợp với việc đang làm. Sơ đồ là mặc định khi trực ca, bản đồ dùng khi cần chỉ đường cho đội hiện trường.", label=False)
        c.seg(1196, 132, ["Bản đồ", "Sơ đồ tuyến"], 1, 36, 20, 14)
        c.region(2, "Trục Trạm Trung Tâm", (40, 190, 150, 600), "Một cột dọc đại diện Trạm Trung Tâm, mọi tuyến xuất phát từ đây.",
                 "Giữ đúng quan hệ cấu trúc (mọi tuyến về trạm) mà không cần tọa độ thật.", fill=FILL2, label=False)
        c.ctext(40, 190, 150, 600, "TRẠM", 18, True)
        ys = [250, 400, 550, 700]
        for i, y in enumerate(ys):
            c.text(210, y - 46, LINES[i], 15, True)
            c.line(190, y, 1290, y, LINE, 6)
            for k in range(10):
                x = 280 + k * 105
                g = status_of(i, k)
                if g != "circle":
                    c.d.ellipse((x - 18, y - 18, x + 18, y + 18), fill=WHITE)
                c.glyph(x, y, g, 16 if g != "circle" else 9, RED if g == "triangle" else INK)
                c.text(x, y + 22, f"{CODES[i]}-{k + 1:02d}", 11, False, MUTED, anchor="ma")
        c.region(3, "Một tuyến là một đường thẳng", (200, 196, 1100, 96), "Các node xếp đúng thứ tự dọc tuyến, cách đều nhau, mã node ghi bên dưới.",
                 "Đọc tuyến như đọc sơ đồ tàu điện: biết node nào nằm trước, nằm sau, để đoán hướng nước chảy hoặc hướng di chuyển của người xâm nhập.",
                 fill=None, dashed=True, label=False)
        c.text(720, 206, "Xâm nhập · 2 phút", 13, True, RED)
        c.region(4, "Node có sự cố", (660, 200, 220, 90), "Marker phóng to, hình tam giác đỏ, có nhãn sự cố ngắn bên cạnh.",
                 "Node lỗi to hơn hẳn node bình thường nên nổi lên ngay cả khi nhìn ngoại vi.", fill=None, dashed=True, label=False, badge=(220, 0))
        c.region(5, "Tóm tắt từng tuyến", (1310, 196, 266, 560), "Mỗi tuyến một ô: số node theo trạng thái và mức xấu nhất của tuyến.",
                 "Trả lời câu hỏi tuyến nào đang có chuyện trước khi đọc từng node.", fill=WHITE, label=False)
        for i, y in enumerate(ys):
            c.rect(1324, y - 40, 238, 80, fill=WARN_BG if i == 0 else FILL, radius=5)
            c.text(1338, y - 32, LINES[i].replace("Tuyến ", ""), 14, True)
            c.text(1338, y - 6, ["10 node · 1 nghiêm trọng", "10 node · 1 cao", "10 node · 2 trung bình", "10 node · 1 mất kết nối"][i], 13, False, MUTED)
        c.region(6, "Chú giải", (40, 830, 1536, 40), "Năm hình mức độ và giờ cập nhật dữ liệu cuối.", "Không bắt người trực phải nhớ quy ước.", fill=WHITE, label=False, badge=(0, 20))
        c.text(70, 840, "Tròn: bình thường · Vuông: trung bình · Thoi: cao · Tam giác: nghiêm trọng · Vòng rỗng: mất kết nối", 14, False, MUTED)
    return make("D1_metro.png", "Ý TƯỞNG D1 · Sơ đồ tuyến kiểu tàu điện", "Màn hình 1", b)


def incident_rail():
    def b(c):
        topbar(c)
        c.region(1, "Dải sự cố bên trái", (24, 124, 400, 752), "Các sự cố chưa đóng, xếp theo mức rồi theo thời gian. Mỗi thẻ là một sự cố.",
                 "Hàng đợi việc luôn nằm cạnh bản đồ, không phải mở trang khác chỉ để biết còn bao nhiêu việc.", fill=WHITE, label=False)
        c.text(40, 134, "SỰ CỐ ĐANG MỞ  (6)", 14, True, MUTED)
        names = ["Xâm nhập", "Mực nước cao", "Khí độc tăng", "Độ ẩm cao", "Pin yếu", "Nhiệt độ cao"]
        glyphs = ["triangle", "diamond", "diamond", "square", "square", "square"]
        for i in range(6):
            y = 164 + i * 112
            c.rect(36, y, 376, 102, fill=WARN_BG if i == 0 else FILL, radius=6)
            c.glyph(58, y + 24, glyphs[i], 9, RED if i == 0 else INK)
            c.text(78, y + 12, names[i], 16, True)
            c.text(78, y + 40, ["DC-05 · Đội Cấn · 2 phút", "PDP-07 · Phan Đình Phùng · 14 phút", "PDP-08 · Phan Đình Phùng · 15 phút",
                                "HHT-03 · Hoàng Hoa Thám · 40 phút", "LG-02 · Liễu Giai · 1 giờ", "HHT-04 · Hoàng Hoa Thám · 2 giờ"][i], 13, False, MUTED)
            if i < 2:
                c.btn(300, y + 62, 100, 32, "Xác nhận", i == 0, 12)
        c.region(2, "Thẻ sự cố", (36, 164, 376, 102), "Thẻ gồm hình mức, tên sự cố, node, thời gian, nút Xác nhận ngay trên thẻ.",
                 "Xác nhận nhanh không cần rời Dashboard. Bấm vào thẻ thì bản đồ bay tới node.", fill=None, dashed=True, label=False, badge=(376, 0))
        c.region(3, "Bản đồ", (436, 124, 1140, 752), "Bản đồ tuyến như phương án gốc.", "Bức tranh không gian vẫn giữ nguyên.", fill=MAPBG, label=False, badge=(1120, 20))
        pts = [(1000, 500), (880, 430), (760, 380), (620, 340)]
        c.poly(pts, LINE, 4)
        c.poly([(1000, 500), (1150, 560), (1300, 620), (1450, 680)], LINE, 4)
        c.poly([(1000, 500), (1100, 380), (1200, 280)], LINE, 4)
        for p in pts[1:] + [(1150, 560), (1300, 620), (1450, 680), (1100, 380), (1200, 280)]:
            c.glyph(p[0], p[1], "circle", 8)
        c.glyph(1000, 500, "circle", 16, ACC)
        c.glyph(760, 380, "triangle", 15, RED)
        c.line_dashed(412, 215, 745, 372, ACC, 3)
        c.region(4, "Đường nối thẻ với node", (430, 200, 350, 200), "Khi rê chuột lên thẻ, một đường mảnh nối thẻ với marker trên bản đồ.",
                 "Liên kết danh sách và không gian bằng mắt, không bắt người trực đọc mã node.", fill=None, dashed=True, label=False, badge=(175, 0))
        c.region(5, "Thu gọn dải", (36, 838, 376, 32), "Nút thu dải thành cột hẹp chỉ còn hình mức độ.", "Khi không có sự cố, trả lại chỗ cho bản đồ.", fill=FILL, label=False, badge=(376, 0))
        c.text(50, 843, "« Thu gọn", 14, True, ACC)
    return make("D2_incident_rail.png", "Ý TƯỞNG D2 · Bản đồ kèm dải sự cố", "Màn hình 1", b)


def node_tile(c, tx, ty, code, st):
    hot = st != "circle"
    c.rect(tx, ty, 140, 128, fill=WARN_BG if st in ("triangle", "diamond") else WHITE,
           outline=INK if hot else FILL3, width=4 if st == "triangle" else 2, dashed=st == "ring", radius=6)
    c.text(tx + 12, ty + 10, code, 15, True, INK if hot else MUTED)
    c.glyph(tx + 120, ty + 22, st, 9, RED if st == "triangle" else INK)
    c.text(tx + 12, ty + 48, "--" if st == "ring" else "27.8°", 24, True, INK if hot else MUTED)
    c.text(tx + 12, ty + 94, "Mất kết nối 08:12" if st == "ring" else "Mực 0.4 m", 12, False, MUTED)


def tile_wall():
    def b(c):
        topbar(c)
        c.region(1, "Thanh sắp xếp", (24, 124, 1552, 50), "Sắp theo: Tuyến, Mức độ, Mã node. Lọc: Chỉ node có vấn đề.",
                 "Sắp theo mức độ thì mọi node lỗi dồn lên góc trên trái, nơi mắt nhìn trước tiên.", label=False)
        c.seg(40, 131, ["Theo tuyến", "Theo mức độ", "Theo mã"], 0, 36, 14, 13)
        c.btn(1380, 131, 180, 36, "Chỉ node có vấn đề", False, 13)
        for gi in range(4):
            gx, gy = 24 + (gi % 2) * 784, 186 + (gi // 2) * 348
            c.rect(gx, gy, 768, 336, fill=FILL, radius=6)
            c.text(gx + 30, gy + 10, LINES[gi], 16, True)
            c.text(gx + 754, gy + 12, "10 node", 13, False, MUTED, anchor="ra")
            for k in range(10):
                node_tile(c, gx + 14 + (k % 5) * 150, gy + 44 + (k // 5) * 140, f"{CODES[gi]}-{k + 1:02d}", status_of(gi, k))
        c.region(2, "Nhóm theo tuyến", (24, 186, 768, 336), "Mỗi tuyến là một khung, trong có một ô cho từng node.",
                 "Người trực vẫn biết node thuộc tuyến nào mà không cần bản đồ.", fill=None, label=False)
        c.region(3, "Ô node nghiêm trọng", (638, 230, 140, 128), "Viền đậm, nền cam, tam giác đỏ, giá trị chữ đậm.",
                 "Một ô lỗi giữa 39 ô bình thường nổi lên như một điểm sáng.", fill=None, label=False, badge=(140, 0))
        c.region(4, "Ô node bình thường", (38, 230, 140, 128), "Chữ xám, viền mảnh.", "Node khỏe lùi xuống nền để không tranh sự chú ý.",
                 fill=None, label=False, badge=(140, 0))
        c.region(5, "Ô node mất kết nối", (1272, 718, 140, 128), "Viền nét đứt, vòng rỗng, giá trị thay bằng --, ghi giờ mất kết nối.",
                 "Không hiện số cũ để khỏi bị tưởng là số đo mới.", fill=None, label=False, badge=(140, 0))
    return make("D3_tile_wall.png", "Ý TƯỞNG D3 · Lưới ô node", "Màn hình 1", b)


def wall_display():
    def b(c):
        c.d.rectangle((2, 42, 1597, 897), fill=DARK)
        c.region(1, "Trạng thái tổng một dòng", (24, 56, 1552, 130), "Một câu cỡ rất lớn: 1 SỰ CỐ NGHIÊM TRỌNG, hoặc TOÀN TRẠM BÌNH THƯỜNG.",
                 "Đọc được từ cuối phòng điều hành, kể cả người không ngồi trước máy.", fill=(70, 30, 30), label=False)
        c.glyph(90, 121, "triangle", 34, (255, 120, 120))
        c.text(150, 82, "1 SỰ CỐ NGHIÊM TRỌNG", 56, True, WHITE)
        c.text(1560, 82, "08:34", 56, True, WHITE, anchor="ra")
        c.region(2, "Bốn cột tuyến", (24, 200, 1180, 470), "Mỗi tuyến một cột: tên, hình mức xấu nhất cỡ lớn, số node bình thường.",
                 "Chỉ giữ thông tin đọc được từ xa. Chi tiết để cho màn hình làm việc.", fill=(34, 40, 52), label=False)
        for i in range(4):
            x = 40 + i * 292
            c.rect(x, 216, 278, 438, fill=(44, 52, 66), outline=(70, 80, 96), radius=8)
            c.text(x + 18, 232, LINES[i].replace("Tuyến ", ""), 22, True, WHITE)
            c.glyph(x + 139, 400, ["triangle", "diamond", "square", "ring"][i], 56, (255, 120, 120) if i == 0 else LIGHT)
            c.text(x + 139, 500, ["Nghiêm trọng", "Cao", "Trung bình", "Mất kết nối"][i], 24, True, WHITE, anchor="ma")
            c.text(x + 139, 560, ["9", "9", "8", "9"][i] + " / 10 bình thường", 18, False, LIGHT, anchor="ma")
        c.region(3, "Camera sự cố", (1218, 200, 358, 470), "Video camera của sự cố nghiêm trọng nhất, tự đổi khi có sự cố nặng hơn.",
                 "Mọi người trong phòng cùng thấy hiện trường mà không cần chia sẻ màn hình.", fill=(34, 40, 52), label=False)
        video(c, 1232, 250, 330, 400, "Video DC-05", 20)
        c.region(4, "Băng chữ sự kiện", (24, 684, 1552, 80), "Dòng chạy chậm năm sự kiện mới nhất với hình mức độ và giờ.",
                 "Ai bước vào phòng cũng nắm được diễn biến vài phút gần nhất.", fill=(34, 40, 52), label=False)
        c.text(60, 708, "08:32  Xâm nhập DC-05   ·   08:20  Mực nước cao PDP-07   ·   08:12  Mất kết nối LG-09", 22, False, LIGHT)
        c.region(5, "Chân trạng thái hệ thống", (24, 778, 1552, 96), "Kết nối máy chủ, số camera hoạt động, số node đang gửi dữ liệu.",
                 "Biết ngay khi chính hệ thống giám sát có vấn đề.", fill=(34, 40, 52), label=False)
        c.text(60, 810, "Máy chủ: kết nối   ·   Camera 15/16   ·   Node gửi dữ liệu 39/40", 22, False, LIGHT)
    return make("D4_wall_display.png", "Ý TƯỞNG D4 · Chế độ màn hình treo tường", "TV phòng điều hành", b)


def single_monitor():
    def b(c):
        c.region(1, "Thanh điều hướng dọc", (24, 56, 84, 820), "Cột nút có chữ: Bản đồ, Cảnh báo, Dữ liệu, Camera, Thiết bị, Cấu hình.",
                 "Khi chỉ có một màn hình (máy xách tay, trạm phụ), chuyển trang trong cùng cửa sổ thay vì mở cửa sổ mới.", fill=FILL2, label=False, badge=(70, 14))
        for i, t in enumerate(["Bản đồ", "Cảnh báo", "Dữ liệu", "Camera", "Thiết bị", "Cấu hình"]):
            c.rect(34, 110 + i * 84, 64, 72, fill=ACC if i == 0 else WHITE, radius=6)
            c.ctext(34, 110 + i * 84, 64, 72, t, 11, True, WHITE if i == 0 else INK)
        c.region(2, "Thẻ trang đang mở", (120, 56, 1456, 48), "Các trang đã mở xếp thành thẻ như trình duyệt. Thẻ kéo ra được thành cửa sổ riêng.",
                 "Một màn hình vẫn giữ được nhiều trang. Khi cắm thêm màn hình, kéo thẻ sang là thành bố cục đa màn hình.", fill=FILL, label=False, badge=(1440, 0))
        x = 136
        for t in ("Bản đồ", "Cảnh báo (5)", "Camera DC-05"):
            c.btn(x, 62, 170, 36, t, t == "Bản đồ", 13)
            x += 178
        c.region(3, "Vùng chính", (120, 116, 1040, 660), "Trang đang chọn, ở đây là bản đồ.", "Không gian lớn nhất dành cho việc chính.", fill=MAPBG, label=False, badge=(14, 14))
        c.poly([(640, 450), (500, 380), (360, 330)], LINE, 4)
        c.poly([(640, 450), (800, 480), (960, 440)], LINE, 4)
        c.glyph(640, 450, "circle", 15, ACC)
        c.glyph(500, 380, "triangle", 13, RED)
        c.glyph(800, 480, "circle", 8)
        c.glyph(960, 440, "circle", 8)
        c.glyph(360, 330, "circle", 8)
        c.region(4, "Ngăn phụ bên phải", (1172, 116, 404, 660), "Ngăn chia đôi: nửa trên cảnh báo mới nhất, nửa dưới camera của node đang chọn. Kéo được độ rộng.",
                 "Thay vai trò màn hình 2 và 3 trong cùng một cửa sổ, thông tin quan trọng không bị giấu sau thẻ.", fill=WHITE, label=False)
        c.rows(1186, 150, 376, 280, 6, cols=(0.12, 0.5, 0.3), highlight=(0,))
        video(c, 1186, 450, 376, 310, "Camera node đang chọn")
        c.region(5, "Thanh trạng thái", (120, 788, 1456, 88), "Kết nối, số cảnh báo chưa xác nhận, giờ, người đang đăng nhập.",
                 "Những gì phải luôn thấy đặt ở chỗ không bao giờ bị trang khác che.", fill=FILL, label=False)
        c.text(140, 820, "Đã kết nối  ·  5 chưa xác nhận  ·  08:34  ·  Administrator", 16, True)
    return make("D5_single_monitor.png", "Ý TƯỞNG D5 · Chế độ một màn hình", "1 màn hình", b)


def ideas_dash():
    return [
        idea("D1", GROUP, "Sơ đồ tuyến kiểu tàu điện", "Màn hình 1",
             ["Thay bản đồ địa lý bằng sơ đồ đơn giản hóa: mỗi tuyến là một đường thẳng, node cách đều theo thứ tự. Cách này giống sơ đồ SCADA của ngành cấp thoát nước và điện."],
             metro(), "Hình D1. Bốn tuyến vẽ thành bốn đường thẳng, node lỗi được phóng to",
             ["Không có node chồng lên nhau như bản đồ thật ở chỗ nhiều hố ga gần nhau.", "Thứ tự node trên tuyến rõ ràng, giúp đoán hướng lan của nước hoặc người xâm nhập.", "Vẽ nhẹ, không cần tải bản đồ nền."],
             ["Mất thông tin vị trí thật, khó chỉ đường cho đội hiện trường.", "Tuyến có nhánh rẽ cần thêm quy tắc vẽ."],
             "Chọn làm chế độ mặc định khi trực ca, giữ bản đồ địa lý làm chế độ phụ."),
        idea("D2", GROUP, "Bản đồ kèm dải sự cố", "Màn hình 1",
             ["Giữ bản đồ nhưng thêm một dải hẹp bên trái liệt kê các sự cố đang mở. Hợp với trạm chỉ có hai màn hình."],
             incident_rail(), "Hình D2. Dải sự cố bên trái, bản đồ bên phải, đường nối hiện khi rê chuột",
             ["Thấy hàng đợi và không gian cùng lúc.", "Xác nhận nhanh không cần mở trang Cảnh báo.", "Ít thay đổi so với thiết kế gốc nên dễ triển khai."],
             ["Lấy mất khoảng một phần tư diện tích bản đồ.", "Trùng một phần chức năng với trang Cảnh báo, cần giữ hai nơi nhất quán."],
             "Chọn khi phòng điều hành chỉ có hai màn hình hoặc một người trực kiêm nhiều việc."),
        idea("D3", GROUP, "Lưới ô node", "Màn hình 1",
             ["Mỗi node là một ô, gom theo tuyến, không có bản đồ. Giống bảng trạng thái máy chủ trong trung tâm dữ liệu."],
             tile_wall(), "Hình D3. 40 node thành 40 ô, ô lỗi nổi lên nhờ viền, nền và hình",
             ["Mật độ cao nhất: 40 node đọc được trong một màn hình, kèm giá trị chính.", "Sắp theo mức độ là gom mọi node lỗi về một chỗ.", "Không phụ thuộc bản đồ nền."],
             ["Không còn quan hệ không gian.", "Khi số node lên vài trăm, ô phải nhỏ lại, cần thêm chế độ thu gọn."],
             "Chọn cho ứng dụng Center (nhiều trạm), hoặc làm chế độ thứ ba bên cạnh bản đồ và sơ đồ."),
        idea("D4", GROUP, "Chế độ màn hình treo tường", "TV phòng điều hành",
             ["Một chế độ riêng cho TV lớn treo tường: chỉ còn vài thông tin cỡ rất lớn, nền tối, không có thao tác."],
             wall_display(), "Hình D4. Câu trạng thái tổng, bốn cột tuyến, camera sự cố và băng chữ",
             ["Cả phòng cùng nắm tình hình, kể cả trưởng ca đang đi lại.", "Không cần chuột, không ai vô tình bấm nhầm.", "Câu trạng thái một dòng loại bỏ mọi diễn giải."],
             ["Thêm một cửa sổ cần bảo trì.", "Hiển thị camera sự cố trên TV có thể cần quy định quyền xem."],
             "Chọn khi phòng điều hành có TV hoặc màn hình ghép. Chạy song song, không thay Dashboard."),
        idea("D5", GROUP, "Chế độ một màn hình", "1 màn hình",
             ["Khi máy chỉ có một màn hình, thay việc mở nhiều cửa sổ bằng thanh điều hướng, thẻ trang và ngăn phụ."],
             single_monitor(), "Hình D5. Thanh điều hướng dọc, thẻ trang, vùng chính và ngăn phụ",
             ["Dùng được trên máy xách tay của kỹ thuật viên hoặc ở trạm phụ.", "Thẻ kéo ra thành cửa sổ riêng nên chuyển sang đa màn hình không phải học lại."],
             ["Thêm một bộ khung điều hướng cần giữ đồng bộ với chế độ đa màn hình.", "Ngăn phụ hẹp nên camera nhỏ."],
             "Nên có như chế độ dự phòng, vì không phải máy nào cũng có ba màn hình."),
    ]
