# USMS — Tệp 07 Thiết kế cơ sở dữ liệu

V1.1 — bản nháp, chờ duyệt · 15/12/2026

| Phiên bản | Trạng thái | Người duyệt | Ngày duyệt |
| --- | --- | --- | --- |
| V1.1 | Bản nháp, chờ duyệt | — | — |

Tệp nói Station lưu gì, ở đâu, ai ghi; thực thể, khoá, quan hệ, hạn giữ; mỗi luồng ghi, đọc gì, theo *Tệp 00*, nhất là *Mục 3, 4.1 (điểm nối 10), 5*. Không thuộc tệp: lược đồ vật lý; quy tắc nghiệp vụ trên dữ liệu (tệp của phần sở hữu); dữ liệu chỉ nằm trong bộ nhớ Service.

| Thuật ngữ | Nghĩa |
| --- | --- |
| Phần sở hữu nghĩa | Phần định nghĩa nghĩa của thực thể và là phần ghi nó, qua dịch vụ lưu trữ của Phần 3 |
| Bảng mã | Tệp mã số và cấu trúc dữ liệu của hạ tầng, có số phiên bản; nguồn nạp danh mục |
| Điểm đo | Thiết bị đầu cuối × đại lượng (× chỉ số phụ, ví dụ nhánh nguồn); đơn vị lưu của dữ liệu đo |
| Mẫu tổng hợp | Nhỏ nhất, lớn nhất, trung bình, số mẫu của một điểm đo trong một giờ 📐 |
| Bản ghi chưa giải mã | Bản ghi có mã loại chưa có trong danh mục, lưu nguyên để giải mã lại |
| Gói lạ | Gói không bóc tách được, lưu nguyên kèm lý do |
| Đối tượng theo cấp | Khu vực, tuyến, Node, khối, thiết bị đầu cuối hoặc nguồn; thực thể trỏ nó ghi cả cấp và khoá |
| Danh bạ luồng | Thông tin nối tới camera của Node: địa chỉ, đường dẫn luồng, ảnh tĩnh, tài khoản camera |
| Nơi lưu media | Một thư mục gốc trên ổ media; tệp được trỏ bằng nơi lưu và đường dẫn tương đối |
| Tổng kiểm | Giá trị băm nội dung tệp, tính lúc ghi, để phát hiện tệp hỏng hoặc bị sửa |

## 1. Phạm vi và nguyên tắc

Mô hình logic của CSDL quan hệ, CSDL timeseries và siêu dữ liệu media trên PC Station. Phần 3 giữ mô hình; mỗi phần giữ nghĩa thực thể mình sở hữu. Phục vụ YC-A5; nền dữ liệu cho YC-A1, A3, A4, A6, A7.

| Nguyên tắc | Nội dung |
| --- | --- |
| Một mô hình, hai CSDL | CSDL timeseries chỉ chứa dữ liệu đến liên tục, khối lượng lớn (cụm C); còn lại ở CSDL quan hệ. Hai CSDL chỉ nối bằng khoá, không ràng buộc chéo |
| Danh mục điều khiển cấu trúc | Thêm loại cảm biến, đại lượng, sự kiện, tham số, lệnh là thêm dòng danh mục, không sửa cấu trúc CSDL (*Tệp 00, Mục 5.10*). Mã đã có không đổi cấu trúc, đơn vị; mã ngừng dùng vẫn giữ để đọc dữ liệu cũ, không cấp lại |
| Mẫu đo dạng hẹp | Mọi giá trị vô hướng lưu một dạng: điểm đo, thời điểm, giá trị, nhãn mẫu. Chỉ radar có thực thể riêng |
| Khoá do Station cấp | Số tuyến, số hiệu Node, mã phần cứng là thuộc tính, không làm khoá. Thay mạch hay lắp sang tuyến khác là Node mới |
| Hai mốc thời gian | Mốc nhận luôn có; mốc lấy mẫu lưu kèm khi có (*Tệp 00, Mục 5.4*) ⏳ Chờ duyệt — Điểm quyết định 2 |
| Media trên đĩa | CSDL quan hệ giữ siêu dữ liệu; tệp hình nằm ở dữ liệu đa phương tiện. Tệp hết hạn hay mất thì siêu dữ liệu vẫn giữ |
| Trích theo đối tượng, thời gian, mã sự việc | Mọi thực thể có tính thời gian mang đối tượng theo cấp và mốc nhận; media, kết quả AI, lệnh phản ứng gắn sự việc bằng mã sự việc (*Tệp 00, Mục 5.7*) |

## 2. Kiến trúc dữ liệu

### 2.1. Kho dữ liệu: ba thành phần, một lối ghi

