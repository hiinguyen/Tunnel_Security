# USMS — Phụ lục D Yêu cầu gửi bên ngoài

V1.1 — bản nháp, chờ duyệt · 15/12/2026

| Phiên bản | Trạng thái | Người duyệt | Ngày duyệt |
| --- | --- | --- | --- |
| V1.1 | Bản nháp, chờ duyệt | — | — |

**Người đọc**: đội nhúng, bên làm Pi Node, bên phần cứng, bên hạ tầng mạng, đơn vị chủ trì. Tệp nêu ta cần bên nào cung cấp gì, phục vụ use case nào, chưa có thì phần mềm chạy ra sao; không nói cách làm bên trong phần của các bên.

**Cách trả lời.** Bên nhận trả lời từng dòng bằng văn bản: **Đáp ứng** · **Đáp ứng một phần** (nêu phần nào) · **Chưa đáp ứng** (nêu dự kiến). Dòng chưa đáp ứng được báo chủ trì kèm cột "Chưa có thì"; ta không thiết kế lại phần của bên khác. Nội dung các điểm ⏳ ở Phụ lục E.

| Thuật ngữ | Nghĩa |
| --- | --- |
| Dữ liệu bù | Dữ liệu Node tự đệm khi mất đường, Gateway kéo về sau |
| Chỉ số hai kênh | Số đo so sánh LAN và RS485 do truyền thông tuyến tự tính |

## 1. Đội nhúng

Truyền thông tuyến và GI trên Pi Gateway, firmware mạch Nhúng, truyền thông trên Pi Node. Danh mục GI phải chở ở Tệp 06.

