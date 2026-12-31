# USMS - Kế hoạch triển khai theo tuần (04/01/2027 - 29/04/2027)

Lập ngày 30/12/2026.
Căn cứ: bộ nháp V1.1 trong `docs/technical/`, `Phan_cong_trien_khai_noi_bo.md`, `docs/Ke_hoach_refactor_MQTT_H2_K1_K2.md` và code trên bản làm việc hiện tại.

## 1. Giả định

- Ba người làm toàn thời gian: Hải, Nga, Lan Anh, chia module theo bảng phân công.
- Bộ tài liệu không nêu hạn chót, nên mốc 29/04/2027 là đề xuất.
- Số trong ngoặc vuông là ước lượng ngày công, chưa có số liệu tốc độ thực của nhóm để kiểm chứng; hiệu chỉnh lại sau tuần 2.
- Mỗi tuần Hải dành 1 ngày để review, gộp code và chạy demo, nên chỉ còn 4 ngày làm việc riêng.
- Tết Nguyên đán là 06/02/2027: tuần 5 tính 3 ngày, tuần 08-12/02 nghỉ.
  Chỉnh lại theo lịch nghỉ chính thức của đơn vị.
- Mọi việc nghiệm thu trên dữ liệu mô phỏng; hạ tầng thật chạy ở đợt Tích hợp, sau kế hoạch này.
- Module AI (UC-2.8) chưa giao ai và Trung tâm để sau, nên không có trong lịch.

## 2. Điểm xuất phát (kiểm tra ngày 30/12/2026)

510 test .NET hiện có đều đạt: WireProtocol 97, LineGateway 213, BackendV2 184, Station.Recording 16.

| Hạng mục | Tình trạng |
| --- | --- |
| Refactor MQTT B0-B8, B10 | Đã làm, chưa commit; chế độ mặc định vẫn là `Legacy` |
| B12 tách video khỏi phần MQTT | Làm một phần, chưa tách tiến trình |
| B9 (`join`, `registry`) | Chưa làm, chờ quyết định 2, 10, 15 và mô hình Tệp 07 |
| B11 (bỏ cây `ts/`) | Chưa làm, chờ `V1` chạy ổn |
| Lỗi 8 (lệnh không tới Node), lỗi 9 (Station tự gửi lại lệnh) | Đã xử lý trong B1, B2 và B8, chưa commit |
| Lỗi 4: tự đăng nhập `admin` | Còn, `Station/ServicesV2/DataService.cs:128` |
| Lỗi 5: `register` không cần đăng nhập | Còn, `BackendV2/Controllers/AuthController.cs:32` |
| Lỗi 6: xoá cứng Node | Còn, `BackendV2/Controllers/NodeController.cs:79` |
| Lỗi 7: WebSocket xem camera không kiểm quyền | Còn, `BackendV2/Middlewares/CameraViewMiddleware.cs` |
| Lỗi 10: cảnh báo tự đóng khi cảm biến về bình thường, không loại trừ An ninh | Còn, `BackendV2/Gateway/Alerts/AlertEngine.cs:148` |
| Lỗi 11: `Readings.Id` kiểu int | Còn, `BackendV2/Models/Reading.cs:17` |
| Lỗi 12: không lưu mẫu đo khi `TimeSeries:Enabled` tắt | Còn; `BackendV2/appsettings.json` không bật cờ này |
| Lỗi 13: làm mới token không kiểm tài khoản bị khoá | Còn, `BackendV2/Services/AuthService.cs:130` |
| Lỗi 15: Service thoát khi SQL Server lỗi lúc khởi động | Còn; bước seed trong `BackendV2/Program.cs` không bắt lỗi |
| Lỗi 1, 2, 3, 14 | Chưa kiểm lại từng dòng code; giữ trong kế hoạch theo bảng phân công |
| Dịch vụ Windows, gRPC trên named pipe | Chưa có trong code |
| Station | Đang .NET 8, thiết kế yêu cầu .NET 10 |

**Rủi ro cần xử lý trước tiên**: 73 tệp đã sửa và 170 tệp mới đang nằm ngoài git.

**Tài liệu được dẫn chiếu nhưng không có trong repo**: `Kiem_thu/USMS_Kiem_thu_V1.1_nhap.md` (tiêu chí xong của mọi việc), Phụ lục E (nội dung các điểm quyết định), hai báo cáo trong `Kiem_dinh/`, thư mục `hinh/`.

## 3. Các mốc

