# USMS — Tệp 01 Thiết bị và điều khiển

V1.1 — bản nháp, chờ duyệt · 15/12/2026

| Phiên bản | Trạng thái | Người duyệt | Ngày duyệt |
| --- | --- | --- | --- |
| V1.1 | Bản nháp, chờ duyệt | — | — |

Phần 1 của Service, theo *Tệp 00*: thiết bị vào, ra hệ thống; kết luận trạng thái; lệnh và cấu hình xuống hiện trường tới kết cục. Bản tin MQTT ở *Phụ lục A*, dữ liệu ở *Tệp 07*; không thuộc V1: khai báo trước Node, duyệt, thu hồi hàng loạt, lệnh quảng bá, lịch điều khiển, kịch bản nhiều bước, Gateway dự phòng.

| Thuật ngữ | Nghĩa |
| --- | --- |
| Luật tại chỗ | Bảng ngưỡng nhỏ chạy trên mạch Nhúng, tự kích thiết bị đầu ra không cần Station |
| Hồ sơ cấu hình | Giá trị khối đích đã xác nhận của từng tham số, kèm nguồn xác nhận và thời điểm |
| Kênh nguồn | Mạch cấp nguồn riêng cho một Node, đặt tại Gateway |

## 1. Các thành phần liên quan

### 1.1. Thành phần của module

Phần 1 là **nơi duy nhất kết luận trạng thái thiết bị** và **cửa duy nhất đưa danh sách đã duyệt, lệnh, cấu hình xuống hiện trường** (*Tệp 00, Mục 2.2*). Phần 1 không lưu mẫu đo, không mở luồng camera.

| Nhóm chức năng | Làm gì | Không làm |
| --- | --- | --- |
| Truyền thông MQTT đầu Station | Nhận bản tin Gateway, bỏ bản lặp do MQTT, chặn mục của Node chưa duyệt, đóng mốc nhận; gửi lệnh, đăng danh sách đã duyệt | Đọc gói của Node; loại trùng hai kênh; tự gửi lại lệnh |
| Danh mục và vòng đời | Tuyến, Gateway, cụm, Node, khối, thiết bị đầu cuối; gia nhập, thu hồi, tạm dừng; hồ sơ Node; danh sách đã duyệt | — |
| Trạng thái | Áp bảng luật lên dữ kiện; xét chất lượng mẫu (*Tệp 00, Mục 5.4*); gộp năm cấp; phát "trạng thái đổi" | Sinh cảnh báo (Phần 2) |
| Lệnh | Một cửa cho người trực, phản ứng của Phần 2, áp cấu hình; kiểm trước khi gửi; theo tới kết cục | Chọn đường tới khối đích (Gateway quyết) |
| Cấu hình | Hồ sơ cấu hình; áp, đọc lại tham số và luật tại chỗ | Tự áp lại khi lệch |

### 1.2. Thành phần ngoài module

| Thành phần | Module nhận | Module trả |
| --- | --- | --- |
| Phần MQTT trên Gateway, qua broker | Dữ liệu, sự kiện, trạng thái Gateway, sự thật kết nối, yêu cầu gia nhập, `rev` đang áp, trạng thái lệnh (*Phụ lục A, Mục 5–8*) | Danh sách đã duyệt; lệnh, cấu hình |
| Giao diện (Phần 4 kiểm quyền) | Thao tác đã kiểm quyền (*Phụ lục B, Mục 4*) | Trạng thái, mức Đã lưu, Đã gửi, Đã áp, bước lệnh, hồ sơ cấu hình (*Phụ lục B, Mục 3*) |
| Phần 2 | Hành động phản ứng kèm mã sự việc; sức khoẻ camera | Dữ liệu đo, sự kiện, Edge AI; "trạng thái đổi" và sự kiện để sinh cảnh báo; kết cục lệnh phản ứng; hồ sơ Node cho phần video |
| Phần 3 | Danh mục từ bảng mã; kết quả ghi; dấu "Kho dữ liệu vừa phục hồi" | Dữ liệu để lưu; dữ liệu Phần 1 sở hữu |
| Phần 4 | Sức khoẻ Station, tham số | Dữ kiện kết nối MQTT; nhịp sống; nhật ký thao tác |

**Dữ liệu** (*Tệp 07, Mục 3.1, 3.2, 3.4, 3.5*): Phần 1 sở hữu nghĩa của hiện trường, lịch sử trạng thái và kết nối, yêu cầu gia nhập, hồ sơ cấu hình, bảng luật trạng thái, lệnh; ghi qua dịch vụ lưu trữ của Phần 3.

