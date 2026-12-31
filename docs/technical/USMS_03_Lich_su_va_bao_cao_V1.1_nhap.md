# USMS — Tệp 03 Lịch sử và báo cáo

V1.1 — bản nháp, chờ duyệt · 15/12/2026

| Phiên bản | Trạng thái | Người duyệt | Ngày duyệt |
| --- | --- | --- | --- |
| V1.1 | Bản nháp, chờ duyệt | — | — |

Tệp nói Phần 3 ghi, đệm, tra cứu, báo cáo, bảo trì dữ liệu thế nào (UC-3.1…UC-3.7), theo *Tệp 00*, nhất là *Mục 5.4, 5.5, 5.8, 5.9, 5.10*. Không thuộc tệp: thực thể, khoá, hạn giữ (Tệp 07); tạo tệp ảnh, clip (Phần 2); màn hình (Tệp 05).

| Thuật ngữ | Nghĩa |
| --- | --- |
| Gói trích xuất | Bản chép mọi dữ liệu quanh một sự việc: bảng dữ liệu, media, tệp mô tả, tổng kiểm |

## 1. Các thành phần liên quan

### 1.1. Thành phần của module

| Thành phần | Làm gì | Không làm |
| --- | --- | --- |
| Dịch vụ lưu trữ | Ghi, đọc thực thể cho mọi phần; nơi duy nhất ghi hai CSDL; báo kết quả ghi | Suy luận nghiệp vụ, loại trùng hai kênh |
| Đệm khi Kho dữ liệu lỗi | Đệm hai lớp, có giới hạn; ghi bù khi Kho dữ liệu sống lại | Đệm trên đĩa |
| Khoảng thiếu dữ kiện | Lập khoảng thiếu quan sát, mất lịch sử, tạm dừng | Nội suy |
| Tra cứu, trích xuất | Lịch sử, đồ thị, dòng thời gian sự việc, gói trích xuất | Trả kết quả cũ khi Kho dữ liệu lỗi |
| Chỉ số, báo cáo | Tính chỉ số khi hỏi; năm báo cáo; xuất PDF, Excel | Cơ sở dữ liệu báo cáo riêng, báo cáo theo lịch |
| Bảo trì | Hạn giữ, tổng hợp, dọn ổ media, sao lưu, phục hồi, nạp danh mục | Tạo tệp media |

### 1.2. Thành phần ngoài module

| Thành phần | Module nhận | Module trả |
| --- | --- | --- |
| Phần 1 | Dữ liệu đo đã bóc tách (*Phụ lục A, Mục 5*); lịch sử trạng thái, kết nối, cờ Tạm dừng | Kết quả ghi; đề nghị lập thiết bị đầu cuối chưa có; dấu "Kho dữ liệu vừa phục hồi" |
| Phần 2 | Cảnh báo, bằng chứng, kết quả AI, mục media | Kết quả ghi; lịch sử, khoảng thiếu |
| Phần 4 | Mốc khởi động, dừng, nhịp sống cuối; tham số; nhật ký thao tác | Kết quả ghi thật (sức khoẻ Kho dữ liệu); lỗi bảo trì |
| Giao diện, qua cổng (*Phụ lục B*) | Yêu cầu tra cứu, trích xuất, báo cáo; tệp bảng mã | Kết quả, khoảng thiếu, chỉ số, tệp xuất |

Kết quả ghi một bản ghi: đã lưu · "Chưa lưu" · "Không lưu được" · bị bỏ. **Dữ liệu**: thực thể Phần 3 sở hữu và ghi hộ theo *Tệp 07, Mục 2.2*; đọc mọi cụm.

## 2. Kiến trúc

### 2.1. Kiến trúc module

![Hình 1 — Kiến trúc Phần 3 Lịch sử và báo cáo](hinh/USMS_03_H1_Kien_truc_module.svg)

Phần 3 là một cụm chức năng trong Service. Dịch vụ lưu trữ là lối duy nhất vào hai CSDL, mọi phần dùng nó để lưu dữ liệu của mình (điểm nối 10). Giao diện tới tra cứu, báo cáo qua cổng giao diện (điểm nối 8). Ghi không chờ tra cứu; hiển thị, cảnh báo không chờ ghi.

### 2.2. Kho dữ liệu

Ba thành phần và ai ghi gì: *Tệp 07, Mục 2.1*.

### 2.3. Nguyên tắc ghi