| Mốc | Ngày | Nghiệm thu |
| --- | --- | --- |
| M0 Chốt hợp đồng | 08/01 | Code hiện có đã vào `master`; bốn hợp đồng ở Mục 4 đã duyệt |
| M1 Nền chạy được | 03/02 | Service là dịch vụ Windows; dữ liệu mô phỏng đi `V1` tới Kho dữ liệu và giao diện qua gRPC |
| M2 Thiết bị, lệnh, người dùng | 12/03 | Luồng 3, 4 chạy đủ ba mức; người dùng, quyền, nhật ký dùng thật |
| M3 Năm luồng trên mô phỏng | 19/03 | Luồng 1-5 chạy từ đầu tới cuối, có cảnh báo, clip, lệnh phản ứng |
| M4 Đủ chức năng | 09/04 | Tra cứu, trích xuất, báo cáo, sao lưu; đủ các màn hình; bỏ cây `ts/` |
| M5 Sẵn sàng tích hợp | 29/04 | Đạt ca kiểm, đo xong chỉ tiêu Tệp 00 Mục 6.1, có bộ cài |

## 4. Hợp đồng chốt trong tuần 1

| Mã | Nội dung | Viết | Duyệt |
| --- | --- | --- | --- |
| C1 | Proto giao diện - Service: ảnh chụp, luồng thay đổi, lời gọi, mã lỗi | Nga | Hải |
| C2 | Dữ liệu, trạng thái Phần 1 chuyển cho Phần 2; lệnh phản ứng gửi qua `CommandService` | Hải, Lan Anh | Hai bên |
| C3 | Dịch vụ lưu trữ: ghi, đọc, kết quả ghi, truy vấn cho tra cứu và báo cáo | Hải | Nga, Lan Anh |
| C4 | Hàm kiểm quyền chung và cách ghi nhật ký thao tác | Nga | Hải |

## 5. Hạn cần quyết định của chủ trì

Quá hạn thì làm theo phương án đang ghi trong thiết kế, đặt sau tham số cấu hình khi có thể.
Hai dòng 03/02 và 26/02 ảnh hưởng định danh và quy trình gia nhập, quyết muộn sẽ phải làm lại nhiều.

| Hạn | Điểm quyết định | Chặn việc |
| --- | --- | --- |
| 08/01 | 1 (bốn phần của Service, giá trị Chưa biết, nơi kiểm quyền) | Toàn bộ đợt 1 |
| 22/01 | 3 (Kho dữ liệu lỗi), 8 (dữ liệu bù), 9 (ngưỡng mất kết nối) | H4.1, H4.2, H5.1 |
| 03/02 | **Số hiệu Node toàn hệ thống thay cho theo tuyến**; 4, 5 (khi nào mở luồng); 11, 16 (Viewer, phân quyền theo tuyến); 7 (nhật ký đọc) | H6.1, L6.1, N6.1, N7.1 |
| 26/02 | **2 (`rev` đang áp, mốc lấy mẫu), 10 (một mã phần cứng), 15 (sau phục hồi)**; giữ hay bỏ xác thực MAC khi gia nhập | H8.1, H8.2, H11.1 |
| 05/03 | 12 (lệnh nguồn, kết quả từng tham số) | H9.1, H9.3 |
| 19/03 | 14 (clip định kỳ) | L12.3 |
| Không chặn lịch | 6 (Module AI), 13 (pin yếu), 17 (tiếng động, từ trường) | Đợt Tích hợp |

## 6. Kế hoạch từng tuần

Mã việc: H là Hải, N là Nga, L là Lan Anh; số đầu là tuần.

### Tuần 1 (04-08/01): đưa code vào git, chốt hợp đồng, vá lỗi bảo mật

