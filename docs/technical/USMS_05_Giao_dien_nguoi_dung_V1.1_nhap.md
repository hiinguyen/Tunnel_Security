# USMS — Tệp 05 Giao diện người dùng

V1.1 — bản nháp, chờ duyệt · 15/12/2026

| Phiên bản | Trạng thái | Người duyệt | Ngày duyệt |
| --- | --- | --- | --- |
| V1.1 | Bản nháp, chờ duyệt | — | — |

Tệp nêu giao diện làm gì, có màn hình nào, bốn luồng thao tác tiêu biểu với Service và quy tắc hiển thị; không có use case riêng, là phía người dùng của các use case ở *Tệp 00, Mục 3.1*, tuân theo *Tệp 00, Mục 5*. Giao diện, kể cả Dashboard, **thiết kế lại trên nền giao diện hiện có**: giữ phần nhìn, bố cục, bản đồ, nhiều cửa sổ và các ý tưởng đã làm, đưa về đúng danh mục màn hình, quy tắc hiển thị dưới đây. **Không thuộc tệp**: quy tắc nghiệp vụ (Tệp 01–04); cách nối Service (Phụ lục B); tạm ẩn cảnh báo, báo cáo theo lịch.

| Thuật ngữ | Nghĩa |
| --- | --- |
| Ảnh chụp trạng thái, luồng thay đổi | Toàn bộ tình hình Service gửi khi cửa sổ vừa nối; các thay đổi đẩy sau đó |
| Chế độ Viewer | Giao diện chạy với quyền Viewer khi không ai đăng nhập; cấu hình trạm bật, tắt |
| Cổng giao diện | Lối duy nhất từ giao diện vào Service, thuộc Phần 4 |
| Mã lần chạy | Mã Service sinh mới mỗi lần khởi động; giao diện dùng để biết Service đã khởi động lại |

## 1. Các thành phần liên quan

### 1.1. Việc của giao diện

| Việc | Làm gì | Không làm |
| --- | --- | --- |
| Điều hướng, khung | Điều hướng sáu nhóm chức năng theo quyền; thanh trạng thái (người dùng, kết nối Service, sức khoẻ Station); vùng cảnh báo ở mọi màn hình | Là hàng rào quyền |
| Màn hình | Hiện những gì Service gửi; nhận thao tác, hiện kết quả và lý do | Kết luận trạng thái, chất lượng, mức cảnh báo, kết cục lệnh |
| Âm thanh, thông báo | Phát theo cảnh báo Service gửi; thông báo nổi, tự mở video theo loại cảnh báo | Chọn cảnh báo nào kêu |
| Video | Hiện video Service chuyển lên | Nối camera, Pi Node |
| Trạng thái hiển thị | Giữ ảnh chụp, áp luồng thay đổi; gắn các dấu (Mục 2.3) | Tự suy trạng thái; lấy giá trị từ Kho dữ liệu |
| Kết nối Service | Nối, nối lại cổng; gửi lời gọi; đăng ký luồng thay đổi; nhận biết lần chạy Service | Nối Kho dữ liệu, broker, Gateway; giữ dữ liệu nghiệp vụ trên đĩa; tự gửi lại lệnh |

### 1.2. Thành phần ngoài module

| Thành phần | Module nhận | Module trả |
| --- | --- | --- |
| Người dùng | Thao tác, đăng nhập, xác nhận, kết luận | Màn hình, âm thanh, thông báo, video |
| Service, qua cổng giao diện (Phần 4; Phụ lục B) | Mã lần chạy; người dùng, quyền; ảnh chụp và luồng thay đổi đã lọc theo quyền; kết quả, lý do từ chối; video; tệp xuất | Lời gọi; đăng ký luồng thay đổi, video; hoạt động chuột, bàn phím |

## 2. Kiến trúc

### 2.1. Kiến trúc module

![Hình 1 — Kiến trúc giao diện người dùng](hinh/USMS_05_H1_Kien_truc_module.svg)

