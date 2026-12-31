# USMS — Tệp 04 Nền tảng Station

V1.1 — bản nháp, chờ duyệt · 15/12/2026

| Phiên bản | Trạng thái | Người duyệt | Ngày duyệt |
| --- | --- | --- | --- |
| V1.1 | Bản nháp, chờ duyệt | — | — |

Tệp nêu Service chạy liên tục, phục vụ giao diện, theo dõi sức khoẻ Station thế nào, và người dùng, quyền, nhật ký, cấu hình qua những use case nào (UC-4.1…4.19); tuân theo *Tệp 00, Mục 5*. **Không thuộc tệp**: nghiệp vụ Phần 1, 2, 3; đường truyền với giao diện (Phụ lục B); màn hình (Tệp 05); tạo vai trò mới, buộc đăng xuất từ xa, đăng nhập một lần, danh bạ tổ chức.

| Thuật ngữ | Nghĩa |
| --- | --- |
| Chế độ Viewer | Vào giao diện không cần đăng nhập, với quyền Viewer; bật, tắt trong cấu hình trạm |
| Nhóm chức năng | Một trong sáu vùng chức năng của giao diện; đơn vị cấp quyền xem |
| Thao tác quan trọng | Thao tác làm thay đổi thiết bị hoặc hệ thống; ai được làm ghi trong bảng quyền |

## 1. Các thành phần liên quan

### 1.1. Thành phần của module

| Thành phần | Làm gì | Không làm |
| --- | --- | --- |
| Khung Service, nhật ký kỹ thuật | Khởi động, dừng, phục hồi Service không cần người; vòng đời tiến trình Module AI; nhịp sống; ghi chẩn đoán ra tệp, chạy cả khi Kho dữ liệu lỗi | Biết nghiệp vụ của phần; thay nhật ký thao tác |
| Cấu hình | Lưu cấu hình trạm, tham số; kiểm dải; báo phần sở hữu khi tham số đổi | Tự đặt tham số cho phần khác |
| Sức khoẻ | Thu nhịp sống, kết quả ghi vào Kho dữ liệu, dung lượng ổ, kết nối MQTT; phát "sức khoẻ Station đổi" | Kết luận trạng thái Khu vực (Phần 1); sinh cảnh báo (Phần 2) |
| Cổng giao diện | Lối duy nhất của giao diện; **kiểm quyền mọi lời gọi** trước khi phần sở hữu thực hiện; lọc đường đọc theo quyền | Chứa nghiệp vụ |
| Phần Người dùng | Người dùng hiện tại; tài khoản; bảng quyền, hàm kiểm quyền chung và cách ghi nhật ký thao tác dùng chung cho mọi phần | Ghi trực tiếp vào Kho dữ liệu |

### 1.2. Thành phần ngoài module

| Thành phần | Module nhận | Module trả |
| --- | --- | --- |
| Windows | Lệnh khởi động, dừng; dung lượng trống ổ | Báo "đã sẵn sàng" |
| Giao diện (Tệp 05, Phụ lục B) | Kết nối, lời gọi, hoạt động chuột và bàn phím | Ảnh chụp trạng thái, luồng thay đổi, kết quả lời gọi, đã lọc theo quyền |
| Module AI (thiết kế riêng 🔲) | Nhịp sống | Khởi động, dừng, khởi động lại |
| Phần 1, 2, 3 | Trạng thái, lời gọi dành cho giao diện; nhịp sống; khai báo tham số, thao tác quan trọng; bản ghi nhật ký thao tác; từ Phần 3: kết quả các lần ghi thật | Lời gọi đã kiểm quyền; người dùng hiện tại; cấu hình trạm, tham số và báo đổi; "sức khoẻ Station đổi"; cho Phần 3: mốc khởi động, dừng, nhịp sống để lập khoảng "Service dừng" |

**Dữ liệu** (*Tệp 07, Mục 3.6*): tài khoản, vai trò, bảng quyền, nhật ký thao tác, cấu hình trạm, tham số. Ghi qua dịch vụ lưu trữ của Phần 3; người dùng hiện tại chỉ ở bộ nhớ.

## 2. Kiến trúc

### 2.1. Kiến trúc module