| Mã | Việc | Căn cứ | Xong khi |
| --- | --- | --- | --- |
| H1.1 [1] | Tách phần chưa commit thành các PR: hợp đồng dây, LineGateway, BackendV2, bộ giả lập, Station và quay clip, tài liệu | - | `git status` sạch; CI xanh; `scripts/e2e-gsan.ps1` chạy được |
| H1.2 [0,5] | Lấy các tài liệu còn thiếu; gửi Phụ lục D cho các bên; gửi chủ trì bảng hạn ở Mục 5 | PL D | Tài liệu kiểm thử và Phụ lục E đã có trong tay |
| H1.3 [0,5] | Service chờ SQL Server có giãn cách khi khởi động, không thoát | Lỗi 15, UC-4.1 | Tắt SQL Server rồi bật Service: chờ, SQL sống lại thì chạy tiếp |
| H1.4 [0,5] | Rà và bỏ mật khẩu mặc định trong repo; mật khẩu nào đang dùng thật thì đổi | Lỗi 14 | Quét repo không còn mật khẩu dùng thật |
| H1.5 [1,5] | Viết C2, C3 thành interface và kiểu dữ liệu | Tệp 00 Mục 2.2, Tệp 07 | Hai bên dùng đã duyệt, biên dịch được |
| N1.1 [1] | Đóng `register`; làm mới token kiểm tài khoản bị khoá | Lỗi 5, 13 | Test: gọi ẩn danh bị từ chối; tài khoản khoá không làm mới được |
| N1.2 [2] | Viết C1 | PL B Mục 2-4 | Hải duyệt; sinh được mã hai đầu |
| N1.3 [1] | Viết C4 | UC-4.16, 4.18 | Hải duyệt; có test cho ba vai trò |
| N1.4 [1] | Thử gRPC trên named pipe giữa WinUI và Service | PL B Mục 2 | Bản mẫu gọi và nhận luồng được |
| L1.1 [1] | Kiểm quyền WebSocket xem camera | Lỗi 7 | Không có token thì bị từ chối |
| L1.2 [0,5] | Cảnh báo An ninh không tự đóng | Lỗi 10 | Test: cảm biến về bình thường, cảnh báo xâm nhập vẫn mở |
| L1.3 [1,5] | Danh mục loại cảnh báo: nhóm, ba mức, cửa sổ gộp, hành động | Tệp 02 Mục 2.3 | Có dữ liệu khởi tạo, nhóm đã xem |
| L1.4 [1] | Viết C2 cùng Hải | - | C2 được duyệt |
| L1.5 [1] | Danh sách kịch bản cảnh báo: diễn biến, kết quả mong đợi | Luồng 2 | Ít nhất: xâm nhập, môi trường, mất Node, mất tuyến, đến trễ |

Lịch theo ngày của Hải:

| Ngày | Việc |
| --- | --- |
| Thứ Hai 04/01 | H1.1; chiều gửi yêu cầu tài liệu và quyết định (H1.2) |
| Thứ Ba 05/01 | H1.3, H1.4 |
| Thứ Tư 06/01 | H1.5: C3, dịch vụ lưu trữ |
| Thứ Năm 07/01 | H1.5: C2 cùng Lan Anh; duyệt C1, C4 vòng đầu |
| Thứ Sáu 08/01 | Theo phản hồi các bên (H1.2); chốt C1-C4, gộp PR, họp M0 |

### Tuần 2 (11-15/01): khung Service, lược đồ CSDL, cổng gRPC

| Mã | Việc | Căn cứ | Xong khi |
| --- | --- | --- | --- |
| H2.1 [2] | Chuyển Service thành dịch vụ Windows: Generic Host, Serilog, mã lần chạy, nhịp sống, dừng có kiểm soát | UC-4.1 | Bật máy, không đăng nhập Windows, Service sẵn sàng; bị buộc dừng thì tự chạy lại |
| H2.2 [2] | Lược đồ quan hệ cụm A, B, chứa được cả một mã và hai mã phần cứng; cách nâng cấp dữ liệu cũ | Tệp 07 Mục 3.1, 3.2 | Migration chạy trên CSDL trống và trên bản sao CSDL hiện có |
| N2.1 [1] | Nâng Station lên .NET 10 | Tệp 00 Mục 4.2 | Build và mở được mọi trang hiện có |
| N2.2 [1,5] | Service giả lập theo C1 | Phân công Mục 4 | Giao diện chạy được không cần Service thật |
| N2.3 [2,5] | Cổng giao diện trong Service; lớp kết nối phía Station | PL B Mục 2 | Nối, nối lại, nhận biết Service khởi động lại |
| L2.1 [3] | Phân loại theo danh mục, gộp, cấp mã sự việc | UC-2.3 | Tín hiệu cùng loại, cùng đối tượng chỉ có một cảnh báo |
| L2.2 [1] | Bỏ ngưỡng viết cứng 30/50, đưa bốn mức về ba mức | Tệp 02 Mục 2.3 | Không còn ngưỡng trong giao diện và `SecurityMapNode.cs` |
| L2.3 [1] | Đưa ba kịch bản đầu vào `AlertInjector` | - | Chạy bằng một lệnh, kết quả lặp lại được |

### Tuần 3 (18-22/01): dịch vụ lưu trữ, ảnh chụp và luồng thay đổi

