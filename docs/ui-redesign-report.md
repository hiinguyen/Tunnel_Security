# Báo cáo thiết kế lại giao diện Station

Phiên bản prototype: `docs/ui-prototype/index.html` (mở bằng trình duyệt, đăng nhập `admin` / `admin`).
Ngày: 06/11/2026.

## 1. Bối cảnh và hướng thiết kế

Người dùng là người trực giám sát trong phòng điều hành, dùng nhiều màn hình, ánh sáng yếu, áp lực thời gian cao.
Hướng đã chốt cùng chủ dự án:

- Dashboard chỉ còn bản đồ. Click node thì hiện cảm biến và camera của node đó.
- Mọi trang thống kê và quản trị mở thành cửa sổ riêng, tự chuyển sang màn hình khác.

Mọi quyết định bên dưới bám theo 5 nguyên tắc trong `PRODUCT.md`.

1. Thông tin hơn trang trí.
2. Mức độ nghiêm trọng không được mơ hồ, không chỉ dựa vào màu.
3. Mật độ cao nhưng vẫn quét được.
4. Xây cho đúng việc, không làm đẹp.
5. Nhất quán để người trực học một lần.

### Cách đọc báo cáo

Phần "Hiện trạng" lấy từ khảo sát mã nguồn bằng 3 agent đọc song song, kèm số dòng.
Tôi chỉ tự đọc lại một phần (Dashboard, popup bản đồ, MainWindow), nên các số dòng còn lại cần được xác nhận khi sửa.
Phần "Thiết kế mới" là thứ đã dựng và kiểm tra trong prototype.

## 2. Ngôn ngữ thiết kế chung (component dùng lại)

### 2.1 Khung trang phụ (Module shell)

**Là gì:** mọi trang mở ở màn hình khác đều có cùng một thanh đầu: tiêu đề và mô tả một dòng, nút hành động chính ở bên phải, chỉ báo "Cập nhật N giây trước", đồng hồ.

**Vì sao:**

- Người trực nhìn sang màn hình thứ hai phải biết ngay "đây là trang nào, dữ liệu có còn sống không".
- Hiện trạng có chip "ĐÃ KẾT NỐI" hiện bất cứ khi nào tồn tại cảm biến (`SensorChartsPage.xaml.cs:716-731`), tức là nó không chứng minh dữ liệu còn đến.
- Chỉ báo "Cập nhật N giây trước" là thứ duy nhất cho biết màn hình có bị đứng hay không.
- Nguyên tắc 5: cùng vị trí, cùng hình dạng ở mọi trang.

### 2.2 Ngữ pháp mức độ nghiêm trọng: hình dạng + nhãn + màu

| Mức | Hình | Nhãn | Màu |
|---|---|---|---|
| Nghiêm trọng | ▲ | Nghiêm trọng | `#FF5252` |
| Cao | ◆ | Cao | `#FF8C42` |
| Trung bình | ■ | Trung bình | `#FFD166` |
| Thấp / bình thường | ● | Thấp hoặc Bình thường | `#3FCF8E` |
| Mất kết nối | ○ | Mất kết nối | `#7B7E85` |

**Vì sao:**

- Hiện trạng dùng chung ký hiệu ▲ cho Cao và Trung bình (`AlertsPage.xaml.cs:80-82`) và cho Chưa xử lý lẫn Đang xử lý (`:104-106`).
- Người mù màu hoặc nhìn ngoại vi không phân biệt được.
- Mỗi mức có hình riêng nên phân biệt được dù mất hoàn toàn màu.
- Marker trên bản đồ dùng cùng 5 hình (hiện tại chỉ đổi màu, bán kính cố định 8).

**Lỗi nhãn đã phát hiện khi kiểm thử prototype:**

- Ban đầu cảm biến bình thường hiện chữ "Thấp", vì dùng chung bảng nhãn với cảnh báo.
- Đây là lỗi ngữ nghĩa thật: "Thấp" là một mức cảnh báo, không phải trạng thái khỏe.
- Đã tách: cảnh báo dùng "Thấp", node và cảm biến dùng "Bình thường" (hàm `nsev` trong `app.js`).
- Khi làm bản WinUI cần giữ đúng phân tách này.

### 2.3 Ô đếm mức độ kiêm bộ lọc (Severity tiles)

**Là gì:** các ô lớn có số, bấm vào là lọc bảng bên dưới, bấm lần nữa là bỏ lọc.

**Vì sao:**

