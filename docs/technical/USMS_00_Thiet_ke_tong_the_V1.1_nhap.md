# USMS — Tệp 00 Thiết kế tổng thể

V1.1 — bản nháp, chờ duyệt · 15/12/2026

| Phiên bản | Trạng thái | Người duyệt | Ngày duyệt |
| --- | --- | --- | --- |
| V1.1 | Bản nháp, chờ duyệt | — | — |

Tệp nêu hệ thống gồm thành phần nào, nối nhau ra sao; năm luồng giao dịch chính, kể cả khi sự cố; kỹ thuật ở mỗi điểm nối; quy tắc dùng chung. **Mọi tệp module phải tuân theo tệp này.**

## 0. Bộ tài liệu

### 0.1. Thuật ngữ riêng

| Thuật ngữ | Nghĩa |
| --- | --- |
| Node, mạch Nhúng, Pi Node | Nút giám sát tại hiện trường, gồm mạch Nhúng (STM32: cảm biến, radar, còi, đèn, nguồn, luật tại chỗ) và Pi Node (Raspberry Pi: truyền thông, camera, Edge AI) |
| Gateway, LM, tuyến | Line Manager, một thiết bị hai tên: điểm thu của một tuyến cống, gồm mạch Nhúng Gateway và Pi Gateway. Pi Gateway chạy **truyền thông tuyến** (đội nhúng: thu hai kênh, loại trùng, chọn đường, gia nhập, đo hai kênh) và **phần MQTT** (ta, Tệp 06) |
| Station, khu vực, Service | PC điều khiển một khu vực; Service là dịch vụ nền trên đó, chứa toàn bộ nghiệp vụ, chạy cả khi không ai mở giao diện |
| GI, M1, M2 | GI: giao diện nội bộ trên Pi Gateway giữa truyền thông tuyến và phần MQTT. M1, M2: đường Pi ↔ mạch Nhúng trong Node, trong Gateway |
| Khối, thiết bị đầu cuối | Khối: phần có trạng thái riêng (Pi Node, mạch Nhúng, M1, M2, Edge AI). Thiết bị đầu cuối: cảm biến, ngoại vi (còi, đèn, khoá, bơm), camera của Node |
| Danh sách đã duyệt, `rev` | Danh sách Node được vào một tuyến; Station đăng xuống Gateway, mang số phiên bản `rev` |
| Dữ kiện | Điều một nơi quan sát được và báo lên; chưa phải kết luận trạng thái (Mục 5.2) |
| Bản tin giữ lại, LWT | Bản tin broker giữ và giao cho bên vừa đăng ký (retained); Last Will and Testament: bản tin broker tự phát khi một bên mất kết nối bất thường |

### 0.2. Các tệp

**Module**: Tệp 01 Thiết bị và điều khiển · 02 Giám sát và cảnh báo · 03 Lịch sử và báo cáo · 04 Nền tảng Station (Phần 1–4 của Service) · 05 Giao diện người dùng · 06 Phần MQTT trên Gateway. **Cơ sở dữ liệu**: Tệp 07. **Phụ lục**: A Hợp đồng MQTT (điểm nối 6) · B Service ↔ giao diện (điểm nối 8) · C Video (điểm nối 7) · D Yêu cầu gửi bên ngoài · E Điểm chờ chủ trì quyết. ⏳ ghi "Chờ duyệt — Điểm quyết định n", nội dung ở Phụ lục E.

## 1. Các thành phần liên quan

### 1.1. Thành phần và người làm

| Thành phần | Ai làm | Làm gì | Không làm |
| --- | --- | --- | --- |
| Node: mạch Nhúng, Pi Node | Đội nhúng; bên làm Pi Node (camera, Edge AI) | Đo, điều khiển ngoại vi, phản ứng tại chỗ; đưa dữ liệu lên hai kênh; Edge AI; phát luồng camera qua IP | Kết luận trạng thái |
| Truyền thông tuyến, mạch Nhúng Gateway | Đội nhúng | Thu hai kênh, loại trùng; chọn đường lệnh; chặn Node chưa duyệt; đo hai kênh; kênh nguồn từng Node | Đệm lâu; kết luận trạng thái |
| **Phần MQTT** | Ta | Đóng gói dữ liệu các Node gửi Station; phân giải bản tin Station thành điều khiển cho đúng Node | Đọc gói của Node; loại trùng; chọn đường |
| **Broker MQTT** | Ta cài đặt | Trung gian giữa các Gateway và Service | — |
| **Service** | Ta | Toàn bộ nghiệp vụ, bốn phần (Mục 2.2); 24/7 | Nằm trên đường phản ứng tại chỗ |
| **Giao diện** | Ta | Hiển thị, thao tác | Chứa nghiệp vụ; nối Kho dữ liệu, broker, thiết bị |
| **Module AI** | Chủ trì nghiên cứu hoặc bên khác; module riêng, thiết kế riêng 🔲 | Phân tích khung hình Phần 2 gửi; trả tín hiệu phát hiện, kết quả xác minh | Tự lấy hình; đổi mức, đóng cảnh báo |
| **Kho dữ liệu** | Ta | CSDL quan hệ, CSDL timeseries, dữ liệu đa phương tiện (Tệp 07) | — |

**Ranh giới.** Bộ này thiết kế phần in đậm. Phần của bên khác chỉ có yêu cầu gửi họ (Phụ lục D) và tóm tắt ở phụ lục cuối tệp này.

### 1.2. Để sau