| Mã | Việc | Căn cứ | Xong khi |
| --- | --- | --- | --- |
| H3.1 [2,5] | Dịch vụ lưu trữ; gom mọi chỗ tự ghi CSDL về đây | Tệp 03 Mục 2, C3 | Ngoài dịch vụ này không còn nơi nào ghi hai CSDL |
| H3.2 [1] | Khoá mẫu đo 64 bit hoặc khoá theo điểm đo và thời gian; bật TimescaleDB mặc định | Lỗi 11, 12 | Mẫu mô phỏng nằm đủ trong hypertable |
| H3.3 [0,5] | Cài thử TimescaleDB dạng dịch vụ Windows, để chạy liên tục | Tệp 00 Mục 6.3 | Có ghi nhận ổn định hay không trước M1 |
| N3.1 [3] | Ảnh chụp, luồng thay đổi, số thứ tự, vùng đệm, lấy lại khi hở | PL B Mục 3 | Giao diện chậm không làm chậm Service; tràn đệm thì tự dựng lại |
| N3.2 [2] | Đăng nhập qua Service, một người dùng cho mọi cửa sổ; bỏ tự đăng nhập `admin` | Lỗi 4, UC-4.4, 4.5 | Đổi người dùng thì mọi cửa sổ dựng lại |
| L3.1 [2,5] | Vòng đời Mới, Đã xác nhận, Đóng kèm kết luận; nhãn "đến trễ" | Tệp 02 Mục 2.4 | Chưa xác nhận thì không đóng được; khởi động lại không kêu lại |
| L3.2 [1,5] | Giá trị hiện tại, chất lượng mẫu, chọn nguồn radar | UC-2.1 | Đủ năm nhãn chất lượng; chuyển nguồn không phát số 0 giả |
| L3.3 [1] | Test UC-2.1, 2.3 | Tài liệu kiểm thử | Đạt các ca hiện áp dụng được |

### Tuần 4 (25-29/01): chuyển sang V1, chịu lỗi Kho dữ liệu, dữ liệu thật lên giao diện

| Mã | Việc | Căn cứ | Xong khi |
| --- | --- | --- | --- |
| H4.1 [1,5] | Chạy `Dual`, so số liệu hai cây, rồi đặt `V1` làm mặc định | PL A, B4-B8 | Số mẫu hai cây khớp; `V1` chạy qua cuối tuần không lỗi |
| H4.2 [2] | Đệm RAM hai lớp, ghi bù, dấu "Chưa lưu" | UC-3.2 | Tắt từng CSDL 5 phút: cảnh báo vẫn chạy, bật lại thì ghi bù đủ |
| H4.3 [0,5] | Khoảng thiếu "Service dừng" từ nhịp sống cuối | UC-3.7 | Buộc dừng Service rồi bật lại thì có đúng một khoảng |
| N4.1 [3] | Cảnh báo, trạng thái, xác nhận, đóng đều qua Service | Lỗi 1, 2, 3 | Ở chế độ thật giao diện không tự sinh dữ liệu |
| N4.2 [2] | Thanh trạng thái, vùng cảnh báo ở mọi màn hình, âm thanh theo mức, báo mất Service | Tệp 05 Mục 2.2, 2.3 | Khẩn cấp lặp tới khi xác nhận; xác nhận một nơi thì mọi cửa sổ dừng |
| L4.1 [2] | Cấu hình cảnh báo phía Service | UC-2.5 | Áp cho tín hiệu tới sau; có giá trị cũ, mới trong nhật ký |
| L4.2 [2] | Khung hành động phản ứng chạy song song | UC-2.4 | Một hành động lỗi không chặn hành động khác |
| L4.3 [1] | Bản đồ lấy Node từ Service thay `nodes.json` | UC-2.2 | Thêm Node trong CSDL thì hiện trên bản đồ |

### Tuần 5 (01-03/02, 3 ngày): chốt M1 trước Tết

| Mã | Việc | Căn cứ | Xong khi |
| --- | --- | --- | --- |
| H5.1 [1] | Sức khoẻ Station: MQTT, hai CSDL, ổ đĩa, các phần | UC-4.3 | Ba chỉ báo riêng; mỗi hạng mục hỏng một cảnh báo |
| H5.2 [1] | `CameraPublisherSim` phát RTSP và ảnh tĩnh | PL C | Mở được bằng trình phát thông dụng |
| H5.3 [1] | Gộp code, demo M1, gắn tag, sao lưu | - | Demo từ bản dựng sạch, không chạy từ máy lập trình |
| N5.1 [3] | Bốn luồng thao tác Tệp 05 trên Service thật, sửa lỗi | Tệp 05 Mục 3.2 | Đạt cả khi Service khởi động lại |
| L5.1 [2] | Chạy lại các kịch bản trên Service thật, sửa lỗi | - | Các kịch bản đã có đều đạt |
| L5.2 [1] | Chọn thư viện RTSP, giải mã, ghi nguyên luồng | PL C Mục 3 | Có bản thử và lý do chọn |