![Hình 1 — Kiến trúc dữ liệu của Station](hinh/USMS_07_H1_Kien_truc_du_lieu.svg)

Mọi phần lưu thực thể mình sở hữu qua **dịch vụ lưu trữ của Phần 3**, lối duy nhất vào hai CSDL (điểm nối 10). Riêng tệp ảnh, clip do phần video của Phần 2 ghi thẳng vào dữ liệu đa phương tiện; siêu dữ liệu vẫn qua Phần 3. Kho dữ liệu lỗi theo *Tệp 00, Mục 5.9*.

| Thành phần của Kho dữ liệu | Chứa | Ai ghi |
| --- | --- | --- |
| CSDL quan hệ (SQL Server) | Cụm A, B, D, E, F; siêu dữ liệu cụm G | Phần 3, cho phần sở hữu |
| CSDL timeseries (PostgreSQL + TimescaleDB 🆕) | Cụm C | Phần 3 |
| Dữ liệu đa phương tiện (trên ổ media) | Tệp ảnh, clip, khung AI, gói trích xuất | Phần 2 (ảnh, clip); Phần 3 (gói trích xuất, dọn theo hạn) |

### 2.2. Các cụm dữ liệu, phần sở hữu nghĩa, nơi lưu

![Hình 2 — Mô hình dữ liệu của Station](hinh/USMS_07_H2_Mo_hinh_du_lieu.svg)

*Hình 2 — Bảy cụm và phần sở hữu nghĩa; mũi tên đi từ thực thể mang khoá tới thực thể được trỏ; nét đứt là khoá nối hai CSDL hoặc đường dẫn tới tệp. Không phải lược đồ bảng.*

| Cụm | Thực thể | Phần sở hữu nghĩa |
| --- | --- | --- |
| A Danh mục | Phiên bản bảng mã; loại thiết bị; đại lượng; nghĩa mã; loại sự kiện; tham số thiết bị; loại lệnh | Phần 3 giữ cấu trúc, nạp bảng mã; lệnh, tham số: Phần 1; loại sự kiện: Phần 2 |
| B Hiện trường | Station; tuyến; Gateway; cụm giám sát; Node; khối; thiết bị đầu cuối; điểm đo | Phần 1; Station: Phần 4; điểm đo: Phần 3 |
| C Dữ liệu đo | Mẫu đo; mẫu tổng hợp; khung, đối tượng radar; bản ghi chưa giải mã; gói lạ; chỉ số hai kênh | Phần 3 |
| D Trạng thái, kết nối, cấu hình | Lịch sử trạng thái; lịch sử kết nối; hồ sơ cấu hình; yêu cầu gia nhập; luật trạng thái | Phần 1 |
| E Sự cố, điều khiển | Sự kiện; loại cảnh báo; luật ngưỡng; cảnh báo; bằng chứng; kết quả AI · lệnh; diễn biến lệnh; kết quả từng phần | Phần 2 · lệnh: Phần 1 |
| F Người dùng, hệ thống | Người dùng; vai trò; nhóm chức năng, thao tác quan trọng; bảng phân quyền; nhật ký thao tác; tham số hệ thống · khoảng thiếu dữ kiện; nhật ký bảo trì; bản sao lưu; gói trích xuất; định nghĩa báo cáo | Phần 4 · Phần 3 |
| G Media | Nơi lưu media · phiên luồng; mục media; liên kết media – sự việc | Phần 3 · Phần 2 (Video) |

## 3. Thực thể từng cụm

Mục này chỉ nêu quan hệ trong cụm và thuộc tính mang quyết định thiết kế; quan hệ giữa các cụm ở Mục 4.

### 3.1. Cụm A — Danh mục

Loại thiết bị 1–n Đại lượng 1–n Nghĩa mã; Loại thiết bị 1–n Loại lệnh. Mọi dòng danh mục ghi phiên bản bảng mã có từ, ngừng dùng từ; loại do Station đặt (như camera) không có mã hạ tầng.

### 3.2. Cụm B — Hiện trường

Station 1–n Tuyến 1–n Node; tuyến có nhiều Gateway theo thời gian, một đang dùng; Node, Gateway 1–n Khối; Node 1–n Thiết bị đầu cuối 1–n Điểm đo; Cụm giám sát 0..1–n Node. Số hiệu Node do Station cấp, không dùng lại; Node ở một tuyến suốt đời. Thiết bị đầu cuối duy nhất theo Node, loại, số thứ tự; thiết bị đầu cuối, điểm đo tự lập khi có dữ liệu đầu.