Giao diện là ứng dụng Windows chạy khi có người dùng, cùng máy với Service, chỉ nối **cổng giao diện** của Phần 4 (điểm nối 8); video cũng do Service chuyển lên. Hình 1 nêu sáu nhóm chức năng và phần dùng chung mọi màn hình. **Trạng thái hiển thị** dựng từ ảnh chụp rồi áp thay đổi, nên mọi cửa sổ cùng thấy một tình hình. Tắt giao diện, hệ thống vẫn chạy; mở lại thì cảnh báo chưa xác nhận vẫn có và kêu.

### 2.2. Cửa sổ, người dùng, quyền

| Hạng mục | Quy tắc |
| --- | --- |
| Cửa sổ, điều hướng | Mọi cửa sổ cùng một người dùng hiện tại, cùng nhận cảnh báo; mở vào Dashboard, tới Giám sát chi tiết một Node một lần bấm. Quyền đổi thì dựng lại mọi cửa sổ |
| Đăng nhập, chế độ Viewer | Có người dùng hiện tại thì vào luôn; không thì chế độ Viewer nếu bật, hoặc màn hình đăng nhập. Viewer chỉ Dashboard, không chi tiết cảnh báo, không video ⏳ Chờ duyệt — Điểm quyết định 11 |
| Sức khoẻ Station | MQTT, CSDL quan hệ, CSDL timeseries là ba chỉ báo riêng; CSDL chưa ghi lần nào trong hạn hiện "Chưa xác nhận", không như hỏng ⏳ Chờ duyệt — Điểm quyết định 3 |
| Âm thanh | Theo mức cao nhất chưa xác nhận; Khẩn cấp lặp tới khi xác nhận; xác nhận ở một cửa sổ thì mọi cửa sổ dừng |

### 2.3. Quy tắc hiển thị chung

Giao diện hiện đúng giá trị Service gửi, chỉ chọn cách hiện; màu nổi, nhấp nháy dành cho cảnh báo và trạng thái xấu; dựng từ dữ liệu, thêm Node, dòng danh mục không sửa giao diện.

| Hạng mục | Quy tắc |
| --- | --- |
| Trạng thái | Theo *Tệp 00, Mục 5.2* ⏳ Chờ duyệt — Điểm quyết định 1; Suy giảm, Chưa biết kèm lý do; Tạm dừng là dấu riêng, không che trạng thái thật |
| Chất lượng, dữ kiện cũ | Theo *Tệp 00, Mục 5.3, 5.4*; "Chưa rõ tuổi" phân biệt được với "Cũ" |
| Dấu lưu | "Chưa lưu", "Không lưu được" ở cảnh báo và kết cục lệnh ⏳ Chờ duyệt — Điểm quyết định 3 |
| Thao tác xuống thiết bị | Mức hiện tại (*Tệp 00, Mục 5.6*) tại chỗ thao tác; lệnh theo từng Node, cấu hình theo từng tham số ⏳ Chờ duyệt — Điểm quyết định 12 |
| Khoảng thiếu | Đứt đúng khoảng, nêu loại, lý do (*Tệp 00, Mục 5.5*); kỳ thiếu dữ liệu không trông như kỳ yên ổn |
| Hỏi lại, từ chối | Thao tác xuống thiết bị hỏi lại một lần, nêu đích và hậu quả; từ chối thì hiện lý do Service trả |

## 3. Màn hình và luồng thao tác

### 3.1. Danh mục màn hình

Danh mục tối thiểu; được chia, gộp trong cùng nhóm chức năng; nút thao tác hiện theo quyền, Service vẫn kiểm mọi lời gọi (*Tệp 00, Mục 5.8*) ⏳ Chờ duyệt — Điểm quyết định 1. Chế độ Viewer chỉ vào màn hình 1, 2 ⏳ Chờ duyệt — Điểm quyết định 11. Nhật ký đọc, xuất do Service ghi ⏳ Chờ duyệt — Điểm quyết định 7.