## 2. Kiến trúc

### 2.1. Kiến trúc module

![Hình 1 — Kiến trúc Phần 1 Thiết bị và điều khiển](hinh/USMS_01_H1_Kien_truc_module.svg)

Phần 1 là một cụm chức năng trong Service (*Tệp 00, Mục 2.2*), gồm năm nhóm ở Mục 1.1. **Truyền thông MQTT** là đầu Station của điểm nối 6; **Lệnh** là cửa duy nhất xuống hiện trường, **Cấu hình** gửi tham số, luật tại chỗ như một loại lệnh. Service nối giao diện ở điểm nối 8, Kho dữ liệu ở điểm nối 10.

### 2.2. Định danh

Số hiệu Node (1–254) do Station cấp lúc duyệt, không dùng lại, là định danh duy nhất trong bản tin, Kho dữ liệu, giao diện. Thiết bị được nhận ra bằng cặp mã phần cứng (Pi, mạch Nhúng) Gateway báo lên; đổi mã hoặc lắp sang tuyến khác là Node mới; hạ tầng chỉ có một mã thì dùng một mã ⏳ Chờ duyệt — Điểm quyết định 10. IP Pi Node không phải định danh: khác hồ sơ thì sự kiện "lệch IP", không tự sửa. Một Node thuộc một tuyến và nhiều nhất một cụm; cụm giám sát là nhãn Admin đặt.

### 2.3. Danh sách đã duyệt

Ba mức và căn cứ "Đã áp": *Tệp 00, Mục 5.6*; cách đăng: *Phụ lục A, Mục 7*. Phần 1 thêm: Service khởi động thì đăng lại mọi tuyến; "Đã áp" chỉ từ `rev` đang áp Gateway phát mới trong lần tái đồng bộ hiện tại, chưa có thì "Chờ xác nhận áp" ⏳ Chờ duyệt — Điểm quyết định 2; trong lúc chờ, Station tự thi hành quyết định đã lưu (Node thu hồi không điều khiển được, Node vừa duyệt được nhận dữ liệu). Sau phục hồi Kho dữ liệu, mỗi tuyến "chờ đối chiếu", không đăng tới khi Admin đối chiếu và xác nhận từng tuyến ⏳ Chờ duyệt — Điểm quyết định 15.

### 2.4. Khi mất kết nối, lỗi

Phần 1 kết luận theo Luồng 5 (*Tệp 00, Mục 3.6*) và *Tệp 00, Mục 5.3, 5.9*; Phần 2 sinh cảnh báo từ kết luận đó. Phần 1 thêm: mất LAN một Node thì Pi Node, Edge AI, camera Chưa biết, lệnh tới mạch Nhúng vẫn đi; mất MQTT ở Station thì Khu vực Suy giảm ⏳ Chờ duyệt — Điểm quyết định 9; Kho dữ liệu lỗi thì Khu vực Suy giảm, lý do là Kho dữ liệu ⏳ Chờ duyệt — Điểm quyết định 3.

### 2.5. Lệnh và kết cục

**Danh mục lệnh là dữ liệu** (mã, khối đích, tham số và dải, thời lượng tối đa, mức thận trọng thường · cần xác nhận), chốt cùng đội nhúng 🔲 (*Phụ lục D*). Ba kết cục: *Tệp 00, Mục 5.6* và Luồng 3; mã kết quả: *Phụ lục A, Mục 8*. Phần 1 thêm: lệnh đã giao xuống hoặc không biết đã giao chưa thì chưa rõ; khối đích báo thất bại khi áp cấu hình thì tham số chưa rõ; "đã thực hiện một phần" chỉ khi hai đầu đã báo phiên bản phụ hỗ trợ (*Phụ lục A, Mục 10*) 🆕 ⏳ Chờ duyệt — Điểm quyết định 12; trạng thái thiết bị báo về khớp lệnh, kết quả đến muộn chỉ ghi thêm, không đổi kết cục.

## 3. Use case và luồng

Thao tác người dùng tới Service qua giao diện, được kiểm quyền (*Tệp 00, Mục 5.8*). Luồng tổng hợp liên quan: Luồng 1, 3, 4, 5 (*Tệp 00, Mục 3*).

### UC-1.1. Đưa thiết bị vào, thu hồi, tạm dừng

