# USMS — Tệp 02 Giám sát và cảnh báo

V1.1 — bản nháp, chờ duyệt · 15/12/2026

| Phiên bản | Trạng thái | Người duyệt | Ngày duyệt |
| --- | --- | --- | --- |
| V1.1 | Bản nháp, chờ duyệt | — | — |

**Tệp cho lập trình viên Phần 2**: Phần 2 nhận gì, trả gì; khi nào tín hiệu thành cảnh báo, cảnh báo đi tới đóng thế nào; khi nào mở luồng camera, ghi ảnh, clip; trao đổi gì với Module AI. **Không thuộc tệp**: đường video (Phụ lục C), đường lên giao diện (Phụ lục B), dữ liệu (Tệp 07), màn hình (Tệp 05); xử lý bão cảnh báo, tạm ẩn cảnh báo, tự nâng mức chưa có ở V1.

| Thuật ngữ | Nghĩa |
| --- | --- |
| Lần phát hiện | Các tín hiệu của một lần thấy đối tượng: cùng mã phát hiện Edge AI, hoặc cùng Node, nguồn, nhãn trong khoảng tách 📐 |
| Radar đầy đủ, radar tóm lược | Đầy đủ: danh sách đối tượng, đi LAN. Tóm lược: số đối tượng, số trong vùng cảnh giới, cự ly gần nhất; đi được RS485 |
| Phiên luồng, lý do mở, đoạn sau | Phiên luồng: một lần mở luồng tới một camera (lý do, kết quả, lúc đóng). Lý do mở: điều đang giữ luồng mở; đoạn sau: thời gian giữ thêm khi lý do hết 📐 |

## 1. Các thành phần liên quan

### 1.1. Thành phần của module

| Thành phần | Làm gì | Không làm |
| --- | --- | --- |
| Giám sát | Giá trị hiện tại; chọn nguồn radar; đẩy giao diện; biến dữ liệu, Edge AI, luật ngưỡng thành tín hiệu; gửi khung cho Module AI, nhận kết quả | Lưu lịch sử; kết luận trạng thái |
| Cảnh báo | Từ tín hiệu ra cảnh báo hoặc sự kiện; gộp; cấp mã sự việc; vòng đời; hành động phản ứng | Thực thi lệnh; ghi clip |
| Video | Nơi duy nhất nối camera; mở luồng khi có lý do, một camera một luồng dùng chung; ghi ảnh, clip; cấp khung cho AI; ghi liên kết media ↔ mã sự việc | Phân tích ảnh; dọn dữ liệu đa phương tiện |

### 1.2. Thành phần ngoài module

| Thành phần | Module nhận | Module trả |
| --- | --- | --- |
| Phần 1 | Dữ liệu đo, radar, sự kiện, bản tin Edge AI; trạng thái, cờ Tạm dừng, hồ sơ Node; kết cục lệnh phản ứng | Lệnh phản ứng mang mã sự việc; dữ kiện sức khoẻ camera |
| Phần 3; Kho dữ liệu | Lịch sử, đồ thị, khoảng thiếu dữ kiện | Bản ghi cảnh báo, bằng chứng, kết quả AI, cấu hình cảnh báo, phiên luồng, mục media, liên kết (*Tệp 07, Mục 3.5, 3.7*); tệp ảnh, clip ghi thẳng vào dữ liệu đa phương tiện |
| Phần 4 (cổng giao diện, Phụ lục B) | Lời gọi đã kiểm quyền: xem, xác nhận, đóng, cấu hình, chụp, ghi; sức khoẻ Station; tham số | Giá trị, cảnh báo, video, media cho giao diện; bản ghi nhật ký |
| Camera Pi Node (Phụ lục C) | Luồng video, ảnh tĩnh | Yêu cầu mở, đóng phiên |
| Module AI (thiết kế riêng 🔲) | Tín hiệu phát hiện, kết quả xác minh | Khung hình kèm dữ liệu gộp, yêu cầu xác minh |

## 2. Kiến trúc

### 2.1. Kiến trúc module

![Hình 1 — Kiến trúc Phần 2 Giám sát và cảnh báo](hinh/USMS_02_H1_Kien_truc_module.svg)

