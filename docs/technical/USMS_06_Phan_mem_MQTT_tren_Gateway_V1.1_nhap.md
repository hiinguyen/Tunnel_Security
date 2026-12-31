# USMS — Tệp 06 Phần mềm MQTT trên Gateway

V1.1 — bản nháp, chờ duyệt · 15/12/2026

| Phiên bản | Trạng thái | Người duyệt | Ngày duyệt |
| --- | --- | --- | --- |
| V1.1 | Bản nháp, chờ duyệt | — | — |

Phần MQTT trên Pi Gateway, theo *Tệp 00*: làm gì giữa truyền thông tuyến và Station, GI phải chở gì. Bản tin MQTT ở *Phụ lục A*; truyền thông tuyến, LAN, RS485, M1, M2, Pi Node chỉ có yêu cầu ở *Phụ lục D*; video không qua Gateway (*Phụ lục C*); lệnh quảng bá tới mọi Node của tuyến không thuộc V1.

| Thuật ngữ | Nghĩa |
| --- | --- |
| Bản ghi | Một đơn vị dữ liệu của Node (đo, trạng thái khối, sự kiện, cảnh báo Edge AI) truyền thông tuyến đã bóc tách và giao qua GI |
| Bảng mã | Danh mục mã loại dữ liệu, sự kiện, trạng thái, lệnh, cấu hình của đội nhúng, có số phiên bản, nạp được |
| Sự thật kết nối | Điều Gateway thấy về kênh của từng Node mà Station không tự thấy |
| Dữ liệu bù | Dữ liệu Node tự đệm khi mất đường, Gateway kéo về sau |
| `boot`, `seq` | Số lần khởi động phần MQTT (lưu bền); bộ đếm bản tin chiều lên, về 0 khi `boot` tăng (*Phụ lục A, Mục 4*) |

## 1. Các thành phần liên quan

### 1.1. Thành phần của module

| Nhóm chức năng | Làm gì | Không làm |
| --- | --- | --- |
| Cửa MQTT | Mọi trao đổi với Station: kết nối, LWT, bản tin giữ lại, gộp dữ liệu định kỳ, nối lại giãn cách (*Phụ lục A, Mục 2–4, 9*) | Xếp hàng bản tin khi mất broker |
| Chuyển đổi theo bảng mã | Đóng gói bản ghi lên, phân giải lệnh xuống bằng cùng một bảng mã; không đổi được thì gửi dạng thô hoặc từ chối, kèm lý do | Đọc gói trên LAN, RS485 |
| Theo dõi | Lệnh (loại trùng, trạng thái, số lần đã gửi); danh sách đã duyệt mới nhất; yêu cầu gia nhập chờ quyết định; dữ kiện Gateway, sự thật kết nối, chỉ số hai kênh | Kết luận trạng thái Node, tuyến; tự duyệt Node |
| Cửa GI | Mọi trao đổi với truyền thông tuyến; mọi phụ thuộc vào cách đội nhúng làm nằm gọn ở đây; báo GI lỗi | Loại trùng hai kênh; chọn đường |
| Lưu bền | Số lần khởi động, danh sách đã duyệt, yêu cầu gia nhập chờ gửi, trạng thái lệnh còn hạn | Lưu dữ liệu đo, sự kiện |

Đổi bảng mã không sửa mã nguồn; định dạng gói của Node đổi không chạm Station.

### 1.2. Thành phần ngoài module

| Thành phần | Module nhận | Module trả |
| --- | --- | --- |
| Truyền thông tuyến (đội nhúng), qua GI | Nội dung chiều lên ở Mục 2.2. Truyền thông tuyến loại trùng hai kênh, chọn đường và gửi lại lệnh trong hạn, chặn Node chưa duyệt, điều khiển kênh nguồn (*Phụ lục D, Mục 1*) | Dữ liệu điều khiển đã phân giải; danh sách đã duyệt kèm `rev` |
| Service trên Station, qua broker | Lệnh, cấu hình; danh sách đã duyệt | Dữ liệu, sự kiện, dạng thô; trạng thái Gateway, kết nối, chỉ số hai kênh; yêu cầu gia nhập; trạng thái lệnh (*Phụ lục A, Mục 5–8*) |
| Đội nhúng; người vận hành Gateway | Bảng mã; cấu hình | Nhật ký, bộ đếm |

## 2. Kiến trúc

### 2.1. Kiến trúc module

![Hình 1 — Kiến trúc phần MQTT trên Pi Gateway](hinh/USMS_06_H1_Kien_truc_module.svg)

Phần MQTT là **một chương trình** trên Pi Gateway, viết bằng ngôn ngữ bên viết chọn (đội ta hoặc đội khác), chỉ buộc nói với broker theo *Phụ lục A*; giữa **GI** (điểm nối 5) và **MQTT** (điểm nối 6), tự chạy không cần người; trong mọi luồng là một thực thể. Các ô trong khung là nhóm chức năng (Mục 1.1). Điểm nối 1–4 thuộc đội nhúng, vẽ để định vị.

### 2.2. GI chở gì

