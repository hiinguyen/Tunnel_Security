# USMS — Phụ lục C Đường video Service ↔ camera

V1.1 — bản nháp, chờ duyệt · 15/12/2026

| Phiên bản | Trạng thái | Người duyệt | Ngày duyệt |
| --- | --- | --- | --- |
| V1.1 | Bản nháp, chờ duyệt | — | — |

**Người đọc**: lập trình viên Phần 2 (phần Video); bên làm Pi Node khi đối chiếu yêu cầu camera. Tệp nêu chuẩn camera và quy tắc mở, giữ, đóng luồng, lấy ảnh tĩnh, mốc khung hình, lỗi và sức khoẻ camera; khi nào mở luồng, ghi clip ở *Tệp 02, Mục 2.6, 2.7*, chuyển video lên giao diện ở Phụ lục B, Mục 5.

**Thuật ngữ riêng** (phần Video, phiên luồng, lý do mở, đoạn sau: Tệp 02)

| Thuật ngữ | Nghĩa |
| --- | --- |
| Luồng chính, luồng phụ | Hai luồng của cùng camera: độ phân giải cao và thấp |
| Ảnh tĩnh | Ảnh JPEG camera trả qua một địa chỉ riêng khi được hỏi, không cần mở luồng |
| Danh bạ luồng | Thông tin nối camera của một Node (IP, cổng, đường dẫn luồng, địa chỉ ảnh tĩnh, tài khoản camera); nằm trong hồ sơ Node (Tệp 07, Mục 3.2) |
| Khung đầu | Khung hình giải mã được đầu tiên sau khi mở luồng |

## 1. Phạm vi

| Đầu | Bên làm | Làm | Không làm |
| --- | --- | --- | --- |
| Phần Video trong Service | Ta | Bên gọi: mở luồng, hỏi ảnh tĩnh, giải mã, ghi, cấp khung AI, chuyển lên giao diện; ghi phiên luồng; báo dữ kiện sức khoẻ camera | Quyết cách Pi Node chia camera giữa Edge AI và luồng phát |
| Camera, phần mềm phát luồng trên Pi Node | Bên làm Pi Node | Bên phục vụ: phát luồng, trả ảnh tĩnh; nhận Station cùng lúc với Edge AI | Quyết khi nào Station mở luồng |
| Mạng IP PC Station ↔ từng Pi Node | Hạ tầng mạng | PC tới thẳng IP từng Pi Node, không qua Gateway; băng thông đủ | — |

**Nguyên tắc** ✅: nối thẳng Pi Node qua IP, không qua Gateway, không qua MQTT, nên mất video và mất MQTT không kéo theo nhau; một luồng mỗi camera, ghi, AI, người xem dùng chung; giao diện không nối Pi Node; khoảng không mở được luồng là khoảng không có hình, ghi lý do, không lấy bù. Thông số video (độ phân giải, tốc độ khung, chuẩn nén, hạn chờ) là tham số 📐.

**Để sau**: đoạn trước sự kiện khi luồng chưa mở; lấy bù hình khoảng mất LAN; ghi 24/7; mã hoá luồng; điều khiển quay quét; gửi video lên Trung tâm.

## 2. Camera, luồng, ảnh tĩnh

Camera theo chuẩn camera IP **ONVIF Profile S hoặc T** 🆕: luồng RTSP, nén H.264 hoặc H.265; ảnh tĩnh JPEG qua HTTP; dùng được thư viện thông dụng, đổi camera không sửa mã.

| # | Yêu cầu với camera (gửi qua Phụ lục D) | Nhãn | Chưa có thì |
| --- | --- | --- | --- |
| 1 | Luồng trực tiếp qua IP, địa chỉ cố định, theo ONVIF Profile S hoặc T | 🆕 | Phần Video làm riêng cho camera đó |
| 2 | Ảnh tĩnh JPEG qua địa chỉ riêng | 🆕 | Ảnh định kỳ phải mở luồng ngắn |
| 3 | Hai luồng: chính và phụ | 🆕 | Một luồng cho mọi việc; tải giải mã cao hơn |
| 4 | Khung đầu ≤ 2 s 📐 khi Station mới nối tới | 📐 | Clip sự việc thiếu đầu dài hơn |
| 5 | Nhận Station cùng lúc với Edge AI dùng camera; có tài khoản truy cập, đặt được thông số luồng | ✅ | Không có hình khi Edge AI chạy; giữ thông số mặc định |
| 6 | Báo sức khoẻ camera trong trạng thái Pi Node | 🆕 | Chỉ biết camera hỏng qua lần mở luồng, lấy ảnh |