Phần 2 là một cụm chức năng trong Service: **Giám sát** biến dữ liệu Phần 1 đưa lên thành tín hiệu, **Cảnh báo** biến tín hiệu thành cảnh báo, **Video** là nơi duy nhất nối camera. **Module AI** là module riêng, thiết kế riêng 🔲 (điểm nối 9): Phần 2 gửi khung kèm dữ liệu gộp, nhận tín hiệu phát hiện, kết quả xác minh; Module AI không tự lấy hình, không đổi mức, không đóng cảnh báo.

**Nguyên tắc**: hiển thị, cảnh báo, âm thanh không chờ Kho dữ liệu, không chờ AI; cảnh báo Thiết bị, Truyền thông dựa vào trạng thái Phần 1 kết luận, "Chưa biết" không sinh cảnh báo.

### 2.2. Giá trị hiện tại và nguồn radar

Giá trị hiện tại và chất lượng theo *Tệp 00, Mục 5.3, 5.4*. Mỗi Node dùng **một nguồn radar** tại một thời điểm cho màn hình, luật, bằng chứng: radar đầy đủ khi khung còn tươi 📐 (Station tính đại lượng xâm nhập), hết tươi thì radar tóm lược, hoặc sự kiện mạch Nhúng nếu Node cấu hình thế. Chuyển nguồn không phát số 0 giả, không mở cảnh báo trùng.

### 2.3. Loại, mức, gộp

Loại cảnh báo là dữ liệu Admin chỉnh: mức (Khẩn cấp · Cao · Thông thường) hoặc "chỉ là sự kiện", cửa sổ gộp 📐, hành động. Không khớp loại nào: "chưa phân loại", mức Cao. Nhóm mặc định: **An ninh** (xâm nhập từ radar, Edge AI, Module AI, mở vỏ; Khẩn cấp) · **Môi trường** · **Thiết bị** · **Truyền thông** · **Hệ thống trạm** · **Sự kiện kỹ thuật** (Node khởi động lại, dữ liệu lạ…; không kêu).

**Gộp**: tín hiệu cùng loại cảnh báo, cùng đối tượng gộp vào cảnh báo đang mở, thêm bằng chứng, không kêu lại; An ninh gộp theo Node. Điểm đo mạch Nhúng đã tính ngưỡng thì Station không đặt luật trùng. **Module AI không tự nuôi vòng lặp** ⏳ Chờ duyệt — Điểm quyết định 6: tín hiệu AI thuộc lần phát hiện đã gắn sự việc X chỉ là bằng chứng của X, không mở cảnh báo mới, không kéo dài luồng.

### 2.4. Vòng đời cảnh báo

**Mới** (mở, có mã sự việc) → **Đã xác nhận** (ở một giao diện; mọi giao diện dừng âm thanh) → **Đóng** kèm kết luận (thật · báo giả · thử nghiệm · khác); kết luận không sửa, chỉ thêm ghi chú. Loại có điều kiện được tự đóng khi hết điều kiện; **An ninh không tự đóng**. Khởi động lại Service: nạp cảnh báo đang mở, không kêu lại; chưa ghi vào Kho dữ liệu được thì mang dấu "Chưa lưu" ⏳ Chờ duyệt — Điểm quyết định 3.

### 2.5. Hành động phản ứng

Danh mục cố định, Admin chọn cho từng loại; chạy khi cảnh báo mở, song song; mỗi hành động ghi kết quả vào cảnh báo, lỗi một hành động không chặn hành động khác. Gồm: âm thanh theo mức, Khẩn cấp lặp tới khi xác nhận (mọi cảnh báo); thông báo nổi, đưa sơ đồ, bản đồ về Node, tự mở video của Node; mở luồng và ghi clip (mọi sự việc gắn Node có camera, không tắt được ✅); Module AI xác minh (An ninh); lệnh phản ứng.

**Lệnh phản ứng** (còi, đèn, bơm… theo danh mục lệnh): chỉ chạy khi Admin bật cho loại cảnh báo, **mặc định tắt**; gửi **ngay khi cảnh báo mở, không chờ xác nhận**, qua Phần 1, với danh nghĩa hệ thống, mang mã sự việc, đi theo Luồng 3; không gửi cho đối tượng tạm dừng (*Tệp 00, Mục 5.1*).

### 2.6. Khi nào mở luồng camera ✅

