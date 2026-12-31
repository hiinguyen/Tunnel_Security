"""Alternative ideas, groups 2-4: Alerts (A1-A3), Sensors (S1-S2), Camera (C1-C2)."""
from idea_common import ACC, FILL, FILL3, INK, LINE, MUTED, WARN_BG, WHITE, header, idea, make, spark, video
from wf_draw import FILL2, RED

G_ALERT = "Cảnh báo và sự cố"
G_SENSOR = "Giám sát cảm biến"
G_CAM = "Camera"
STEPS = ["Chưa xác nhận", "Đã xác nhận", "Đang xử lý", "Đã giải quyết"]


def alert_card(c, x, y, w, glyph, title, hot=False, late=False):
    c.rect(x, y, w, 96, fill=WARN_BG if hot else WHITE, outline=INK if hot else LINE, width=3 if hot else 2, radius=6)
    c.glyph(x + 20, y + 22, glyph, 8, RED if glyph == "triangle" else INK)
    c.text(x + 38, y + 10, title, 15, True)
    c.text(x + 14, y + 40, "DC-05 · Tuyến Đội Cấn", 13, False, MUTED)
    c.text(x + 14, y + 64, "Quá 10 phút" if late else "4 phút", 13, True, RED if late else MUTED)
    c.text(x + w - 12, y + 64, "Nguyễn A", 12, False, MUTED, anchor="ra")


# --------------------------------------------------------------------------
def kanban():
    def b(c):
        header(c, "Cảnh báo · Bảng theo bước xử lý", "Kéo thẻ sang cột kế tiếp, hoặc dùng nút trên thẻ")
        c.region(1, "Thanh lọc gọn", (24, 126, 1552, 48), "Khoảng thời gian, tuyến, mức độ và ô tìm kiếm trên một hàng.",
                 "Giữ cùng bộ lọc với trang danh sách để người dùng không phải học lại.", label=False)
        c.seg(40, 132, ["Hôm nay", "7 ngày", "Tất cả"], 0, 36, 14, 13)
        c.field(340, 132, 160, 36, "Tuyến", 13)
        c.field(510, 132, 160, 36, "Mức độ", 13)
        c.field(680, 132, 260, 36, "Tìm sự cố, node...", 13)
        cols = [24, 366, 708, 1050]
        counts = [5, 3, 2, 12]
        for i, x in enumerate(cols):
            c.rect(x, 186, 330, 690, fill=FILL, radius=6)
            c.text(x + 30, 196, STEPS[i], 17, True)
            c.text(x + 316, 198, str(counts[i]), 17, True, MUTED, anchor="ra")
        cards = [
            (0, ["triangle", "diamond", "diamond", "square"], [True, False, False, False], [True, False, False, False]),
            (1, ["diamond", "square", "square"], [False] * 3, [False, True, False]),
            (2, ["triangle", "square"], [False] * 2, [False] * 2),
            (3, ["square", "circle", "circle", "circle"], [False] * 4, [False] * 4),
        ]
        titles = ["Xâm nhập", "Mực nước cao", "Khí độc tăng", "Độ ẩm cao"]
        for col, glyphs, hots, lates in cards:
            for k, g in enumerate(glyphs):
                alert_card(c, cols[col] + 12, 230 + k * 108, 306, g, titles[k % 4], hots[k], lates[k])
        c.region(2, "Cột theo bước", (24, 186, 330, 690), "Bốn cột: Chưa xác nhận, Đã xác nhận, Đang xử lý, Đã giải quyết, kèm số thẻ. Đã đóng nằm ở trang lịch sử.",
                 "Nhìn độ dài cột là biết việc đang ùn ở bước nào trong ca.", fill=None, label=False)
        c.region(3, "Thẻ cảnh báo", (36, 230, 306, 96), "Hình mức, tên sự cố, node, thời gian từ lúc phát sinh, người phụ trách.",
                 "Đủ thông tin để quyết định mà không phải mở chi tiết.", fill=None, label=False, badge=(306, 0))
        c.region(4, "Thẻ quá hạn", (378, 338, 306, 96), "Dòng thời gian chuyển đỏ, ghi Quá 10 phút.",
                 "Quy định thời gian xử lý trở thành tín hiệu nhìn thấy được.", fill=None, label=False, badge=(306, 0))
        c.region(5, "Kéo sang bước kế", (1050, 186, 330, 690), "Kéo thả thẻ hoặc bấm nút trên thẻ để chuyển bước. Chuyển sang Đã giải quyết thì bắt buộc nhập ghi chú.",
                 "Chuyển trạng thái trực quan mà vẫn bảo đảm có lưu vết.", fill=None, label=False, badge=(165, 676))
        c.region(6, "Ngăn chi tiết", (1392, 186, 184, 690), "Bấm một thẻ thì ngăn chi tiết trượt ra từ phải (camera, cảm biến, nhật ký).",
                 "Giữ được bảng tổng mà vẫn xem sâu một sự cố.", fill=FILL2, dashed=True, label=False)
        c.ctext(1392, 186, 184, 690, "Ngăn chi tiết", 15, True, MUTED)
    return make("A1_kanban.png", "Ý TƯỞNG A1 · Cảnh báo dạng bảng theo bước", "Màn hình 2", b)