- Một thao tác thay cho việc mở combo, chọn mức, đóng combo.
- Số đếm và bộ lọc nằm cùng chỗ nên "có 5 cảnh báo chưa xác nhận" và "xem 5 cảnh báo đó" là một cú bấm.
- Trên Dashboard, ba ô này (Nghiêm trọng, Cao, Trung bình) nằm trên thanh đầu để người trực luôn thấy tình hình dù đang xem node nào.
- Bấm vào sẽ mở trang Cảnh báo ở màn hình khác.

### 2.4 Danh sách + chi tiết (Master-detail)

**Là gì:** trái là bảng chiếm gần hết chiều rộng, phải là panel chi tiết cố định (380-420px) của dòng đang chọn.

**Vì sao:**

- Màn hình phòng điều hành đủ rộng để thấy cả hai cùng lúc.
- Hiện trạng buộc người trực mở hộp thoại modal (`AlertsPage.xaml.cs:183-226`), che mất hàng đợi.
- Với hàng đợi sự cố, mất ngữ cảnh khi đang xử lý nhiều việc là lỗi nghiêm trọng hơn một cú bấm thừa.
- Dùng ở: Cảnh báo, Thiết bị.

### 2.5 Bảng dữ liệu

- Tiêu đề cột dính (sticky), chữ in hoa nhỏ.
- Số căn phải và dùng chữ số đều chiều rộng (tabular).
- Dòng chưa xác nhận có vạch đỏ ở mép trái.
- Dòng đang chọn có vạch xanh ở mép trái và nền khác.
- Không phân trang bằng nút Trước/Tiếp khi có thể cuộn: màn hình lớn thì hiện nhiều dòng.
- Hiện trạng Thiết bị chỉ hiện 8 dòng mỗi trang (`DevicesViewModel.cs:111`) nên màn hình lớn trống phần lớn.
- Vì sao: nguyên tắc 3, mật độ tăng theo kích thước màn hình, không chỉ giãn ra.

### 2.6 Hộp thoại xác nhận theo mức rủi ro

| Rủi ro | Cách xử lý |
|---|---|
| Thấp (xác nhận cảnh báo) | Không hỏi, có thể hoàn tác bằng nhật ký |
| Trung bình (khóa người dùng, phê duyệt thiết bị) | Hộp thoại nêu hậu quả cụ thể bằng một câu |
| Cao (xóa node, đổi URL trung tâm) | Nêu hậu quả và, với xóa node, bắt gõ lại mã node |

**Vì sao:**

- Hiện trạng Phê duyệt/Từ chối thiết bị chạy ngay không hỏi (`DevicesPage.xaml:625-634`).
- Đổi URL trung tâm trỏ lại cả trạm và tải lại cửa sổ chính mà không hỏi (`ConfigurationViewModel.cs:181-185`).
- Ngược lại, xác nhận một cảnh báo là thao tác diễn ra hàng chục lần mỗi ca nên không được thêm hộp thoại.
- Hộp thoại chỉ hợp lý khi thao tác khó đảo ngược.

### 2.7 Trạng thái rỗng phân biệt nguyên nhân

- "Chưa có cảnh báo nào, hệ thống bình thường" khác với "Không có cảnh báo khớp bộ lọc" (kèm nút Xóa bộ lọc).
- Hiện trạng dùng một câu cho cả hai (`AlertsPage.xaml:394-401`).
- Vì sao: người trực cần biết "yên" khác với "bộ lọc của tôi đang ẩn sự cố".

### 2.8 Phím tắt và điều khiển luôn hiện

- Esc đóng drawer node, thu nhỏ toàn màn hình, đóng ảnh phóng to, đóng hộp thoại.
- Cảnh báo: ↑ ↓ chọn dòng, A xác nhận.
- Nút hành động luôn hiện, không ẩn tới khi rê chuột.
- Vì sao: hiện trạng ẩn nút Phóng to/Xóa/kéo cỡ tới khi hover (`LiveVideoPage.xaml:576-581`, `SensorChartsPage.xaml.cs:1062`), và không có Esc để thoát toàn màn hình.
- Người trực phải tìm nút đúng lúc có sự cố.

### 2.9 Chữ và mật độ

- Chữ nhỏ nhất 11-12px (hiện trạng có chữ 8pt và 9pt trong trang cảm biến).
- Một họ chữ (Segoe UI Variable), phân cấp bằng cỡ và độ đậm.
- Chữ trạng thái bằng tiếng Việt (hiện trạng hiện CRITICAL/WARNING/OFFLINE/NORMAL bằng tiếng Anh trong giao diện tiếng Việt, `SensorChartsPage.xaml.cs:247-250`).