Chỉ mở khi có lý do; không chế độ luôn mở, không ghi 24/7. Lý do, theo ưu tiên khi vượt số luồng 📐: (1) cảnh báo gắn Node có camera, giữ tới khi xác nhận; (2) tín hiệu Edge AI, mở ngay không chờ cảnh báo, giữ tới bản "kết thúc"; (3) sự kiện hiện trường, giữ tới hết điều kiện; (4) người xem, không tự đóng luồng có người xem; (5) clip định kỳ khi lịch bật ⏳ Chờ duyệt — Điểm quyết định 14. Mỗi lý do hết thì giữ thêm đoạn sau; lý do tự động không giữ quá giới hạn 📐. Ảnh định kỳ ở camera không có ảnh tĩnh: mở luồng ngắn lấy một khung.

Sự kiện kỹ thuật, sự việc cấp khu vực, tuyến không mở luồng ⏳ Chờ duyệt — Điểm quyết định 4. Node tạm dừng vẫn mở cho cảnh báo còn sinh ra; Node thu hồi không mở ⏳ Chờ duyệt — Điểm quyết định 5.

### 2.7. Ảnh, clip và liên kết với sự việc

Media gồm: clip sự việc (mỗi luồng một chuỗi đoạn, mỗi đoạn gắn mọi mã sự việc có lý do mở trong đoạn); media theo yêu cầu người xem (vào nhật ký); khung có phát hiện của Module AI; ảnh định kỳ mỗi camera 📐 bằng ảnh tĩnh 🆕 (cũng là một lần kiểm camera); clip định kỳ theo lịch Admin đặt, mặc định tắt, không gắn sự việc.

Video là **nơi duy nhất ghi liên kết** media ↔ mã sự việc (*Tệp 00, Mục 5.7*). Phiên luồng cho biết vì sao một khoảng có hay không có hình.

### 2.8. Module AI và Edge AI

Bản tin Edge AI đi nguyên dạng, Giám sát chuyển thành tín hiệu An ninh. **Module AI không phải đường phát hiện liên tục**: chỉ xét ảnh định kỳ và khung của luồng đang mở; AI chậm thì bỏ khung cũ, xác minh đi trước. Kết quả không đổi mức, không đóng cảnh báo; "Chưa xác minh" là đang chờ, "Không kết luận" là kết quả.

## 3. Use case và luồng

UC-2.1 chi tiết Luồng 1 bước 5; UC-2.3, 2.4, 2.6, 2.7, 2.8 chi tiết Luồng 2 (*Tệp 00, Mục 3.2, 3.3*). Lời gọi từ giao diện đều được kiểm quyền; không đủ quyền, Kho dữ liệu lỗi theo *Tệp 00, Mục 5.8, 5.9*, không nhắc lại trong bảng ngoại lệ.

### UC-2.1. Giữ và đẩy dữ liệu trực tiếp

| Mục tiêu | Tác nhân | Phải đạt | Phục vụ |
| --- | --- | --- | --- |
| Luôn biết giá trị hiện tại và còn tin được không | Phần 1; giao diện | Mỗi điểm đo có giá trị, chất lượng (*Tệp 00, Mục 5.4*) ⏳ Chờ duyệt — Điểm quyết định 2; một nguồn radar mỗi Node; tới giao diện ≤ 1 s 📐 | YC-A2 |

![Hình 2 — UC-2.1 Giữ và đẩy dữ liệu trực tiếp](hinh/USMS_02_H2_UC21_Du_lieu_truc_tiep.svg)

| Ngoại lệ | Xử lý | Bước |
| --- | --- | --- |
| Khung radar đầy đủ hết tươi | Chuyển radar tóm lược, không phát số 0 giả (Mục 2.2) | 2 |
| Giao diện nhận chậm | Không làm chậm việc nhận | 4–6 |

### UC-2.2. Màn hình giám sát

| Mục tiêu | Tác nhân | Phải đạt | Phục vụ |
| --- | --- | --- | --- |
| Một màn hình biết có cảnh báo không, ở đâu, hệ thống giám sát có đủ không | Viewer, Giám sát viên, Admin | Service cấp đủ dữ liệu cho Dashboard, Tình trạng hệ thống, Giám sát chi tiết Node; Dashboard có sơ đồ tuyến và bản đồ, Node đặt theo toạ độ trong hồ sơ Node (Phần 1), Node có cảnh báo nổi bật, bấm vào hiện tóm tắt cảnh báo tại chỗ; giao diện không tự suy trạng thái | YC-A2 |