def incident_group():
    def b(c):
        header(c, "Sự cố đã gộp", "Các cảnh báo cùng node, cùng khoảng thời gian được gộp thành một sự cố")
        c.region(1, "Danh sách sự cố gộp", (24, 126, 460, 750), "Mỗi dòng là một sự cố, ghi số cảnh báo con. Mở ra thấy từng cảnh báo con.",
                 "Một người xâm nhập có thể kích hoạt PIR, radar và camera cùng lúc. Gộp lại để người trực xử lý một việc, không phải ba.", fill=WHITE, label=False)
        rows = [("triangle", "Xâm nhập DC-05", "3 cảnh báo"), ("diamond", "Mực nước PDP-07", "2 cảnh báo"), ("square", "Độ ẩm HHT-03", "1 cảnh báo")]
        y = 140
        for i, (g, t, n) in enumerate(rows):
            c.rect(36, y, 436, 60, fill=WARN_BG if i == 0 else FILL, radius=5)
            c.glyph(58, y + 30, g, 9, RED if i == 0 else INK)
            c.text(78, y + 8, t, 16, True)
            c.text(78, y + 34, n + " · 08:30 - 08:34", 12, False, MUTED)
            y += 68
            if i == 0:
                for sub in ("PIR phát hiện chuyển động", "Radar có vật thể", "Camera nhận dạng người"):
                    c.line(80, y + 4, 80, y + 16, LINE, 2)
                    c.line(80, y + 16, 92, y + 16, LINE, 2)
                    c.text(100, y + 6, sub, 13, False, INK)
                    y += 30
                y += 8
        c.region(2, "Cảnh báo con", (48, 206, 420, 96), "Ba cảnh báo gốc nằm dưới sự cố, thụt vào.",
                 "Không mất dữ liệu gốc. Xác nhận sự cố là xác nhận cả ba.", fill=None, dashed=True, label=False, badge=(420, 0))
        c.region(3, "Dòng thời gian theo làn cảm biến", (500, 126, 1076, 470), "Mỗi làn là một nguồn: PIR, Radar, Camera, Mực nước, Khí. Mỗi sự kiện là một dấu theo hình mức độ trên trục thời gian.",
                 "Thấy thứ tự xảy ra: PIR trước, radar sau, camera xác nhận. Thứ tự này cho biết người xâm nhập đi hướng nào.", fill=WHITE, label=False)
        for i, ln in enumerate(["PIR", "Radar", "Camera", "Mực nước", "Khí"]):
            y = 190 + i * 76
            c.text(516, y - 10, ln, 14, True)
            c.line(620, y, 1556, y, FILL3, 2)
        c.d.rectangle((740, 160, 1060, 490), fill=(236, 242, 252))
        for i in range(5):
            c.line(740, 190 + i * 76, 1060, 190 + i * 76, FILL3, 2)
        for lane, x, g in ((0, 780, "triangle"), (1, 900, "triangle"), (2, 1030, "triangle"), (3, 680, "square"), (1, 1240, "diamond")):
            c.glyph(x, 190 + lane * 76, g, 11, RED if g == "triangle" else INK)
        for k, t in enumerate(["08:28", "08:30", "08:32", "08:34", "08:36"]):
            c.text(640 + k * 220, 560, t, 13, False, MUTED)
        c.region(4, "Cửa sổ gộp", (740, 160, 320, 330), "Khung tô nhạt bao các sự kiện đã được gộp vào sự cố đang chọn.",
                 "Cho người trực thấy và sửa được việc gộp nếu hệ thống gộp sai.", fill=None, dashed=True, label=False, badge=(320, 0))
        c.region(5, "Tóm tắt và hành động", (500, 608, 1076, 268), "Câu tóm tắt tự sinh, ảnh camera tại thời điểm đầu tiên, nút Tách cảnh báo và Xác nhận sự cố.",
                 "Tóm tắt giúp bàn giao và báo cáo nhanh. Nút Tách để sửa khi hai việc khác nhau bị gộp nhầm.", fill=WHITE, label=False)
        c.text(520, 626, "Tự động: có người vào hố ga DC-05 lúc 08:30, di chuyển về phía DC-06.", 17, True)
        video(c, 520, 670, 360, 190, "Camera DC-05 lúc 08:30")
        c.btn(1240, 810, 160, 44, "Tách cảnh báo", False, 14)
        c.btn(1410, 810, 150, 44, "Xác nhận sự cố", True, 14)
    return make("A2_incident_group.png", "Ý TƯỞNG A2 · Gộp cảnh báo thành sự cố", "Màn hình 2", b)