## 3. Từng trang

### 3.1 Đăng nhập

**Hiện trạng**

- Enter không gửi form (không có KeyDown, nút không phải mặc định).
- Lỗi thô bằng tiếng Anh ("HTTP ERROR: ...").
- Trường không bị khóa khi đang gửi.
- Panel trái chiếm 1.25 phần, form nhỏ trong khoảng trắng rộng.

**Thiết kế mới**

- Panel trái hẹp lại (2/5) và hiển thị trạng thái thật của trạm: mã trạm, máy chủ, phiên bản.
- Form (400px) có nút Hiện/Ẩn mật khẩu, Enter để gửi.
- Thông báo lỗi tiếng Việt, nêu số lần thử còn lại.

**Vì sao**

- Màn hình đăng nhập là nơi duy nhất người trực thấy trạng thái máy chủ trước khi vào.
- Biết "máy chủ chưa sẵn sàng" trước khi gõ mật khẩu tránh nhầm thành "sai mật khẩu".
- Số lần thử còn lại giúp tránh bị khóa ngoài ý muốn.

### 3.2 Dashboard (Màn hình 1)

**Hiện trạng**

- Ba cột và dải 300px phía dưới, mật độ cao nhưng thông tin phân tán.
- Số liệu thống kê chiếm khoảng hai phần ba diện tích, bản đồ chỉ còn một phần.
- Popup node trên bản đồ hiển thị số liệu giả cứng (28,5°C, 75%, 12 ppm cho mọi node), đã gỡ trong bản WinUI.

**Thiết kế mới**

- Bản đồ chiếm toàn khung.
- Thanh đầu: tên trạm, trạng thái kết nối, 3 ô đếm cảnh báo chưa xác nhận, 5 nút mở trang riêng (có biểu tượng ↗), đồng hồ, tài khoản.
- Chọn node: vòng xanh trên bản đồ và drawer 400px bên phải (cảm biến thời gian thực, camera, Xem lại camera, Quản lý thiết bị).
- Chú giải 5 mức ở góc dưới trái.
- Banner nghiêm trọng ở giữa dưới khi có sự cố chưa xác nhận.

**Vì sao**

- Bản đồ là bức tranh chung của tình hình, mọi thứ khác là chi tiết theo yêu cầu.
- Ô đếm trên thanh đầu là thay đổi so với yêu cầu ban đầu của chủ dự án ("chỉ hiển thị map"): tôi giữ lại một chút thông tin vì khi chỉ có bản đồ, người trực không thấy được số cảnh báo chưa xác nhận.
- Nếu không muốn giữ, có thể bỏ ba ô này mà không ảnh hưởng phần còn lại.
- Drawer phủ lên bản đồ thay vì đẩy bản đồ co lại, để bản đồ không giật. Bản đồ tự dịch tâm sang trái 190px để node không bị che.
- Nút ↗ và tooltip nói rõ nó mở cửa sổ khác, tránh hiểu nhầm là chuyển trang.
- Banner nghiêm trọng đủ nổi bật để thay cho dấu hiệu nhấp nháy đỏ, nhưng không tự đổi node đang xem (tránh giật mất ngữ cảnh khi người trực đang xem node khác).

### 3.3 Cảnh báo & sự cố

**Hiện trạng**

- Chỉ thao tác "Xác nhận". Bắt đầu xử lý, giải quyết, đóng, ghi chú đã code nhưng không có giao diện.
- Một cột cuộn dài, ListView đặt trong ScrollViewer nên mất ảo hóa.
- Cột tiêu đề sự cố 200px bị cắt trong khi cột vị trí rộng.
- Nhãn lệch: ô đếm ghi "Thông tin", bộ lọc ghi "Thấp".
- Chọn "Lịch sử" không đồng bộ với bộ lọc thời gian.
- Biểu đồ xu hướng 7 ngày thay ngày không có dữ liệu bằng số ngẫu nhiên (`AlertsViewModel.cs:663`).
- Xuất CSV chỉ là hộp thoại "đang phát triển".

**Thiết kế mới**