**08-12/02: nghỉ Tết.**
Để hệ thống chạy liên tục trên máy thử nếu có, lấy số liệu ổn định sau Tết.

### Tuần 6 (15-19/02): danh mục, trạng thái, người dùng, video

| Mã | Việc | Căn cứ | Xong khi |
| --- | --- | --- | --- |
| H6.1 [2] | Danh mục tuyến, Gateway, cụm, hồ sơ Node; số hiệu Node toàn hệ thống; thu hồi thay xoá cứng | UC-1.7, lỗi 6 | Thu hồi giữ lịch sử; gỡ tuyến còn Node bị từ chối |
| H6.2 [2] | Bảng luật trạng thái, năm cấp, chống chập chờn | UC-1.2 | Mất một tuyến chỉ sinh một sự cố, Node là Chưa biết |
| N6.1 [3] | Màn hình 17, 18: người dùng, bảng quyền; bỏ xoá người dùng và vai trò tuỳ chỉnh | UC-4.6-4.12, 4.14, 4.15 | Không khoá hoặc hạ được Admin cuối cùng |
| N6.2 [2] | Bắt buộc đổi mật khẩu, chế độ Viewer, tự đăng xuất | UC-4.13, Tệp 04 Mục 2.3 | Viewer chỉ thấy Dashboard, kiểm cả phía Service |
| L6.1 [3] | Quản lý luồng: mở theo lý do, một camera một luồng, đoạn sau | UC-2.6 | Hai người xem và một cảnh báo chỉ mở một luồng |
| L6.2 [2] | Lỗi camera, nối lại giãn cách, ưu tiên khi vượt số luồng | PL C Mục 5 | Đủ các dòng lỗi trong bảng, đúng lý do |

### Tuần 7 (22-26/02): lệnh, nhật ký, media

| Mã | Việc | Căn cứ | Xong khi |
| --- | --- | --- | --- |
| H7.1 [2] | Lệnh theo danh mục, ghi trước khi gửi, ba kết cục, lịch sử | UC-1.3 | Mất Gateway thì từ chối; Service khởi động lại thì lệnh chờ thành "chưa rõ" |
| H7.2 [1] | Tạm dừng Node, tuyến; hoàn tất trạng thái nguồn | UC-1.1, 1.2 | Tạm dừng không chặn cảnh báo An ninh |
| H7.3 [1] | Đủ ba loại khoảng thiếu | UC-3.7 | Mất tuyến, tạm dừng, tràn đệm đều có bản ghi |
| N7.1 [2] | Ghi nhật ký dùng chung; màn hình 19 | UC-4.17, 4.18 | Mọi thao tác thay đổi và lần bị từ chối đều có dòng |
| N7.2 [2] | Màn hình 6 Điều khiển | UC-1.3, Tệp 05 luồng 3 | Hiện mức và kết cục từng Node; không tự gửi lại |
| N7.3 [1] | Chốt thiết kế lại Dashboard | Tệp 05 | Bản thiết kế được duyệt |
| L7.1 [3] | Clip sự việc, media gắn mã sự việc, tổng kiểm | UC-2.7 | Cắt điện khi đang ghi không để lại mục trỏ tệp hỏng |
| L7.2 [1] | Phiên luồng, mục "không có hình" kèm lý do | UC-2.7 | Sự việc nào gắn Node có camera cũng có hình hoặc lý do |
| L7.3 [1] | Test video | PL C | Đạt các ca đang áp dụng được |

### Tuần 8 (01-05/03): gia nhập thiết bị

Cần quyết định 2, 10, 15 trước 26/02.
Nếu chưa có, đổi chỗ với tuần 10 của Hải.