Trung tâm (chỉ huy nhiều khu vực) và đồng bộ với Trung tâm · khu vực, Node cơ động, 4G/5G · mã hoá chặng Gateway ↔ Station · phân quyền theo tuyến, cụm ⏳ Chờ duyệt — Điểm quyết định 16 · xác thực nhiều lớp · giao diện trên máy khác · gửi bù khoảng mất MQTT · đệm trên đĩa · cập nhật firmware, phần MQTT từ xa · thông báo ra ngoài Station.

## 2. Kiến trúc

### 2.1. Kiến trúc tổng thể

![Hình 1 — Kiến trúc tổng thể và các điểm nối](hinh/USMS_00_H1_Kien_truc_tong_the.svg)

Ba vùng: **Node** dọc tuyến cống (mạch Nhúng và Pi Node nối qua M1); **Gateway** thu một tuyến (mạch Nhúng Gateway là đầu RS485, Pi Gateway chạy truyền thông tuyến và phần MQTT); **PC Station** chạy broker, Service, giao diện, Module AI, Kho dữ liệu. Mỗi Node nối Gateway bằng **hai kênh** song song, LAN và RS485; Gateway lấy bản đến trước; hai kênh bù nhau và để đo so sánh. Station chỉ nói với Gateway qua MQTT. **Video đi đường riêng**: Service mở luồng thẳng tới camera Pi Node qua IP khi cần. Ở mức tổng thể **Service là một khối**: nối giao diện, broker, Kho dữ liệu, Module AI, camera; phần nào bên trong lo điểm nối nào ở Hình 2. Số trong vòng tròn là điểm nối (Mục 4.1).

### 2.2. Bên trong Station ⏳ Chờ duyệt — Điểm quyết định 1

![Hình 2 — Bên trong Station: bốn cụm chức năng của Service](hinh/USMS_00_H2_Ben_trong_Station.svg)

Service là **một thực thể**: một tiến trình, một code base, chạy đa luồng. Bốn phần là bốn **cụm chức năng** trong đó; tổ chức bên trong Service do lập trình viên chọn; hình luồng ở mọi tệp vẽ Service là một cột.

| Phần | Làm gì | Tệp |
| --- | --- | --- |
| **Phần 1 Thiết bị và điều khiển** | Đầu Station của MQTT; danh mục, gia nhập, thu hồi, tạm dừng; kết luận trạng thái; lệnh, nguồn, luật tại chỗ; cấu hình thiết bị | Tệp 01 |
| **Phần 2 Giám sát và cảnh báo** | Giá trị trực tiếp; cảnh báo; video (luồng, ảnh, clip); gửi khung cho Module AI, nhận kết quả | Tệp 02 |
| **Phần 3 Lịch sử và báo cáo** | Dịch vụ lưu trữ cho mọi phần; đệm khi Kho dữ liệu lỗi; tra cứu, trích xuất, báo cáo; hạn giữ, sao lưu | Tệp 03 |
| **Phần 4 Nền tảng Station** | Khung Service; cổng giao diện; sức khoẻ Station; tham số; người dùng, quyền, nhật ký | Tệp 04 |

**Quy tắc giữa các phần** (trách nhiệm, không phải cách nối): mỗi phần giữ dữ liệu, trạng thái của mình, phần khác không sửa thẳng · việc chậm không làm chậm việc nhanh: ghi vào Kho dữ liệu, Module AI, đẩy lên giao diện không chặn thu nhận, hiển thị, cảnh báo · một cửa đưa danh sách đã duyệt, lệnh, cấu hình xuống hiện trường là Phần 1 · đọc, ghi Kho dữ liệu qua **dịch vụ lưu trữ** của Phần 3, lớp dùng chung mọi phần gọi để lưu dữ liệu của mình; riêng tệp ảnh, clip do video Phần 2 ghi · một cổng ra giao diện là Phần 4: nhận lời gọi, kiểm quyền; đẩy trạng thái, sự kiện lên giao diện. Khởi động, dừng, phục hồi không cần người dùng.

## 3. Use case và luồng giao dịch

### 3.1. Use case và yêu cầu gốc

Yêu cầu gốc là *Chức năng hệ thống phần mềm*. V1 làm phần mềm khu vực (YC-A1…A7); Trung tâm (YC-B1…B7) để sau; YC-N là yêu cầu ngầm định của hệ an ninh hiện trường. Trọng tâm: cảnh báo, giám sát, điều khiển, xu hướng; chức năng bổ trợ làm đơn giản nhất.

| Mã | Yêu cầu | Use case | Luồng |
| --- | --- | --- | --- |
| YC-A1 | Quản lý thiết bị: danh mục, đưa vào, thu hồi, trạng thái, mất kết nối, lỗi | UC-1.1, 1.2, 1.6, 1.7, 6.3, 6.4 | 1, 4, 5 |
| YC-A2 | Giám sát thời gian thực: thu thập, hiển thị, AI, bản đồ, video trực tiếp và xem lại | UC-1.7, 2.1, 2.2, 2.3, 2.6, 2.7, 2.8, 4.2, 6.1 | 1, 2 |
| YC-A3 | Cảnh báo: phát hiện, phân loại, còi đèn tại chỗ, thông báo có âm thanh, cấu hình mức và phản ứng | UC-2.3…2.6, 2.8, 4.2 | 2 |
| YC-A4 | Điều khiển ngoại vi thủ công và tự động theo ngưỡng; giám sát, bảo vệ, phân phối nguồn cho Node | UC-1.1…1.6, 6.2 | 3 |
| YC-A5 | Lưu trữ: dữ liệu đo kèm thời gian, ảnh, video theo sự kiện và định kỳ, tìm kiếm, dung lượng | UC-2.7, 3.1…3.4, 3.6, 3.7 | 1, 2, 5 |
| YC-A6 | Báo cáo: thống kê cảnh báo, xu hướng lỗi thiết bị và cảnh báo, xuất PDF, Excel | UC-3.5, 3.7 | 5 |
| YC-A7 | Người dùng: vai trò, phân quyền, đăng nhập, nhật ký thao tác | UC-4.2, 4.4…4.19 | 2, 3 |
| YC-N1 | Chạy liên tục 24/7, không cần người trực máy | UC-4.1, 4.3, 4.19; Mục 5.9 | 5 |
| YC-N2 | Cảnh báo tới người trực trong vài giây | UC-2.3, 2.4, 6.1 | 2 |
| YC-N3 | Không mất cảnh báo khi một đường truyền hỏng | UC-1.3, 6.1, 6.2, 6.4 | 1, 5 |
| YC-N4 | Phản ứng tại chỗ không phụ thuộc PC | UC-1.3, 1.5 | 2 |