| # | Màn hình | Hiện, cho làm | Use case | Nhóm chức năng |
| --- | --- | --- | --- | --- |
| 1 | Đăng nhập | Đăng nhập; đổi mật khẩu (bắt buộc, hoặc tự đổi từ menu người dùng) | UC-4.4, 4.5, 4.13 | Ngoài nhóm |
| 2 | Dashboard | Sơ đồ tuyến, bản đồ; trạng thái, mức cảnh báo cao nhất từng Node | UC-2.2, 2.4 | Dashboard |
| 3 | Tình trạng hệ thống | Cây năm cấp: trạng thái, lý do; hai kênh từng Node | UC-1.2, 4.3, 6.4 | Giám sát chi tiết 🆕 |
| 4 | Giám sát chi tiết một Node | Giá trị, đồ thị, radar, ảnh, cảnh báo, video, điều khiển nhanh | UC-2.1, 2.2, 2.6, 1.3, 1.4 | Giám sát chi tiết |
| 5 | Video trực tiếp | Một hoặc vài Node; chụp, ghi ngay | UC-2.6, 2.7 | Giám sát chi tiết |
| 6 | Điều khiển | Lệnh cho một hoặc nhiều Node; mức, kết cục từng Node | UC-1.3, 1.4 | Giám sát chi tiết; ngắt hẳn nguồn thuộc Quản lý thiết bị |
| 7 | Danh sách cảnh báo | Cảnh báo mở theo mức rồi thời gian; tra cứu, xuất | UC-2.4, 3.3 | Cảnh báo và sự kiện |
| 8 | Chi tiết cảnh báo | Bằng chứng, ảnh, clip, kết quả AI, hành động phản ứng; xác nhận, đóng kèm kết luận | UC-2.4, 2.7, 2.8 | Cảnh báo và sự kiện |
| 9 | Cấu hình cảnh báo | Loại cảnh báo, luật ngưỡng | UC-2.5 | Cảnh báo và sự kiện |
| 10 | Thiết bị và gia nhập | Danh sách thiết bị; khai tuyến, Gateway, cụm; sửa hồ sơ Node; duyệt, từ chối, thu hồi, tạm dừng; lịch clip định kỳ ⏳ Chờ duyệt — Điểm quyết định 14; xác nhận đăng sau phục hồi Kho dữ liệu ⏳ Chờ duyệt — Điểm quyết định 15 | UC-1.1, 1.7, 2.7 | Quản lý thiết bị |
| 11 | Cấu hình thiết bị, luật tại chỗ | Tham số từng khối đích, tình trạng khớp; luật tại chỗ | UC-1.5, 1.6 | Quản lý thiết bị |
| 12 | Tra cứu dữ liệu | Dữ liệu đo, lịch sử lệnh, media; xuất | UC-3.3, 1.3 | Báo cáo và phân tích |
| 13 | Dòng thời gian sự việc | Mọi dữ liệu quanh một sự việc, kể cả khoảng thiếu; xuất gói | UC-3.4 | Cảnh báo và sự kiện; xuất gói thuộc Báo cáo và phân tích 🆕 |
| 14 | Thống kê và báo cáo | Báo cáo theo kỳ, phạm vi; xuất PDF, Excel | UC-3.5 | Báo cáo và phân tích |
| 15, 16 | Kho dữ liệu và sao lưu; Cấu hình trạm | Dung lượng, sao lưu, hạn giữ, nạp danh mục; chế độ Viewer, tự đăng xuất, tham số | UC-3.6, 4.19 | Quản trị hệ thống |
| 17, 18, 19 | Người dùng; Bảng quyền; Nhật ký thao tác | Tài khoản; vai trò × nhóm chức năng; xem nhật ký, không sửa, không xoá | UC-4.6…4.12, 4.14, 4.15, 4.17 | Quản trị hệ thống |

### 3.2. Luồng thao tác

Bốn luồng dưới đây là phía giao diện của các luồng tổng hợp (*Tệp 00, Mục 3*): mở ứng dụng (UC-4.2), nhận cảnh báo (Luồng 2), ra lệnh (Luồng 3), mất kết nối Service (*Phụ lục B, Mục 2*). Màn hình khác theo cùng cách: gửi lời gọi qua cổng, hiện kết quả hoặc lý do từ chối.

#### Luồng thao tác 1 — Mở ứng dụng và dựng từ ảnh chụp

![Hình 2 — Mở ứng dụng và dựng từ ảnh chụp](hinh/USMS_05_H2_Mo_ung_dung.svg)