- 5 ô đếm kiêm bộ lọc (Chưa xác nhận, 4 mức đang mở).
- Thanh lọc: khoảng thời gian (Hôm nay, 7 ngày, 30 ngày, Tất cả), trạng thái, tuyến, tìm kiếm, Xóa bộ lọc.
- Bảng master-detail. Chưa xác nhận luôn nằm đầu, trong cùng nhóm xếp theo mức độ rồi thời gian.
- Chi tiết: thanh tiến trình 5 bước, một nút hành động chính đổi theo bước (Xác nhận, Bắt đầu xử lý, Đánh dấu đã giải quyết, Đóng sự cố), camera tại thời điểm cảnh báo, cảm biến tại node, nhật ký và ghi chú.
- Chọn nhiều dòng để xác nhận hàng loạt (có hộp thoại).
- Xuất CSV tạo file thật theo bộ lọc hiện tại.

**Vì sao**

- Trang này là nơi làm việc, không phải nơi xem số: biểu đồ xu hướng và thống kê tổng hợp chuyển sang trang Thống kê.
- Thanh tiến trình cho thấy "đang ở đâu, bước tiếp theo là gì" thay vì để người trực tự nhớ quy trình.
- Nút hành động chính đổi nhãn theo bước nên luôn chỉ có một nút đúng ở vị trí cố định.
- Xác nhận hàng loạt cần thiết khi nhiều node cùng báo một nguyên nhân (ví dụ mất mạng cả tuyến).
- Bảng xếp "chưa xác nhận trước, mức độ cao trước" vì thứ tự thời gian thuần túy khiến cảnh báo mức thấp mới đến đẩy cảnh báo nghiêm trọng xuống.

### 3.4 Phân tích & báo cáo (thống kê)

**Hiện trạng**

- Dùng `MockDataService` trực tiếp, không qua `IDataService` nên không bao giờ đọc dữ liệu thật (`AnalyticsReportPage.xaml.cs:33`).
- Luôn chèn 12 bản ghi giả và 14 ngày bản ghi ngẫu nhiên khi lịch sử trống, rồi tính vào KPI và biểu đồ (`:86, :114-126, :199-205`). Dòng trạng thái tự thừa nhận "Snapshot: N mẫu mock".
- Cửa sổ "12 phút gần nhất" không có timer nên cũ đi sau khi khởi động.
- 6 combo lọc, chiều cao hàng cố định theo pixel (330/320/360/190) nên không co theo màn hình.
- Chú giải bản đồ nhiệt dùng thang xanh-hồng, chỉ dựa vào màu.
- "Lọc nâng cao" không có xử lý. Xuất Excel ghi cứng tên trạm.

**Thiết kế mới**

- Thanh lọc gọn: 24 giờ, 7 ngày, 30 ngày, hộp So sánh kỳ trước, tuyến, mức độ.
- 6 KPI: tổng, nghiêm trọng (có chênh lệch so với kỳ trước, kèm hình ▲/▼ và chữ), đang mở, thời gian xác nhận TB (MTTA), thời gian xử lý TB (MTTR), node trực tuyến.
- Lưới 2×2 co giãn theo màn hình: xu hướng xếp chồng theo mức độ, top node (kèm hình mức độ cao nhất), nhịp theo giờ/thứ, cơ cấu mức độ.
- Bản đồ nhiệt một sắc xanh, **số hiển thị ngay trong ô**.
- Bảng lịch sử bỏ khỏi trang này, thay bằng liên kết sang Cảnh báo.
- Chip "Dữ liệu minh họa" chỉ có trong prototype. Bản thật chỉ dùng dữ liệu backend.
- Khi kỳ trước không có dữ liệu thì ghi "Chưa đủ dữ liệu kỳ trước" thay vì so sánh với 0.

**Vì sao**

- Số liệu thống kê chỉ có giá trị nếu đáng tin: trộn dữ liệu giả vào KPI là lỗi nghiêm trọng nhất của trang này, nên quy tắc là "không bao giờ trộn, không bao giờ sinh ngẫu nhiên".
- MTTA và MTTR là hai số người quản lý thực sự hỏi, đo hiệu quả ứng phó chứ không chỉ khối lượng cảnh báo. Trong prototype hai số này là giá trị minh họa cố định, bản thật phải tính từ nhật ký xử lý.
- Bản đồ nhiệt có số trong ô vì thang màu một sắc vẫn khó đọc chính xác, số giải quyết điều đó và không phụ thuộc màu.
- Bỏ biểu đồ "12 phút gần nhất": thứ đó thuộc về việc vận hành (đã có hàng đợi cảnh báo), không thuộc trang thống kê.
- Bỏ bảng lịch sử vì trùng với trang Cảnh báo (chế độ "Tất cả").

### 3.5 Giám sát cảm biến

**Hiện trạng**