| Tệp | Use case (số trong ngoặc: điểm quyết định liên quan) |
| --- | --- |
| Tệp 01 | UC-1.1 Đưa thiết bị vào, thu hồi, tạm dừng (2, 10, 14, 15) · UC-1.2 Kết luận trạng thái và quan sát (1, 9, 13) · UC-1.3 Ra lệnh và theo dõi tới kết cục · UC-1.4 Điều khiển nguồn Node (2, 12) · UC-1.5 Điều khiển tự động theo ngưỡng (luật chạy ở mạch Nhúng) · UC-1.6 Cấu hình tham số thiết bị (12) · UC-1.7 Quản lý danh mục thiết bị |
| Tệp 02 | UC-2.1 Giữ và đẩy dữ liệu trực tiếp (2) · UC-2.2 Màn hình giám sát (11) · UC-2.3 Phát hiện, phân loại, gộp cảnh báo (6, 17) · UC-2.4 Thông báo, xác nhận, phản ứng, đóng cảnh báo · UC-2.5 Cấu hình cảnh báo · UC-2.6 Mở luồng và xem trực tiếp (4, 5) · UC-2.7 Lưu media và liên kết với sự việc (6, 14) · UC-2.8 Phát hiện, xác minh qua Module AI (6) |
| Tệp 03 | UC-3.1 Ghi dữ liệu đo (2) · UC-3.2 Ghi khi Kho dữ liệu lỗi (3) · UC-3.3 Tra cứu và xem lại (7) · UC-3.4 Trích xuất dữ liệu quanh một sự việc (7) · UC-3.5 Thống kê, xu hướng, báo cáo (7) · UC-3.6 Hạn giữ, sao lưu, phục hồi, nạp danh mục (14, 15) · UC-3.7 Lập khoảng thiếu dữ kiện (1) |
| Tệp 04 | UC-4.1 Vận hành liên tục (3, 15) · UC-4.2 Phục vụ giao diện (1, 11) · UC-4.3 Sức khoẻ Station (3, 9) · UC-4.4 Đăng nhập · UC-4.5 Đăng xuất · UC-4.6 Xem danh sách người dùng · UC-4.7 Xem chi tiết người dùng · UC-4.8 Tạo người dùng mới · UC-4.9 Cập nhật người dùng · UC-4.10 Khoá người dùng · UC-4.11 Mở khoá người dùng · UC-4.12 Đặt lại mật khẩu · UC-4.13 Tự đổi mật khẩu · UC-4.14 Xem bảng quyền · UC-4.15 Cập nhật bảng quyền (11, 16) · UC-4.16 Kiểm quyền thao tác (1) · UC-4.17 Xem nhật ký thao tác · UC-4.18 Ghi nhật ký thao tác (7) · UC-4.19 Cấu hình trạm và tham số |
| Tệp 06 | UC-6.1 Thu thập dữ liệu hai kênh lên Station (2, 8, 9) · UC-6.2 Đưa lệnh và cấu hình xuống khối đích (12) · UC-6.3 Gia nhập thiết bị (2, 10) · UC-6.4 Báo sự thật kết nối và đo hai kênh (2, 9) |

Năm luồng dưới đây vẽ **mức tổng hợp**, mỗi cột một thành phần; bảng ngoại lệ chỉ gồm ngoại lệ xuyên thành phần. **Luồng ở tệp module phải khớp**: cùng thứ tự, cùng bảo đảm, cùng cách xử lý ngoại lệ; module chỉ chi tiết hoá bước của mình.

### 3.2. Luồng 1 — Dữ liệu đo và trạng thái lên tới màn hình, Kho dữ liệu

![Hình 3 — Luồng 1: dữ liệu đo và trạng thái lên](hinh/USMS_00_H3_Luong_du_lieu_len.svg)

Node gửi một mẫu qua hai kênh; Gateway lấy bản đến trước, gộp ngắn rồi đăng lên (bước 1–3). Service bỏ bản tin lặp, đóng mốc nhận, xét chất lượng mẫu (4, Mục 5.4). Hiển thị và ghi vào Kho dữ liệu song song, không chờ nhau; Kho dữ liệu lỗi theo Mục 5.9 (5, 6). Trạng thái kết nối đi đường riêng; chỉ Service kết luận trạng thái (7–9, Mục 5.2).

**Use case**: UC-6.1, 6.4, 1.2, 2.1, 3.1. **Chi tiết ở**: bước 1 Phụ lục D · bước 2–3, 7 Tệp 06 · bước 4, 8 Tệp 01 · bước 5 Tệp 02 · bước 6 Tệp 03 · hiển thị bước 5, 9 Tệp 05.