| Mã | Việc | Căn cứ | Xong khi |
| --- | --- | --- | --- |
| H8.1 [2] | B9 phía Gateway: giữ chờ, `join`, `registry` lưu bền, báo `reg_rev` | UC-6.3, PL A Mục 6, 7 | `rev` cũ bị bỏ; khởi động lại không chờ broker |
| H8.2 [2] | B9 phía Station: duyệt, từ chối, thu hồi, đăng danh sách, ba mức | UC-1.1 | Node lạ hiện trong 30 s; duyệt xong có dữ liệu; thu hồi đóng phiên ngay |
| N8.1 [2,5] | Màn hình 10 Thiết bị và gia nhập | UC-1.1, 1.7 | Hiện đúng "Chờ xác nhận áp" |
| N8.2 [2,5] | Màn hình 3 Tình trạng hệ thống | UC-1.2, 6.4 | Cây năm cấp kèm lý do, hai kênh từng Node |
| L8.1 [2] | Chuyển video lên giao diện qua named pipe | PL B Mục 5 | Mất quyền thì ngừng gửi ngay |
| L8.2 [2] | Ảnh định kỳ, dữ kiện sức khoẻ camera cho Phần 1 | UC-2.7, PL C Mục 5 | Mất LAN thì camera Chưa biết, không báo hỏng |
| L8.3 [1] | Đo thời gian khung đầu | Tệp 00 Mục 6.1 | Có số đo so với 3 s |

### Tuần 9 (08-12/03): cấu hình, luật tại chỗ, nguồn; chốt M2

| Mã | Việc | Căn cứ | Xong khi |
| --- | --- | --- | --- |
| H9.1 [2] | Áp, đọc lại cấu hình; bốn tình trạng từng tham số | UC-1.6 | Hồ sơ chỉ đổi khi khối đích xác nhận |
| H9.2 [1] | Luật tại chỗ, kiểm trùng với phản ứng của Phần 2 | UC-1.5 | Đích trùng thì không lưu được |
| H9.3 [1] | Lệnh nguồn trên mô phỏng | UC-1.4 | Ngắt có chủ ý không sinh cảnh báo |
| N9.1 [2] | Màn hình 11 Cấu hình thiết bị, luật tại chỗ | UC-1.5, 1.6 | Hiện đã khớp, chờ áp, lệch, chưa rõ |
| N9.2 [3] | Màn hình 4 Giám sát chi tiết Node | UC-2.1, 1.3, 1.4 | Giá trị, đồ thị, radar, video, điều khiển nhanh |
| L9.1 [1,5] | Lệnh phản ứng qua `CommandService`, mặc định tắt | Tệp 02 Mục 2.5 | Không gửi cho Node tạm dừng; kết cục ghi vào cảnh báo |
| L9.2 [1,5] | Một bảng màu cho `Colors.xaml`, `map.html`, `SecurityMapNode.cs` | Tệp 05 Mục 2.3 | Cùng trạng thái thì cùng màu ở mọi nơi |
| L9.3 [2] | Bằng chứng của cảnh báo: sự kiện, dữ liệu đo, lệnh | Tệp 07 Mục 3.5 | Mở cảnh báo thấy đủ bằng chứng |

### Tuần 10 (15-19/03): tham số, hạn giữ, Dashboard; chốt M3

| Mã | Việc | Căn cứ | Xong khi |
| --- | --- | --- | --- |
| H10.1 [1,5] | Cấu hình trạm và tham số của mọi phần | UC-4.19 | Ngoài dải bị từ chối; đổi có hiệu lực và vào nhật ký |
| H10.2 [2,5] | Hạn giữ, nén, mẫu tổng hợp, dọn ổ media | UC-3.6, Tệp 07 Mục 5 | Chạy trên dữ liệu 90 ngày giả mà không chặn ghi |
| N10.1 [2,5] | Dashboard mới | UC-2.2 | Đúng quyền Viewer; bấm một lần tới chi tiết Node |
| N10.2 [2,5] | Màn hình 7, 8: danh sách và chi tiết cảnh báo | UC-2.4 | Đóng phải kèm kết luận; bỏ nút "Bỏ qua cảnh báo" |
| L10.1 [2,5] | Chạy Luồng 2 đầu cuối với mọi kịch bản | Luồng 2 | Cảnh báo tới giao diện trong 1 s, không chờ Kho dữ liệu |
| L10.2 [1,5] | Tự đóng cho loại có điều kiện; kiểm trùng luật ngưỡng | UC-2.4, 2.5 | An ninh không bao giờ tự đóng |
| L10.3 [1] | Dữ liệu bản đồ, sơ đồ tuyến cho Dashboard (làm đầu tuần) | UC-2.2 | Nga dùng được trong N10.1 |

### Tuần 11 (22-26/03): sao lưu, tra cứu