Mốc thời gian, nhãn mẫu theo *Tệp 00, Mục 5.4*; mốc lấy mẫu lưu kèm khi có ⏳ Chờ duyệt — Điểm quyết định 2. Ghi đúng như nhận: không lọc, không làm tròn; mẫu hỏng vẫn lưu; mã chưa có trong danh mục lưu thành bản ghi chưa giải mã. Dữ liệu bù của hạ tầng không tới Station ⏳ Chờ duyệt — Điểm quyết định 8.

### 2.4. Đệm khi Kho dữ liệu lỗi ⏳ Chờ duyệt — Điểm quyết định 3

Theo *Tệp 00, Mục 5.9*. CSDL quan hệ lỗi thì đệm hai lớp: **ưu tiên** (cảnh báo, lệnh, nhật ký thao tác) và **thường** (lịch sử trạng thái, kết nối, sự kiện kỹ thuật); đầy thì bỏ lớp thường trước.

### 2.5. Khoảng thiếu dữ kiện

Ba loại theo *Tệp 00, Mục 5.5*, lập ngay khi xảy ra, không suy lại lúc hỏi. Nguồn: mốc khởi động, dừng, chờ Kho dữ liệu của Service (thiếu quan sát cấp Khu vực); trạng thái Chưa biết và cờ Tạm dừng của Phần 1; bản bị bỏ khỏi đệm (mất lịch sử).

### 2.6. Chỉ số vận hành

Ba chỉ số tính trên thời gian theo dõi một đối tượng (từ lúc duyệt tới lúc thu hồi, trừ tạm dừng): **độ phủ quan sát** (phần thời gian Station biết trạng thái), **độ khả dụng** (thời gian hoạt động / thời gian biết trạng thái), **độ đầy đủ dữ liệu đo**. Thời gian không biết không tính là tốt hay hỏng; với một tuyến, báo riêng kết nối Gateway – Station và các Node. Nhóm chỉ số: cảnh báo, thiết bị, hai kênh, AI, môi trường. Xu hướng bằng so kỳ trước, xếp hạng, chuỗi theo ngày; không mô hình dự báo.

## 3. Use case và luồng

Mọi lời gọi từ giao diện qua cổng và kiểm quyền (*Tệp 00, Mục 5.8*). Khớp luồng tổng hợp (*Tệp 00, Mục 3*): Luồng 1 bước 6 và Luồng 2 bước 11 là UC-3.1; Luồng 5 là UC-3.7; Kho dữ liệu lỗi ở mọi luồng là UC-3.2.

### UC-3.1. Ghi dữ liệu đo ⏳ Chờ duyệt — Điểm quyết định 2

| Mục | Nội dung |
| --- | --- |
| Mục tiêu | Mọi dữ liệu đo nằm trong Kho dữ liệu đúng điểm đo, đúng thời điểm; thực thể phần khác ghi đúng nghĩa của phần đó |
| Tác nhân · phục vụ | Phần 1; Phần 2, 4 (ghi hộ) · YC-A5 |
| Phải đạt | Tách theo danh mục, tự lập điểm đo; ở tải gấp 10 lần (*Tệp 00, Mục 6.1*) số mẫu trong Kho dữ liệu khớp số mẫu được giao; báo kết quả ghi thật cho Phần 4 |

![Hình 2 — UC-3.1 Ghi dữ liệu đo](hinh/USMS_03_H2_UC31_Ghi_du_lieu_do.svg)

| Ngoại lệ | Xử lý | Bước |
| --- | --- | --- |
| Không có mốc lấy mẫu | Lưu mọi mẫu, nhãn "chưa rõ tuổi", theo mốc nhận | 1 |
| Mã loại chưa có trong danh mục | Lưu bản ghi chưa giải mã; phần khác của bản tin vẫn ghi | 1 |
| Kho dữ liệu lỗi | UC-3.2 | 2–4 |

### UC-3.2. Ghi khi Kho dữ liệu lỗi ⏳ Chờ duyệt — Điểm quyết định 3

| Mục | Nội dung |
| --- | --- |
| Mục tiêu | Kho dữ liệu lỗi không làm mất giám sát, cảnh báo; người trực biết gì chưa lưu; báo cáo giải thích được khoảng thiếu |
| Tác nhân · phục vụ | Service · YC-A5 |
| Phải đạt | Kho dữ liệu sống lại thì ghi bù đủ, dấu "Chưa lưu" mất; bộ nhớ không vượt giới hạn đệm; phần bị bỏ thành khoảng mất lịch sử |

![Hình 3 — UC-3.2 Ghi khi Kho dữ liệu lỗi](hinh/USMS_03_H3_UC32_Ghi_khi_Kho_du_lieu_loi.svg)