| Mục | Nội dung |
| --- | --- |
| Mục tiêu | Chỉ thiết bị Admin đã duyệt mới gửi dữ liệu, nhận lệnh; Station luôn biết quyết định đã có hiệu lực ở Gateway chưa |
| Tác nhân | Admin; Giám sát viên (tạm dừng); Node qua Gateway |
| Phải đạt | Yêu cầu gia nhập hiện trong danh sách chờ trong 30 s 📐, gộp theo mã phần cứng; Admin duyệt, từ chối, thu hồi (giữ lịch sử); thêm mới chỉ qua duyệt, xoá bằng thu hồi; tạm dừng Node hoặc tuyến kèm lý do; thiết bị đầu cuối tự lập khi có dữ liệu lần đầu; đặt lịch clip định kỳ từng camera ⏳ Chờ duyệt — Điểm quyết định 14; giao diện hiện mức Đã lưu, Đã gửi, Đã áp từng Node, tuyến |
| Phục vụ | YC-A1, YC-A4. Chờ quyết: `rev` đang áp ⏳ Chờ duyệt — Điểm quyết định 2; một mã phần cứng ⏳ Chờ duyệt — Điểm quyết định 10; sau phục hồi Kho dữ liệu ⏳ Chờ duyệt — Điểm quyết định 15 |

![Hình 2 — UC-1.1 Đưa thiết bị vào, thu hồi, tạm dừng](hinh/USMS_01_H2_UC11_Gia_nhap.svg)

| Ngoại lệ | Xử lý | Bước |
| --- | --- | --- |
| Thay một mạch; thiết bị đã thu hồi chào lại | Yêu cầu nêu "trùng một nửa với Node X" hoặc Node cũ; Admin xem rồi quyết | 2 |
| CSDL quan hệ lỗi; Kho dữ liệu vừa phục hồi | Từ chối duyệt, thu hồi; tuyến chờ đối chiếu, không đăng (Mục 2.3) | 6, 7 |
| Station mất broker; chưa có `rev` đang áp | "Đã lưu — chưa gửi được", đăng lại khi nối lại broker; "Chờ xác nhận áp", quá 60 s 📐 khi Gateway còn kết nối thì tuyến Suy giảm "danh sách chưa áp", báo Phần 2 | 7, 8 |

### UC-1.2. Kết luận trạng thái và quan sát

| Mục | Nội dung |
| --- | --- |
| Mục tiêu | Mỗi đối tượng luôn có một trạng thái đúng thực tế trong vài giây, mọi phần dùng chung; người trực biết trạng thái nào đang quan sát, trạng thái nào đã cũ |
| Tác nhân | Service (tự chạy) |
| Phải đạt | Áp bảng luật trạng thái lên dữ kiện từ Gateway, phần video, sức khoẻ Station, lệnh nguồn, theo *Tệp 00, Mục 5.2, 5.3*; nguồn Node (điện áp, dòng, cờ bảo vệ, pin yếu) cho Suy giảm hoặc Mất; ghi mọi lần đổi kèm lý do, mỗi đối tượng kèm thời điểm có dữ kiện gần nhất |
| Phục vụ | YC-A1, YC-A4. Chờ quyết: giá trị Chưa biết ⏳ Chờ duyệt — Điểm quyết định 1; tiêu chí mất kết nối ⏳ Chờ duyệt — Điểm quyết định 9; pin yếu ⏳ Chờ duyệt — Điểm quyết định 13 |

![Hình 3 — UC-1.2 Kết luận trạng thái và quan sát](hinh/USMS_01_H3_UC12_Ket_luan_trang_thai.svg)

| Ngoại lệ | Xử lý | Bước |
| --- | --- | --- |
| Bản tin lặp do MQTT; Node chưa duyệt, đã thu hồi; bản tin không bóc tách được | Bỏ theo `boot`, `seq` (*Phụ lục A, Mục 3*); chặn, đếm; bản tin lạ lưu thô. Không vứt im lặng | 2, 3 |
| Service vừa khởi động; Node bị ngắt nguồn có chủ ý | Mọi đối tượng Chưa biết, không phát loạt "hồi phục"; Node Mất "do ngắt nguồn", không cảnh báo (UC-1.4) | 4, 7 |

### UC-1.3. Ra lệnh và theo dõi tới kết cục

