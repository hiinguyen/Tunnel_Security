# USMS — Phụ lục B Đường truyền Service ↔ Giao diện

V1.1 — bản nháp, chờ duyệt · 15/12/2026

| Phiên bản | Trạng thái | Người duyệt | Ngày duyệt |
| --- | --- | --- | --- |
| V1.1 | Bản nháp, chờ duyệt | — | — |

**Người đọc**: lập trình viên khung Service và lập trình viên giao diện. Tệp nêu quy tắc của đường: kết nối, trạng thái và luồng thay đổi, lời gọi, video, tệp xuất, lọc quyền trên đường; hành vi phục vụ giao diện ở Tệp 04, màn hình ở Tệp 05, quy tắc kiểm quyền ở *Tệp 00, Mục 5.8*, đường camera ở Phụ lục C.

| Thuật ngữ | Nghĩa |
| --- | --- |
| Cổng giao diện | Đầu Service của đường này, thuộc khung Phần 4 |
| Ảnh chụp trạng thái | Toàn bộ trạng thái hiện tại một cửa sổ nhận khi nối |
| Mã lần chạy | Mã Service sinh mới mỗi lần khởi động |

## 1. Phạm vi

Hai đầu đều của ta, cùng chạy trên PC Station. **Service** (cổng giao diện): mở named pipe, gom ảnh chụp, phát luồng thay đổi, chuyển lời gọi tới phần sở hữu, lọc theo quyền, chuyển video, bàn giao tệp xuất. **Giao diện** (WinUI 3, mỗi cửa sổ một kết nối): nối, nối lại, dựng màn hình, gửi lời gọi, hiện lỗi, báo hoạt động người dùng.

**Nguyên tắc ✅**: một đường duy nhất, giao diện không nối Kho dữ liệu, broker, Gateway, camera; lời gọi không mang mã phiên, người dùng hay quyền, Service dùng người dùng hiện tại nó giữ; Phần 1, 2, 3, 4 khai dịch vụ qua cổng giao diện, không phần nào mở đường riêng. Hai đầu dùng chung một lược đồ Protocol Buffers, cài cùng một bộ.

## 2. Kết nối, phiên

| Hạng mục | Quy tắc |
| --- | --- |
| Giao thức | gRPC trên named pipe `usms-station-runtime` ✅; không mở cổng mạng; pipe chỉ nhận kết nối trong máy |
| Nối, phiên bản 🆕 | Mỗi cửa sổ một kết nối, nhận mã lần chạy và trao phiên bản lược đồ. Khác phiên bản chính: báo không khớp, không dùng tiếp. Lời gọi có hạn chờ 📐, quá hạn thì báo, không treo màn hình |
| Đứt kết nối, nối lại | Báo đang nối lại, giữ màn hình, làm mờ dữ liệu; nối được thì lấy lại ảnh chụp. Cùng mã lần chạy: người dùng hiện tại giữ nguyên; khác mã: về Chưa đăng nhập 🆕 |
| Service dừng; mất MQTT, Kho dữ liệu lỗi | Dừng có kiểm soát: Service gửi "Service đang dừng" trước khi đóng cổng. Mất MQTT, Kho dữ liệu lỗi không phải mất kết nối Service, chỉ sức khoẻ đổi |

## 3. Trạng thái hiện tại và luồng thay đổi

| Hạng mục | Quy tắc |
| --- | --- |
| Thứ tự ✅ | Ảnh chụp trước, sự kiện sau: lấy ảnh chụp, đăng ký luồng từ số thứ tự của ảnh chụp, rồi chỉ áp thay đổi; Service giữ các thay đổi sau mốc ảnh chụp nên không hở 🆕 |
| Ảnh chụp | Cổng giao diện gom phần của các phần, đã lọc quyền; mang mã lần chạy, số thứ tự, thời điểm có dữ kiện gần nhất của từng đối tượng (*Tệp 00, Mục 5.3*) |
| Số thứ tự 🆕 | Mỗi cửa sổ một dãy, gán sau khi lọc quyền và gộp nhịp; số nhảy là mất sự kiện |
| Bên nhận chậm, nhịp đẩy | Mỗi luồng một vùng đệm 📐; tràn thì báo "cần dựng lại", giao diện lấy lại ảnh chụp, Service và cửa sổ khác không chậm. Giá trị đo gộp theo nhịp 📐; cảnh báo mới, đổi người dùng, đổi quyền đẩy ngay |