![Hình 1 — Kiến trúc Phần 4 Nền tảng Station](hinh/USMS_04_H1_Kien_truc_module.svg)

Service là một tiến trình; Phần 4 là cụm chức năng nền tảng trong đó. **Khung Service** do Windows khởi động; MQTT mở sau khi Service sẵn sàng nhận; Module AI là tiến trình riêng (điểm nối 9), dừng không làm dừng Service. **Cổng giao diện** (điểm nối 8) đưa mọi lời gọi qua hàm kiểm quyền chung của **phần Người dùng** trước khi tới phần sở hữu. Dữ liệu ghi qua dịch vụ lưu trữ của Phần 3 (điểm nối 10); **nhật ký kỹ thuật** ghi ra tệp, không qua Kho dữ liệu. Giao diện chạy cùng máy, một người dùng một lúc.

### 2.2. Người dùng, vai trò, quyền ⏳ Chờ duyệt — Điểm quyết định 1

Người dùng hiện tại, vai trò, nơi kiểm theo *Tệp 00, Mục 5.8*. Quyền hai lớp: **xem** theo nhóm chức năng, gồm cả video, tệp xuất; **làm** thao tác quan trọng khi vai trò vừa vào được nhóm chứa thao tác, vừa được đánh dấu thao tác đó; xem, tra cứu không cần đánh dấu; không phân quyền theo tuyến, cụm ⏳ Chờ duyệt — Điểm quyết định 16. Thao tác quan trọng mặc định ở phụ lục cuối tệp: phần sở hữu khai thao tác, Admin chỉ chỉnh ai được làm. Bảng nhóm mặc định khi cài, Admin sửa (UC-4.15) trừ ô khoá:

| Nhóm chức năng | Viewer | Giám sát viên | Admin |
| --- | --- | --- | --- |
| Dashboard | ✓ khoá ⏳ Chờ duyệt — Điểm quyết định 11 | ✓ | ✓ |
| Giám sát chi tiết · Quản lý thiết bị · Cảnh báo và sự kiện · Báo cáo và phân tích | — khoá | ✓ | ✓ |
| Quản trị hệ thống | — khoá | — khoá | ✓ khoá |

### 2.3. Tài khoản và phiên

| Trạng thái | Vào được | Chuyển khi |
| --- | --- | --- |
| Tài khoản Hoạt động | Đăng nhập bình thường | Admin khoá; sai mật khẩu liên tiếp 📐 thì Khoá tạm |
| Tài khoản Bắt buộc đổi mật khẩu 🆕 | Chỉ đổi mật khẩu hoặc đăng xuất | Đổi mật khẩu xong (UC-4.13) |
| Tài khoản Khoá tạm, Bị khoá | Không; bản ghi giữ cho nhật ký | Khoá tạm: hết thời gian khoá 📐; cả hai: Admin mở khoá |
| Phiên Chưa đăng nhập, Đã đăng nhập | Chưa: chế độ Viewer nếu bật, không thì chỉ màn hình đăng nhập. Đã: quyền của vai trò | Đăng nhập thành công: Đã. Đăng xuất, tự đăng xuất, tài khoản bị khoá, đóng cửa sổ cuối, Service khởi động lại: về Chưa |

Tài khoản mới (kể cả Admin khởi tạo khi cài) và tài khoản vừa đặt lại mật khẩu mang cờ bắt buộc đổi. "Xoá người dùng" của YC-A7 làm bằng khoá 🆕. Luôn còn ít nhất một Admin hoạt động. Tự đăng xuất: Admin chọn mức, mặc định Không bao giờ; chỉ tính thao tác trong cửa sổ USMS; có báo trước.

### 2.4. Sức khoẻ Station

| Hạng mục | Cách biết | Hỏng khi (ngưỡng 📐) |
| --- | --- | --- |
| Kết nối MQTT | Kết nối của Phần 1 với broker; không kiểm Gateway | Mất quá ngưỡng |
| Các phần của Service; Module AI | Nhịp sống | Không báo quá ngưỡng |
| Ổ dữ liệu, ổ media | Dung lượng trống | Dưới ngưỡng |
| CSDL quan hệ; CSDL timeseries | Kết quả các lần ghi thật do Phần 3 báo; không kiểm định kỳ | Ghi thất bại liên tiếp quá ngưỡng. Chưa có lần ghi nào trong hạn: "Chưa xác nhận", không cảnh báo ⏳ Chờ duyệt — Điểm quyết định 3 |