**Lên**: bản ghi, mỗi bản ghi một lần (Node, khối, loại, giá trị, lúc và kênh đến trước, mức ưu tiên, mốc lấy mẫu tại nguồn nếu có, dấu dữ liệu bù); kết quả lệnh (trạng thái, số lần đã gửi, kết quả từng tham số); yêu cầu gia nhập; sự thật kết nối, tình trạng M2, chỉ số hai kênh, `rev` danh sách đang áp, trạng thái kênh nguồn. **Xuống**: dữ liệu điều khiển (lệnh, cấu hình, lệnh nguồn); toàn bộ danh sách đã duyệt kèm `rev`. Dạng, cách gọi chốt cùng đội nhúng 🔲.

### 2.3. Nguyên tắc riêng

Ngoài *Tệp 00, Mục 5.1*: **một bản ghi, một mục** trên MQTT, không nhân bản; **gộp định kỳ, sự kiện đi ngay** (gộp tối đa 100 ms 📐); **gửi xong là bỏ**, chỉ giữ yêu cầu gia nhập và trạng thái lệnh còn hạn; **mỗi nhánh bỏ có bộ đếm**; **không kết luận**: chuyển nguyên dữ kiện, không suy trạng thái Node, tuyến.

## 3. Use case và luồng

Hình chi tiết hoá phần Gateway của Luồng 1–5 (*Tệp 00, Mục 3*); cột Phần MQTT là cả chương trình.

### UC-6.1. Thu thập dữ liệu hai kênh lên Station

| Mục | Nội dung |
| --- | --- |
| Mục tiêu | Bản ghi do Node sinh tới Station không quá một lần, trong vài giây, kể cả khi hỏng một kênh; phần bị bỏ được đếm |
| Tác nhân | Node (mạch Nhúng, Pi Node), qua truyền thông tuyến |
| Phải đạt | Mỗi bản ghi thành đúng một mục trong `data` hoặc `event` (*Phụ lục A, Mục 5*); một gói gom dữ liệu của nhiều Node, gộp ngắn rồi gửi, ít gói nhất; mốc lấy mẫu tại nguồn có thì chuyển lên; bản ghi không đóng gói được lên dạng thô kèm lý do, có giới hạn lưu lượng 📐 |
| Phục vụ | YC-A2, YC-N2, YC-N3. Chờ quyết: mốc lấy mẫu ⏳ Chờ duyệt — Điểm quyết định 2; dữ liệu bù ⏳ Chờ duyệt — Điểm quyết định 8; mất MQTT ở Station ⏳ Chờ duyệt — Điểm quyết định 9 |

![Hình 2 — UC-6.1 Thu thập dữ liệu hai kênh](hinh/USMS_06_H2_UC61_Thu_thap_du_lieu.svg)

| Ngoại lệ | Xử lý | Bước |
| --- | --- | --- |
| Node chưa duyệt; bản ghi mang dấu dữ liệu bù | Bỏ, đếm; không lên `data`, `event` | 2 |
| Không có mốc lấy mẫu tại nguồn | Bỏ khoá `ts_src`; Station hiểu là chưa rõ tuổi | 2 |
| Mất broker (Gateway hoặc Station) | Bỏ dữ liệu của khoảng đó, đếm; Station thấy một sự cố cho cả tuyến hoặc cả khu vực (UC-6.4) | 4–6 |

### UC-6.2. Đưa lệnh và cấu hình xuống khối đích

| Mục | Nội dung |
| --- | --- |
| Mục tiêu | Lệnh của Station tới khối đích qua đường còn tới được, thực thi không quá một lần, Station biết kết quả |
| Tác nhân | Service trên Station (thay người trực, phản ứng tự động, áp cấu hình) |
| Phải đạt | Kiểm mã lệnh đã gặp, cấu trúc, Node đã duyệt, mã có trong bảng mã, thời hạn; phân giải đúng Node, đúng khối; báo trạng thái lệnh theo *Phụ lục A, Mục 8*, hết hạn mang đúng số lần đã gửi; không xếp hàng lệnh chờ đường, không tự gửi lại; cấu hình và lệnh nguồn (tới kênh nguồn tại Gateway, chỉ cần Node đã duyệt) đi như lệnh |
| Phục vụ | YC-A4, YC-N3. Chờ quyết: lệnh nguồn, kết quả từng tham số ⏳ Chờ duyệt — Điểm quyết định 12 |

![Hình 3 — UC-6.2 Đưa lệnh và cấu hình xuống](hinh/USMS_06_H3_UC62_Dua_lenh_xuong.svg)

