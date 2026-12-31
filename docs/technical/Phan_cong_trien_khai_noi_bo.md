# USMS — Dự thảo phân công triển khai (nội bộ)

Dự thảo, chờ chủ trì duyệt (19/12/2026). Không thuộc bộ thiết kế. Căn cứ: bộ nháp V1.1 trong `Cho_duyet/`; lỗi code theo `Kiem_dinh/USMS_Ra_soat_code_theo_thiet_ke_14122026.md` (gọi tắt "báo cáo code", số lỗi theo Mục 3 của báo cáo) và `Kiem_dinh/USMS_Ra_soat_giao_dien_theo_Tep05_14122026.md`.

**Chia theo module:** mỗi người giữ trọn module của mình, chỉ đọc phần chung (`CLAUDE.md`; *Tệp 00* Mục 0–5; *Tệp 07*) cộng các tệp ghi ở mục của mình. Các phần nói với nhau qua năm luồng ở *Tệp 00* và các hợp đồng ở Mục 4 dưới. Ca kiểm của phần mình ở `Kiem_thu/USMS_Kiem_thu_V1.1_nhap.md`: xong là đạt các ca đó. Chỉ làm mã, không soạn tài liệu; chủ trì tổng hợp tài liệu cuối.

**Hiện trạng:** chưa có hạ tầng thật; Gateway mô phỏng phần bên dưới (Node, camera), dữ liệu thật mới tới Gateway. Phần mềm làm song hành với hạ tầng, không chờ nhau: mỗi việc xong khi đạt ca kiểm trên dữ liệu mô phỏng; chạy lại trên hạ tầng thật ở đợt Tích hợp (*Tệp 00*, Mục 6.2). Phần nào phụ thuộc hạ tầng chưa có (video thật, kênh nguồn, số đo của đội nhúng) thì làm tới ranh giới, giữ giá trị mặc định 📐.

## 1. Hải — đường từ hiện trường lên, khung Service, CSDL; gộp code, chạy demo, review

**Đọc:** phần chung; *Tệp 01*; *Tệp 06*; *Phụ lục A*; *Tệp 04* phần khung (UC-4.1, 4.3, 4.19); *Tệp 03* phần ghi, lưu giữ (UC-3.1, 3.2, 3.6, 3.7). Khi review phần của Nga, Lan Anh thì đối chiếu với tệp của phần đó.

| Việc | Đọc ở đâu |
| --- | --- |
| Khung Service: dịch vụ Windows, sức khoẻ, cấu hình trạm (UC-4.1, 4.3, 4.19) | *Tệp 04* |
| MQTT hai đầu: đầu Station và phần MQTT trên Gateway (UC-6.1…6.4) | *Phụ lục A*, *Tệp 06* |
| Thiết bị: danh mục, gia nhập, trạng thái, lệnh, cấu hình thiết bị, nguồn, luật tại chỗ (UC-1.1…1.7) | *Tệp 01*; Luồng 3, 4, 5 ở *Tệp 00* |
| CSDL: rà soát CSDL hiện có theo *Tệp 07*; lược đồ hai CSDL, nâng cấp cấu trúc khi cài bản mới; dịch vụ lưu trữ (lối ghi, đọc duy nhất); ghi dữ liệu đo, ghi khi Kho dữ liệu lỗi, khoảng thiếu, hạn giữ, sao lưu (UC-3.1, 3.2, 3.6, 3.7) | *Tệp 07*, *Tệp 03* |
| Gateway mô phỏng và bộ giả lập Node, camera (`NodePublisherSim`, `CameraPublisherSim`, `AlertInjector`), chạy được kịch bản tự động | *Phụ lục A*, *Phụ lục C* |