def focus_mode():
    def b(c):
        c.region(1, "Dải sự cố", (24, 56, 1552, 80), "Hình tam giác, tên sự cố, node, đồng hồ đếm từ lúc phát sinh, nút Thoát chế độ.",
                 "Toàn bộ cửa sổ dành cho một sự cố nghiêm trọng. Đồng hồ đếm nhắc thời gian đang trôi.", fill=(255, 226, 226), label=False)
        c.glyph(60, 96, "triangle", 18, RED)
        c.text(92, 74, "XÂM NHẬP · Hố ga Đội Cấn 5", 26, True)
        c.text(1290, 70, "03:42", 34, True, RED)
        c.btn(1440, 74, 120, 44, "Thoát", False, 14)
        c.region(2, "Camera lớn", (24, 148, 760, 470), "Video trực tiếp của node, kèm nút xem lại 30 giây trước.",
                 "Bằng chứng chính, chiếm diện tích lớn nhất.", fill=WHITE, label=False)
        video(c, 40, 180, 728, 420, "Video trực tiếp DC-05", 20)
        c.region(3, "Quy trình xử lý", (796, 148, 440, 728), "Danh sách bước theo quy trình đã duyệt, mỗi bước có ô tick và giờ thực hiện.",
                 "Người trực không phải nhớ quy trình lúc căng thẳng. Bước đã tick tự ghi vào nhật ký.", fill=WHITE, label=False)
        steps = ["Xác nhận đã thấy cảnh báo", "Xem camera, xác định có người", "Gọi đội tuần tra khu vực", "Báo trưởng ca", "Theo dõi đến khi rời khỏi", "Ghi kết quả"]
        for i, s in enumerate(steps):
            y = 190 + i * 74
            done = i < 2
            c.rect(812, y, 408, 62, fill=FILL if done else WHITE, radius=5)
            c.rect(826, y + 18, 26, 26, fill=ACC if done else WHITE, radius=4)
            c.text(866, y + 10, s, 15, True, MUTED if done else INK)
            c.text(866, y + 34, "08:31" if done else "Chưa làm", 12, False, MUTED)
        c.region(4, "Liên hệ nhanh", (1248, 148, 328, 330), "Danh bạ của tuyến: đội tuần tra, trưởng ca, công an phường, mỗi người một nút gọi.",
                 "Đúng người, đúng số, ngay trên màn hình. Mỗi cuộc gọi tự ghi vào nhật ký.", fill=WHITE, label=False)
        for i, t in enumerate(["Đội tuần tra khu 2", "Trưởng ca", "Công an phường"]):
            c.rect(1262, 186 + i * 94, 300, 80, fill=FILL, radius=5)
            c.text(1276, 196 + i * 94, t, 15, True)
            c.btn(1460, 220 + i * 94, 88, 34, "Gọi", i == 0, 13)
        c.region(5, "Ghi chú nhanh", (1248, 490, 328, 386), "Ô ghi chú và các câu mẫu (Đã liên hệ, Báo động giả, Đã đến hiện trường).",
                 "Ghi lại trong vài giây. Câu mẫu giúp báo cáo thống nhất.", fill=WHITE, label=False)
        c.field(1262, 526, 300, 120, "Ghi chú...", 13)
        for i, t in enumerate(["Đã liên hệ", "Báo động giả", "Đã đến hiện trường"]):
            c.btn(1262, 662 + i * 52, 300, 42, t, False, 13)
        c.region(6, "Số đo liên quan", (24, 630, 760, 246), "Các cảm biến của node với giá trị và xu hướng ngắn.",
                 "Kiểm tra chéo: radar và PIR cùng báo thì khả năng báo động giả thấp.", fill=WHITE, label=False)
        for i, t in enumerate(["PIR", "Radar", "Mực nước (m)", "Khí (% LEL)"]):
            x = 40 + i * 184
            c.rect(x, 668, 172, 190, fill=FILL, radius=5)
            c.text(x + 12, 678, t, 14, True)
            c.text(x + 12, 704, ["Có", "Có", "0.4", "2"][i], 24, True)
            spark(c, x + 12, 790, 148, 50, i)
    return make("A3_focus_mode.png", "Ý TƯỞNG A3 · Chế độ tập trung một sự cố", "Màn hình 2", b)