| Ngoại lệ | Xử lý | Bước |
| --- | --- | --- |
| Mã lệnh đã gặp trong 120 s 📐 | Đăng lại trạng thái cuối, không giao lại xuống | 2 |
| Sai cấu trúc, Node chưa duyệt, mã không có trong bảng mã, chưa hỗ trợ lệnh nguồn; quá hạn trước khi giao | `REJECTED` / `UNSUPPORTED` kèm lý do; `EXPIRED` với số lần đã gửi 0 | 2 |
| Không còn đường; khối đích báo lỗi; cấu hình áp được một phần | `UNREACHABLE`; `FAILED` kèm mã, không bao giờ `DONE` | 5–10 |
| Gián đoạn, hết lượt, quá hạn khi chờ phản hồi; mất broker khi lệnh đang chạy | `INTERRUPTED`, `TIMEOUT`, `EXPIRED`, không thực thi lại; giữ `cmd/state` còn hạn, gửi khi nối lại | 7–10 |

### UC-6.3. Gia nhập thiết bị

| Mục | Nội dung |
| --- | --- |
| Mục tiêu | Chỉ Node đã duyệt gửi dữ liệu và nhận lệnh; Station biết quyết định đã có hiệu lực ở Gateway chưa |
| Tác nhân | Pi Node; Admin (qua Station) |
| Phải đạt | Chuyển lên yêu cầu gia nhập của Node lạ kèm mã phần cứng, gửi lại mỗi lần nối broker tới khi có quyết định; nhận danh sách, bỏ bản `rev` không lớn hơn bản đang giữ, lưu bền, giao toàn bộ qua GI; báo `rev` truyền thông tuyến đang áp (không phải `rev` đã nhận), đăng ngay khi đổi |
| Phục vụ | YC-A1. Chờ quyết: `rev` đang áp ⏳ Chờ duyệt — Điểm quyết định 2; một mã phần cứng ⏳ Chờ duyệt — Điểm quyết định 10 |

![Hình 4 — UC-6.3 Gia nhập thiết bị](hinh/USMS_06_H4_UC63_Gia_nhap.svg)

| Ngoại lệ | Xử lý | Bước |
| --- | --- | --- |
| Hạ tầng chỉ có một mã phần cứng; M1 hỏng | Dùng một mã, mã thứ hai để rỗng | 1, 5 |
| Mất broker; phần MQTT khởi động lại | Yêu cầu được giữ, gửi khi nối lại; giao lại danh sách đã lưu, không chờ broker | 4, 5, 8 |
| Truyền thông tuyến chưa báo `rev` đang áp | Không có `reg_rev`; Station dừng ở "Chờ xác nhận áp" | 10, 11 |

### UC-6.4. Báo sự thật kết nối và đo hai kênh

| Mục | Nội dung |
| --- | --- |
| Mục tiêu | Station biết điều chỉ Gateway thấy về kênh của từng Node; có số liệu so sánh hai kênh; biết khi chính Gateway mất, nối lại, khởi động lại |
| Tác nhân | Gateway (truyền thông tuyến, phần MQTT) |
| Phải đạt | Đăng `status`, `link` khi đổi, theo chu kỳ 📐 và toàn bộ sau mỗi lần nối broker; đăng `linkstats` do truyền thông tuyến tính, chỉ số quyết định là tỉ lệ bản ghi chỉ đến qua một kênh khi kênh kia vẫn lên; chuyển nguyên, không suy trạng thái; tắt có kiểm soát thì tự đăng `offline` |
| Phục vụ | YC-A1, YC-N3. Chờ quyết: kênh nguồn, `rev` đang áp ⏳ Chờ duyệt — Điểm quyết định 2; tiêu chí mất kết nối ⏳ Chờ duyệt — Điểm quyết định 9 |

![Hình 5 — UC-6.4 Báo sự thật kết nối](hinh/USMS_06_H5_UC64_Su_that_ket_noi.svg)

| Ngoại lệ | Xử lý | Bước |
| --- | --- | --- |
| Truyền thông tuyến chưa biết kênh của một Node; M2 hỏng | Báo không xác định, không đoán; RS485 cả tuyến `unknown` | 1, 2 |
| Mất broker; nối lại | Bỏ bản tin đang chờ, trừ `join`, `cmd/state` còn hạn, broker phát LWT; nối lại giãn cách, đăng `status`, `link` mọi Node, `join` đang chờ | 5–7 |
| GI lỗi, MQTT còn | `status` mang GI lỗi; `link` còn đăng chỉ là tham chiếu; GI về thì đăng lại đủ | 8 |
| Phần MQTT khởi động lại | `boot` tăng trước bản tin đầu, `seq` về 0; giao lại danh sách đã lưu | 9, 10 |

## 4. Kỹ thuật ở các điểm nối của module

| Điểm nối (*Tệp 00, Mục 4.1*) | Kỹ thuật | Module bảo đảm | Chi tiết |
| --- | --- | --- | --- |
| 5 GI | Chốt cùng đội nhúng 🔲 | Mỗi bản ghi nhận một lần; phụ thuộc đội nhúng nằm gọn trong Cửa GI | Mục 2.2 |
| 6 MQTT | MQTT v5; cấu trúc gói theo *Phụ lục A*; phiên bền, LWT, nối lại giãn cách | Sự kiện đi ngay; không gửi bù; lệnh thực thi không quá một lần | *Phụ lục A* |

---

*USMS — Tệp 06 Phần mềm MQTT trên Gateway, V1.1 — bản nháp, chờ duyệt*