| Ngoại lệ | Xử lý | Bước |
| --- | --- | --- |
| Một kênh hỏng | Dữ liệu lên qua kênh còn lại; Node Suy giảm (Luồng 5) | 1 |
| Bản ghi không đóng gói được, Node chưa duyệt | Gateway đăng dạng thô kèm lý do, hoặc bỏ và đếm | 2 |

### 3.3. Luồng 2 — Phát hiện xâm nhập tới cảnh báo, video, xác nhận, phản ứng

![Hình 4 — Luồng 2: từ phát hiện tới cảnh báo](hinh/USMS_00_H4_Luong_canh_bao.svg)

Node phát hiện và **tự kích còi, đèn tại chỗ**, không chờ Station (bước 1). Sự kiện đi ngay, không gộp (2–3). Service phân loại, gộp theo Node, cấp mã sự việc (4, Mục 5.7). Song song, không chờ nhau: báo người trực (5–6); mở luồng camera thẳng tới Node (7–9); Module AI xác minh (10); ghi cảnh báo, clip, bằng chứng gắn mã sự việc (11); nếu Admin bật phản ứng cho loại cảnh báo, Service tự gửi lệnh phản ứng theo Luồng 3 (12). Người trực xác nhận (13), đóng kèm kết luận (14). Kho dữ liệu lỗi theo Mục 5.9.

**Use case**: UC-6.1, 2.3, 2.4, 2.6, 2.7, 2.8, 3.1, 4.16. **Chi tiết ở**: bước 2–3 Tệp 06 · bước 4–6, 10, 12–14 Tệp 02 · bước 7–9 Tệp 02, Phụ lục C · bước 11 Tệp 02, Tệp 03 · kiểm quyền bước 13, 14 Tệp 04 · hiển thị Tệp 05.

| Ngoại lệ | Xử lý | Bước |
| --- | --- | --- |
| Mất đường về Station | Còi, đèn tại chỗ vẫn chạy; sự kiện còn hạn tới sau thành "đến trễ" (Mục 5.3) | 1–3 |
| Camera không mở được; Module AI dừng, quá hạn | Cảnh báo vẫn đi; sự việc ghi thiếu hình hoặc thiếu xác minh, kèm lý do | 7–10 |
| Lệnh phản ứng không thực hiện, chưa rõ; Node Tạm dừng | Kết cục ghi vào cảnh báo, cảnh báo không đổi trạng thái; không gửi cho Node tạm dừng | 12 |

### 3.4. Luồng 3 — Ra lệnh, cấu hình thiết bị và theo dõi tới kết cục

![Hình 5 — Luồng 3: ra lệnh, cấu hình thiết bị](hinh/USMS_00_H5_Luong_ra_lenh_cau_hinh.svg)

Lệnh viết dạng **đặt trạng thái**, thiết bị chạy lâu có thời lượng, nên thực hiện lại không gây hại. Service kiểm quyền, kiểm lệnh hợp lệ, kiểm Gateway đang nối và thời hạn trong giới hạn (bước 1–3). Lệnh qua ba mức **Đã lưu → Đã gửi → Đã thực hiện** (4, 5, 9; Mục 5.6). Gateway phân giải, chọn đường, gửi khối đích (6–7), báo kết thúc lên (8–9). Kết cục và nhật ký được ghi, người trực thấy kết cục (10–11). **Cấu hình thiết bị** đi cùng đường: Admin sửa tham số, Service gửi như lệnh loại cấu hình; hồ sơ chỉ giữ giá trị khối đích xác nhận, mỗi tham số đã khớp, đang chờ áp, lệch hoặc chưa rõ; đọc lại để phát hiện lệch, không tự áp lại (UC-1.6). Lệnh nguồn cũng đi cùng luồng. **Station không tự gửi lại lệnh**.

**Use case**: UC-1.3, 1.4, 1.6, 6.2, 4.16, 4.18. **Chi tiết ở**: kiểm quyền bước 3 Tệp 04 · bước 3–5, 9–11 Tệp 01 · bước 6–8 Tệp 06, Phụ lục A.

| Ngoại lệ | Kết cục tại Station | Bước |
| --- | --- | --- |
| Không đủ quyền; mất broker hoặc Gateway; thời hạn quá giới hạn; tham số chỉ đọc, ngoài dải | Từ chối ngay, báo lý do | 3 |
| Gateway từ chối, không còn đường, quá hạn trước khi gửi, khối đích báo lỗi | **Không thực hiện**, hiện nguyên văn lý do; cấu hình: hồ sơ không đổi | 6–8 |
| Gián đoạn, hết lượt gửi lại, quá hạn chờ phản hồi; Service khởi động lại khi lệnh đang chờ | **Chưa rõ**; người trực tự quyết ra lệnh lại; tham số chưa được xác nhận là "chưa rõ" | 7–9 |

### 3.5. Luồng 4 — Gia nhập thiết bị ⏳ Chờ duyệt — Điểm quyết định 2, 10, 15

![Hình 6 — Luồng 4: gia nhập thiết bị](hinh/USMS_00_H6_Luong_gia_nhap.svg)

Node mới chào kèm cặp mã phần cứng; Gateway chặn nó, gửi yêu cầu gia nhập lên tới khi có quyết định (bước 1–3). Admin duyệt, cấp số Node (4–5). Danh sách đã duyệt qua ba mức (6, 7, 9; Mục 5.6); Gateway chưa báo `rev` đang áp thì dừng ở "Chờ xác nhận áp". Từ đó Node gửi dữ liệu theo Luồng 1 (11).

