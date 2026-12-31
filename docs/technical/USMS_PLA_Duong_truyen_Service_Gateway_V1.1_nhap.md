# USMS — Phụ lục A Đường truyền Service ↔ Gateway

V1.1 — bản nháp, chờ duyệt · 15/12/2026

| Phiên bản | Trạng thái | Người duyệt | Ngày duyệt |
| --- | --- | --- | --- |
| V1.1 | Bản nháp, chờ duyệt | — | — |

**Người đọc**: lập trình viên hai đầu MQTT (phần MQTT trên Pi Gateway, Phần 1 của Service). Tệp nêu hợp đồng của đường: chủ đề, khoá chính, mã kết quả và nguyên tắc giao nhận, gia nhập, danh sách đã duyệt, lệnh, mất kết nối; GI ở Tệp 06, video ở Phụ lục C, kết luận trạng thái ở *Tệp 00, Mục 5.2*.

**Thuật ngữ riêng** (ngoài *Tệp 00, Mục 0.1*)

| Thuật ngữ | Nghĩa |
| --- | --- |
| Bản ghi, mục | Bản ghi: đơn vị dữ liệu truyền thông tuyến giao qua GI. Mục: bản ghi đã đóng gói trong `data`, `event` |
| Bảng mã | Danh mục mã loại dữ liệu, sự kiện, trạng thái, lệnh, cấu hình của đội nhúng, có số phiên bản |
| Sự thật kết nối | Điều Gateway thấy về kênh của từng Node mà Station không tự thấy |
| Hạn sống | Message Expiry Interval của MQTT v5: quá hạn thì broker bỏ bản tin chưa giao |

## 1. Phạm vi và hai đầu

| Đầu | Làm | Không làm |
| --- | --- | --- |
| Phần MQTT trên Pi Gateway (Tệp 06) | Đóng gói bản ghi lên; đăng trạng thái Gateway, sự thật kết nối, chỉ số hai kênh, yêu cầu gia nhập; phân giải lệnh, báo trạng thái lệnh; nhận danh sách đã duyệt | Loại trùng hai kênh, chọn đường, kết luận trạng thái, gửi bù |
| Service (Phần 1) | Đọc bản tin của Gateway, bỏ bản tin lặp, chuyển tới cụm cần dùng; gửi lệnh, theo dõi theo mã lệnh; đăng danh sách đã duyệt | Đọc gói của Node, loại trùng hai kênh, xét đường, tự gửi lại lệnh |

Ở đầu Station, Phần 1 là nơi duy nhất trong Service dùng MQTT: một kết nối broker, báo dữ kiện "kết nối MQTT" cho sức khoẻ Station; chỉ nhận mục của Node trong danh sách đã duyệt theo Kho dữ liệu (Node tạm dừng vẫn nhận); không ghép đôi, không chờ, không sắp lại thứ tự trên đường dữ liệu; nơi dùng chậm không làm tắc nơi dùng khác.

Phụ lục nêu mỗi loại bản tin phải mang gì, đi theo chủ đề nào, giao nhận thế nào ✅. **Cấu trúc gói** (mã hoá, tên chủ đề, tên khoá) chưa chốt 🔲: hai đầu chốt khi hiện thực, đổi thì đổi đồng thời; chỉ buộc đạt real-time với số gói ít nhất (Mục 4). Tên dưới đây là tên tạm.

## 2. Kết nối, broker, phiên

Broker Mosquitto là dịch vụ Windows tại Station, bật lưu bền, chạy khi chưa ai đăng nhập Windows ✅. MQTT v5 trên TCP 1883, không mã hoá, trong mạng riêng ✅. Mỗi Gateway và Service một tài khoản broker 🆕. Phiên bền, keepalive 10 s 📐, Gateway đặt LWT trên `status` (Mục 5.2). Nối lại có giãn cách 📐, cả hai bên. Pi Gateway đồng bộ giờ với PC Station, chỉ để đo độ trễ.