**Code hiện có phải xử lý:**
- Ba chỗ kiến trúc lệch (báo cáo code, Mục 2), làm theo thứ tự, không cần đợi:
  - Phần MQTT trên Gateway: ngôn ngữ tuỳ bên viết (code C# hiện có dùng tiếp được); tách khỏi phần mô phỏng, truyền thông tuyến, chỉ nói qua GI.
  - Giải mã gói Node: chuyển xuống Gateway (truyền thông tuyến bóc tách, phần MQTT đóng gói); Gateway đóng gói lại dữ liệu nhiều Node gửi Station, real-time, ít gói nhất. Cấu trúc gói Hải chốt trong mã cùng bên viết Gateway, chưa cần chốt bây giờ.
  - Service chạy thành dịch vụ Windows.
- Sửa ngay: lệnh không tới Node (lỗi 8); Station tự gửi lại lệnh (9); xoá cứng Node thành thu hồi, giữ lịch sử (6); Service thoát khi SQL Server lỗi lúc khởi động (15); mật khẩu mặc định trong kho mã (14).
- CSDL: `Readings.Id` kiểu int (11); mẫu đo không lưu khi `TimeSeries:Enabled` tắt (12); gom mọi chỗ tự ghi Kho dữ liệu về dịch vụ lưu trữ.
- Bỏ mã chết, đường lên Trung tâm (báo cáo code, Mục 5).

## 2. Nga — giao diện, người dùng, khai thác dữ liệu

**Đọc:** phần chung; *Tệp 05*; *Phụ lục B*; *Tệp 04* phần người dùng (UC-4.2, 4.4…4.18); *Tệp 03* phần khai thác (UC-3.3…3.5).

| Việc | Đọc ở đâu |
| --- | --- |
| Toàn bộ giao diện: khung, quy tắc hiển thị, 19 màn hình, bốn luồng thao tác | *Tệp 05* |
| Đường giao diện – Service, hai đầu (UC-4.2) | *Phụ lục B*, *Tệp 04* |
| Người dùng, quyền, kiểm quyền chung, nhật ký, đổi mật khẩu (UC-4.4…4.18) | *Tệp 04* |
| Khai thác dữ liệu qua dịch vụ lưu trữ của Hải: tra cứu, trích xuất quanh sự việc, báo cáo (UC-3.3…3.5) | *Tệp 03*, *Tệp 07* |
| Chế độ trình diễn: giữ, đặt sau một công tắc | Mục 4 dưới |

**Code hiện có phải xử lý:**
- Chế độ thật:
  - Lấy cảnh báo, trạng thái từ Service, thay cho giao diện tự sinh (lỗi 1, 3).
  - Xác nhận, đóng gửi về Service (2).
  - Dùng người đăng nhập thật, bỏ tự đăng nhập `admin` (4).
- Đóng `/api/Auth/register` (5); làm mới token kiểm tài khoản khoá (13).
- Thiếu theo báo cáo giao diện:
  - Màn hình 3, 6, 9, 11, 13, 15.
  - Chưa biết, chất lượng mẫu, ba mức lệnh, âm thanh theo mức, ba mức cảnh báo một bảng màu, mất kết nối Service.
  - Chế độ Viewer, tự đăng xuất theo cấu hình.
- Nghiên cứu, chuyển đường giao diện – Service từ HTTP, SignalR sang gRPC trên named pipe theo *Phụ lục B*; Service giả lập cho giao diện dùng cùng lược đồ.
- Thiết kế lại Dashboard và toàn bộ giao diện trên nền giao diện hiện có (giữ phần nhìn, bố cục, bản đồ, nhiều cửa sổ, các ý tưởng đã làm), theo *Tệp 05*; số liệu, trạng thái lấy từ Service. Thư viện, nền tảng theo *Tệp 00*, Mục 4.2.
- Bỏ: xoá người dùng, vai trò tuỳ chỉnh, nút "Bỏ qua cảnh báo", mã chết ở `Station/Services`. Nhánh `origin/Nga` cũ, không gộp.

## 3. Lan Anh — giám sát và cảnh báo (Tệp 02 trọn), video, bản đồ

**Đọc:** phần chung; *Tệp 02*; *Phụ lục C*; *Tệp 05* Mục 2.3 (quy tắc hiển thị chung).

| Việc | Đọc ở đâu |
| --- | --- |
| Dữ liệu trực tiếp, phát hiện, phân loại, gộp, vòng đời, phản ứng cảnh báo (UC-2.1, 2.3, 2.4) | *Tệp 02*; Luồng 2 *Tệp 00* |
| Danh mục loại cảnh báo (nhóm, mức, cửa sổ gộp, hành động), ngưỡng mặc định, cấu hình cảnh báo (UC-2.5) | *Tệp 02* |
| Video: mở luồng, xem, lưu media gắn sự việc (UC-2.6, 2.7) | *Phụ lục C*, *Tệp 02* |
| Bản đồ, sơ đồ tuyến (phần của UC-2.2): nối vào dữ liệu thật | *Tệp 02*, *Tệp 05* |
| Kịch bản cảnh báo để demo và thử, chạy trên bộ giả lập của Hải; mỗi kịch bản có diễn biến và kết quả mong đợi | Luồng 2; ca UC-2.x trong tài liệu kiểm thử |

**Code hiện có phải xử lý:**
- Cảnh báo xâm nhập tự đóng (lỗi 10); cảnh báo bốn mức, ngưỡng viết cứng 30/50 ở giao diện và trong `SecurityMapNode.cs`: đưa về ba mức của *Tệp 02*, vào danh mục.
- Video theo *Phụ lục C* (Service mở luồng khi cần), dùng luồng camera thử từ Gateway mô phỏng; đường đẩy ảnh hiện có giữ cho demo tới khi xong. WebSocket camera không kiểm quyền (7).
- Bản đồ: Node lấy từ `nodes.json` tĩnh; ba bộ màu khác nhau (`Colors.xaml`, `map.html`, `SecurityMapNode.cs`).

## 4. Chung

| Việc | Ai |
| --- | --- |
| Chế độ trình diễn: giữ để demo, tách bằng công tắc; dần thay bằng kịch bản chạy qua bộ giả lập và Service | Nga (giao diện), Lan Anh (kịch bản) |
| Chốt trong mã trước khi làm: lời gọi, sự kiện giao diện – Service (tệp proto), kèm Service giả lập | Nga viết, Hải duyệt |
| Chốt trong mã trước khi làm: dữ liệu, trạng thái thiết bị Phần 1 chuyển cho giám sát, cảnh báo; lệnh phản ứng cảnh báo gửi qua lệnh của Phần 1 | Hải, Lan Anh |
| Chốt trong mã trước khi làm: lời gọi dịch vụ lưu trữ (ghi, đọc Kho dữ liệu) cho các phần; truy vấn đọc cho tra cứu, báo cáo | Hải viết; Nga, Lan Anh dùng |
| Chốt trước khi làm: hàm kiểm quyền chung (*Tệp 00*, Mục 5.8), mọi lời gọi ghi đều qua nó | Nga viết, Hải duyệt |
| Chưa giao: Module AI (UC-2.8). Để sau: Trung tâm | Chủ trì |

**Chờ chủ trì:** duyệt bảng này.