### 2.5. Cấu hình trạm và tham số

Cấu hình trạm gồm mã trạm, tên, vị trí, bật tắt chế độ Viewer, mức tự đăng xuất. Mã trạm có thể nằm trong chủ đề MQTT (*Phụ lục A, Mục 4*) nên khai trước khi Gateway nối vào, chỉ đổi được khi chưa khai tuyến nào 🆕. Mỗi phần khai tham số của mình theo *Tệp 00, Mục 5.10*.

## 3. Use case và luồng

Trong hình, Service là một cột. Lời gọi từ giao diện đều qua cổng giao diện và được kiểm quyền (UC-4.16); hình chỉ vẽ bước này khi nó là trọng tâm. Luồng tổng hợp liên quan (*Tệp 00, Mục 3*): Luồng 2, 3, 4 (kiểm quyền, nhật ký), Luồng 5 (sức khoẻ, khởi động lại).

### UC-4.1. Vận hành liên tục

**Mục tiêu**: Station tự chạy 24/7 khi bật máy, cả khi không ai đăng nhập Windows hay mở giao diện; tự phục hồi khi một phần lỗi. **Tác nhân**: Windows. **Phải đạt**: Sẵn sàng trong hạn 📐, MQTT mở sau khi sẵn sàng nhận (Mục 2.1); sau khởi động cảnh báo đang mở không kêu lại, lệnh đang chờ thành "chưa rõ"; dừng có kiểm soát ghi nốt dữ liệu; nhịp sống đều để Phần 3 lập khoảng "Service dừng". **Phục vụ**: YC-N1.

![Hình 2 — UC-4.1 Vận hành liên tục](hinh/USMS_04_H2_UC41_Van_hanh_lien_tuc.svg)

| Ngoại lệ | Xử lý | Bước |
| --- | --- | --- |
| Kho dữ liệu lỗi khi khởi động | CSDL quan hệ: Service chờ, khoảng chờ là khoảng thiếu quan sát (*Tệp 00, Mục 5.9*); CSDL timeseries không chặn khởi động ⏳ Chờ duyệt — Điểm quyết định 3 | 2 |
| Tuyến đang chờ đối chiếu sau phục hồi Kho dữ liệu | Không đăng danh sách của tuyến đó ⏳ Chờ duyệt — Điểm quyết định 15 | 5 |
| Module AI dừng; một phần lỗi lặp lại; Service dừng bất thường | Service khởi động lại Module AI có giãn cách, không bị ảnh hưởng; phần lỗi lặp lại thì Service thoát; Windows khởi động lại Service | 1, 4 |

### UC-4.2. Phục vụ giao diện

**Mục tiêu**: Mở giao diện là thấy ngay tình hình hiện tại và nhận thay đổi liên tục, đúng quyền người dùng hiện tại. **Tác nhân**: Viewer, Giám sát viên, Admin. **Phải đạt**: Dashboard hiện trong hạn 📐, điều hướng theo quyền; ảnh chụp rồi chỉ áp thay đổi (Phụ lục B); Service lọc mọi đường đọc, video, tệp xuất lúc gửi ⏳ Chờ duyệt — Điểm quyết định 1; chế độ Viewer chỉ nhận phần Dashboard ⏳ Chờ duyệt — Điểm quyết định 11; người dùng hoặc quyền đổi thì mọi cửa sổ dựng lại. **Phục vụ**: YC-A2, YC-A3, YC-A7.

![Hình 3 — UC-4.2 Phục vụ giao diện](hinh/USMS_04_H3_UC42_Phuc_vu_giao_dien.svg)

| Ngoại lệ | Xử lý | Bước |
| --- | --- | --- |
| Service chưa chạy, đứt kết nối, Service khởi động lại | Giao diện báo, tự nối lại, dựng lại từ ảnh chụp mới (Phụ lục B) | 2 |

### UC-4.3. Sức khoẻ Station