**Use case**: UC-1.1, 6.3, 4.16. **Chi tiết ở**: bước 1–3, 7–9 Tệp 06, Phụ lục A · bước 3–7, 9–10 Tệp 01 · kiểm quyền bước 5 Tệp 04.

| Ngoại lệ | Xử lý | Bước |
| --- | --- | --- |
| Yêu cầu trùng; thiết bị thay mạch hoặc đã thu hồi chào lại | Gộp theo cặp mã; yêu cầu mang lý do, Admin quyết | 3–5 |
| Admin từ chối; thu hồi Node đang chạy | Node bị chặn; thu hồi đăng ngay, Gateway đóng phiên của Node | 5–8 |
| Gateway mất kết nối khi Station đăng | Danh sách là bản tin giữ lại; nối lại nhận bản mới nhất | 7 |

### 3.6. Luồng 5 — Mất kết nối và tái đồng bộ

![Hình 7 — Luồng 5: mất kết nối và tái đồng bộ](hinh/USMS_00_H7_Luong_mat_ket_noi.svg)

Ngoại lệ chung của mọi luồng. **Lớp quan sát phía trên hỏng thì đối tượng phía dưới thành Chưa biết, không thành Mất** (Mục 5.3); một sự cố tầng trên chỉ sinh một cảnh báo; khoảng gián đoạn ghi và hiện rõ, không nội suy (Mục 5.5); **không gửi bù** chặng Gateway–Station.

**Use case**: UC-1.2, 6.4, 4.3, 3.7. **Chi tiết ở**: phía Gateway Tệp 06 · kết luận trạng thái Tệp 01 · sức khoẻ Station Tệp 04 · khoảng thiếu dữ kiện Tệp 03.

| Tình huống | Xử lý |
| --- | --- |
| Node mất LAN (bước 1–3); mất cả hai kênh | Mất LAN: Suy giảm, dữ liệu mạch Nhúng, sự kiện, lệnh nhỏ vẫn qua RS485. Mất cả hai: Node Mất, thiết bị đầu cuối Chưa biết |
| Gateway mất broker (4–5) | Tuyến Mất, mọi Node Chưa biết, một sự cố; lệnh mới bị từ chối; Gateway bỏ bản tin chờ, trừ yêu cầu gia nhập và kết quả lệnh còn hạn |
| Gateway nối lại (6–7) | Mở lần tái đồng bộ; Node rời Chưa biết khi có dữ kiện mới của chính nó |
| Station mất broker (8) | Quá hạn 📐: một cảnh báo Hệ thống trạm, mọi tuyến Chưa biết; luật "Gateway im lặng" tạm ngưng ⏳ Chờ duyệt — Điểm quyết định 9 |

## 4. Kỹ thuật ở từng điểm nối

### 4.1. Các điểm nối

| Điểm nối | Hai đầu | Ai làm | Kỹ thuật | Bảo đảm | Chi tiết |
| --- | --- | --- | --- | --- | --- |
| 1 M1 | Mạch Nhúng ↔ Pi Node | Đội nhúng | Đội nhúng chọn | Mạch Nhúng chạy độc lập khi Pi treo; M1 hỏng là dữ kiện | Phụ lục D |
| 2 LAN | Pi Node ↔ truyền thông tuyến | Đội nhúng; hạ tầng | IP mạng riêng, IP cố định | Một trong hai kênh; chở cả video | Phụ lục D |
| 3 RS485 | Mạch Nhúng Node ↔ mạch Nhúng Gateway | Đội nhúng | Bus nối tiếp | Kênh còn lại khi mất LAN | Phụ lục D |
| 4 M2 | Mạch Nhúng Gateway ↔ Pi Gateway | Đội nhúng | Đội nhúng chọn | Hỏng thì RS485 cả tuyến Chưa biết | Phụ lục D |
| 5 GI | Truyền thông tuyến ↔ phần MQTT | Ta và đội nhúng | Hai bên chốt | Mỗi bản ghi giao một lần | Tệp 06 |
| 6 MQTT | Phần MQTT ↔ broker ↔ Service (Phần 1) | Ta | MQTT v5, Mosquitto; QoS theo chủ đề; LWT; bản tin giữ lại; cấu trúc gói chốt sau 🔲 | Gói gom dữ liệu nhiều Node, ít gói nhất; sự kiện đi ngay; không gửi bù; lệnh thực thi không quá một lần | Phụ lục A |
| 7 Video | Camera Pi Node ↔ Service (Phần 2) | Ta; bên làm Pi Node | RTSP, ONVIF, JPEG qua IP | Mở khi cần; một camera một luồng dùng chung | Phụ lục C |
| 8 | Service (Phần 4) ↔ giao diện | Ta | gRPC trên named pipe | Ảnh chụp trạng thái rồi luồng thay đổi; lọc theo quyền | Phụ lục B |
| 9 | Service (Phần 2) ↔ Module AI | Ta (đầu Service); Module AI thiết kế riêng | Tiến trình riêng; Phần 4 lo vòng đời, Phần 2 trao đổi | Module AI dừng không ảnh hưởng Service | Tệp 02, 04 |
| 10 | Service ↔ Kho dữ liệu | Ta | SQL Server; PostgreSQL + TimescaleDB 🆕; thư mục trên ổ media | Mọi phần lưu qua dịch vụ lưu trữ dùng chung; Kho dữ liệu lỗi không chặn thu nhận, cảnh báo | Tệp 07 |
| 11 | Bên trong Service (Hình 2) | Ta | Lập trình viên chọn | Quy tắc Mục 2.2 | — |
| 12 | Station ↔ Trung tâm | Để sau | — | Chừa chỗ một phần nhận sự kiện của Service | — |