**Phân quyền chủ đề** 🆕. Gateway chỉ đăng chủ đề chiều lên của mình, chỉ đăng ký `cmd`, `registry` của mình. Service đăng `cmd`, `registry` mọi tuyến, đăng ký từng chủ đề chiều lên.

## 3. Thuộc tính giao nhận ✅

| Thuộc tính | Bảo đảm | Không bảo đảm |
| --- | --- | --- |
| Không xử lý lặp | Mỗi bản ghi tới nghiệp vụ không quá một lần: loại trùng hai kênh chỉ ở Gateway; Station bỏ bản tin QoS 1 lặp theo (`gw`, `boot`, `seq`), nhớ 60 s 📐, `boot` đổi thì xoá | Lần đo bị gửi lại thành bản ghi mới khi không có mốc lấy mẫu |
| Nhận đủ | Chủ đề QoS 1 tới nơi khi broker và mạng thông, trong hạn sống | Chủ đề QoS 0 có thể mất khi mạng, broker có sự cố |
| Biết mình thiếu | Mọi khoảng mất thành khoảng thiếu quan sát (*Tệp 00, Mục 5.5*); số bản tin Gateway bỏ có bộ đếm | — |

**Hạn sống.** Mọi bản tin QoS 1 chiều lên, trừ `join`, có hạn sống để MQTT không thành đường gửi bù: `event`, `raw` 30 s 📐; `cmd/state` bằng thời hạn còn lại của lệnh. `cmd` mang thời hạn tuyệt đối `until` (Mục 8).

**Lần đo đã nhận** 🆕. Khi mục mang mốc lấy mẫu `ts_src`, một lần đo là (điểm đo, `ts_src`): Station không lưu lại, không tính lại lần đo đã nhận, không để mẫu đến muộn ghi đè giá trị hiện tại (*Tệp 00, Mục 5.4*). ⏳ Chờ duyệt — Điểm quyết định 2

## 4. Chủ đề và khoá chung

Gốc `usms/{station}/gw/{gw}/` (tên tạm); `{gw}` là số tuyến; `{node}` là số hiệu Node do Station cấp, duy nhất toàn hệ thống.

| Chủ đề | Hướng | QoS | Giữ lại | Khi đăng | Mục |
| --- | --- | --- | --- | --- | --- |
| `data` | lên | 0 | Không | Dữ liệu đo, trạng thái khối của cả tuyến, gộp ≤ 100 ms 📐 | 5.1 |
| `event` | lên | 1 | Không | Ngay: sự kiện, cảnh báo Edge AI, mục khẩn | 5.1 |
| `status` | lên | 0 (LWT: 1) | Có | Khi đổi, định kỳ 📐; LWT khi Gateway mất | 5.2 |
| `node/{node}/link` | lên | 0 | Có | Khi đổi, định kỳ 📐, toàn bộ sau mỗi lần nối broker | 5.3 |
| `linkstats` | lên | 0 | Không | Mỗi 60 s 📐 | 5.4 |
| `raw` | lên | 1 | Không | Ngay: bản ghi không đóng gói được | 5.5 |
| `join` | lên | 1 | Không | Có yêu cầu gia nhập; gửi lại mỗi lần nối broker | 6 |
| `cmd/state` | lên | 1 | Không | Mỗi lần lệnh đổi trạng thái | 8 |
| `cmd` | xuống | 1 | Không | Khi có lệnh, cấu hình (cấu hình là một loại lệnh) | 8 |
| `registry` | xuống | 1 | Có | Khi danh sách đổi; khi Service khởi động | 7 |

**Khoá chung.** Bản tin chiều lên (trừ LWT) mang `v` (phiên bản hợp đồng, Mục 10), `gw`, `boot` (số lần khởi động phần MQTT, lưu bền), `seq` (một bộ đếm cho mọi chủ đề chiều lên, về 0 khi `boot` tăng), `ts`. Bản tin chiều xuống mang `v`, `ts`.