Tuyến giữ `rev` đã đăng, `rev` đang áp ⏳ Chờ duyệt — Điểm quyết định 2 và dấu "chờ đối chiếu sau phục hồi" ⏳ Chờ duyệt — Điểm quyết định 15. Khối giữ mã phần cứng; chỉ có một mã cho cả Node thì mã ở Node ⏳ Chờ duyệt — Điểm quyết định 10. Node giữ danh bạ luồng, lịch clip định kỳ ⏳ Chờ duyệt — Điểm quyết định 14.

### 3.3. Cụm C — Dữ liệu đo

Mẫu đo, mẫu tổng hợp trỏ điểm đo; có mốc lấy mẫu thì mỗi mốc một mẫu. Khung radar (chỉ khung có đối tượng) 1–n Đối tượng radar. Bản ghi chưa giải mã, gói lạ lưu nguyên. Dữ liệu bù của hạ tầng không vào mô hình ⏳ Chờ duyệt — Điểm quyết định 8.

### 3.4. Cụm D — Trạng thái, kết nối, cấu hình

Lịch sử trạng thái ghi cấp, trạng thái cũ, mới (*Tệp 00, Mục 5.2*) ⏳ Chờ duyệt — Điểm quyết định 1, lý do, cờ Tạm dừng; cấp nguồn gồm kênh nguồn tại Gateway ⏳ Chờ duyệt — Điểm quyết định 2. Hồ sơ cấu hình giữ mọi phiên bản giá trị đã xác nhận; giá trị mong muốn nằm ở lệnh đang chờ; theo từng tham số khi hai đầu hỗ trợ ⏳ Chờ duyệt — Điểm quyết định 12. Yêu cầu gia nhập ghi mã phần cứng, lý do, kết cục.

### 3.5. Cụm E — Sự cố, điều khiển

Loại cảnh báo 1–n Luật ngưỡng, Cảnh báo. Cảnh báo mang mã sự việc, 1–n Bằng chứng; mỗi bằng chứng trỏ đúng một sự kiện, kết quả AI, lệnh phản ứng hoặc khoảng dữ liệu đo. Sự kiện 0..1 Cảnh báo đã gộp vào. Lệnh 1–n Diễn biến lệnh, 0–n Kết quả từng phần ⏳ Chờ duyệt — Điểm quyết định 12; lệnh ghi nguồn gốc (người · phản ứng · áp cấu hình) và kết cục (*Tệp 00, Mục 5.6*).

### 3.6. Cụm F — Người dùng, hệ thống

Người dùng n–1 Vai trò; bảng phân quyền là vai trò × nhóm chức năng và vai trò × thao tác quan trọng. Nhật ký thao tác trỏ người dùng và đối tượng bất kỳ. Tham số hệ thống gồm mọi ngưỡng, chu kỳ, hạn giữ. Phần 3 giữ khoảng thiếu dữ kiện (*Tệp 00, Mục 5.5*), nhật ký bảo trì, bản sao lưu, gói trích xuất, định nghĩa báo cáo.

### 3.7. Cụm G — Media

Nơi lưu media 1–n Mục media; Phiên luồng 1–n Mục media; lý do mở phiên luồng gồm clip định kỳ ⏳ Chờ duyệt — Điểm quyết định 14. Liên kết media – sự việc nối mục media với mã sự việc, nhiều–nhiều, chỉ phần Video ghi. Phần 3 chỉ đổi tình trạng mục media sang "đã hết hạn", "mất tệp".

## 4. Quan hệ chính

Cụm B là trung tâm. Cột "Từ" mang khoá của cột "Tới"; quan hệ nối hai CSDL chỉ là khoá.

| Từ | Tới |
| --- | --- |
| C Mẫu đo, mẫu tổng hợp | B Điểm đo (nối hai CSDL) |
| C Khung radar, bản ghi chưa giải mã, gói lạ, chỉ số hai kênh | B Node, thiết bị đầu cuối hoặc Gateway |
| B Thiết bị đầu cuối, điểm đo | A Loại thiết bị, đại lượng |
| D Lịch sử trạng thái, kết nối; E Cảnh báo; F Khoảng thiếu dữ kiện | B Đối tượng theo cấp |
| D Hồ sơ cấu hình | B Khối hoặc Gateway; A Tham số thiết bị; E Lệnh đã áp |
| E Sự kiện, lệnh | B Node hoặc đích theo cấp; A Loại sự kiện, loại lệnh; F Người ra lệnh |
| G Liên kết media – sự việc; E Kết quả AI, lệnh phản ứng; F Gói trích xuất | E Cảnh báo hoặc sự kiện, theo mã sự việc |
| F Nhật ký thao tác | Mọi cụm, bằng loại và khoá đối tượng |

Trích xuất quanh một sự việc lấy mọi thực thể có tính thời gian theo đối tượng và khoảng thời gian, cộng các thực thể trỏ cùng mã sự việc.