**Mục tiêu**: Biết Station có chạy đủ không; phân biệt lỗi MQTT, CSDL quan hệ, CSDL timeseries. **Tác nhân**: Service (chạy nền). **Phải đạt**: Xét các hạng mục Mục 2.4 định kỳ và ngay khi một phần báo lỗi; mỗi hạng mục hỏng một cảnh báo Hệ thống trạm; ba chỉ báo riêng trên giao diện. Kho dữ liệu xét từ kết quả ghi thật ⏳ Chờ duyệt — Điểm quyết định 3; mất broker là mất MQTT ở Station, không phải mất từng Gateway ⏳ Chờ duyệt — Điểm quyết định 9. **Phục vụ**: YC-N1.

![Hình 4 — UC-4.3 Sức khoẻ Station](hinh/USMS_04_H4_UC43_Suc_khoe_Station.svg)

| Ngoại lệ | Xử lý | Bước |
| --- | --- | --- |
| Hạng mục tự hồi phục | Phát lại; Khu vực về Bình thường khi không còn hạng mục hỏng | 5–6 |

### UC-4.4, UC-4.5. Đăng nhập, đăng xuất

| Use case | Mục tiêu | Tác nhân | Phải đạt | Phục vụ |
| --- | --- | --- | --- | --- |
| UC-4.4 Đăng nhập | Đúng người vào đúng quyền | Người dùng | Tài khoản Hoạt động, mật khẩu khớp bản băm thì mọi cửa sổ theo quyền người đó; nhật ký ghi thành công, thất bại; CSDL quan hệ lỗi vẫn đăng nhập được trên bản trong bộ nhớ (*Tệp 00, Mục 5.9*) | YC-A7 |
| UC-4.5 Đăng xuất | Rời máy thì mọi cửa sổ về quyền thấp nhất | Người dùng; Service (tự đăng xuất) | Mọi cách ra khỏi phiên (Mục 2.3) đưa mọi cửa sổ về Chưa đăng nhập; tự đăng xuất có báo trước; nhật ký ghi đăng xuất, tự đăng xuất | YC-A7 |

![Hình 5 — UC-4.4, 4.5 Đăng nhập, đăng xuất](hinh/USMS_04_H5_UC44_45_Dang_nhap_dang_xuat.svg)

| Ngoại lệ | Xử lý | Bước |
| --- | --- | --- |
| Sai tên hoặc mật khẩu | Một thông báo chung, không nói sai phần nào; nhật ký thất bại; sai liên tiếp thì Khoá tạm | 3 |

### UC-4.6…UC-4.12. Quản lý người dùng

Tác nhân: Admin. Phục vụ: YC-A7. Mọi thay đổi vào nhật ký kèm giá trị cũ, mới; không hiện mật khẩu, bản băm ở đâu.

| Use case | Mục tiêu | Phải đạt |
| --- | --- | --- |
| UC-4.6 Xem danh sách người dùng | Tìm, lọc tài khoản | Tìm theo tên đăng nhập, họ tên; lọc theo vai trò, trạng thái; mỗi dòng có vai trò, trạng thái, lần đăng nhập cuối |
| UC-4.7 Xem chi tiết người dùng | Xem đủ một tài khoản | Thêm lúc tạo, lúc cập nhật, số lần đăng nhập sai, Khoá tạm tới khi nào |
| UC-4.8 Tạo người dùng mới | Thêm người dùng | Tên đăng nhập không trùng, không sửa về sau; họ tên, vai trò, mật khẩu ban đầu đạt yêu cầu; mang cờ bắt buộc đổi mật khẩu |
| UC-4.9 Cập nhật người dùng | Sửa họ tên, vai trò | Đổi vai trò có hiệu lực ngay với người đang đăng nhập; không hạ vai trò Admin hoạt động cuối cùng |
| UC-4.10 Khoá người dùng | Chặn đăng nhập, giữ bản ghi (Mục 2.3) | Hỏi xác nhận; người đang đăng nhập về Chưa đăng nhập ngay; không khoá Admin hoạt động cuối cùng |
| UC-4.11 Mở khoá người dùng | Cho đăng nhập lại | Mở cả Khoá tạm; đặt lại bộ đếm sai |
| UC-4.12 Đặt lại mật khẩu | Cấp lại khi người dùng quên | Không cần mật khẩu cũ; tài khoản mang cờ bắt buộc đổi mật khẩu |