### 4.2. Công nghệ từng khối

Giao diện: ứng dụng Windows, .NET 10, WinUI 3, Telerik · Service: dịch vụ Windows 24/7, .NET 10 Generic Host, Serilog · Module AI: tiến trình riêng, thiết kế riêng 🔲 · Broker: Mosquitto, MQTT v5 · CSDL quan hệ SQL Server, CSDL timeseries PostgreSQL + TimescaleDB 🆕 (dịch vụ Windows), dữ liệu đa phương tiện đặt trên ổ media · Phần MQTT: dịch vụ systemd trên Pi Gateway, ngôn ngữ bên viết chọn.

## 5. Quy tắc dùng chung

### 5.1. Nguyên tắc chung

| Nguyên tắc | Nội dung |
| --- | --- |
| Một nơi kết luận trạng thái | Phần 1 kết luận trạng thái, xét chất lượng mẫu; nơi khác chỉ báo dữ kiện, dùng nhãn Phần 1 gắn |
| Mỗi đối tượng một nơi phản ứng tự động | Thiết bị đầu ra là đích của luật tại chỗ hoặc của lệnh phản ứng Phần 2, không cả hai; lưu bên này kiểm trùng bên kia |
| Sự kiện đi ngay, không gửi bù trên chặng Gateway–Station | Sự kiện gửi ngay, dữ liệu định kỳ gộp ngắn 📐. Gửi xong là bỏ, trừ yêu cầu gia nhập, kết quả lệnh còn hạn; khoảng mất là khoảng thiếu quan sát. Dữ liệu hạ tầng tự đệm không đưa lên, chỉ đếm ⏳ Chờ duyệt — Điểm quyết định 8 |
| Không xử lý lặp | Gateway là nơi duy nhất loại trùng hai kênh; Station chỉ bỏ bản tin lặp do MQTT gửi lại |
| Lệnh thực thi không quá một lần | Lệnh đặt trạng thái, chạy lâu có thời lượng; Station không tự gửi lại |
| Chỉ thiết bị đã duyệt vào mạng | Station quyết, Gateway thi hành; Node chờ duyệt không gửi dữ liệu, không nhận lệnh |
| Không vứt im lặng | Gì không xử lý được thì lưu thô hoặc đếm, kèm lý do |

### 5.2. Trạng thái thiết bị

**Năm cấp**: Khu vực (Service, Kho dữ liệu, MQTT, ổ đĩa, Module AI) → Tuyến (Gateway, GI, M2) → Node (LAN, RS485, các khối) → Thiết bị đầu cuối → Nguồn của Node. Gộp: con không Bình thường thì cha Suy giảm; cha Mất hoặc Chưa biết thì con Chưa biết, không sinh sự cố riêng. Chống chập chờn bằng thời gian giữ 📐; lịch sử ghi mọi lần đổi kèm lý do.

**Giá trị**: Bình thường · Suy giảm, kèm lý do (có phần hỏng) · Mất (có dữ kiện cho thấy không hoạt động) · Chưa biết, kèm lý do (không có dữ kiện để kết luận) ⏳ Chờ duyệt — Điểm quyết định 1. **Cờ Tạm dừng** khi bảo dưỡng phủ lên trạng thái thật: chặn cảnh báo Thiết bị, Truyền thông; không chặn An ninh, Môi trường; không tính vào độ khả dụng.

### 5.3. Quan sát và lần tái đồng bộ

Lớp quan sát phía trên hỏng thì đối tượng phía dưới **Chưa biết**, không Mất: Station mất broker → mọi tuyến Chưa biết; Gateway im lặng quá hạn 📐 hoặc có LWT → tuyến Mất, Node Chưa biết; GI lỗi → tuyến Suy giảm, Node Chưa biết. Camera kiểm riêng qua IP. Đường quan sát trở lại mở một **lần tái đồng bộ**: bản tin giữ lại, dữ kiện cũ chỉ là tham chiếu; đối tượng rời Chưa biết khi có dữ kiện mới của chính nó. Bản tin còn hạn tới sau gián đoạn vẫn sinh cảnh báo, nhãn "đến trễ", không làm mới giá trị hiện tại. Sau gián đoạn giá trị cuối hiện mờ kèm "cũ, từ hh:mm"; vừa khởi động Service thì "chưa có dữ liệu".

### 5.4. Mốc thời gian và chất lượng mẫu

**Mốc nhận** là giờ Station nhận, đồng hồ PC Station, lưu UTC, đóng một lần tại điểm nhận. **Mốc lấy mẫu tại nguồn** lưu kèm khi hạ tầng cung cấp ⏳ Chờ duyệt — Điểm quyết định 2, dùng nhận mẫu lặp, đến muộn và xếp đồ thị. Chất lượng hiển thị: Tốt · Chưa rõ tuổi · Cũ · Không tin được · Chưa có dữ liệu.

| Mẫu | Giá trị hiện tại | Luật cảnh báo | Lưu vào Kho dữ liệu |
| --- | --- | --- | --- |
| Tốt: mới hơn lần đang giữ | Cập nhật | Tính | Lưu |
| Lặp (cần mốc lấy mẫu) | Không đổi | Không tính | Không lưu lại |
| Đến muộn (cần mốc lấy mẫu) | Không ghi đè | Không tính | Lưu theo mốc lấy mẫu |
| Chưa rõ tuổi: không có mốc lấy mẫu | Cập nhật | Tính ngưỡng; luật đếm dùng điều kiện có mặt liên tục 📐 | Lưu theo mốc nhận |
| Hỏng: không phải số, ngoài dải | Hiện "không tin được" | Không tính | Lưu |