def sparkline_matrix():
    def b(c):
        header(c, "Ma trận cảm biến · Tuyến Đội Cấn", "Mỗi hàng là một node, mỗi cột là một loại cảm biến")
        c.region(1, "Tiêu đề cột theo loại", (220, 126, 1356, 44), "Sáu loại cảm biến kèm đơn vị.", "Cột cố định nên mắt quen vị trí: mực nước luôn ở cột thứ ba.", fill=FILL2, label=False)
        for k, t in enumerate(["TEMP °C", "HUM %", "LVL m", "GAS % LEL", "RAD", "PIR"]):
            c.text(240 + k * 224, 136, t, 15, True)
        c.region(2, "Tên node", (24, 126, 186, 750), "Mã node, cố định khi cuộn ngang.", "Luôn biết hàng đang đọc là node nào.", fill=FILL2, label=False)
        for r in range(11):
            y = 182 + r * 62
            c.text(40, y + 16, f"DC-{r + 1:02d}", 15, True)
            for k in range(6):
                x = 220 + k * 224
                odd = (r, k) in ((4, 2), (4, 4), (2, 1))
                missing = (r, k) in ((7, 3), (9, 3), (1, 5))
                c.rect(x, y, 216, 54, fill=WARN_BG if odd else WHITE, outline=INK if odd else FILL3, width=3 if odd else 1,
                       dashed=missing, radius=4)
                if missing:
                    c.ctext(x, y, 216, 54, "Không lắp", 12, False, MUTED)
                    continue
                spark(c, x + 10, y + 10, 120, 34, r + k, INK if odd else LINE, 2, rising=odd)
                c.text(x + 206, y + 14, "1.8" if odd else "0.4", 17, True, INK if odd else MUTED, anchor="ra")
        c.region(3, "Ô bất thường", (668, 430, 216, 54), "Viền đậm, nền cam, đường xu hướng đậm, giá trị chữ đậm.",
                 "Trong 66 ô, mắt tìm ra ô lỗi ngay. Thấy cả xu hướng chứ không chỉ một con số.", fill=None, label=False, badge=(216, 0))
        c.region(4, "Ô bình thường", (220, 182, 216, 54), "Đường xu hướng xám nhạt, số xám.", "Lùi xuống nền để ô lỗi nổi lên.", fill=None, label=False, badge=(216, 0))
        c.region(5, "Ô không có cảm biến", (892, 616, 216, 54), "Ô nét đứt ghi Không lắp.", "Phân biệt node không có cảm biến với cảm biến mất kết nối.", fill=None, label=False, badge=(216, 0))
        c.region(6, "Hàng có sự cố", (24, 430, 1552, 54), "Cả hàng DC-05 có hai ô bất thường cùng lúc.",
                 "Đọc theo hàng để thấy nhiều cảm biến cùng node báo cùng lúc, dấu hiệu sự cố thật chứ không phải cảm biến hỏng.", fill=None, dashed=True, label=False, badge=(0, 27))
    return make("S1_sparkline_matrix.png", "Ý TƯỞNG S1 · Ma trận node nhân loại cảm biến", "Màn hình 2", b)