Điều kiện hạ tầng: PC tới thẳng IP từng Pi Node (chưa có thì không có video); băng thông, sức giải mã, ổ media đủ cho số luồng tối đa và hạn giữ 🔲 (chưa đo thì giữ mặc định 📐). Luồng chính hay phụ là tham số theo camera 📐; đề xuất 🆕: luồng phụ cho xem nhiều ô và khung AI, luồng chính cho ghi và xem một camera.

**Ảnh tĩnh.** Ảnh định kỳ hỏi địa chỉ ảnh tĩnh, **không mở luồng** 🆕; camera không có ảnh tĩnh thì mở luồng ngắn lấy một khung, luồng đang mở thì trích khung từ đó. Quá hạn chờ 📐 là một lần thất bại, ghi lý do, chờ lịch sau; mất LAN thì không lấy, không lấy bù.

## 3. Mở, giữ, đóng luồng

| Bước | Quy tắc |
| --- | --- |
| Mở | Chỉ phần Video, khi có lý do mở (*Tệp 02, Mục 2.6*), theo danh bạ luồng; danh bạ đổi thì đóng, mở lại theo địa chỉ mới. Nhiều nhất một luồng mỗi camera. Mật khẩu camera không để dạng rõ trong Kho dữ liệu, nhật ký, bản tin |
| Thời gian | Khung đầu ≤ 2 s 📐 từ lúc gửi yêu cầu mở; toàn đường ≤ 3 s 📐 từ lúc Station nhận tín hiệu (*Tệp 00, Mục 6.1*) |
| Giữ | Giữ phiên RTSP sống để camera không tự cắt; giải mã mỗi luồng một lần, các việc dùng chung; ghi nguyên luồng, không mã hoá lại 🆕; chỉ đệm hình khi luồng đang mở |
| Đóng | Khi mọi lý do mở đã hết, kể cả đoạn sau; kết thúc phiên RTSP đúng cách. Node thu hồi: đóng, không mở mới |
| Clip định kỳ ⏳ Chờ duyệt — Điểm quyết định 14 | Mở như lý do khác, ưu tiên thấp nhất; ghi đủ độ dài rồi bỏ lý do. Mất LAN: không ghi, ghi lý do |
| Phiên luồng | Mỗi lần mở ghi lý do, người xem hoặc mã sự việc, luồng dùng, kết quả kèm lý do; khi đóng ghi thời điểm và vì sao |

## 4. Mốc thời gian khung hình

Mốc của khung và media là **lúc phần Video nhận khung**, theo đồng hồ PC Station, lưu UTC (*Tệp 00, Mục 5.4*); clip, ảnh, kết quả AI dùng chung mốc này nên đối chiếu được với dữ liệu đo, cảnh báo. Khoảng không có hình lấy mốc từ phiên luồng.

## 5. Lỗi và sức khoẻ camera

| Lỗi | Nhận ra khi | Phần Video làm | Ghi |
| --- | --- | --- | --- |
| Mất LAN của Node | Phần 1 báo, hoặc không tới được IP | Không mở; mở lại khi LAN về và lý do còn | "Không có hình — mất LAN" |
| Camera không trả lời, từ chối, LAN còn | Quá hạn chờ kết nối 📐; lỗi khi mở | Thử lại giãn cách 📐 khi lý do còn | "Camera không trả lời" · "Camera từ chối" |
| Sai tài khoản | Camera từ chối xác thực | Báo rõ; giãn cách dài 📐 | "Sai tài khoản" |
| Có luồng không có khung | Không có khung giải mã được trong hạn 📐 | Đóng, thử lại giãn cách | "Có luồng không có khung" |
| Luồng đứt giữa chừng | Mất khung quá hạn 📐, hoặc kết nối đóng | Tự nối lại giãn cách; giao diện hiện "đang nối lại" | Phiên "đứt"; clip "bị cắt" |
| Vượt số luồng tối đa 📐 | Phía Service, trước khi mở | Theo ưu tiên (*Tệp 02, Mục 2.6*) | "Không có hình — vượt số luồng" |

**Sức khoẻ.** Phần Video chỉ báo dữ kiện cho Phần 1 (mở được, không mở được kèm lý do, không có khung, không lấy được ảnh định kỳ); Phần 1 kết luận (*Tệp 00, Mục 5.2, 5.3*). Dữ kiện xấu **khi Node còn LAN** là căn cứ kết luận camera Mất; Node mất LAN thì camera Chưa biết, không báo camera hỏng.

*USMS — Phụ lục C Đường video Service ↔ camera, V1.1 — bản nháp, chờ duyệt*