**Đóng gói ✅.** Gateway gom dữ liệu của nhiều Node trong tuyến vào một gói, gộp ngắn ≤ 100 ms 📐 rồi gửi, để tới Station gần thời gian thực với số gói ít nhất; sự kiện, mục khẩn đi ngay, không chờ gộp. Mã hoá gọn, giải mã nhanh 🔲. Mốc là mili-giây UTC. Mã từ bảng mã giữ nguyên số. Mốc nhận là lúc Station nhận (*Tệp 00, Mục 5.4*); `ts` và mốc Gateway nhận chỉ để đo độ trễ.

## 5. Dữ liệu lên

### 5.1. Đo, trạng thái khối, sự kiện, Edge AI: `data`, `event`

Khoá chung + `items`: mảng mục theo thứ tự nhận, có thể của nhiều Node; Node chưa duyệt không bao giờ có mục. Mỗi mục có `k` (loại: `meas` dữ liệu đo · `state` trạng thái khối · `evt` sự kiện tự trị · `ai` cảnh báo Edge AI), `node`, `blk` (khối sinh), `t`, `ch` (lúc Gateway nhận, kênh đến trước: chỉ để đo, Station không rẽ nhánh theo kênh), cùng nội dung theo loại: giá trị đo (mọi giá trị trong một mục thuộc cùng một lần lấy mẫu), map trạng thái khối, mã sự kiện và tham số, nội dung Edge AI chuyển nguyên cho Phần 2 đọc 🆕. `data` chở `meas`, `state`; `event` chở `evt`, `ai` và mục khẩn. Kết quả lệnh đi qua `cmd/state`.

Tuỳ chọn `ts_src` ở `meas`, `evt`: mốc lấy mẫu tại nguồn; không xác định thì bỏ khoá, Station hiểu là "chưa rõ tuổi". ⏳ Chờ duyệt — Điểm quyết định 2

### 5.2. Trạng thái Gateway: `status`

Khoá: `state` (`online` · `offline`); phiên bản phần MQTT, phiên bản bảng mã, thời gian chạy; tình trạng GI, M2 (`ok` · `fail`); số Node đang kết nối, số yêu cầu gia nhập đang chờ; tình trạng đồng bộ giờ. Tuỳ chọn: `reg_rev` (`rev` danh sách đã duyệt mà truyền thông tuyến đang áp) và `pwr` (trạng thái kênh nguồn từng Node: đang cấp, ngắt theo lệnh, ngắt do bảo vệ), đổi thì đăng ngay. ⏳ Chờ duyệt — Điểm quyết định 2

**LWT**: `status` với `state` = `offline`, giữ lại, QoS 1. Tắt có kiểm soát thì phần MQTT tự đăng `offline` trước khi ngắt.

### 5.3. Sự thật kết nối: `node/{node}/link`

Gateway báo dữ kiện, Station kết luận; không có trường trạng thái tổng hợp. Khoá: `lan` (`up` · `down`), `rs485` (`up` · `down` · `unknown` khi M2 hỏng), mốc đổi gần nhất của mỗi kênh; `ip` thật của phiên LAN; mã phần cứng thấy trên LAN, trên RS485. Truyền thông tuyến chống báo chập chờn trước khi đổi 📐.

### 5.4. Chỉ số hai kênh: `linkstats` 🆕

Chỉ số truyền thông tuyến đã tính cho khoảng vừa qua, theo từng Node: theo lớp chiều lên (số bản ghi, tỉ lệ thấy ở cả hai kênh, tỉ lệ **chỉ đến qua một kênh khi kênh kia vẫn lên** — chỉ số quyết định, chênh lệch thời điểm tới hai kênh); theo kênh (tỉ lệ thời gian lên, số lần mất, gói lỗi); chiều lệnh (tỉ lệ có phản hồi, độ trễ). Mất một bản là mất số liệu khoảng đó.