def profile():
    def b(c):
        header(c, "Mặt cắt dọc tuyến Đội Cấn", "Mực nước và khí tại từng hố ga, theo vị trí dọc tuyến")
        c.region(1, "Chọn tuyến và thời điểm", (24, 126, 1552, 48), "Chọn tuyến, thanh trượt thời gian để tua lại 24 giờ, nút Phát để xem diễn biến.",
                 "Xem nước dâng lan dọc tuyến như một đoạn phim.", label=False)
        c.seg(40, 132, ["Đội Cấn", "Phan Đình Phùng", "Hoàng Hoa Thám", "Liễu Giai"], 0, 36, 14, 13)
        c.line(760, 150, 1420, 150, FILL3, 6)
        c.glyph(1300, 150, "circle", 10, ACC)
        c.btn(1440, 132, 120, 36, "Phát", False, 13)
        c.region(2, "Mặt cắt mực nước", (24, 186, 1552, 430), "Trục ngang là vị trí node dọc tuyến, trục đứng là mực nước. Vùng tô là nước.",
                 "Thấy chỗ nước dâng cao nhất và hướng lan, điều mà biểu đồ từng cảm biến riêng lẻ không cho thấy.", fill=WHITE, label=False)
        xs = [120 + i * 150 for i in range(10)]
        lv = [0.3, 0.35, 0.4, 0.6, 1.4, 1.8, 1.1, 0.6, 0.4, 0.35]
        top = [(x, 560 - v * 180) for x, v in zip(xs, lv)]
        c.d.polygon(top + [(xs[-1], 560), (xs[0], 560)], fill=(206, 222, 244))
        c.poly(top, ACC, 4)
        c.line(80, 560, 1540, 560, INK, 2)
        c.line_dashed(80, 290, 1540, 290, RED, 3)
        c.text(1540, 262, "Ngưỡng 1.5 m", 13, True, RED, anchor="ra")
        for i, x in enumerate(xs):
            c.line(x, 560, x, 580, LINE, 2)
            c.text(x, 584, f"DC-{i + 1:02d}", 12, False, MUTED, anchor="ma")
        c.region(3, "Đoạn vượt ngưỡng", (800, 220, 160, 300), "Đỉnh nước tại DC-06 vượt đường ngưỡng đứt đỏ.",
                 "Chỉ đúng hố ga cần mở cửa xả hoặc điều đội.", fill=None, dashed=True, label=False, badge=(160, 0))
        c.region(4, "Dải khí độc", (24, 628, 1552, 120), "Một dải ô theo mức khí tại từng node, cùng trục vị trí với mặt cắt.",
                 "So sánh nước và khí trên cùng vị trí: nước dâng thường đẩy khí sang các hố ga lân cận.", fill=WHITE, label=False)
        for i, x in enumerate(xs):
            g = "square" if i in (5, 6) else "circle"
            c.rect(x - 60, 668, 120, 60, fill=WARN_BG if g == "square" else FILL, radius=4)
            c.glyph(x, 698, g, 8)
        c.region(5, "Đọc giá trị tại điểm", (24, 760, 1552, 116), "Rê chuột lên một node để thấy giá trị đúng, giờ đo, và nút mở chi tiết node.",
                 "Biểu đồ để thấy hình dạng, con số chính xác vẫn luôn lấy được.", fill=FILL, label=False)
        c.text(44, 798, "DC-06 · Mực nước 1.8 m · Khí CH4 12 % LEL · đo lúc 08:33", 17, True)
    return make("S2_profile.png", "Ý TƯỞNG S2 · Mặt cắt dọc tuyến", "Màn hình 2", b)