### 5.5. Khoảng thiếu dữ kiện

Ba loại: **thiếu quan sát** (Station không có dữ kiện: Service dừng, mất MQTT, Gateway, GI, cấp trên Mất hoặc Chưa biết); **mất lịch sử** (quan sát được nhưng không lưu được); **tạm dừng** (không tính độ khả dụng). Mỗi khoảng là một bản ghi (Tệp 07); mọi tra cứu, đồ thị, báo cáo, gói trích xuất đứt đúng khoảng kèm loại, lý do, không nội suy.

### 5.6. Ba mức của thao tác xuống thiết bị

Danh sách đã duyệt, lệnh, cấu hình đều qua **Đã lưu** (đã ghi vào CSDL quan hệ) → **Đã gửi** (broker hoặc Gateway nhận) → **Đã áp / Đã thực hiện** (hiện trường xác nhận trực tiếp); dữ kiện gián tiếp không thay xác nhận. Giao diện hiện mức hiện tại.

- **Danh sách đã duyệt**: `rev` chỉ tăng; "Đã áp" khi Gateway báo `rev` đang áp không nhỏ hơn `rev` của lần đăng chứa quyết định ⏳ Chờ duyệt — Điểm quyết định 2. Sau khi phục hồi Kho dữ liệu từ bản sao lưu, không đăng danh sách của tuyến tới khi Admin đối chiếu, xác nhận; danh sách ở hiện trường giữ hiệu lực ⏳ Chờ duyệt — Điểm quyết định 15.
- **Lệnh**: kết cục **đã thực hiện** · **không thực hiện** (có căn cứ là chưa làm) · **chưa rõ** (người trực tự quyết ra lệnh lại).
- **Cấu hình**: "đã khớp" chỉ khi khối đích xác nhận áp; không đủ căn cứ thì "chưa rõ" ⏳ Chờ duyệt — Điểm quyết định 12.

### 5.7. Sự việc

**Tín hiệu** (sự kiện mạch Nhúng, phát hiện Edge AI hoặc Module AI, vượt ngưỡng, đổi trạng thái) có thể thành cảnh báo. **Sự việc** là cảnh báo hoặc sự kiện hiện trường cùng các tín hiệu gộp vào, có **mã sự việc** do Phần 2 cấp. Ảnh, clip, phiên luồng, kết quả AI, lệnh phản ứng gắn vào sự việc **bằng mã**, không bằng trùng thời gian; phần video của Phần 2 là nơi duy nhất ghi liên kết media ↔ mã sự việc.

### 5.8. Kiểm quyền ⏳ Chờ duyệt — Điểm quyết định 1

| Hạng mục | Quy tắc |
| --- | --- |
| Người dùng hiện tại | Một người cho cả PC Station, mọi cửa sổ dùng chung; đổi người dùng, quyền áp ngay, dữ liệu, video hết quyền ngừng gửi |
| Vai trò | Ba vai trò (Viewer, Giám sát viên, Admin) × sáu nhóm chức năng; bảng quyền trong CSDL quan hệ, Admin sửa. Viewer mặc định chỉ Dashboard, không làm thao tác thay đổi ⏳ Chờ duyệt — Điểm quyết định 11 |
| Service là nơi kiểm | Đường đọc kiểm theo nhóm chức năng lúc gửi; thao tác thay đổi qua một hàm kiểm quyền chung. Giao diện ẩn nút chỉ để tiện |
| Nhật ký thao tác | Thao tác thay đổi, đăng nhập, đăng xuất, xuất tệp; thao tác đọc chủ động ⏳ Chờ duyệt — Điểm quyết định 7 |

### 5.9. Khi Kho dữ liệu lỗi ⏳ Chờ duyệt — Điểm quyết định 3

Thu nhận, hiển thị, cảnh báo **không phụ thuộc Kho dữ liệu**. Đệm trong RAM có giới hạn 📐, không đệm trên đĩa; dữ kiện chưa lưu mang dấu "Chưa lưu"; phần bị bỏ là khoảng mất lịch sử. Một lần Kho dữ liệu lỗi sinh một cảnh báo Hệ thống trạm.

| Kho dữ liệu lỗi | Vẫn chạy | Bị từ chối hoặc mất |
| --- | --- | --- |
| CSDL timeseries | Mọi chức năng trừ tra cứu khoảng mới; sống lại thì ghi bù | Đệm đầy: bỏ mẫu cũ nhất |
| CSDL quan hệ | Cảnh báo, xác nhận, đóng; lệnh điều khiển, tạm dừng; đăng nhập. Cảnh báo, lệnh, nhật ký ưu tiên trong đệm | Thao tác quản trị (duyệt, thu hồi, áp cấu hình, tài khoản, quyền, tham số). Service khởi động thì chờ CSDL quan hệ |
| Ổ media đầy | Dọn theo hạn giữ, còn chỗ thì vẫn ghi clip sự việc | Mục media ghi "không có hình — ổ media đầy" |

### 5.10. Tham số cấu hình