Nối Service, nhận mã lần chạy, người dùng và quyền (bước 1–3); dựng điều hướng theo quyền hoặc mở đăng nhập (4–5); Dashboard hiện từ ảnh chụp trong 3 s 📐, cảnh báo chưa xác nhận kêu (6–7); sau đó chỉ áp thay đổi (8).

| Ngoại lệ | Xử lý | Bước |
| --- | --- | --- |
| Không nối được | Báo "Không kết nối được dịch vụ trạm", tự thử lại (Luồng thao tác 4) | 2 |
| Luồng thay đổi bị hở | Lấy lại ảnh chụp rồi đăng ký lại | 8 |

#### Luồng thao tác 2 — Nhận cảnh báo, xác nhận, đóng

![Hình 3 — Nhận cảnh báo, xác nhận, đóng](hinh/USMS_05_H3_Nhan_canh_bao.svg)

Cảnh báo vào vùng cảnh báo mọi cửa sổ, kêu, thông báo nổi (bước 1–2); tự mở video nếu loại cảnh báo đặt và người dùng được xem (3–4). Xác nhận: mọi cửa sổ dừng âm thanh khi Service báo đã xác nhận, không trước đó (5–8). Đóng kèm kết luận (9–10).

| Ngoại lệ | Xử lý | Bước |
| --- | --- | --- |
| Video không mở được | "Không có hình" kèm lý do; cảnh báo vẫn hiện | 4 |
| Không đủ quyền xác nhận, đóng | Hiện lý do Service trả; âm thanh tiếp tục | 6, 10 |
| Đóng cảnh báo không kèm kết luận | Không cho gửi | 9 |

#### Luồng thao tác 3 — Ra lệnh và hiện ba mức tới kết cục

![Hình 4 — Ra lệnh và hiện ba mức tới kết cục](hinh/USMS_05_H4_Ra_lenh.svg)

Hỏi lại một lần (bước 1–3); Service nhận hoặc từ chối ngay (4–5); Đã lưu, Đã gửi, kết cục từng Node đến qua luồng thay đổi và hiện tại chỗ ra lệnh (6–8). **Giao diện không tự gửi lại lệnh**.

| Ngoại lệ | Xử lý | Bước |
| --- | --- | --- |
| Từ chối | Hiện lý do Service trả | 5 |
| Không thực hiện; chưa rõ | Hiện nguyên văn lý do; với chưa rõ, người trực tự quyết ra lệnh lại | 7 |

#### Luồng thao tác 4 — Mất kết nối Service và nối lại

![Hình 5 — Mất kết nối Service và nối lại](hinh/USMS_05_H5_Mat_ket_noi_Service.svg)

Giữ màn hình, làm mờ dữ liệu, thử nối lại mỗi 5 s 📐 (bước 1–2). Nối được thì so mã lần chạy: cùng lần chạy giữ người dùng 🆕; Service đã khởi động lại thì về chế độ Viewer hoặc đăng nhập 🆕 (3–5). Dựng lại từ ảnh chụp mới (6–7).

| Ngoại lệ | Xử lý | Bước |
| --- | --- | --- |
| Mất MQTT, Kho dữ liệu lỗi | Không phải mất kết nối Service: chỉ chỉ báo sức khoẻ đổi | — |
| Thao tác đang chờ kết quả lúc mất | Không tự gửi lại; kết quả lấy từ ảnh chụp mới | 6 |

## 4. Kỹ thuật ở các điểm nối của module

| Điểm nối | Kỹ thuật | Module bảo đảm |
| --- | --- | --- |
| 8 Giao diện ↔ Service (cổng giao diện) | gRPC trên named pipe, cùng PC; video cùng đường (Phụ lục B) | Ảnh chụp trước, thay đổi sau; nối lại tự động; không đường nào khác ra ngoài |
| Khối giao diện | Theo *Tệp 00, Mục 4.2* ✅; bản đồ nền ngoại tuyến | Không cần Internet, không cần Office |

---

*USMS — Tệp 05 Giao diện người dùng, V1.1 — bản nháp, chờ duyệt*