def auto_priority():
    def b(c):
        header(c, "Camera giám sát · Ưu tiên tự động", "Camera của sự cố nghiêm trọng nhất luôn ở ô lớn")
        c.region(1, "Ô ưu tiên lớn", (24, 126, 1060, 600), "Video của camera đang có sự cố nghiêm trọng nhất, chiếm hai phần ba màn hình, viền đỏ và nhãn mức.",
                 "Không cần ai chọn: có sự cố là hình ảnh đúng chỗ tự lên ô lớn.", fill=WHITE, label=False)
        video(c, 40, 160, 1028, 550, "Video DC-05 · Xâm nhập", 22)
        c.rect(40, 160, 1028, 550, outline=RED, width=5, radius=5)
        c.region(2, "Ghim camera", (900, 176, 150, 48), "Nút ghim giữ camera ở ô lớn, kể cả khi có sự cố khác.",
                 "Người trực đang theo dõi một người xâm nhập sẽ không bị hệ thống tự đổi hình.", fill=WHITE, label=False)
        c.ctext(900, 176, 150, 48, "Ghim", 15, True)
        c.region(3, "Cột camera nhỏ", (1096, 126, 480, 750), "Các camera còn lại thành ô nhỏ, xếp theo mức sự cố rồi theo tuyến.",
                 "Vẫn giám sát toàn bộ, nhưng nhỏ hơn để không tranh với ô ưu tiên.", fill=WHITE, label=False)
        for i in range(6):
            x, y = 1110 + (i % 2) * 230, 160 + (i // 2) * 180
            video(c, x, y, 220, 170, f"CAM {i + 2:02d}", 13)
        c.region(4, "Tuần tra tự động", (1110, 712, 452, 150), "Khi không có sự cố, ô lớn lần lượt hiện từng camera mỗi 20 giây. Có nút Tạm dừng.",
                 "Thay việc người trực phải tự bấm qua từng camera trong ca đêm.", fill=FILL, label=False)
        c.text(1126, 740, "Tuần tra: CAM 07 · còn 14 giây", 15, True)
        c.btn(1126, 792, 140, 40, "Tạm dừng", False, 13)
        c.region(5, "Hàng đợi sự cố", (24, 738, 1060, 138), "Các sự cố khác đang chờ, mỗi sự cố một thẻ có ảnh nhỏ. Bấm để đưa lên ô lớn.",
                 "Không sự cố nào bị giấu khi ô lớn đang bận.", fill=WHITE, label=False)
        for i in range(3):
            x = 40 + i * 340
            c.rect(x, 760, 326, 100, fill=FILL, radius=5)
            video(c, x + 8, 768, 120, 84, "ảnh", 11)
            c.glyph(x + 150, 790, ["diamond", "square", "square"][i], 8)
            c.text(x + 166, 778, ["Mực nước PDP-07", "Độ ẩm HHT-03", "Pin yếu LG-02"][i], 14, True)
    return make("C1_auto_priority.png", "Ý TƯỞNG C1 · Camera ưu tiên tự động", "Màn hình 3", b)


def playback():
    def b(c):
        header(c, "Xem lại camera DC-05", "Ngày 06/11 · đang xem 08:30:12")
        c.region(1, "Khung video", (24, 126, 1160, 560), "Video ghi lại tại thời điểm con trỏ trên dòng thời gian.", "Xem lại chính xác lúc sự cố.", fill=WHITE, label=False)
        video(c, 40, 142, 1128, 528, "Video ghi DC-05 · 08:30:12", 22)
        c.region(2, "Dòng thời gian 24 giờ", (24, 698, 1160, 110), "Trục 24 giờ, đoạn có ghi hình tô đậm, sự kiện đánh dấu bằng hình mức độ ngay trên trục.",
                 "Nhảy thẳng tới chỗ có sự kiện thay vì tua mò.", fill=WHITE, label=False)
        c.d.rectangle((50, 748, 1160, 766), fill=FILL3)
        c.d.rectangle((50, 748, 820, 766), fill=LINE)
        # 08:30 sits at 50 + 8.5/24 * 1110 = 443 px on the 24 h axis.
        for x, g in ((190, "square"), (443, "triangle"), (700, "diamond"), (980, "square")):
            c.glyph(x, 732, g, 9, RED if g == "triangle" else INK)
        c.line(443, 720, 443, 790, ACC, 4)
        for k in range(7):
            c.text(50 + k * 182, 776, f"{k * 4:02d}:00", 12, False, MUTED)
        c.region(3, "Đánh dấu đoạn trích", (360, 708, 170, 90), "Hai điểm đầu và cuối để cắt một đoạn ngắn quanh sự kiện.",
                 "Xuất đúng đoạn cần làm bằng chứng, không phải tải cả giờ video.", fill=None, dashed=True, label=False, badge=(170, 0))
        c.region(4, "Điều khiển phát", (24, 820, 1160, 56), "Lùi 10 giây, Phát/Dừng, Tới 10 giây, từng khung hình, tốc độ, Xuất đoạn.",
                 "Điều khiển quen thuộc như trình xem video, thêm từng khung để đọc biển số hoặc khuôn mặt.", fill=FILL, label=False)
        x = 40
        for t in ("-10s", "Phát", "+10s", "Khung", "1x", "4x"):
            c.btn(x, 828, 90, 40, t, t == "Phát", 13)
            x += 98
        c.btn(1030, 828, 140, 40, "Xuất đoạn", True, 13)
        c.region(5, "Danh sách sự kiện", (1196, 126, 380, 460), "Các sự kiện trong ngày của camera, mỗi dòng có hình mức, tên, giờ. Bấm để nhảy tới.",
                 "Một cách tìm khác, bằng chữ thay vì nhìn trục.", fill=WHITE, label=False)
        c.rows(1210, 160, 352, 400, 8, cols=(0.12, 0.55, 0.25), highlight=(2,))
        c.region(6, "Đồng bộ nhiều camera", (1196, 600, 380, 276), "Thêm camera lân cận để xem cùng mốc giờ.",
                 "Theo dấu người xâm nhập đi từ hố ga này sang hố ga khác.", fill=FILL, label=False)
        video(c, 1210, 640, 170, 110, "DC-04", 12)
        video(c, 1392, 640, 170, 110, "DC-06", 12)
        c.btn(1210, 770, 352, 40, "Thêm camera cùng mốc giờ", False, 13)
    return make("C2_playback.png", "Ý TƯỞNG C2 · Xem lại theo dòng thời gian sự kiện", "Màn hình 3", b)


def ideas_ops():
    return [
        idea("A1", G_ALERT, "Bảng theo bước xử lý (Kanban)", "Màn hình 2",
             ["Thay bảng danh sách bằng các cột theo bước xử lý. Mỗi cảnh báo là một thẻ di chuyển từ trái sang phải."],
             kanban(), "Hình A1. Bốn cột theo bước, thẻ quá hạn đổi màu chữ",
             ["Nhìn là biết việc ùn ở bước nào.", "Thời hạn xử lý thành tín hiệu nhìn thấy được.", "Hợp với ca có nhiều người cùng xử lý vì thẻ ghi người phụ trách."],
             ["Kém hiệu quả khi số cảnh báo lớn (trên 50 thẻ mỗi cột).", "Kéo thả không thao tác được bằng bàn phím, cần thêm phím tắt."],
             "Chọn làm chế độ xem thứ hai cạnh danh sách, dành cho trưởng ca theo dõi tiến độ."),
        idea("A2", G_ALERT, "Gộp cảnh báo thành sự cố", "Màn hình 2",
             ["Hệ thống tự gộp các cảnh báo cùng node trong cùng khoảng thời gian thành một sự cố, và vẽ dòng thời gian theo từng làn cảm biến."],
             incident_group(), "Hình A2. Danh sách sự cố gộp, dòng thời gian theo làn và câu tóm tắt",
             ["Giảm số việc phải xử lý khi một sự cố kích hoạt nhiều cảm biến.", "Thứ tự sự kiện giúp suy ra hướng di chuyển.", "Câu tóm tắt dùng thẳng cho bàn giao ca và báo cáo."],
             ["Cần quy tắc gộp ở backend và cách sửa khi gộp sai.", "Câu tóm tắt tự sinh có thể sai, phải ghi rõ là tự động."],
             "Nên làm sau khi trang Cảnh báo cơ bản ổn định. Giá trị cao nhất với cảnh báo xâm nhập."),
        idea("A3", G_ALERT, "Chế độ tập trung một sự cố", "Màn hình 2",
             ["Khi có sự cố nghiêm trọng, người trực bấm Xử lý để vào chế độ toàn cửa sổ chỉ dành cho sự cố đó: camera, quy trình, liên hệ, ghi chú."],
             focus_mode(), "Hình A3. Đồng hồ đếm, camera lớn, quy trình từng bước và danh bạ",
             ["Giảm sai sót lúc căng thẳng nhờ quy trình có sẵn.", "Mọi thao tác tự ghi vào nhật ký, báo cáo sau sự cố gần như có sẵn.", "Không phải chuyển qua lại nhiều trang."],
             ["Cần soạn quy trình cho từng loại sự cố.", "Gọi điện từ ứng dụng cần tích hợp tổng đài, giai đoạn đầu có thể chỉ hiện số."],
             "Chọn cho sự cố mức Nghiêm trọng. Mức thấp hơn vẫn dùng trang Cảnh báo bình thường."),
        idea("S1", G_SENSOR, "Ma trận node nhân loại cảm biến", "Màn hình 2",
             ["Thay lưới thẻ biểu đồ bằng một bảng: hàng là node, cột là loại cảm biến, mỗi ô có đường xu hướng nhỏ và giá trị."],
             sparkline_matrix(), "Hình S1. 66 ô trên một màn hình, ô bất thường nổi lên",
             ["Xem được toàn bộ cảm biến của một tuyến cùng lúc thay vì 9 thẻ.", "Đọc theo hàng phát hiện sự cố nhiều cảm biến cùng node.", "Đọc theo cột để so sánh cùng loại giữa các node."],
             ["Ô nhỏ nên không có đường ngưỡng, phải bấm vào để xem thẻ chi tiết.", "Node có loại cảm biến lạ cần thêm cột."],
             "Chọn làm chế độ mặc định của trang. Thẻ biểu đồ lớn mở ra khi bấm vào ô."),
        idea("S2", G_SENSOR, "Mặt cắt dọc tuyến", "Màn hình 2",
             ["Vẽ mực nước của mọi hố ga trên một tuyến thành một mặt cắt, giống bản vẽ thủy lực. Thêm dải khí độc cùng trục vị trí."],
             profile(), "Hình S2. Mặt cắt mực nước, đường ngưỡng và dải khí",
             ["Thấy hướng lan của nước, điều mà biểu đồ từng cảm biến không cho thấy.", "Tua lại 24 giờ như xem phim, hữu ích khi phân tích sau mưa lớn.", "Gần với cách kỹ sư thoát nước suy nghĩ."],
             ["Chỉ có nghĩa với cảm biến đo theo vị trí (mực nước, khí).", "Cần khoảng cách thật giữa các node."],
             "Chọn như một thẻ phụ của trang Giám sát, hữu ích nhất vào mùa mưa."),
        idea("C1", G_CAM, "Camera ưu tiên tự động", "Màn hình 3",
             ["Bỏ lưới đều. Một ô lớn luôn hiện camera quan trọng nhất, các camera khác thu nhỏ bên cạnh. Không có sự cố thì ô lớn tự tuần tra."],
             auto_priority(), "Hình C1. Ô ưu tiên lớn, cột camera nhỏ, tuần tra và hàng đợi",
             ["Hình ảnh đúng chỗ tự xuất hiện mà không cần thao tác.", "Ca đêm có tuần tra tự động.", "Nút Ghim tránh việc hệ thống giành quyền điều khiển."],
             ["Nhiều sự cố cùng lúc thì chỉ một sự cố có ô lớn.", "Tự đổi hình gây khó chịu nếu quy tắc ưu tiên không rõ."],
             "Chọn cho màn hình 3 khi trạm có nhiều camera hơn số ô hiển thị được."),
        idea("C2", G_CAM, "Xem lại theo dòng thời gian sự kiện", "Màn hình 3",
             ["Trình xem lại có trục 24 giờ đánh dấu sẵn sự kiện, cắt đoạn trích và xem nhiều camera cùng mốc giờ."],
             playback(), "Hình C2. Trục thời gian có dấu sự kiện, cắt đoạn và đồng bộ camera",
             ["Tìm đoạn video cần xem trong vài giây.", "Xuất đoạn ngắn làm bằng chứng.", "Theo dấu người xâm nhập qua nhiều camera."],
             ["Cần dữ liệu ghi hình liên tục và chỉ mục theo thời gian.", "Đồng bộ nhiều luồng video tốn tài nguyên máy."],
             "Nên có, vì nút Xem lại camera ở panel node hiện chưa có đích đến rõ ràng."),
    ]