## 5. Hạn giữ, khối lượng

Mọi hạn giữ là tham số 📐, Admin đổi được; Phần 3 thực hiện, sao lưu hai CSDL (UC-3.6); tệp media không sao lưu.

| Dữ liệu | Hạn giữ 📐 |
| --- | --- |
| Mẫu đo | 90 ngày |
| Khung, đối tượng radar; bản ghi chưa giải mã | 90 ngày |
| Mẫu tổng hợp; khoảng thiếu dữ kiện | 2 năm |
| Gói lạ | 7 ngày |
| Chỉ số hai kênh; lịch sử trạng thái, kết nối; nhật ký bảo trì; phiên luồng không gắn sự việc | 1 năm |
| Cụm E; nhật ký thao tác; phiên luồng gắn sự việc; siêu dữ liệu media, gói trích xuất; cụm A, B; phần còn lại của D, F | Không tự xoá; thu hồi, ngừng dùng chỉ đánh dấu |
| Tệp ảnh, clip gắn sự việc hoặc theo yêu cầu | 90 ngày |
| Tệp khung AI không gắn sự việc; tệp gói trích xuất | 30 ngày |
| Tệp ảnh định kỳ; tệp clip định kỳ ⏳ Chờ duyệt — Điểm quyết định 14 | 7 ngày |

**Khối lượng 📐**: 15 Node khoảng 1.000 mẫu mỗi giây; số thật đo khi chạy thử (*Phụ lục D, Mục 5*).

## 6. Luồng dữ liệu

| Luồng, use case | Ghi (phần sở hữu) | Đọc |
| --- | --- | --- |
| Luồng 1 Dữ liệu lên | C (Phần 3); B Thiết bị đầu cuối, điểm đo tự lập; D Lịch sử trạng thái, kết nối (Phần 1) | A để giải mã; B |
| Luồng 2 Cảnh báo | E Sự kiện, cảnh báo, bằng chứng, kết quả AI; G và tệp (Phần 2); F Nhật ký thao tác | E Loại cảnh báo, luật ngưỡng; B Danh bạ luồng; C làm bằng chứng |
| Luồng 3 Ra lệnh, cấu hình | E Lệnh và diễn biến; D Hồ sơ cấu hình (Phần 1); F Nhật ký thao tác | A Loại lệnh, tham số; B; D |
| Luồng 4 Gia nhập | D Yêu cầu gia nhập; B Node, khối, `rev` của tuyến (Phần 1); F Nhật ký thao tác | B Tuyến, khối |
| Luồng 5 Mất kết nối | D (Phần 1); E Cảnh báo (Phần 2); F Khoảng thiếu dữ kiện (Phần 3) | B; mốc khởi động, dừng của Phần 4 |
| UC-1.7 Danh mục thiết bị | B Tuyến, Gateway, cụm, hồ sơ Node, danh bạ luồng (Phần 1); F Nhật ký thao tác | B |
| UC-3.3…3.5 Tra cứu, trích xuất, báo cáo | F Gói trích xuất, định nghĩa báo cáo (Phần 3) | Mọi cụm theo đối tượng, thời gian, mã sự việc |
| UC-3.6 Hạn giữ, sao lưu, nạp danh mục | A; F Nhật ký bảo trì, bản sao lưu; G tình trạng mục media (Phần 3) | Mọi cụm theo hạn giữ |
| UC-4.4…4.19 Người dùng, quản trị | F; B Station (Phần 4) | F, nạp vào bộ nhớ khi khởi động |

## 7. Kỹ thuật ở điểm nối 10

| Hạng mục | Kỹ thuật | Bảo đảm |
| --- | --- | --- |
| CSDL quan hệ | SQL Server (*Tệp 00, Mục 4.2*) | Mỗi thao tác của phần sở hữu là một giao dịch; ràng buộc khoá trong CSDL |
| CSDL timeseries | PostgreSQL + TimescaleDB 🆕 | Thời gian tra cứu theo *Tệp 00, Mục 6.1* |
| Dữ liệu đa phương tiện | Thư mục gốc trên ổ media | Tổng kiểm tính lúc ghi; chuyển ổ chỉ sửa nơi lưu media |
| Bí mật | Băm mật khẩu người dùng; mã hoá mật khẩu camera, tham số bí mật | Không bí mật dạng rõ trong Kho dữ liệu |
| Sao lưu | Công cụ sẵn có của từng hệ quản trị 🆕 | Phục hồi thử được; sau phục hồi tuyến chờ đối chiếu (Mục 3.2) ⏳ Chờ duyệt — Điểm quyết định 15 |

---

*USMS — Tệp 07 Thiết kế cơ sở dữ liệu, V1.1 — bản nháp, chờ duyệt*