| Mục | Nội dung |
| --- | --- |
| Mục tiêu | Người trực ra lệnh cho thiết bị hiện trường và biết chắc lệnh đang ở bước nào, đã thực hiện, không thực hiện hay chưa rõ |
| Tác nhân | Giám sát viên, Admin; Phần 2 (hành động phản ứng) |
| Phải đạt | Kiểm trước khi gửi (bước 3), không chặn vì Node đang Mất; lệnh cần xác nhận hỏi lại một lần; theo tới kết cục (Mục 2.5), hiện ở chỗ ra lệnh và lịch sử lệnh; trạng thái thiết bị không khớp lệnh trong hạn thì báo Phần 2; lệnh nhiều Node tách từng Node; mỗi lệnh ghi nguồn gốc, vào nhật ký; danh mục V1 tối thiểu: bật, tắt còi, đèn có thời lượng, khởi động lại thiết bị đầu cuối (cảm biến, camera) |
| Phục vụ | YC-A4, YC-N3, YC-N4 |

![Hình 4 — UC-1.3 Ra lệnh và theo dõi tới kết cục](hinh/USMS_01_H4_UC13_Ra_lenh.svg)

| Ngoại lệ | Xử lý | Bước |
| --- | --- | --- |
| Không qua kiểm; Gateway mất kết nối; Station mất broker | Từ chối ngay, báo lý do | 3 |
| Quá thời hạn + 10 s 📐 chưa có trạng thái kết thúc; Service khởi động lại khi lệnh đang chờ | Chưa rõ | 6, 7 |
| Node tạm dừng | Lệnh của người vẫn gửi; lệnh của Phần 2 bị từ chối | 10 |

### UC-1.4. Điều khiển nguồn Node

| Mục | Nội dung |
| --- | --- |
| Mục tiêu | Khởi động lại Node treo, cấp lại nguồn cho Node đang tắt, cô lập Node có sự cố nguồn mà không ra hiện trường |
| Tác nhân | Giám sát viên (chu trình nguồn, cấp); Admin (ngắt hẳn) |
| Phải đạt | Ba lệnh chu trình nguồn, cấp, ngắt hẳn, đích là kênh nguồn; chỉ cần Gateway đang kết nối và Node đã duyệt; luôn hỏi lại, nêu Node sẽ ngừng giám sát; hiện trạng thái kênh nguồn; không có lệnh ngắt nguồn Gateway hay cả tuyến |
| Phục vụ | YC-A4. Chờ quyết: trạng thái kênh nguồn ⏳ Chờ duyệt — Điểm quyết định 2; lệnh nguồn theo phiên bản phụ ⏳ Chờ duyệt — Điểm quyết định 12 |

![Hình 5 — UC-1.4 Điều khiển nguồn Node](hinh/USMS_01_H5_UC14_Nguon_Node.svg)

| Ngoại lệ | Xử lý | Bước |
| --- | --- | --- |
| Gateway mất kết nối, chưa hỗ trợ lệnh nguồn | Từ chối, giao diện không bật thao tác; phần MQTT trả `REJECTED` / `UNSUPPORTED` thì Không thực hiện | 2, 6 |
| Ngắt hẳn; bảo vệ nguồn tác động | Node Mất "do ngắt nguồn" (không cảnh báo) hoặc kèm lý do sự cố; cho cấp lại | 7, 8 |
| Node không trở lại sau chu trình trong hạn 📐 | Báo Phần 2 | 9 |

### UC-1.5. Điều khiển tự động theo ngưỡng

| Mục | Nội dung |
| --- | --- |
| Mục tiêu | Thiết bị đầu ra tự phản ứng khi cảm biến vượt ngưỡng, kể cả lúc mất đường về Station; Admin đặt luật từ Station |
| Tác nhân | Admin (đặt luật); mạch Nhúng (chạy luật) |
| Phải đạt | Mỗi dòng luật: đại lượng, ngưỡng, độ trễ ngưỡng, hành động có thời lượng, bật/tắt; áp như cấu hình (UC-1.6); mỗi đối tượng một nơi phản ứng tự động (*Tệp 00, Mục 5.1*); luật chạy thì Station ghi lịch sử lệnh, nguồn gốc "luật tại chỗ" |
| Phục vụ | YC-A4, YC-N4 |

![Hình 6 — UC-1.5 Điều khiển tự động theo ngưỡng](hinh/USMS_01_H6_UC15_Luat_tai_cho.svg)

| Ngoại lệ | Xử lý | Bước |
| --- | --- | --- |
| Trùng hành động gửi lệnh của Phần 2 | Báo trùng, không lưu | 2 |
| Firmware chưa có luật tại chỗ | Dùng hành động gửi lệnh của cảnh báo (Phần 2) | 4–6 |
| Mất đường về Station khi luật chạy | Luật vẫn chạy; sự kiện còn hạn tới sau thành "đến trễ" (*Tệp 00, Mục 5.3*) | 7–9 |
| Lệnh tay và luật cùng tác động | Lệnh tay thắng trong thời lượng của nó 🔲 (*Phụ lục D*) | 7 |