![Hình 6 — UC-4.6…4.12 Quản lý người dùng](hinh/USMS_04_H6_UC46_412_Quan_ly_nguoi_dung.svg)

| Ngoại lệ | Xử lý | Bước |
| --- | --- | --- |
| Tên trùng; mật khẩu không đạt | Từ chối, báo lý do | 6 |
| Hạ vai trò, khoá Admin hoạt động cuối cùng | Từ chối | 9 |

### UC-4.13. Tự đổi mật khẩu

**Mục tiêu**: Người dùng tự đổi mật khẩu; bắt buộc ở lần đầu và sau khi Admin đặt lại. **Tác nhân**: Người dùng đã đăng nhập. **Phải đạt**: Đúng mật khẩu cũ; mật khẩu mới đạt yêu cầu, khác cũ; xong thì bỏ cờ bắt buộc đổi; nhật ký ghi lần đổi, không ghi mật khẩu. **Phục vụ**: YC-A7.

![Hình 7 — UC-4.13 Tự đổi mật khẩu](hinh/USMS_04_H7_UC413_Doi_mat_khau.svg)

| Ngoại lệ | Xử lý | Bước |
| --- | --- | --- |
| Sai mật khẩu cũ; mật khẩu mới không đạt | Từ chối, báo lý do; sai mật khẩu cũ tính vào bộ đếm sai như đăng nhập 🆕 | 3 |

### UC-4.14…UC-4.16. Bảng quyền và kiểm quyền (phục vụ YC-A7)

| Use case | Mục tiêu | Tác nhân | Phải đạt |
| --- | --- | --- | --- |
| UC-4.14 Xem bảng quyền | Thấy vai trò nào vào nhóm nào, làm thao tác quan trọng nào | Admin | Hai bảng: vai trò × nhóm chức năng (Mục 2.2), vai trò × thao tác quan trọng (phụ lục); hiện rõ ô khoá |
| UC-4.15 Cập nhật bảng quyền | Chỉnh quyền không sửa mã | Admin | Sửa trừ ô khoá (cột Viewer khoá ở Dashboard ⏳ Chờ duyệt — Điểm quyết định 11), khôi phục mặc định; hiệu lực ngay ở mọi cửa sổ; nhật ký giá trị cũ, mới |
| UC-4.16 Kiểm quyền thao tác | Service kiểm mọi lời gọi theo một căn cứ | Mọi người dùng (bị kiểm) | Mọi lời gọi qua hàm kiểm quyền chung trước khi tới phần sở hữu ⏳ Chờ duyệt — Điểm quyết định 1; việc tự động trong Service (lệnh phản ứng) chạy với danh nghĩa hệ thống, có nhật ký |

![Hình 8 — UC-4.14…4.16 Bảng quyền và kiểm quyền](hinh/USMS_04_H8_UC414_416_Phan_quyen.svg)

| Ngoại lệ | Xử lý | Bước |
| --- | --- | --- |
| Không đủ quyền | Từ chối, không thực hiện; giao diện báo; nhật ký ghi lần bị từ chối 🆕 | 3 |
| Sửa ô khoá; CSDL quan hệ lỗi | Không cho sửa ô khoá; CSDL quan hệ lỗi thì lưu bảng bị từ chối, giữ bảng cũ | 9 |

### UC-4.17, UC-4.18. Nhật ký thao tác (phục vụ YC-A7)

| Use case | Mục tiêu | Tác nhân | Phải đạt |
| --- | --- | --- | --- |
| UC-4.17 Xem nhật ký thao tác | Truy vết ai, lúc nào, làm gì, trên đối tượng nào, kết quả ra sao | Admin | Lọc theo thời gian, người, thao tác, đối tượng, kết quả; không sửa, không xoá |
| UC-4.18 Ghi nhật ký thao tác | Mọi phần ghi cùng một cách | Phần 1, 2, 3, 4 | Một cách ghi dùng chung, phần nhận lời gọi ghi; phạm vi theo *Tệp 00, Mục 5.8*, gồm thao tác đọc chủ động và xuất ra tệp ⏳ Chờ duyệt — Điểm quyết định 7 |