| Ngoại lệ | Xử lý | Bước |
| --- | --- | --- |
| Lớp ưu tiên đầy | Không bỏ bản đã đệm; bản mới mang "Không lưu được", vẫn xử lý; lệnh vẫn gửi | 5 |
| Khởi động khi CSDL quan hệ lỗi | Service chờ CSDL quan hệ; khoảng chờ là "Service chưa sẵn sàng" | 1–2 |
| Service dừng khi đệm còn | Số bản mất ghi nhật ký kỹ thuật, thành khoảng mất lịch sử ở lần chạy sau | — |

### UC-3.3. Tra cứu và xem lại ⏳ Chờ duyệt — Điểm quyết định 7

| Mục | Nội dung |
| --- | --- |
| Mục tiêu | Lấy lại dữ liệu đo, cảnh báo, sự kiện, lệnh, media theo tuyến, Node, loại cảm biến, loại sự kiện, thời gian |
| Tác nhân · phục vụ | Giám sát viên, Admin; Phần 2 · YC-A5 |
| Phải đạt | Lọc kết hợp theo thời gian, tuyến, Node, loại, mức, tình trạng; đồ thị giảm điểm vẫn giữ đỉnh; mở được bằng chứng, media của cảnh báo; khoảng thiếu hiện kèm lý do; đạt thời gian ở *Tệp 00, Mục 6.1* |

![Hình 4 — UC-3.3 Tra cứu và xem lại](hinh/USMS_03_H4_UC33_Tra_cuu.svg)

| Ngoại lệ | Xử lý | Bước |
| --- | --- | --- |
| Vượt hạn giữ mẫu đo | Trả mẫu tổng hợp, nói rõ | 3 |
| Kho dữ liệu lỗi | Báo lỗi, không trả kết quả cũ | 3–4 |
| Media hết hạn, mất tệp | Mục còn, hiện "đã hết hạn" hoặc "mất tệp" | 8 |

### UC-3.4. Trích xuất dữ liệu quanh một sự việc ⏳ Chờ duyệt — Điểm quyết định 7

| Mục | Nội dung |
| --- | --- |
| Mục tiêu | Từ một cảnh báo, sự kiện, hoặc Node và thời điểm, có đủ dữ liệu liên quan trên một dòng thời gian, xuất được thành gói làm bằng chứng |
| Tác nhân · phục vụ | Giám sát viên, Admin · YC-A5 |
| Phải đạt | Lấy mọi thực thể có tính thời gian quanh sự việc, gồm khoảng thiếu (*Tệp 07, Mục 4*); media theo mã sự việc (*Tệp 00, Mục 5.7*); gói có tổng kiểm |

![Hình 5 — UC-3.4 Trích xuất dữ liệu quanh một sự việc](hinh/USMS_03_H5_UC34_Trich_xuat.svg)

| Ngoại lệ | Xử lý | Bước |
| --- | --- | --- |
| Media hết hạn, mất; tổng kiểm không khớp | Không chép; tệp mô tả ghi lý do | 8 |
| Mất quyền giữa chừng | Huỷ, không trả gói | 8–10 |

### UC-3.5. Thống kê, xu hướng, báo cáo ⏳ Chờ duyệt — Điểm quyết định 7

| Mục | Nội dung |
| --- | --- |
| Mục tiêu | Biết nơi nào hay có cảnh báo, xâm nhập lúc nào, thiết bị nào hay hỏng, kênh nào đáng tin, AI đúng tới đâu, tình hình tốt lên hay xấu đi. Kỳ thiếu dữ liệu không được trông như kỳ yên ổn |
| Tác nhân · phục vụ | Giám sát viên, Admin; mọi phần (xuất bảng) · YC-A6 |
| Phải đạt | Chỉ số theo Mục 2.6, so kỳ trước, kèm độ phủ quan sát; từ con số đi tới danh sách chi tiết; kỳ ngày, tuần, tháng, quý hoặc tuỳ chọn, phạm vi trạm, tuyến, Node; năm báo cáo: cảnh báo, thiết bị (trạng thái hoạt động), xâm nhập, hai kênh, nhật ký sự kiện; PDF, Excel cùng con số với màn hình, không cần Office, không cần mạng |

![Hình 6 — UC-3.5 Thống kê, xu hướng, báo cáo](hinh/USMS_03_H6_UC35_Bao_cao.svg)