![Hình 3 — UC-2.2 Màn hình giám sát](hinh/USMS_02_H3_UC22_Man_hinh_giam_sat.svg)

| Ngoại lệ | Xử lý | Bước |
| --- | --- | --- |
| Tuyến Mất | Node "Chưa biết" | 3 |
| Viewer | Chỉ Dashboard, lọc theo quyền ⏳ Chờ duyệt — Điểm quyết định 11 | 3, 5 |

### UC-2.3. Phát hiện, phân loại, gộp cảnh báo

| Mục tiêu | Tác nhân | Phải đạt | Phục vụ |
| --- | --- | --- | --- |
| Mọi tín hiệu thành đúng một cảnh báo hoặc sự kiện, đúng loại, đúng mức | Các nguồn tín hiệu | Phân loại, gộp, cấp mã sự việc (Mục 2.3); ghi bằng chứng; luật mặc định "có đối tượng trong vùng cảnh giới → Xâm nhập"; tiếng động lạ, từ trường nhận như sự kiện mạch Nhúng hoặc luật ngưỡng khi phần cứng có ⏳ Chờ duyệt — Điểm quyết định 17 | YC-A2, YC-A3, YC-N2 |

![Hình 4 — UC-2.3 Phát hiện, phân loại, gộp cảnh báo](hinh/USMS_02_H4_UC23_Phat_hien_canh_bao.svg)

| Ngoại lệ | Xử lý | Bước |
| --- | --- | --- |
| Tín hiệu An ninh từ Node Chưa biết, Suy giảm, Tạm dừng | Vẫn mở cảnh báo | 4 |
| Tín hiệu AI thuộc lần phát hiện đã gắn sự việc | Chỉ là bằng chứng ⏳ Chờ duyệt — Điểm quyết định 6 | 5 |
| Tín hiệu còn hạn tới sau gián đoạn | Vẫn mở, nhãn "đến trễ" (*Tệp 00, Mục 5.3*) | 6 |

### UC-2.4. Thông báo, xác nhận, phản ứng, đóng cảnh báo

| Mục tiêu | Tác nhân | Phải đạt | Phục vụ |
| --- | --- | --- | --- |
| Người trực biết ngay, đủ thông tin để quyết, có kết quả xử lý | Giám sát viên, Admin; Service | Cảnh báo tới giao diện ≤ 1 s 📐; hành động phản ứng chạy song song khi mở (Mục 2.5); vòng đời theo Mục 2.4, có nhật ký | YC-A3, YC-N2 |

![Hình 5 — UC-2.4 Thông báo, xác nhận, phản ứng, đóng cảnh báo](hinh/USMS_02_H5_UC24_Xac_nhan_dong.svg)

| Ngoại lệ | Xử lý | Bước |
| --- | --- | --- |
| Không giao diện nào mở; một hành động lỗi | Cảnh báo vẫn mở, hành động khác vẫn chạy; lỗi ghi vào cảnh báo | 1–4 |
| Đối tượng tạm dừng; lệnh không thực hiện hoặc chưa rõ | Không gửi lệnh cho đối tượng tạm dừng; kết cục ghi vào cảnh báo, cảnh báo không đổi trạng thái | 5, 6 |
| Đóng khi chưa xác nhận | Không cho; An ninh không tự đóng | 10 |

### UC-2.5. Cấu hình cảnh báo

| Mục tiêu | Tác nhân | Phải đạt | Phục vụ |
| --- | --- | --- | --- |
| Chỉnh loại, mức, hành động, luật ngưỡng cho hợp trạm, không sửa phần mềm | Admin | Áp cho tín hiệu tới sau; không thêm, xoá loại hệ thống; nhật ký có giá trị cũ, mới | YC-A3 |

![Hình 6 — UC-2.5 Cấu hình cảnh báo](hinh/USMS_02_H6_UC25_Cau_hinh_canh_bao.svg)

| Ngoại lệ | Xử lý | Bước |
| --- | --- | --- |
| Hạ loại An ninh thành "chỉ là sự kiện" | Hỏi xác nhận trước khi lưu | 1, 3 |
| Luật trùng ngưỡng mạch Nhúng đã tính; lệnh phản ứng trùng đích luật tại chỗ | Báo trùng, không lưu (*Tệp 00, Mục 5.1*) | 3 |