- Trạng thái "ĐÃ KẾT NỐI" dựa vào việc có cảm biến, không dựa vào dữ liệu tới.
- Bộ vẽ thêm giá trị cuối mỗi 200ms dù không có tick mới, nên biểu đồ lặp giá trị (`SensorChartsPage.xaml.cs:111-112, 221-231`).
- "Lịch sử" tính theo số điểm (30/60/100) thay vì theo thời gian.
- Bộ đếm "Cảnh báo" dùng `>= Warning`, mà enum xếp Offline sau Critical nên cảm biến offline cũng bị đếm là cảnh báo (`:758`).
- Chữ trạng thái 8pt bằng tiếng Anh. Trục Y mực nước đặt 0-3 nhưng đơn vị "mm".
- Nút phóng to/xóa/kéo cỡ ẩn tới khi rê chuột.

**Thiết kế mới**

- Bố cục 2×2, 3×3 hoặc 4×3, khoảng thời gian chọn theo thời gian thực (5 phút, 1 giờ, 24 giờ).
- Nút "Lấp đầy bằng cảm biến bất thường": ưu tiên nghiêm trọng, rồi cao, rồi trung bình, rồi offline (mỗi node offline chỉ chiếm một thẻ).
- Mỗi thẻ vẽ đường **ngưỡng cảnh báo và ngưỡng khẩn cấp** (đường đứt) ngay trên biểu đồ, kèm chú thích giá trị ngưỡng.
- Cảm biến mất kết nối không vẽ đường, ghi "Không có dữ liệu mới. Mất kết nối từ 08:12."
- Danh sách bên trái gom theo node, tự mở node có cảm biến bất thường, có ô tìm kiếm.
- Nút phóng to và bỏ khỏi bảng luôn hiện, Esc để thu nhỏ.

**Vì sao**

- Giá trị đơn lẻ không nói lên gì: người trực cần biết nó đang cách ngưỡng bao xa và đang đi lên hay xuống, nên ngưỡng nằm trên biểu đồ.
- Một đường phẳng cho cảm biến offline là thông tin sai (trông như "ổn định"), nên thay bằng thông báo.
- Mặc định hiển thị cảm biến bất thường thay vì 9 cảm biến đầu danh sách, vì với 190 cảm biến người trực không thể tự chọn ra thứ cần xem.
- Mỗi node offline chỉ một thẻ để năm cảm biến cùng mất kết nối không chiếm nửa bảng (lỗi này tìm ra khi kiểm tra ảnh chụp prototype).

### 3.6 Camera giám sát

**Hiện trạng**

- Thẻ cảnh báo **không có video**: vùng video chỉ là nền tối kèm chữ, và thiếu các nút luồng/ghi/chụp/phóng to (`LiveVideoPage.xaml:588-684`). Người trực mất luồng hình đúng lúc có sự cố.
- Độ phân giải 320×240, 30 fps, 2,5 Mbps là hằng số cứng, hiển thị như thông số thật (`LiveVideoViewModel.cs:173-179`).
- Nút Ghi hình chỉ đổi một biến bool. Nút Chụp ảnh chỉ ghi Debug nhưng vẫn bấm được.
- Bố cục hiện tại (`SelectedLayoutText`) không hiển thị ở đâu.
- Toàn màn hình không có Esc, nút độ phân giải không có trạng thái chọn.

**Thiết kế mới**

- Bố cục 1×1, 2×2, 3×3, 4×4 với trạng thái chọn rõ.
- Camera đang cảnh báo **tự được ghim vào ô đầu tiên và vẫn phát hình**, có viền đỏ, hình ▲ và nhãn CẢNH BÁO. Banner phía trên có nút "Xem ngay" để phóng to.
- Danh sách camera bên trái xếp camera cảnh báo lên đầu, thu gọn được.
- Mỗi ô có Ghi hình, Chụp ảnh, Phóng to **luôn hiện** ở chân ô. Chụp ảnh báo đã lưu vào Thư viện ảnh.
- Toàn màn hình có nút SD/VGA/HD với trạng thái chọn, Esc để thu nhỏ.

**Vì sao**

- Lỗi nghiêm trọng nhất của trang cũ: sự cố xảy ra thì hình biến mất. Thiết kế mới đảo ngược hoàn toàn: sự cố thì hình được ưu tiên.
- Thông số kỹ thuật (độ phân giải, fps) chỉ nên hiển thị khi lấy được từ luồng thật. Nếu chưa có thì hiện "—" thay vì số cứng. Prototype hiện "HD · 25 fps" chỉ để minh họa bố cục.
- Nút Ghi hình/Chụp ảnh chưa làm được thì phải tắt (disabled) hoặc ẩn, không để bấm được mà không có tác dụng.