| # | Yêu cầu | Phục vụ | Chưa có thì |
| --- | --- | --- | --- |
| 1 | GI chở đủ: bản ghi kèm Node, khối, kênh, mốc lấy mẫu; kết quả lệnh kèm số lần đã gửi, kết quả từng phần; yêu cầu gia nhập; sự thật kết nối; chỉ số hai kênh; `rev` đang áp ✅. `rev` đang áp, mốc lấy mẫu ⏳ Chờ duyệt — Điểm quyết định 2; kết quả từng phần ⏳ Chờ duyệt — Điểm quyết định 12 | UC-6.1…6.4 | Chưa nghiệm thu tích hợp; danh sách đã duyệt không lên "Đã áp" |
| 2 | Loại trùng hai kênh, không chờ bản thứ hai; mỗi bản ghi giao phần MQTT không quá một lần. Mất LAN: dữ liệu mạch Nhúng, gói cấp bách của Pi Node vẫn tới qua RS485 ✅ | UC-6.1; YC-N3 | Station nhận trùng hoặc trễ |
| 3 | Gửi lệnh trên mọi đường còn tới được; Pi Node nhận được lệnh nhỏ qua RS485; khối đích thực thi không quá một lần, nhận lại thì trả phản hồi cũ; hết đường thì báo ngay kèm lý do; gửi lại chỉ trong hạn lệnh, số lần là tham số ✅ | UC-6.2, UC-1.3 | Lệnh có thể chạy hai lần |
| 4 | Gia nhập theo danh sách đã duyệt: khớp thì nhận, lạ thì giữ chờ và báo lên, đã thu hồi thì từ chối; Node chờ được nhận ngay khi có trong danh sách mới; Node chờ không gửi dữ liệu, không nhận lệnh; vẫn gia nhập được khi mất Station ✅ | UC-6.3, UC-1.1 | Không bảo đảm chỉ thiết bị đã duyệt vào mạng |
| 5 | Định danh: báo cặp mã phần cứng (Pi và mạch Nhúng) hay một mã; Gateway không tự nhận Node lạ ✅. Chỉ một mã ⏳ Chờ duyệt — Điểm quyết định 10 | UC-1.1, UC-6.3 | Không phát hiện thay một nửa Node |
| 6 | Theo dõi kết nối từng Node (LAN, RS485) và Gateway (M2), chống chập chờn; tự tính chỉ số hai kênh; giữ cơ chế đo cả khi sau này bỏ một kênh ✅ | UC-6.4, UC-1.2, UC-3.5 | Không so sánh được hai kênh |
| 7 | Cho biết ngưỡng kết luận mất LAN, mất RS485 📐 ⏳ Chờ duyệt — Điểm quyết định 9 | UC-1.2, UC-6.4 | Tiêu chí phát hiện đặt lại sau đo |
| 8 | Đánh dấu dữ liệu bù khi giao qua GI 🆕 ⏳ Chờ duyệt — Điểm quyết định 8 | UC-6.1 | Dữ liệu cũ có thể mang mốc hiện tại |
| 9 | Kích thước gói, độ trễ tối đa trên RS485 📐 | UC-6.1, UC-6.2 | Dùng mặc định, đo khi chạy thử |
| 10 | Môi trường cho phần MQTT trên Pi Gateway: nền chạy cho ngôn ngữ bên viết chọn, systemd có watchdog, chỗ lưu bền nhỏ; chạy chung hay tách tiến trình 🆕 🔲 | UC-6.1…6.4 | Chưa cài được lên Gateway thật |
| 11 | Bảng mã dữ liệu, sự kiện, lệnh, tham số có số phiên bản, kèm bộ mẫu ✅ | UC-6.1, UC-6.2, UC-3.6 | Dữ liệu về dạng thô |
| 12 | Tuổi mẫu tại nguồn, để tính mốc lấy mẫu 🆕 ⏳ Chờ duyệt — Điểm quyết định 2 | UC-2.1, UC-3.1 | Mọi mẫu "chưa rõ tuổi" |
| 13 | Cờ lỗi từng cảm biến, ngoại vi; điện áp, dòng nguồn; mạch bảo vệ; trạng thái ngủ của Node 🆕 | UC-1.2 | Trạng thái chỉ tới mức khối |
| 14 | Radar đầy đủ đi LAN; radar tóm lược đi được RS485; số khung hoặc mốc lấy mẫu 🆕 📐 | UC-2.1, UC-2.3 | Mất LAN chỉ còn sự kiện radar |
| 15 | Danh sách thiết bị đầu cuối thực có; khởi động lại theo mức; sự kiện có điều kiện báo cả lúc bắt đầu và lúc hết 🆕 | UC-1.1, UC-1.3, UC-2.3 | Cảnh báo có điều kiện không tự đóng |
| 16 | Trạng thái ngoại vi báo về; luật tại chỗ cấu hình được; sự kiện "đã tự kích" 🆕. Lệnh tay thắng luật trong thời lượng lệnh 🔲 | UC-1.3, UC-1.5; YC-N4 | Điều khiển tự động phải qua Station |
| 17 | Bơm, còi tự về trạng thái an toàn khi Node mất cả hai kênh quá lâu 🆕 | UC-1.3; YC-N4 | Chỉ dựa vào thời lượng của lệnh |
| 18 | Mạch Nhúng chạy độc lập khi Pi Node treo; nhịp sống trên cả hai kênh ✅ | UC-1.2; YC-N3 | Mất Pi Node kéo theo mất mạch Nhúng |
| 19 | Đọc tham số; kết quả ghi từng tham số 🆕 ⏳ Chờ duyệt — Điểm quyết định 12 | UC-1.6 | Tham số không đủ căn cứ thành "chưa rõ" |
| 20 | Cờ chất lượng từng giá trị đo; trạng thái hiệu chuẩn 🔲 | UC-3.1 | Chất lượng chỉ theo quy tắc Station |

## 2. Bên làm Pi Node