Mọi giá trị 📐 là mặc định của tham số cấu hình; Phần 4 lưu, báo các phần khi đổi; Admin sửa, có nhật ký. Danh mục (loại thiết bị, đại lượng, mã sự kiện, lệnh, loại cảnh báo, luật trạng thái) là dữ liệu: thêm dòng không sửa mã. Tham số dùng chung: Gateway im lặng thành Mất 90 s 📐 · mất broker thành Hỏng 10 s 📐 · thời hạn tối đa của lệnh 110 s 📐 · gộp dữ liệu ở phần MQTT 100 ms 📐 · ghi vào Kho dữ liệu thất bại thành Hỏng 10 s 📐 · ổ đĩa trống tối thiểu 15 % 📐.

## 6. Chất lượng và các đợt

### 6.1. Yêu cầu chất lượng

Đo phân vị 95 trên máy thử, quy mô 3 tuyến × 5 Node, một camera mỗi Node; mọi mục tiêu là 📐, lần chạy đầu ghi mốc, chủ trì đặt ngưỡng nghiệm thu sau.

| Thuộc tính | Mục tiêu |
| --- | --- |
| Chạy liên tục | Bật máy, không đăng nhập Windows: Service sẵn sàng ≤ 2 phút; bị buộc dừng thì tự khởi động lại |
| Cảnh báo, dữ liệu trực tiếp, hình | Từ Station nhận tới giao diện kêu, hiện ≤ 1 s, không chờ AI, Kho dữ liệu; khung hình đầu ≤ 3 s sau tín hiệu; Module AI xác minh ≤ 5 s |
| Phát hiện mất kênh, mất MQTT | Mất LAN một Node ≤ 10 s; mất broker hiện trên giao diện ≤ 20 s; LAN chập chờn 30 s đổi trạng thái ≤ 2 lần ⏳ Chờ duyệt — Điểm quyết định 9 |
| Chịu tải, tra cứu | 15 Node gửi gấp 10 lần trong 10 phút vẫn ≤ 1 s, Kho dữ liệu đủ mẫu; một điểm đo 30 ngày ≤ 3 s; báo cáo một quý ≤ 5 s |

### 6.2. Các đợt

| Đợt | Nội dung | Cần trước |
| --- | --- | --- |
| 1. Nền | UC-4.1…4.3; đầu Station của Phụ lục A; UC-6.1…6.4 với bộ giả lập; Kho dữ liệu bản đầu | Điểm quyết định 1 |
| 2. Người dùng, quản trị | UC-4.4…4.19 | Đợt 1 |
| 3. Thiết bị và lưu dữ liệu | UC-1.1…1.7; UC-3.1, 3.2, 3.7; nạp danh mục. Chạy được Luồng 3, 4 và phần Gateway – Service – Kho dữ liệu của Luồng 1, 5 | Đợt 1, 2 |
| 4. Giám sát, cảnh báo, video, AI | UC-2.1…2.8. Chạy được Luồng 2 | Đợt 3; Phụ lục C |
| 5. Khai thác | UC-3.3…3.6; giao diện hoàn chỉnh | Đợt 4 |
| Tích hợp | Năm luồng với phần của đội nhúng, bên làm Pi Node, phần cứng | Phụ lục D |

### 6.3. Giả thiết

Quy mô 3 tuyến × 5 Node, một tiến trình Service đủ sức. Hạ tầng có thể không có mốc lấy mẫu; thiết kế chạy đúng cả khi không có. TimescaleDB trên Windows đủ ổn định 24/7, kiểm khi dựng máy thử. Bảng mã của đội nhúng có số phiên bản; mã lạ đi lên dạng thô. Phần mềm làm song hành với hạ tầng: tới khi có hạ tầng thật, Gateway mô phỏng phần dưới (Node, camera), mỗi đợt xong trên dữ liệu mô phỏng; đợt Tích hợp chạy lại trên hạ tầng thật.

### 6.4. Tài liệu kiểm thử

Mọi ca kiểm thử ở `Kiem_thu/USMS_Kiem_thu_V1.1_nhap.md`, mã ca dạng "UC-1.2 #3". Một use case xong khi đạt các ca của nó; năm luồng ở Mục 3 là căn cứ kiểm tích hợp. Ca lệch quy tắc trong thiết kế thì sửa ca.

## Phụ lục. Các thành phần của bên khác

| Thành phần | Bên làm | Ta dựa vào | Nếu chưa có |
| --- | --- | --- | --- |
| Mạch Nhúng Node | Đội nhúng | Chạy độc lập khi Pi Node treo; luật tại chỗ cấu hình được; báo "đã tự kích"; về trạng thái an toàn khi mất cả hai kênh quá lâu | Phản ứng tại chỗ chỉ dựa vào thời lượng lệnh |
| Pi Node: camera, Edge AI | Bên làm Pi Node | ONVIF, RTSP, IP cố định; mã phát hiện ổn định, bản "bắt đầu" đủ nhỏ để đi RS485 | Không có video; phát hiện dựa vào radar, cảm biến |
| Truyền thông (Pi Node, tuyến), mạch Nhúng Gateway, bảng mã | Đội nhúng | Mỗi bản ghi giao một lần; thực thi không quá một lần; gia nhập theo danh sách đã duyệt; báo `rev` đang áp; kênh nguồn đo được; bảng mã có số phiên bản | Bộ giả lập; dữ liệu về dạng thô; không có lệnh nguồn |
| Hạ tầng mạng, PC Station | Đơn vị chủ trì | Mạng riêng, Station tới thẳng IP từng Pi Node; PC đủ sức giải mã, chạy AI; ổ media đủ hạn giữ, ổ thứ hai cho sao lưu | Không có video; hạ số luồng |

*USMS — Tệp 00 Thiết kế tổng thể, V1.1 — bản nháp, chờ duyệt*