Nội dung ảnh chụp và luồng do phần sở hữu khai: Phần 1 thiết bị, trạng thái, kết quả lệnh; Phần 2 giá trị, cảnh báo, camera; Phần 4 sức khoẻ Station, người dùng và quyền.

## 4. Lời gọi, mã lỗi

Mỗi phần khai lời gọi cho chức năng của mình, gồm cả lời gọi gắn ⏳: lịch clip định kỳ của camera ⏳ Chờ duyệt — Điểm quyết định 14; xác nhận đăng danh sách đã duyệt sau phục hồi Kho dữ liệu ⏳ Chờ duyệt — Điểm quyết định 15.

| Quy tắc | Nội dung |
| --- | --- |
| Kiểm quyền | Lời gọi xem kiểm theo nhóm chức năng; lời gọi thay đổi kiểm thêm bằng hàm kiểm quyền chung (Tệp 04, UC-4.16) |
| Hỏi lại, lời gọi dài | Bước hỏi lại trước thao tác quan trọng do giao diện làm. Lời gọi dài trả theo trang hoặc theo luồng, huỷ được |
| Hoạt động người dùng 🆕 | Giao diện báo khi có chuột, bàn phím trong bất kỳ cửa sổ USMS nào, gộp theo nhịp; Service tính thời gian không thao tác chung |
| Lỗi | Mã lỗi gRPC kèm mã lỗi miền và thông báo tiếng Việt hiện nguyên văn, không chứa mật khẩu, vết lỗi kỹ thuật. Nhóm chung: không có quyền; CSDL quan hệ lỗi ⏳ Chờ duyệt — Điểm quyết định 3; đối tượng không tồn tại hoặc sai trạng thái; tham số sai; cần đổi mật khẩu; Service đang dừng |

## 5. Video và tệp xuất

| Hạng mục | Quy tắc |
| --- | --- |
| Video ✅ | Phần Video nhận luồng camera (Phụ lục C), chuyển lên qua đường này; một luồng camera phục vụ nhiều cửa sổ. Clip, ảnh đọc từ dữ liệu đa phương tiện rồi chuyển lên. Kiểm quyền lúc gửi (Mục 6) |
| Tệp xuất | PDF, Excel, CSV, gói trích xuất, media: Service tạo, bàn giao qua đường này, kiểm quyền lúc bàn giao; giao diện lưu ra nơi người dùng chọn |
| Nhật ký | Xem trực tiếp, phát lại, mở ảnh, xuất ra tệp do phần nhận lời gọi ghi ⏳ Chờ duyệt — Điểm quyết định 7 |

## 6. Lọc theo quyền ⏳ Chờ duyệt — Điểm quyết định 1

Quy tắc ở *Tệp 00, Mục 5.8*; mục này nói cách áp trên đường.

| Quy tắc | Nội dung |
| --- | --- |
| Lọc tại cổng giao diện | Mọi thứ gửi lên lọc theo nhóm chức năng của người dùng hiện tại tại lúc gửi, không theo quyền lúc đăng ký. Việc lọc tự động không ghi nhật ký thao tác |
| Mỗi thứ một nhóm | Mỗi nội dung, lời gọi, luồng video, loại tệp gắn đúng một nhóm chức năng do phần sở hữu khai; phần không có quyền không hiện |
| Chế độ Viewer | Chỉ phần Dashboard: trạng thái tóm tắt từng Node, mức cảnh báo cao nhất, cảnh báo mới, tình trạng Khu vực ⏳ Chờ duyệt — Điểm quyết định 11 |
| Người dùng, quyền đổi | Sự kiện đổi tới mọi cửa sổ; video, dữ liệu hết quyền ngừng gửi ngay; tệp chưa bàn giao thì không bàn giao; lời gọi hết quyền bị từ chối |

*USMS — Phụ lục B Đường truyền Service ↔ Giao diện, V1.1 — bản nháp, chờ duyệt*