### 3.7 Thư viện ảnh camera

**Hiện trạng**

- "Đến ngày" gửi lên là 00:00 nên **loại mất ngày kết thúc** (`SnapshotGalleryPage.xaml.cs:45`).
- Bấm Trước/Tiếp kích hoạt hai lần tải dữ liệu, gây đua nhau cập nhật lưới (`SnapshotGalleryViewModel.cs:102-117`, `.xaml.cs:86-100`).
- Tìm kiếm không reset về trang 1.
- Bấm vào ảnh không làm gì (`SelectionChanged` rỗng).
- Danh sách camera nạp sau trễ cố định 500ms, trống nếu backend chậm. Lỗi nạp ảnh bị nuốt im lặng.
- Thời gian hiển thị thiếu năm.

**Thiết kế mới**

- Lọc: camera, từ ngày, **đến hết ngày** (bao gồm cả ngày đó), Đặt lại.
- Lưới ảnh co giãn (cột tối thiểu 210px), mỗi ảnh có mã camera, node, thời gian đầy đủ cả năm.
- Phân trang có số trang, nút Trước/Tiếp vô hiệu ở đầu/cuối, đổi bộ lọc thì về trang 1.
- Bấm ảnh mở lớp xem ảnh gốc với ← → để duyệt, Tải xuống, Esc để đóng.
- Hai trạng thái rỗng: chưa chọn gì, và không có ảnh trong khoảng đã chọn.

**Vì sao**

- Thư viện ảnh phục vụ điều tra sau sự cố, nên đúng khoảng thời gian và duyệt nhanh là hai thứ quan trọng nhất.
- Lỗi ngày kết thúc bị loại là lỗi dữ liệu thầm lặng: người dùng tưởng đã xem hết nhưng thực tế thiếu cả một ngày.
- Duyệt bằng phím mũi tên vì khi điều tra, người dùng lướt hàng chục ảnh liên tiếp.

### 3.8 Quản lý thiết bị

**Hiện trạng**

- **Bộ lọc không tác dụng lên bảng**: `ApplyFilters` chỉ áp lên `FilteredDevices` mà XAML không bind. Vòng lặp node không có điều kiện lọc (`DevicesViewModel.cs:515-636`). Combo "Loại" có handler rỗng (`DevicesPage.xaml.cs:130-134`).
- Nút "Xuất báo cáo" không có handler.
- Phân đoạn trạng thái thiếu "Lỗi" và "Tắt" dù ViewModel hỗ trợ.
- Phê duyệt/Từ chối không hỏi. Nhập Node ID sai bị âm thầm ép về 1 (`:1137`). Lỗi phê duyệt không hiện đâu cả vì `StatusText` không được bind.
- Mỗi trang 8 dòng, chân trang ghi cứng `min(count, 12)`.
- Nhà sản xuất "Bosch/Hikvision", firmware, lần online cuối sinh cứng (`:446-467`), "Vừa xong" cho mọi cảm biến.

**Thiết kế mới**

- 5 ô đếm trạng thái (Tổng, Hoạt động, Cảnh báo, Lỗi, Ngoại tuyến) có hình mức độ.
- Thanh lọc **hoạt động thật**: tìm kiếm, loại (Có camera, Chỉ cảm biến), tuyến, trạng thái (Tất cả, Hoạt động, Cảnh báo, Lỗi, Ngoại tuyến).
- Bảng node xếp **node bất thường lên đầu**, không phân trang, cuộn để xem tiếp.
- Panel chi tiết bên phải: cảm biến và giá trị, camera, nút Trên bản đồ, Chỉnh sửa, Xóa node.
- Xóa node: hộp thoại nêu số cảm biến và camera sẽ bị gỡ, **bắt gõ lại mã node**.
- Tab Yêu cầu tham gia có huy hiệu số lượng. Mỗi dòng có ô Node ID kèm kiểm tra: số nguyên 1-254, không trùng ID đã dùng, báo lỗi rõ ràng. Phê duyệt có hộp thoại xác nhận, Từ chối bắt chọn lý do.

**Vì sao**