| # | Yêu cầu | Phục vụ | Chưa có thì |
| --- | --- | --- | --- |
| 21 | Camera ONVIF Profile S hoặc T; luồng chính, phụ; ảnh tĩnh JPEG; khung đầu ≤ 2 s 📐 🆕 | UC-2.6, UC-2.7 | Ảnh định kỳ phải mở luồng |
| 22 | Luồng RTSP H.264 hoặc H.265; IP cố định; tài khoản truy cập luồng 🆕 | UC-2.6 | Danh bạ luồng sửa tay |
| 23 | Camera chịu kết nối từ Station cùng lúc với Edge AI; báo sức khoẻ camera 🆕 | UC-2.6, UC-1.2 | Camera chỉ kiểm qua lần mở luồng |
| 24 | Bản tin Edge AI: mã phát hiện ổn định; giai đoạn bắt đầu, cập nhật, kết thúc; nhãn, độ tin cậy, phiên bản mô hình; bản "bắt đầu" đủ nhỏ 📐 để đi RS485 🆕 | UC-2.3, UC-2.8 | Không gộp được một lần phát hiện |
| 25 | Cho biết Edge AI có trong V1 không; nếu có, mô hình, ngưỡng cấu hình được, báo sức khoẻ, độ trễ ≤ 0,5 s 📐 🆕 | UC-2.8; YC-A2 | Phát hiện dựa vào radar, cảm biến |

## 3. Phần cứng

| # | Yêu cầu | Phục vụ | Chưa có thì |
| --- | --- | --- | --- |
| 26 | Kênh nguồn riêng từng Node tại Gateway, điều khiển và đo được; trạng thái báo qua GI (đội nhúng) 🔲. Lệnh nguồn ⏳ Chờ duyệt — Điểm quyết định 12; trạng thái kênh nguồn ⏳ Chờ duyệt — Điểm quyết định 2 | UC-1.4, UC-1.2 | Chỉ khởi động lại bằng lệnh |
| 27 | Cho biết Node có pin dự phòng không; nếu có, báo mức pin (đội nhúng) 🔲 ⏳ Chờ duyệt — Điểm quyết định 13 | UC-1.2 | "Pin yếu" thay bằng giám sát nguồn |
| 28 | PC Station đủ sức giải mã số luồng tối đa và chạy Module AI; ổ media đủ hạn giữ 🔲 📐 | UC-2.6, UC-2.8 | Phải hạ số luồng |
| 29 | Ổ thứ hai trên PC Station cho sao lưu 🆕 | UC-3.6 | Không chống được hỏng ổ |
| 36 | Cảm biến tiếng động, từ trường: có không, báo gì (phần cứng, đội nhúng) ⏳ Chờ duyệt — Điểm quyết định 17 | UC-2.3 | Phát hiện dựa vào radar, cảm biến hiện có |

## 4. Hạ tầng mạng

| # | Yêu cầu | Phục vụ | Chưa có thì |
| --- | --- | --- | --- |
| 30 | Mạng riêng nối PC Station, Pi Gateway, Pi Node; Station tới thẳng IP từng Pi Node; IP Pi Node cố định ✅ | UC-6.1, UC-2.6 | Không có video |
| 31 | Lớp nền bản đồ ngoại tuyến (đơn vị chủ trì) 🆕 | UC-2.2 | Nền trống |
| 32 | Xác nhận quy mô 3 tuyến × 5 Node, một camera mỗi Node (đơn vị chủ trì) 📐 | *Tệp 00, Mục 6.1* | Dùng giả thiết này |

## 5. Số đo phải có khi chạy thử

| # | Yêu cầu | Phục vụ | Chưa có thì |
| --- | --- | --- | --- |
| 33 | Băng thông LAN, sức giải mã PC cho số luồng tối đa; dung lượng ổ thực dùng 📐 | UC-2.6, UC-3.6 | Giữ mặc định |
| 34 | Đồng bộ giờ Pi với PC Station (đội nhúng) 🆕 | *Tệp 00, Mục 6.1* | Không đo được độ trễ từ nguồn |
| 35 | Số đo tham số phía đội nhúng: cửa sổ loại trùng, số lần gửi lại lệnh, ngưỡng mất kênh, giới hạn gói RS485 📐 | UC-1.2, UC-6.1 | Giữ mặc định |

Số đo phía ta ghi ở ca kiểm trong tài liệu kiểm thử; chủ trì đặt ngưỡng nghiệm thu sau lần đo đầu (*Tệp 00, Mục 6.1*).

**Để sau**: đường cập nhật phần mềm Pi Gateway từ xa (*Tệp 00, Mục 1.2*).

*USMS — Phụ lục D Yêu cầu gửi bên ngoài, V1.1 — bản nháp, chờ duyệt*