| Mã | Việc | Căn cứ | Xong khi |
| --- | --- | --- | --- |
| H11.1 [2,5] | Sao lưu hai CSDL, phục hồi, trạng thái "chờ đối chiếu" | UC-3.6, PL A Mục 7 | Phục hồi thử thành công; không tự đăng danh sách |
| H11.2 [1] | Nâng cấp cấu trúc CSDL khi cài bản mới | UC-3.6 | Nâng từ bản M1 lên mà giữ dữ liệu |
| H11.3 [0,5] | Truy vấn đọc cho tra cứu, có phân trang (làm đầu tuần) | C3 | Nga dùng được trong N11.1 |
| N11.1 [3] | Màn hình 12 Tra cứu | UC-3.3 | Giảm điểm vẫn giữ đỉnh; đứt đúng khoảng thiếu |
| N11.2 [2] | Màn hình 9 Cấu hình cảnh báo | UC-2.5 | Hạ loại An ninh phải xác nhận |
| L11.1 [2] | Màn hình 5 Video nhiều ô, chụp, ghi, phát lại (Nga duyệt giao diện) | UC-2.6, 2.7 | Xem nhiều Node, có nhật ký |
| L11.2 [2] | Thử đầy ổ media, đứt luồng, chạy dài | Tệp 00 Mục 5.9 | Không rò bộ nhớ, không có tệp hỏng |
| L11.3 [1] | Kịch bản mất kết nối, đến trễ | Luồng 5 | Tự động chạy được |

### Tuần 12 (29/03-02/04): trích xuất, bảng mã, bỏ đường cũ

| Mã | Việc | Căn cứ | Xong khi |
| --- | --- | --- | --- |
| H12.1 [1,5] | Nạp bảng mã có phiên bản, giải mã lại bản ghi thô | UC-3.6 | Đổi đơn vị của mã cũ thì từ chối cả tệp |
| H12.2 [1] | B11: bỏ cây `ts/` và mã chế độ `Legacy` | PL A | Test xác nhận Station không đăng ký `ts/#` |
| H12.3 [1,5] | Kịch bản tự động cho cả năm luồng | Tệp 00 Mục 3 | Chạy bằng một lệnh, báo đạt hay hỏng |
| N12.1 [3] | Dòng thời gian sự việc, gói trích xuất, màn hình 13 | UC-3.4 | Gói có tổng kiểm; media thiếu có lý do |
| N12.2 [2] | Màn hình 15, 16 | UC-3.6, 4.19 | Đủ dung lượng, sao lưu, hạn giữ, tham số |
| L12.1 [2] | Thay chế độ trình diễn bằng kịch bản qua Service | Phân công Mục 4 | Demo không cần `MockDataService` |
| L12.2 [1,5] | Số liệu cảnh báo cho báo cáo | UC-3.5 | Nga dùng được trong N13.1 |
| L12.3 [1,5] | Clip định kỳ, mặc định tắt | UC-2.7 | Ưu tiên thấp nhất, không gắn sự việc |

### Tuần 13 (05-09/04): báo cáo, tải, bộ cài; chốt M4

| Mã | Việc | Căn cứ | Xong khi |
| --- | --- | --- | --- |
| H13.1 [2] | Thử tải gấp 10 lần trong 10 phút; tra cứu 30 ngày; tối ưu | Tệp 00 Mục 6.1 | Có số đo từng chỉ tiêu; Kho dữ liệu đủ mẫu |
| H13.2 [2] | Bộ cài: Service, broker, hai CSDL, tài khoản dịch vụ riêng, mã hoá bí mật | Tệp 04 Mục 4 | Cài trên máy sạch, không sửa tay |
| N13.1 [4] | Năm báo cáo, xuất PDF, Excel; màn hình 14 | UC-3.5 | Số trên tệp khớp màn hình; thiếu dữ liệu không hiện số 0 |
| N13.2 [1] | Rà lại đủ danh mục màn hình | Tệp 05 Mục 3.1 | Danh sách thiếu đã đóng hoặc có người nhận |
| L13.1 [1,5] | Nền bản đồ ngoại tuyến | PL D #31 | Rút mạng vẫn có bản đồ |
| L13.2 [3,5] | Chạy toàn bộ ca UC-2.x, sửa lỗi | Tài liệu kiểm thử | Đạt, trừ UC-2.8 |

### Tuần 14 (12-15/04, 4 ngày, nghỉ Giỗ Tổ 16/04): dọn mã, đóng băng chức năng