- Bộ lọc không hoạt động là lỗi chức năng, phải sửa trước khi nói đến thiết kế.
- Xếp node bất thường lên đầu vì người vào trang này thường để tìm "cái gì đang hỏng", không phải để duyệt theo mã.
- Gỡ node kéo theo cảm biến và camera, thao tác khó đảo ngược, nên là một trong số ít chỗ bắt gõ lại mã.
- Gán Node ID là việc cấp phát tài nguyên duy nhất: ID trùng làm hai thiết bị ghi đè dữ liệu nhau, nên kiểm tra trước khi cho phê duyệt, và phải hiện lỗi thay vì ép về 1.

### 3.9 Cấu hình trạm

**Hiện trạng**

- Đổi URL trung tâm trỏ lại cả trạm rồi tải lại cửa sổ chính mà không hỏi.
- Không theo dõi thay đổi chưa lưu, không có nút hoàn tác.
- Lỗi chỉ là một InfoBar chung, không đánh dấu từng ô.
- Nút Lưu nằm cuối cột phải, xa các ô bên trái trên màn hình rộng. Thông báo thành công không tự tắt.

**Thiết kế mới**

- Form một cột (tối đa 720px) chia 3 nhóm: Thông tin cơ bản, Thông tin liên hệ, Kết nối trung tâm (có nhãn cảnh báo "ảnh hưởng toàn trạm").
- Panel "Thay đổi chưa lưu" bên phải: liệt kê từng trường với giá trị cũ (gạch ngang) và mới, cùng nút Hoàn tác và Lưu cấu hình.
- Nút Lưu chỉ bật khi **có thay đổi và hợp lệ**. Từng ô báo lỗi ngay dưới nó (bắt buộc, định dạng URL, số điện thoại).
- Đổi URL thì hộp thoại nêu rõ URL cũ, URL mới và hậu quả "ứng dụng sẽ tải lại".
- Thông báo lưu tự tắt sau 4 giây.

**Vì sao**

- Cấu hình ít khi sửa nên người dùng không nhớ trường nào đã đổi. Bảng "Thay đổi chưa lưu" cho thấy chính xác sắp lưu gì.
- Nút Lưu nằm ngay cạnh bảng thay đổi nên luôn trong tầm mắt.
- Chỉ một trường (URL trung tâm) có thể làm trạm mất liên lạc với trung tâm, nên chỉ trường đó cần xác nhận thêm.

### 3.10 Quản trị người dùng

**Hiện trạng**

- Khóa/mở khóa phải qua hộp thoại sửa đầy đủ.
- Bảng vai trò chỉ hiện số quyền, muốn xem tập quyền phải mở hộp thoại sửa.
- Xác thực lỗi chỉ chuyển tiêu điểm, không có thông báo (`UserManagementPage.xaml.cs:389-420`). Tạo mới không kiểm tra độ dài mật khẩu, sửa thì có (6 ký tự).
- Hộp thoại dựng thủ công (`CreateStyledDialog`, thanh Lưu/Hủy riêng) dễ vỡ. Mã trong code-behind dùng bộ token màu thứ hai song song với `Dk*` trong XAML.
- `SeedFallbackRoles()` chạy ngay trong constructor, nên khi tải lỗi, vai trò dự phòng có thể vẫn hiện cạnh thông báo lỗi.

**Thiết kế mới**

- Bảng người dùng có nút Khóa/Mở khóa, Sửa, Xóa ngay trên dòng. Trạng thái dùng hình + chữ.
- Tab Phân quyền là **ma trận quyền × vai trò** (Có/Không) kèm số người dùng mỗi vai trò.
- **Chốt chặn:** không khóa được quản trị viên cuối cùng đang hoạt động, không xóa được chính tài khoản đang đăng nhập.
- Hộp thoại thêm/sửa báo lỗi ngay trong hộp: thiếu họ tên, thiếu tài khoản, tài khoản trùng, mật khẩu dưới 6 ký tự (áp dụng cả khi tạo mới).
- Nhật ký thao tác là drawer bên phải, không phải hộp thoại che màn hình.

**Vì sao**

- Khóa tài khoản là việc khẩn cấp (nhân viên nghỉ việc, nghi lộ mật khẩu), phải làm được bằng một cú bấm kèm xác nhận.
- Ma trận cho thấy "vai trò nào làm được gì" trong một cái nhìn, thứ mà con số "3 quyền" không nói được.
- Hai chốt chặn ngăn hai kiểu tự khóa hệ thống: khóa hết quản trị viên, hoặc tự xóa tài khoản đang dùng.
- Nhật ký là thứ người dùng tham chiếu khi đang xem bảng, nên để drawer cạnh bảng thay vì che bảng.