### 5.5. Bản ghi lạ và sự kiện kỹ thuật

**`raw`**: khoá chung + nguyên byte bản ghi, phiên bản bảng mã, Node nếu biết, lý do (`NO_FORMAT` · `BAD_FORMAT` · `UNKNOWN_TYPE`); giới hạn cỡ và tần suất 📐, vượt thì chỉ đếm. Station lưu `raw` kèm lý do để truy vết, bóc tách lại khi có định dạng.

Station với bản tin không dùng được: không giải mã được, thiếu khoá, `k` lạ → bỏ bản tin hoặc mục, ghi nhật ký; `v` khác phiên bản chính → bỏ, sự kiện kỹ thuật "lệch phiên bản"; khoá lạ → bỏ qua khoá; mục của Node không có trong danh sách đã duyệt theo Kho dữ liệu → bỏ mục, sự kiện kỹ thuật; `ip` lệch hồ sơ Node → sự kiện "lệch IP", không tự sửa. Mỗi kết cục có bộ đếm riêng.

## 6. Gia nhập

**`join`** (lên): cặp mã phần cứng `pi_uid`, `nh_uid` (`nh_uid` rỗng nếu M1 hỏng, hoặc khi hạ tầng chỉ có một mã cho cả Node ⏳ Chờ duyệt — Điểm quyết định 10); lý do (`1` thiết bị mới · `2` thay mạch · `3` thiết bị đã thu hồi chào lại); Node cũ trùng mã khi lý do 2, 3; IP của phiên; lần chào đầu, số lần đã chào. Phần MQTT gửi lại mỗi lần nối broker tới khi `registry` có mục cho mã đó. Station gộp yêu cầu trùng theo mã phần cứng; IP không phải định danh. Quy tắc gia nhập: Tệp 06, UC-6.3.

## 7. Danh sách đã duyệt

**`registry`** (xuống, giữ lại): `v`, `ts`, `rev`, `items` (mỗi mục: `node`, `pi_uid`, `nh_uid`, `st` = `approved` · `rejected` · `revoked`). Mỗi lần danh sách một tuyến đổi, Station đăng lại **toàn bộ**, gộp thay đổi trong cùng giây; đăng lại khi Service khởi động và khi nối lại broker mà còn quyết định chưa gửi. Thu hồi thì đăng ngay. Ba mức Đã lưu, Đã gửi, Đã áp: *Tệp 00, Mục 5.6*.

**`rev` chỉ tăng** 🆕: lớn hơn mọi `rev` Station biết cho tuyến, kể cả số đọc được ở hiện trường sau phục hồi Kho dữ liệu. Phần MQTT bỏ bản có `rev` không lớn hơn bản đang giữ; lớn hơn thì lưu bền và giao truyền thông tuyến, nơi nhận ngay Node vừa duyệt, đóng phiên ngay Node `revoked`.

**Xác nhận đã áp** 🆕. Quyết định "Đã áp" khi `reg_rev` (Mục 5.2) trong `status` phát mới của lần tái đồng bộ hiện tại không nhỏ hơn `rev` của lần đăng đầu chứa quyết định. Dữ kiện về Node không phải xác nhận. Chưa có `reg_rev` thì dừng ở "Chờ xác nhận áp". ⏳ Chờ duyệt — Điểm quyết định 2

**Sau phục hồi Kho dữ liệu** 🆕 ⏳ Chờ duyệt — Điểm quyết định 15. Mỗi tuyến vào trạng thái "chờ đối chiếu sau phục hồi", lưu vào Kho dữ liệu, giữ qua khởi động lại; trong lúc chờ Station **không đăng `registry` của tuyến đó**, truyền thông tuyến áp danh sách đang có. Service đăng ký `registry` của tuyến một lần để đọc bản giữ lại, rồi huỷ. Admin đối chiếu bản trong Kho dữ liệu với bản đã đăng gần nhất (bản giữ lại, `reg_rev` nếu có), sửa, xác nhận từng tuyến; lúc đó Station mới đăng bản trong Kho dữ liệu, `rev` theo quy tắc trên.