| Mã | Việc | Xong khi |
| --- | --- | --- |
| H14.1 [2] | Bỏ đường lên Trung tâm, mã chết phía Service; rà bảo mật | Không còn tham chiếu; không còn lỗi mức cao |
| H14.2 [1] | Chạy lại ca UC-1.x, 3.x, 6.x | Có danh sách lỗi đã xếp mức |
| N14.1 [2] | Bỏ mã chết trong `Station/Services`, HTTP và SignalR cũ | Giao diện chỉ còn một đường vào Service |
| N14.2 [2] | Chạy ca UC-4.x và giao diện; rà nhiều cỡ màn hình | Có danh sách lỗi đã xếp mức |
| L14.1 [2] | Bỏ đường đẩy ảnh cũ và cầu nối video demo | Video chỉ còn đường RTSP |
| L14.2 [2] | Hoàn chỉnh bộ kịch bản demo | Mỗi kịch bản có kết quả mong đợi |

### Tuần 15 (19-23/04): kiểm thử hệ thống

| Mã | Việc | Xong khi |
| --- | --- | --- |
| H15.1 [2] | Cài lên máy thử, chạy liên tục ít nhất 72 giờ, theo dõi bộ nhớ và ổ đĩa | Không dừng, không tăng bộ nhớ liên tục |
| H15.2 [2] | Thử sự cố: rút mạng, tắt broker, tắt từng CSDL, buộc dừng Service | Đúng Tệp 00 Mục 3.6 và 5.9 |
| N15.1 [5] | Kiểm chéo phần của Lan Anh, sửa lỗi giao diện | Không còn lỗi chặn |
| L15.1 [5] | Kiểm chéo phần của Nga, sửa lỗi cảnh báo và video | Không còn lỗi chặn |

### Tuần 16 (26-29/04, 4 ngày): sửa lỗi, bàn giao M5

| Mã | Việc | Xong khi |
| --- | --- | --- |
| H16.1 [1] | Đo lần cuối các chỉ tiêu, gửi chủ trì đặt ngưỡng nghiệm thu | Có bảng số đo |
| H16.2 [2] | Bộ cài phát hành, gắn tag, danh sách kiểm khi nối hạ tầng thật | Cài mới và nâng cấp đều được |
| N16.1, L16.1 [3 mỗi người] | Sửa lỗi còn lại, chạy lại ca hỏng | Mọi ca áp dụng được đều đạt |
| Cả nhóm [1] | Demo năm luồng cho chủ trì | Biên bản M5 |

## 7. Sau 29/04: đợt Tích hợp

Chưa xếp ngày vì phụ thuộc câu trả lời Phụ lục D của đội nhúng, bên Pi Node, phần cứng và mạng.
Thứ tự đề xuất: GI thật với bảng mã thật, hai kênh LAN và RS485, gia nhập, lệnh và nguồn, camera thật, rồi chạy lại năm luồng.

## 8. Rủi ro và cách lùi

| Rủi ro | Cách xử lý |
| --- | --- |
| Hải là điểm nghẽn: vừa giữ CSDL, MQTT, thiết bị, vừa duyệt mọi PR | Khoá C1-C4 trong tuần 1; Nga và Lan Anh kiểm chéo PR nhỏ, Hải chỉ duyệt PR chạm hợp đồng |
| Nga có khối lượng giao diện lớn nhất từ tuần 6 tới tuần 13 | Ưu tiên màn hình 2, 3, 6, 7, 8, 10; Lan Anh nhận màn hình 5 |
| Quyết định 2, 10, 15 tới muộn | Đổi tuần 8 với tuần 10 của Hải; trễ quá 19/03 thì M4 lùi theo |
| TimescaleDB trên Windows không ổn định 24/7 | Biết sớm nhờ H3.3; báo chủ trì ngay ở M1 |
| gRPC trên named pipe vướng ở WinUI | Biết sớm nhờ N1.4 |
| Trễ tiến độ | Lùi trước: clip định kỳ, lệnh nguồn, video nhiều ô, bớt loại báo cáo. Không lùi: cảnh báo, ghi dữ liệu, kiểm quyền, sao lưu |

## 9. Nhịp làm việc

- Thứ Hai: 30 phút chốt việc tuần và phụ thuộc.
- Thứ Tư: gộp code giữa tuần, chạy E2E.
- Thứ Sáu: demo trên Service thật, đối chiếu cột "Xong khi", cập nhật kế hoạch.
- Một việc chỉ tính xong khi: có test, CI xanh, đã review, đạt ca kiểm liên quan và chạy được trên bộ giả lập.