## 4. Lỗi ngoài phạm vi giao diện tìm thấy trong khảo sát

Các mục dưới đây không thuộc thiết kế giao diện nhưng cần xử lý.
Chưa mục nào được tôi tự xác minh trên mã, và chưa sửa mục nào.

| Mức | Vấn đề | Vị trí (theo khảo sát) |
|---|---|---|
| Cao | Mật khẩu bị ghi ra Debug output cùng body request đăng nhập, và toàn bộ response cũng bị ghi | `LoginPage.xaml.cs:105, 114` |
| Cao | Lỗi phân tích token bị nuốt, hàm vẫn trả thành công nên người dùng có thể vào ứng dụng không có phiên | `LoginPage.xaml.cs:142-146` |
| Cao | Thống kê dùng `MockDataService` trực tiếp và chèn dữ liệu giả vào KPI | `AnalyticsReportPage.xaml.cs:33, 86, 114-126` |
| Trung bình | Thông tin đăng nhập đi qua HTTP thường, mặc định `http://localhost:5080` | `LoginPage.xaml.cs:103-108` |
| Trung bình | Bộ lọc trang Thiết bị không tác dụng | `DevicesViewModel.cs:515-636` |
| Trung bình | "Đến ngày" của thư viện ảnh loại mất ngày kết thúc | `SnapshotGalleryPage.xaml.cs:45` |
| Trung bình | Trạng thái xác nhận cảnh báo ghi cứng tên "Current User" | `AlertsViewModel.cs:744, 768, 781` |
| Trung bình | Cảm biến offline bị đếm là "cảnh báo" do so sánh enum | `SensorChartsPage.xaml.cs:758` |
| Thấp | Trang camera hiển thị fps/độ phân giải/bitrate cứng | `LiveVideoViewModel.cs:173-179` |
| Thấp | Spinner bind bool vào Visibility không có converter, chưa xác minh có chạy | `ConfigurationPage.xaml:178` |

Hai lỗi giao diện tôi đã **tự xác minh** và gỡ trong bản WinUI của Dashboard:

- Số liệu cảm biến giả cứng trong popup bản đồ.
- `SimulateAlertDetection` tự bật cảnh báo giả sau 15 giây.

## 5. Giới hạn của prototype và báo cáo này

- Prototype là HTML/JS với **dữ liệu tổng hợp**. Không có kết nối backend, không chạy trong WinUI.
- Bản đồ là SVG minh họa, không phải bản đồ MapLibre thật.
- Camera là ô giả lập, không phát luồng.
- Dashboard WinUI (đã sửa trước đó) build thành công nhưng **chưa chạy thử được** trên máy này vì thiếu Windows App Runtime 1.8, nên chưa có ảnh chụp thực tế để đối chiếu với prototype.
- Các trang khác chưa được cài đặt vào WinUI, chỉ có thiết kế.
- Chưa có kiểm thử với người dùng thật. Mọi lập luận trong báo cáo dựa vào nguyên tắc trong `PRODUCT.md` và đọc mã, chưa đo thời gian thao tác.
- Prototype đã kiểm tra 13 luồng tương tác bằng script (xác nhận cảnh báo, lọc rỗng, lọc thiết bị, kiểm tra Node ID, chốt chặn người dùng, xác nhận đổi URL, xem ảnh, đăng nhập sai) và không có lỗi JS. Bốn lỗi hiển thị tìm thấy qua ảnh chụp đã được sửa.

## 6. Thứ tự triển khai vào WinUI đề xuất

1. **Sửa lỗi dữ liệu và bảo mật** (mục 4, các dòng mức Cao): đây không phụ thuộc thiết kế và rủi ro nhất.
2. **Ngôn ngữ chung:** module shell, bộ nhãn và hình mức độ (có phân tách `Thấp` / `Bình thường`), ô đếm kiêm bộ lọc, hộp thoại xác nhận theo mức rủi ro.
3. **Cảnh báo** (giá trị vận hành cao nhất): master-detail và quy trình 5 bước.
4. **Camera:** ghim camera cảnh báo giữ nguyên video.
5. **Thiết bị:** sửa bộ lọc, xác thực Node ID.
6. **Cảm biến và Thống kê:** thêm đường ngưỡng, bỏ dữ liệu giả.
7. **Thư viện ảnh, Cấu hình, Người dùng, Đăng nhập.**

Mỗi bước nên chạy thử trên máy có Windows App Runtime và chụp ảnh đối chiếu với prototype trước khi sang bước sau.