## 8. Lệnh, cấu hình, mã kết quả

**`cmd`** (xuống): `id` (mã lệnh UUID Station cấp); Node đích (`0` là chính Gateway) và khối đích; `kind` (`cmd` điều khiển · `cfg` cấu hình, kèm phiên bản cấu hình `cfg_ver`); `op`, `args` dạng đặt trạng thái, thiết bị chạy lâu luôn có thời lượng, phần MQTT phân giải theo bảng mã; `until` thời hạn tuyệt đối ≤ 110 s 📐 kể từ `ts`.

**Station** chỉ kiểm, về truyền thông, Gateway của tuyến đang kết nối và thời hạn hợp lệ ✅ (lệnh nguồn: thêm Gateway đã báo hỗ trợ, Mục 10); không xét đường, không tự gửi lại: muốn gửi lại, người trực ra lệnh mới. **Phần MQTT** kiểm: mã lệnh đã gặp trong khoảng nhớ 📐 thì đăng lại trạng thái cuối; rồi cấu trúc, Node đã duyệt, lệnh có trong bảng mã; rồi thời hạn; rồi giao truyền thông tuyến. Không xếp hàng lệnh chờ đường.

**`cmd/state`** (lên): `id`, `st`, `att` (số lần đã gửi xuống khối đích), lý do đọc được, `code` (mã phản hồi của khối đích: `0` thành công · `1` lỗi thực thi · `2` gián đoạn · `3` tham số sai hoặc không hỗ trợ · còn lại khối đích định nghĩa); tuỳ chọn: phần còn lại của phản hồi `result`, `cfg_ver` khối đích báo đang chạy, độ trễ, kênh mang phản hồi, cờ `late`. Mã lý do: `BAD_CMD` · `NOT_APPROVED` · `UNSUPPORTED` · `NO_PATH` · `TOO_BIG`.

| `st` | Khi | Kết cục tại Station (*Tệp 00, Mục 5.6*) |
| --- | --- | --- |
| `SENT` | Truyền thông tuyến đã gửi xuống; trạng thái duy nhất chưa kết thúc | Đang chờ |
| `REJECTED`, `UNREACHABLE` | Phần MQTT từ chối; truyền thông tuyến không còn đường hoặc lệnh quá lớn | Không thực hiện; hiện nguyên văn lý do |
| `EXPIRED`, `att` = 0 | Quá `until` trước khi giao xuống | Không thực hiện |
| `EXPIRED`, `att` > 0 hoặc thiếu | Quá `until` khi đang chờ phản hồi | Chưa rõ |
| `DONE` | `code` = 0 | Đã thực hiện |
| `FAILED` | `code` khác 0 và 2; đích `gw` áp tham số không được | Lệnh: không thực hiện. Cấu hình: Mục 8.2 |
| `INTERRUPTED`, `TIMEOUT` | `code` = 2; hết lượt gửi lại của truyền thông tuyến | Chưa rõ |

Station còn ghi "chưa rõ" khi quá `until` + 10 s 📐 chưa có trạng thái kết thúc, hoặc Service khởi động lại khi lệnh đang chờ. `late` chỉ ghi "kết quả đến muộn", không đổi kết cục.

### 8.1. Lệnh nguồn Node 🆕

⏳ Chờ duyệt — Điểm quyết định 12. Lệnh nguồn nhắm tới kênh nguồn tại Gateway: `node` = 0, khối đích `gw`, `op` thuộc nhóm chu trình (ngắt rồi tự cấp lại), cấp, ngắt; `args` nêu Node. Gateway chỉ đòi Node đã duyệt, không đòi Node có phiên. `DONE` khi kênh nguồn đã đổi. Bên chưa hỗ trợ trả `REJECTED` / `UNSUPPORTED`, không áp gì. Cấu hình đích Gateway là việc riêng, tách với lệnh nguồn.