| Ngoại lệ | Xử lý | Bước |
| --- | --- | --- |
| Độ phủ hoặc số mẫu dưới ngưỡng 📐 | "Không đủ quan sát"; chỉ hiện số đếm | 5 |
| Phần không trả lời được | "Không có số liệu", không hiện số 0 | 6 |
| Mất quyền giữa lúc xuất | Huỷ | 10 |

### UC-3.6. Hạn giữ, sao lưu, phục hồi, nạp danh mục ⏳ Chờ duyệt — Điểm quyết định 14 · ⏳ Chờ duyệt — Điểm quyết định 15

| Mục | Nội dung |
| --- | --- |
| Mục tiêu | Dữ liệu lưu không lớn mãi; dữ liệu cũ xem được ở mức tổng hợp; hỏng ổ, hỏng Kho dữ liệu thì dựng lại được; hạ tầng thêm mã thì Station nhận bằng nạp danh mục |
| Tác nhân · phục vụ | Service (theo lịch); Admin · YC-A5 |
| Phải đạt | Hạn giữ theo *Tệp 07, Mục 5*, không chặn ghi; nén mẫu đo đủ tuổi 📐; tệp gắn sự việc xoá sau cùng; sao lưu hai CSDL mỗi ngày sang ổ khác, phục hồi thử được; sau phục hồi mang dấu "Kho dữ liệu vừa phục hồi" (*Tệp 00, Mục 5.6*); nạp bảng mã có số phiên bản, giải mã lại bản ghi chưa giải mã; cài bản mới thì nâng cấp cấu trúc CSDL, giữ dữ liệu |

![Hình 7 — UC-3.6 Hạn giữ, sao lưu, phục hồi, nạp danh mục](hinh/USMS_03_H7_UC36_Bao_tri.svg)

| Ngoại lệ | Xử lý | Bước |
| --- | --- | --- |
| Bảo trì lỗi lặp; quá hạn chưa có bản sao lưu | Một cảnh báo Hệ thống trạm | 1–4 |
| Dọn xong vẫn thiếu chỗ | Ngừng ảnh, clip định kỳ; clip sự việc vẫn ghi khi còn chỗ | 2 |
| Kho dữ liệu vừa phục hồi | Phần 1 không đăng danh sách đã duyệt tới khi Admin đối chiếu, xác nhận | 7 |
| Bảng mã đổi cấu trúc hay đơn vị của mã đã có | Từ chối cả tệp | 9 |

### UC-3.7. Lập khoảng thiếu dữ kiện ⏳ Chờ duyệt — Điểm quyết định 1

| Mục | Nội dung |
| --- | --- |
| Mục tiêu | Mọi khoảng không quan sát được, không lưu được hoặc tạm dừng đều có bản ghi, để tra cứu, báo cáo đứt đúng chỗ và chỉ số không coi thời gian không biết là tốt |
| Tác nhân · phục vụ | Service · YC-A5, YC-A6 |
| Phải đạt | Lập từ ba nguồn ở Mục 2.5 ngay khi xảy ra; khoảng "Service dừng" lập ở lần khởi động sau, từ nhịp sống cuối của lần chạy trước |

![Hình 8 — UC-3.7 Lập khoảng thiếu dữ kiện](hinh/USMS_03_H8_UC37_Khoang_thieu.svg)

| Ngoại lệ | Xử lý | Bước |
| --- | --- | --- |
| Service dừng bất thường | Khoảng "Service dừng" bắt đầu từ nhịp sống cuối; khoảng đang mở đóng tại đó | 1 |
| Kho dữ liệu lỗi khi ghi khoảng | Khoảng vào đệm (UC-3.2) | 5 |

## 4. Kỹ thuật ở các điểm nối của module

| Điểm nối | Kỹ thuật | Module bảo đảm | Chi tiết |
| --- | --- | --- | --- |
| 10 Service ↔ hai CSDL, qua dịch vụ lưu trữ; sao lưu ra ổ thứ hai | SQL Server; PostgreSQL + TimescaleDB 🆕 | Một nơi ghi; bên ghi không chờ CSDL; ghi bù đúng mốc ban đầu | Tệp 07 |
| 10 Service ↔ dữ liệu đa phương tiện | Thư mục trên ổ; tổng kiểm | Chỉ dọn tệp, đổi tình trạng mục media | Tệp 07 |
| 8 Giao diện ↔ tra cứu, báo cáo | gRPC trên named pipe, qua cổng | Lọc theo quyền; trả theo trang | Phụ lục B |

---

*USMS — Tệp 03 Lịch sử và báo cáo, V1.1 — bản nháp, chờ duyệt*