![Hình 9 — UC-4.17, 4.18 Nhật ký thao tác](hinh/USMS_04_H9_UC417_418_Nhat_ky_thao_tac.svg)

| Ngoại lệ | Xử lý | Bước |
| --- | --- | --- |
| CSDL quan hệ lỗi | Nhật ký vào đệm ưu tiên, ghi bù khi CSDL quan hệ sống lại (*Tệp 00, Mục 5.9*); xem nhật ký thì báo lỗi | 1, 4 |

### UC-4.19. Cấu hình trạm và tham số

**Mục tiêu**: Sửa cấu hình trạm (Mục 2.5) và tham số các phần mà không sửa mã. **Tác nhân**: Admin. **Phải đạt**: Tham số hiện theo phần, kèm đơn vị, mặc định, dải; ngoài dải bị từ chối; lưu thì có hiệu lực từ lần dùng sau; khôi phục mặc định; nhật ký giá trị cũ và mới. **Phục vụ**: YC-A7, YC-N1.

![Hình 10 — UC-4.19 Cấu hình trạm và tham số](hinh/USMS_04_H10_UC419_Cau_hinh_tram.svg)

| Ngoại lệ | Xử lý | Bước |
| --- | --- | --- |
| Ngoài dải; đổi mã trạm khi đã có tuyến 🆕 | Từ chối, báo lý do | 3 |
| Tham số cần khởi động lại Service | Lưu, báo "có hiệu lực sau khi khởi động lại" | 5 |

## 4. Kỹ thuật ở các điểm nối của module

| Điểm nối (*Tệp 00, Mục 4.1*) | Kỹ thuật | Module bảo đảm |
| --- | --- | --- |
| 8 Service (cổng giao diện) ↔ giao diện | gRPC trên named pipe (Phụ lục B) | Chỉ nhận kết nối trong máy; ảnh chụp rồi luồng thay đổi; lọc quyền lúc gửi |
| 9 Service ↔ Module AI | Tiến trình riêng, thiết kế riêng 🔲; Phần 4 khởi động, dừng | Khởi động lại có giãn cách; Module AI dừng không làm dừng Service |
| Windows ↔ Service | Dịch vụ Windows (*Tệp 00, Mục 4.2*), tài khoản dịch vụ riêng | Tự khởi động, tự khởi động lại, không bước nào cần người dùng |
| Mật khẩu | Người dùng: băm có muối 🆕; Kho dữ liệu, broker, camera: mã hoá bằng Data Protection API của Windows | Không mật khẩu dạng rõ trong Kho dữ liệu, nhật ký, tệp cấu hình |

## Phụ lục. Thao tác quan trọng mặc định 🆕

| Ai được làm | Thao tác (nhóm chức năng) |
| --- | --- |
| Giám sát viên, Admin | Ra lệnh điều khiển, chu trình nguồn, cấp nguồn; chụp, ghi media theo yêu cầu (Giám sát chi tiết) · Tạm dừng, bỏ tạm dừng (Quản lý thiết bị) · Xác nhận, đóng cảnh báo (Cảnh báo và sự kiện) · Xuất báo cáo, trích xuất dữ liệu (Báo cáo và phân tích) |
| Chỉ Admin, sửa được | Ngắt hẳn nguồn; áp, đọc lại cấu hình và luật tại chỗ; duyệt, từ chối, thu hồi thiết bị; khai, sửa, gỡ tuyến, Gateway, cụm; sửa hồ sơ Node; đặt lịch clip định kỳ của camera ⏳ Chờ duyệt — Điểm quyết định 14; xác nhận đăng danh sách đã duyệt sau phục hồi Kho dữ liệu ⏳ Chờ duyệt — Điểm quyết định 15 (Quản lý thiết bị) · Sửa loại cảnh báo, luật ngưỡng (Cảnh báo và sự kiện) |
| Chỉ Admin, khoá | Hạn giữ, sao lưu ngay, nạp danh mục; tài khoản, bảng quyền, cấu hình trạm, tham số (Quản trị hệ thống) |