### 8.2. Kết quả cấu hình 🆕

⏳ Chờ duyệt — Điểm quyết định 12. Cấu hình áp được một phần: `st` = `FAILED`, không bao giờ `DONE`. Khi hai bên cùng hỗ trợ phiên bản phụ có nghĩa này, `result` mang tham số đã áp và bị từ chối kèm lý do, `cfg_ver` thành tuỳ chọn; không thì `DONE` phải kèm `cfg_ver`, kết quả tính theo cả bộ. Station chỉ ghi "đã khớp" cho tham số khối đích xác nhận đã áp.

## 9. Mất kết nối, không gửi bù

**Không gửi bù** ✅. Phần MQTT gửi xong là bỏ, không xếp hàng khi mất broker; ngoại lệ: `join` và `cmd/state` còn hạn. Dữ liệu bù của hạ tầng không lên Station; truyền thông tuyến đánh dấu, phần MQTT chỉ đếm. ⏳ Chờ duyệt — Điểm quyết định 8

| Tình huống | Phần MQTT | Station |
| --- | --- | --- |
| Gateway mất broker | Bỏ bản tin đang chờ, trừ ngoại lệ trên | LWT hoặc im lặng quá 90 s 📐: mất Gateway, một sự cố cho cả tuyến; từ chối lệnh mới cho tuyến |
| Gateway nối lại | Đăng `status`, `link` mọi Node; gửi lại `join` đang chờ | Mở lần tái đồng bộ (*Tệp 00, Mục 5.3*) |
| GI lỗi, MQTT còn | `status` mang GI `fail`; `link` chỉ là tham chiếu | Tuyến Suy giảm "GI lỗi"; lệnh vẫn gửi; GI về `ok` mở lần tái đồng bộ |
| Phần MQTT khởi động lại | `boot` tăng, `seq` về 0; giao lại `registry` đã lưu, không chờ broker | Xoá bộ nhớ `seq` của Gateway đó |
| Station mất broker | — | Quá 10 s 📐: mất MQTT ở Station, một cảnh báo Hệ thống trạm, mọi tuyến Chưa biết; luật "Gateway im lặng" tạm ngưng. ⏳ Chờ duyệt — Điểm quyết định 9 |
| Station nối lại, Service khởi động lại | — | Bản tin giữ lại chỉ là tham chiếu; `event` còn hạn thành tín hiệu "đến trễ"; đăng `registry` chưa gửi |

## 10. Tương thích, phiên bản phụ

`v` mang phiên bản chính.phụ bên gửi hỗ trợ (bản cơ sở 1.0); hỗ trợ phụ n là hỗ trợ mọi phụ nhỏ hơn. Thay đổi không tương thích: tăng phiên bản chính, bên nhận bỏ bản tin khác phiên bản chính, chỉ chủ trì quyết. Thêm khoá tuỳ chọn: tăng phiên bản phụ, bên nhận bỏ qua khoá lạ. Đổi nghĩa, đổi hành vi: tăng phiên bản phụ, mỗi bên chỉ dùng nghĩa mới khi bên kia đã báo hỗ trợ.

**Phiên bản phụ đề xuất** 🆕: một bản thêm `reg_rev`, `ts_src`, `pwr` (⏳ Chờ duyệt — Điểm quyết định 2); một bản thêm lệnh nguồn, kết quả từng tham số, `cfg_ver` tuỳ chọn (⏳ Chờ duyệt — Điểm quyết định 12). Khoá tuỳ chọn hạ tầng chưa cấp thì bỏ khoá; Station chạy đúng cả hai trường hợp. Thiếu hỗ trợ một phía thì hai bên làm như bản 1.0.

*USMS — Phụ lục A Đường truyền Service ↔ Gateway, V1.1 — bản nháp, chờ duyệt*