### UC-1.6. Cấu hình tham số thiết bị

| Mục | Nội dung |
| --- | --- |
| Mục tiêu | Admin đổi được tham số thiết bị từ Station và luôn biết thiết bị đang chạy với tham số nào |
| Tác nhân | Admin |
| Phải đạt | Danh mục tham số là dữ liệu, V1 tối thiểu chu kỳ đo, chu kỳ gửi, bật tắt cảm biến và ngoại vi, luật tại chỗ; ba đích Pi Node, mạch Nhúng, Gateway; gửi như lệnh loại cấu hình (UC-1.3); hồ sơ chỉ giữ giá trị khối đích đã xác nhận; mỗi tham số hiện đã khớp · đang chờ áp · lệch · chưa rõ; có "Đọc lại cấu hình"; nhật ký có giá trị trước và sau |
| Phục vụ | YC-A1, YC-A4. Chờ quyết: kết quả từng tham số ⏳ Chờ duyệt — Điểm quyết định 12 |

![Hình 7 — UC-1.6 Cấu hình tham số thiết bị](hinh/USMS_01_H7_UC16_Cau_hinh.svg)

| Ngoại lệ | Xử lý | Bước |
| --- | --- | --- |
| Tham số mạng, chỉ đọc, ngoài dải; CSDL quan hệ lỗi | Từ chối, không gửi | 2, 3 |
| Không thực hiện; áp được một phần; `DONE` thiếu `cfg_ver` (*Phụ lục A, Mục 8.2*) | Hồ sơ không đổi; chỉ tham số khối đích xác nhận mới "đã khớp", còn lại "chưa rõ" | 5, 6 |
| Thiết bị báo khác hồ sơ | "Lệch", báo Phần 2, không tự áp lại | 10, 11 |

### UC-1.7. Quản lý danh mục thiết bị

| Mục | Nội dung |
| --- | --- |
| Mục tiêu | Station biết đúng tuyến, Gateway, cụm và hồ sơ từng Node để hiển thị, lọc, mở video |
| Tác nhân | Admin (khai, sửa); Giám sát viên, Admin (xem) |
| Phải đạt | Khai, sửa, gỡ tuyến, Gateway của tuyến, cụm giám sát; sửa hồ sơ Node (tên, cụm, toạ độ bản đồ, vị trí dọc tuyến, danh bạ luồng, tên thiết bị đầu cuối); danh sách thiết bị lọc theo tuyến, cụm, loại, trạng thái; số tuyến, số hiệu Node không đổi sau khi cấp; mọi thay đổi vào nhật ký |
| Phục vụ | YC-A1, YC-A2 |

![Hình 8 — UC-1.7 Quản lý danh mục thiết bị](hinh/USMS_01_H8_UC17_Danh_muc_thiet_bi.svg)

| Ngoại lệ | Xử lý | Bước |
| --- | --- | --- |
| Tên trùng; gỡ tuyến, cụm còn Node đã duyệt | Từ chối, báo lý do; gỡ tuyến thì thu hồi Node trước, gỡ cụm thì chuyển Node sang cụm khác trước 🆕 | 3 |
| CSDL quan hệ lỗi | Từ chối thay đổi (*Tệp 00, Mục 5.9*) | 4, 6 |

## 4. Kỹ thuật ở các điểm nối của module

| Điểm nối (*Tệp 00, Mục 4.1*) | Kỹ thuật | Module bảo đảm | Chi tiết |
| --- | --- | --- | --- |
| 6 Service ↔ broker | MQTT v5; cấu trúc gói theo *Phụ lục A* | Hai mức bóc tách ✅ (Gateway đọc gói Node, Station đọc bản tin Gateway); chỉ bỏ bản lặp do MQTT ✅; mỗi kết cục trên đường nhận được đếm ✅ | *Phụ lục A, Mục 2–4* |
| 8 Service ↔ giao diện | Lời gọi đã kiểm quyền; thay đổi đẩy lên | Mọi thao tác ghi nhật ký kết quả | *Phụ lục B, Mục 3, 4* |
| 10 Service ↔ Kho dữ liệu | Dịch vụ lưu trữ dùng chung | Không nối Kho dữ liệu trực tiếp | *Tệp 07* |

---

*USMS — Tệp 01 Thiết bị và điều khiển, V1.1 — bản nháp, chờ duyệt*