### UC-2.6. Mở luồng và xem trực tiếp

| Mục tiêu | Tác nhân | Phải đạt | Phục vụ |
| --- | --- | --- | --- |
| Có hình hiện trường trong vài giây khi có người xem hoặc sự việc; hết việc thì đóng | Giám sát viên, Admin; Video | Mở, giữ, đóng theo Mục 2.6 ⏳ Chờ duyệt — Điểm quyết định 4, 5; khung đầu ≤ 3 s 📐; báo sức khoẻ camera cho Phần 1 | YC-A2, YC-A3 |

![Hình 7 — UC-2.6 Mở luồng và xem trực tiếp](hinh/USMS_02_H7_UC26_Mo_luong_xem.svg)

| Ngoại lệ | Xử lý | Bước |
| --- | --- | --- |
| Vượt số luồng tối đa 📐 | Theo ưu tiên Mục 2.6; "không có hình — vượt số luồng" | 3 |
| Node mất LAN; camera không trả lời | "Không có hình" kèm lý do; thử lại giãn cách (*Phụ lục C*); dữ kiện cho Phần 1 | 4–6 |
| Luồng đứt | Giao diện "đang nối lại"; tự nối lại giãn cách | 8 |

### UC-2.7. Lưu media và liên kết với sự việc

| Mục tiêu | Tác nhân | Phải đạt | Phục vụ |
| --- | --- | --- | --- |
| Mỗi sự việc có hình gắn đúng mã; thiếu hình thì biết vì sao | Video; người trực | Đủ các loại media ở Mục 2.7 ⏳ Chờ duyệt — Điểm quyết định 6, 14; nhiều sự việc một luồng dùng chung một chuỗi đoạn | YC-A2, YC-A5 |

![Hình 8 — UC-2.7 Lưu media và liên kết với sự việc](hinh/USMS_02_H8_UC27_Luu_media.svg)

| Ngoại lệ | Xử lý | Bước |
| --- | --- | --- |
| Không có hình (mất LAN, camera hỏng, vượt số luồng) | Mục media "không có hình" kèm lý do | 1–4 |
| Luồng đứt, cắt điện khi đang ghi | Không mục media nào trỏ tệp hỏng | 3 |

### UC-2.8. Phát hiện, xác minh qua Module AI

| Mục tiêu | Tác nhân | Phải đạt | Phục vụ |
| --- | --- | --- | --- |
| Hình được AI xét cùng radar, cảm biến; mỗi cảnh báo An ninh có ý kiến thứ hai | Video; Cảnh báo; Module AI | Phát hiện: khung tới tín hiệu ≤ 2 s 📐 ⏳ Chờ duyệt — Điểm quyết định 6; xác minh: Xác nhận · Bác bỏ · Không kết luận trong 5 s 📐, gắn vào sự việc | YC-A2, YC-A3 |

![Hình 9 — UC-2.8 Phát hiện, xác minh qua Module AI](hinh/USMS_02_H9_UC28_Module_AI.svg)

| Ngoại lệ | Xử lý | Bước |
| --- | --- | --- |
| Module AI dừng, chậm | Phần 4 khởi động lại; bỏ khung cũ; cảnh báo "chưa xác minh" | 1, 6 |
| Không có hình; quá hạn | "Không kết luận" kèm lý do | 5, 7 |

## 4. Kỹ thuật ở các điểm nối của module

| Điểm nối (*Tệp 00, Mục 4.1*) | Kỹ thuật | Module bảo đảm | Chi tiết |
| --- | --- | --- | --- |
| 7 Video ↔ camera | RTSP, ONVIF, ảnh JPEG qua IP, không qua Gateway | Mở khi có lý do; một camera một luồng | Phụ lục C |
| 8 Service → giao diện | Cổng giao diện | Không chặn bên phát khi giao diện chậm | Phụ lục B |
| 9 Service ↔ Module AI | Tiến trình riêng; cách trao đổi theo thiết kế Module AI 🔲 | Module AI dừng không ảnh hưởng cảnh báo | — |
| 10 Service → Kho dữ liệu | Bản ghi qua dịch vụ lưu trữ; ảnh, clip Video ghi thẳng | Hiển thị, cảnh báo không chờ ghi | Tệp 07 |

---

*USMS — Tệp 02 Giám sát và cảnh báo, V1.1 — bản nháp, chờ duyệt*
