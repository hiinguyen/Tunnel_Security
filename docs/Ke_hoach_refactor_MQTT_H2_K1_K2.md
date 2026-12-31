# Kế hoạch tái cấu trúc đường MQTT Pi Gateway ↔ Station (H2 + K1 + K2)

Phạm vi: việc H2, K1, K2 của Hải trong `docs/technical/Phan_cong_trien_khai_noi_bo.md`.
Căn cứ thiết kế: Phụ lục A (toàn bộ), Tệp 06 (UC-6.1…6.4), Tệp 00 Mục 5.1-5.4 và 5.10, Tệp 01 Mục 4 (hai mức bóc tách).
Báo cáo chỉ đọc mã, không sửa repo.
Số dòng `file:dòng` lấy theo bản làm việc hiện tại (nhánh master, có thay đổi chưa commit).
Mọi tên chủ đề, tên khoá, định dạng gói ở Mục 5 là **đề xuất**, vì Phụ lục A Mục 1 ghi "cấu trúc gói chưa chốt 🔲, tên dưới đây là tên tạm".

---

## 1. Hiện trạng

### 1.1. Các thành phần

| Thành phần | Tệp chính | Vai trò hiện tại |
| --- | --- | --- |
| LineGateway (C#, systemd, chạy trên Pi Gateway "NM") | `LineGateway/Program.cs:6-21` | Một tiến trình gộp: máy chủ GSAN, cửa MQTT, nhận video UDP, metadata YOLO TCP, đẩy video WebSocket lên PC |
| Máy chủ GSAN (truyền thông tuyến, chỉ kênh LAN TCP) | `LineGateway/Gsan/GsanServer.cs:9-97`, `GsanSession.cs:14-164`, `NodeSessionTable.cs:10-82`, `DownlinkRouter.cs:10-44`, `TcpNodeLink.cs:8-29` | Nghe TCP 9300, mỗi Node một phiên, dịch bắt tay A1/A3, chuyển A7/A4 lên, định tuyến lệnh xuống |
| Cửa MQTT trên Gateway | `LineGateway/Mqtt/MqttLineUplink.cs:17-221`, `LineCredentialsStore.cs:8-27` | Xin cấp tuyến, nối broker có LWT, đăng khung Node nguyên dạng theo từng Node, nhận lệnh xuống |
| Video trên Gateway | `LineGateway/Video/VideoReceiver.cs`, `MetaReceiver.cs`, `CameraForwarder.cs`, `CameraForwarderPool.cs` | Nhận mảnh JPEG UDP 6000 và metadata TCP 6002 từ Node, ghép, đẩy WebSocket `ws://.../ws/camera/CAM-L{k}-N{n}/ingest` |
| Hợp đồng dùng chung | `WireProtocol/GatewayTopics.cs:33-213`, `WireFrameCodec.cs`, `GsanMessages.cs`, `NodeMessages.cs`, `SensorTlvCodec.cs`, `MetaTlv.cs`, `SensorValues.cs` | Cây chủ đề `ts/...`, khung nhị phân Start/Cmd/Len/NodeId/Payload/CRC/Stop, TLV cảm biến |
| Đầu Station: kết nối MQTT | `BackendV2/Gateway/Mqtt/MqttConnectionService.cs:18-283` | Một client, đăng ký wildcard, hai hàng đợi (điều khiển, dữ liệu), worker tuần tự |
| Đầu Station: phân loại bản tin | `BackendV2/Gateway/GatewayMessageRouter.cs:17-182` | Giải khung, kiểm Node ID, chặn Node chưa tham gia, chuyển cho dịch vụ theo (chủ đề con, mã lệnh) |
| Đầu Station: giải mã dữ liệu đo | `BackendV2/Gateway/Ingestion/SensorIngestion.cs:12-97`, `SensorFrameDecoder.cs:25-89`, `SensorCatalog.cs:16-160` | Bóc TLV A7 tại Station, chọn mốc thời gian, tự lập cảm biến, phân mức, ghi, đẩy realtime |
| Đầu Station: lệnh | `BackendV2/Gateway/Commands/CommandDispatcher.cs:27-115`, gọi từ `BackendV2/Controllers/NodeCommandsController.cs:44-113` | Gửi khung xuống `ts/{line}/n/{node}/down`, chờ phản hồi cùng mã lệnh, **tự gửi lại** |
| Đầu Station: gia nhập Node | `BackendV2/Gateway/Provisioning/NodeJoinService.cs:23-370`, `DeviceKeyStore.cs` | Thách đố A1 bằng MAC với khoá thiết bị, tự cấp Node ID 1..254 theo tuyến |
| Đầu Station: cấp tuyến cho Gateway | `BackendV2/Gateway/Provisioning/GatewayProvisioningService.cs:33-331`, `Mqtt/DynamicSecurityClient.cs` | Gateway mới xin `ts/prov/{hw}/req`, Admin duyệt, tạo tài khoản và ACL broker theo tuyến |
| Đầu Station: sức khoẻ | `BackendV2/Gateway/Health/HealthTracker.cs:22-207`, `DeviceHealthService.cs:19-339` | Node online/offline theo hạn 30 s, Gateway theo `state` online/offline |
| Đường lên Trung tâm | `BackendV2/Gateway/Uplink/UplinkPublisher.cs:19-205` | Đăng `center/{stationId}/...` (ngoài phạm vi V1, đề xuất bỏ theo việc X) |
| Bộ giả lập Gateway + Node | `NodePublisherSim/SimulatedGateway.cs:17-363`, `SimulatedNode.cs`, `SimControlServer.cs:27-176` | Tự đóng vai LineGateway, **nói thẳng MQTT, không chạy LineGateway thật**; HTTP `127.0.0.1` `/inject`, `/clear`, `/state` |
| Bộ phát lỗi | `AlertInjector/SimClient.cs:23-48`, `MainForm.cs` | Gọi HTTP của SimControlServer để ép giá trị cảm biến |
| Camera giả lập | `CameraPublisherSim/Program.cs:3-91`, `CameraPublisher.cs` | Đẩy JPEG qua WebSocket thẳng vào BackendV2, không qua Gateway |
| Node thật (Python) | `NodeAgent/gsan_client.py`, `gsan_protocol.py`, `camera_stream.py` | Client GSAN TCP tới LineGateway, phát video UDP |

### 1.2. Cây chủ đề và gói tin hiện tại

Gốc `ts/` (`WireProtocol/GatewayTopics.cs:49-68`).

| Chủ đề hiện tại | Hướng | QoS / giữ lại | Nội dung | Nơi phát / nhận |
| --- | --- | --- | --- | --- |
| `ts/{line}/gw/state` | lên | 1, giữ lại | Chuỗi `online` / `offline`; cũng là LWT | `MqttLineUplink.cs:161-162, 181, 86-88` → `GatewayMessageRouter.cs:67-69` |
| `ts/{line}/gw/status` | lên | 1, giữ lại | JSON `{uptimeSeconds, nodes, bufferFillPercent=0, version}` mỗi 30 s | `MqttLineUplink.cs:184-193` → `GatewayMessageRouter.cs:71-73` |
| `ts/{line}/n/{node}/up/data` | lên | 0 | Khung LAN chứa A7 (TLV), Gateway chèn TLV mốc thời gian nếu thiếu | `GsanSession.cs:114-116, 155-163`, `MqttLineUplink.cs:46-51` |
| `ts/{line}/n/{node}/up/status` | lên | 1, giữ lại | Khung LAN A4 (KeepAliveStatus) đổi từ heartbeat GSAN | `GsanSession.cs:118-120`, `GsanMessages.cs:295-306` |
| `ts/{line}/n/0/up/join` | lên | 1 | Khung A1: ID vật lý 4 byte, hoặc ID + MAC | `GsanSession.cs:80-92` |
| `ts/{line}/n/0/up/config` | lên | 1 | Khung A3 xác nhận cấp Node ID | `GsanSession.cs:94-108` |
| `ts/{line}/n/{node}/up/config`, `up/ack` | lên | 1 | Phản hồi A2/A3, A5/A6 (chỉ bộ giả lập phát; LineGateway thật không phát) | `SimulatedGateway.cs:272`, router `GatewayMessageRouter.cs:135-143` |
| `ts/{line}/n/{node}/down` | xuống | 1 | Khung A1 thách đố, A3 cấp ID, A2/A3/A5/A6 lệnh; Node 255 là phát cả tuyến | `CommandDispatcher.cs:49-50`, `NodeJoinService.cs` → `MqttLineUplink.cs:206-220` |
| `ts/prov/{hw}/req`, `resp` | lên / xuống | 1 | JSON xin cấp tuyến và kết quả (kèm tài khoản broker) | `MqttLineUplink.cs:101-151`, `GatewayProvisioningService.cs:88-305` |

Không có khoá chung `v`, `gw`, `boot`, `seq`, `ts` nào trên bất kỳ chủ đề nào.
Mỗi bản tin là **một khung của một Node**, không gom nhiều Node, không gộp theo thời gian.

### 1.3. Ai giải mã gì

- Gateway chỉ bóc khung GSAN (CRC tính từ Command) và đóng lại thành khung LAN (CRC tính từ Start): `GsanServer.cs:68-84`, `MqttLineUplink.cs:48`.
- Gateway **không** đọc TLV cảm biến, trừ việc kiểm và chèn TLV mốc thời gian: `GsanSession.cs:155-163`.
- Station giải khung LAN (`GatewayMessageRouter.cs:84-88`), rồi **giải TLV cảm biến** (`SensorFrameDecoder.cs:41-85`) với bảng loại cứng trong mã (`SensorFrameDecoder.cs:32-39`, `WireProtocol/SensorTypeByte.cs`).
- Station giải KeepAlive A4 (`GatewayMessageRouter.cs:130-133`) và phản hồi lệnh (`CommandAck.TryDecode` trong `CommandDispatcher.cs:76`).
- Như vậy Station đang đọc gói của Node, trái Tệp 01 Mục 4 ("Gateway đọc gói Node, Station đọc bản tin Gateway") và Tệp 06 Mục 1.1.

### 1.4. Loại trùng, trạng thái, gửi lại

| Việc | Hiện trạng |
| --- | --- |
| Loại trùng hai kênh | Không có; chỉ có kênh LAN TCP, không có RS485 trong mã |
| Loại bản lặp do MQTT tại Station | Không có; bản QoS 1 lặp được xử lý hai lần |
| Đếm bản bị bỏ | Gateway bỏ im lặng khi mất broker (`MqttLineUplink.cs:39-43`, chỉ log Debug). Station bỏ bản cũ nhất khi hàng đợi đầy và chỉ đếm tổng (`MqttConnectionService.cs:45-50, 271-276`). Bản tin lạ chỉ có log cảnh báo có giãn cách (`GatewayMessageRouter.cs:163-181`), không có bộ đếm theo kết cục |
| Trạng thái Gateway | `online`/`offline` qua LWT; không có `boot`, không có GI/M2, không có `reg_rev` |
| Trạng thái Node | Station tự tính online/offline theo hạn 30 s (`GatewayOptions.cs:47`, `HealthTracker.cs:36-82`); Gateway `offline` thì Node thành Unknown (`HealthTracker.cs:105-107`), đúng tinh thần Tệp 00 Mục 5.3 |
| Gửi lại lệnh | **Station tự gửi lại** tới 3 lần, hạn 3 s mỗi lần (`CommandDispatcher.cs:64-90`, `GatewayOptions.cs:49-50`); test `tests/BackendV2.Tests/CommandDispatcherTests.cs` có ca `Retries_on_timeout_then_gives_up` khoá hành vi này (lỗi 9) |
| Mã lệnh | Không có; khung không mang mã giao dịch, khoá chờ theo (tuyến, Node, mã lệnh) (`CommandDispatcher.cs:24-35`) |
| Lệnh tới Node đã gắn | **Bị bỏ tại Gateway**: `GsanSession.HandleDownlinkAsync` chỉ xử lý thách đố và cấp ID, mọi lệnh khác vào nhánh mặc định "not supported in this release" (`GsanSession.cs:128-151`); phản hồi A2/A3/A5/A6 từ Node đã gắn cũng bị bỏ (`GsanSession.cs:122-124`). Đây gần như chắc là **lỗi 8 "lệnh không tới Node"**. Bộ giả lập che lỗi này vì tự trả lời lệnh (`SimulatedGateway.cs:308-330`) mà không đi qua LineGateway |
| Lưu bền ở Gateway | Chỉ tài khoản tuyến (`LineCredentialsStore.cs`); không lưu `boot`, danh sách, lệnh |
| Phiên MQTT | Cả hai đầu `CleanSession(true)` (`MqttLineUplink.cs:160`, `MqttConnectionService.cs:141`); keepalive 15 s |
| Phiên bản MQTT | Không đặt phiên bản giao thức tường minh; chưa dùng tính năng MQTT v5 nào (Message Expiry, User Properties) |
| Bảo mật kênh | Gateway mặc định TLS 8883 (`LineGatewayOptions.cs:13-15`); Station mặc định 1883 không TLS (`GatewayOptions.cs:8-10`); Dynamic Security cấp tài khoản và ACL theo tuyến (`DynamicSecurityClient.cs` khoảng dòng 83-97: đăng `ts/{k}/gw/#`, `ts/{k}/n/+/up/#`, đăng ký `ts/{k}/n/+/down`) |

### 1.5. Định danh và gia nhập hiện tại

- Node ID 1 byte **duy nhất trong một tuyến**, cấp bởi `NodeJoinService.AllocateAsync` (khối quanh `NodeJoinService.cs:254-310`), định danh chuỗi `L{k}-N{n}` (`DeviceIds.cs:9`).
- Thiết bị nhận ra bằng **một** ID vật lý 32 bit (`GsanJoin.TryDecodeRequest`, `GsanMessages.cs:225`).
- Gia nhập tự động khi khoá thiết bị khớp (thách đố MAC, `NodeJoinService.cs` khoảng dòng 225-251); chỉ thiết bị lạ hoặc đã thu hồi mới vào danh sách chờ (`NodeJoinService.cs:190-212`).
- Station tự cấp IP cho Node trong bản tin cấp ID (`NodeConfig.IpAddress`).
- Không có danh sách đã duyệt ở Gateway; Gateway không biết Node nào được phép, chỉ chuyển tiếp.

---

## 2. Đích đến theo Phụ lục A và Tệp 06

### 2.1. Trên Pi Gateway

Tách LineGateway thành ba lớp, vẫn có thể chạy chung một tiến trình (Phụ lục D #10 để ngỏ chạy chung hay tách):

1. **Truyền thông tuyến** (của đội nhúng về lâu dài; hiện tại là mã GSAN của ta làm thay):
   - Máy chủ GSAN LAN (giữ `GsanServer`, `GsanSession`, `NodeSessionTable`, `TcpNodeLink`), sau này thêm RS485 qua mạch Nhúng Gateway (M2).
   - Bóc tách gói Node thành **bản ghi** (Node, khối, loại, mã, giá trị thô, lúc và kênh đến trước, `ts_src` nếu có, dấu dữ liệu bù).
   - Loại trùng hai kênh, chọn đường, gửi lại lệnh trong hạn, chặn Node chưa duyệt theo danh sách, đo hai kênh, điều khiển kênh nguồn.
2. **GI**: một giao diện C# trong tiến trình (Mục 5.1), về sau có thể thành IPC nếu đội nhúng viết truyền thông tuyến bằng ngôn ngữ khác.
3. **Phần MQTT** (của ta, Tệp 06 Mục 1.1), năm nhóm:
   - **Cửa MQTT**: nối broker MQTT v5, LWT trên `status`, bản tin giữ lại, gộp `data` ≤ 100 ms, nối lại giãn cách, không xếp hàng khi mất broker.
   - **Chuyển đổi theo bảng mã**: đóng gói bản ghi lên, phân giải lệnh xuống bằng cùng một bảng mã có số phiên bản; không đổi được thì `raw` hoặc từ chối kèm lý do.
   - **Theo dõi**: bảng lệnh theo `id` (nhớ 120 s, trạng thái, `att`), danh sách đã duyệt mới nhất, `join` chờ, dữ kiện Gateway, sự thật kết nối, chỉ số hai kênh.
   - **Cửa GI**: mọi phụ thuộc vào truyền thông tuyến nằm gọn ở đây; báo GI lỗi.
   - **Lưu bền**: `boot`, danh sách đã duyệt kèm `rev`, `join` chờ gửi, trạng thái lệnh còn hạn.
4. **Video** ra khỏi phần MQTT: Phụ lục C nói Service nối thẳng camera qua RTSP, không qua Gateway, không qua MQTT. Đường đẩy JPEG hiện có tách thành dịch vụ riêng chỉ để demo (Mục 4, bước B12).

### 2.2. Trên Station (Phần 1, đầu Station của điểm nối 6)

- Một kết nối broker duy nhất (giữ `MqttConnectionService`), báo dữ kiện "kết nối MQTT" cho sức khoẻ.
- **Cửa vào Phần 1** mới (đề xuất tên `GatewayIngress`) thay `GatewayMessageRouter`:
  - Kiểm phiên bản chính `v`; khác thì bỏ, sự kiện kỹ thuật "lệch phiên bản".
  - Bỏ bản lặp QoS 1 theo (`gw`, `boot`, `seq`), nhớ 60 s, xoá khi `boot` đổi.
  - Đóng **mốc nhận** một lần tại đây (UTC, đồng hồ PC).
  - Bỏ mục của Node không có trong danh sách đã duyệt (Node tạm dừng vẫn nhận), sự kiện kỹ thuật, có bộ đếm.
  - Không ghép đôi, không chờ, không sắp lại thứ tự; nơi dùng chậm không làm tắc nơi khác.
  - Mỗi kết cục (nhận, lặp, lệch phiên bản, thiếu khoá, `k` lạ, Node chưa duyệt, lệch IP, không giải mã được) có bộ đếm riêng.
- Station **không** giải mã gói Node; nhận mục đã có loại, mã, giá trị theo bảng mã.
- Lệnh: Station cấp `id` UUID, `until` ≤ 110 s, chỉ kiểm Gateway đang kết nối và thời hạn, **không tự gửi lại**, theo `cmd/state` tới một trong ba kết cục.
- Danh sách đã duyệt: Station đăng `registry` giữ lại, `rev` chỉ tăng, xác nhận "Đã áp" qua `reg_rev` trong `status`.
- Sức khoẻ: Gateway im lặng 90 s hoặc LWT thì tuyến Mất; Station mất broker 10 s thì mọi tuyến Chưa biết.

---

## 3. Bảng khoảng cách

| # | Hạng mục (Phụ lục A, Tệp 06) | Hiện trạng | Đích | Bước (Mục 4) |
| --- | --- | --- | --- | --- |
| 1 | Cây chủ đề `usms/{station}/gw/{gw}/...` | `ts/{line}/gw/*`, `ts/{line}/n/{node}/up/*`, `/down` (`GatewayTopics.cs:52-68`) | Theo tuyến, không theo Node: `data`, `event`, `status`, `node/{node}/link`, `linkstats`, `raw`, `join`, `cmd/state`, `cmd`, `registry` | B4, B11 |
| 2 | Mã trạm trong chủ đề | Không có; `StationOptions.Id` chỉ dùng cho Trung tâm (`GatewayOptions.cs:65-71`) | `{station}` lấy từ cấu hình trạm (Tệp 04 Mục 2.5) | B4 |
| 3 | `data` gộp ≤ 100 ms gom nhiều Node | Mỗi khung một bản tin (`MqttLineUplink.cs:37-52`) | Một gói `items[]` mọi Node của tuyến, gộp ≤ 100 ms, QoS 0 | B6 |
| 4 | `event` QoS 1 đi ngay | Không có; sự kiện chưa tồn tại, xâm nhập chỉ là A7 radar | `evt`, `ai`, mục khẩn đi ngay, QoS 1, hạn sống 30 s | B6 |
| 5 | `status` giữ lại + LWT | `state` (chuỗi) và `status` (JSON) tách hai chủ đề; LWT trên `state` | Một chủ đề `status` giữ lại có `state`, phiên bản, GI, M2, số Node, `join` chờ, đồng bộ giờ, tuỳ chọn `reg_rev`, `pwr`; LWT là `status` với `offline` | B7 |
| 6 | `node/{node}/link` | Không có; LAN ngầm định qua phiên TCP | `lan`, `rs485`, mốc đổi, `ip`, mã phần cứng mỗi kênh, giữ lại, khi đổi + định kỳ + toàn bộ sau nối lại | B7 |
| 7 | `linkstats` | Không có | Mỗi 60 s theo Node, do truyền thông tuyến tính | B7 (khung), đội nhúng (số liệu) |
| 8 | `raw` | Không có; TLV lạ bị Station bỏ và chỉ log Debug (`SensorIngestion.cs:43-47`) | Byte gốc + phiên bản bảng mã + lý do `NO_FORMAT`/`BAD_FORMAT`/`UNKNOWN_TYPE`, có giới hạn | B10 |
| 9 | `join` | Khung A1 nhị phân, một ID 32 bit, có MAC, Station tự duyệt bằng khoá | `pi_uid`, `nh_uid`, lý do 1/2/3, Node cũ, IP, lần chào đầu, số lần chào; gửi lại mỗi lần nối broker tới khi `registry` có mục | B9 |
| 10 | `registry` giữ lại, `rev` | Không có | Toàn bộ danh sách tuyến, `rev` chỉ tăng, Gateway lưu bền, giao truyền thông tuyến, báo `reg_rev` đang áp | B9 |
| 11 | `cmd` | Khung nhị phân theo Node trên `/down`, không `id`, không hạn | `id` UUID, `node` (0 = Gateway), khối, `kind` `cmd`/`cfg` + `cfg_ver`, `op`, `args`, `until` ≤ 110 s | B8 |
| 12 | `cmd/state` | Phản hồi khung A2/A3/A5/A6 trên `up/config`, `up/ack` | `id`, `st` (`SENT`, `DONE`, `FAILED`, `REJECTED`, `UNREACHABLE`, `EXPIRED`, `INTERRUPTED`, `TIMEOUT`), `att`, `code`, lý do, tuỳ chọn `result`, `cfg_ver`, `late` | B8 |
| 13 | Khoá chung `v`, `gw`, `boot`, `seq`, `ts` | Không có | Mọi bản tin chiều lên trừ LWT; chiều xuống `v`, `ts` | B4 |
| 14 | `boot` lưu bền | Không có | Tăng và ghi đĩa trước bản tin đầu mỗi lần khởi động; `seq` một bộ đếm cho mọi chủ đề, về 0 khi `boot` tăng | B4 |
| 15 | Station bỏ bản lặp theo (`gw`, `boot`, `seq`) 60 s | Không có | Cửa vào Phần 1 | B5 |
| 16 | Message Expiry | Không dùng | `event`, `raw` 30 s; `cmd/state` bằng hạn còn lại của lệnh; không đặt cho `join` | B6, B8 |
| 17 | Phiên bền, keepalive 10 s | `CleanSession(true)`, keepalive 15 s | Phiên bền + Message Expiry để không thành đường gửi bù; keepalive 10 s 📐 | B7 |
| 18 | ACL theo tuyến | Có, theo cây `ts/` (`DynamicSecurityClient.cs` khoảng 83-97) | Gateway chỉ đăng chiều lên của mình, chỉ đăng ký `cmd`, `registry` của mình | B4 (thêm cây mới), B11 (bỏ cây cũ) |
| 19 | Phiên bản chính.phụ | Không có | `v` = `"1.0"`; khác chính thì bỏ; khoá lạ bỏ qua; nghĩa mới chỉ dùng khi bên kia đã báo hỗ trợ | B4, B5 |
| 20 | Xử lý bản tin hỏng (Phụ lục A Mục 5.5) với bộ đếm | Log có giãn cách, không bộ đếm theo kết cục (`GatewayMessageRouter.cs:163-181`) | Mỗi kết cục một bộ đếm, công bố cho sức khoẻ và giao diện | B5, B10 |
| 21 | Station không tự gửi lại lệnh | Gửi lại 3 lần (`CommandDispatcher.cs:64-90`) | Một lần gửi; hết hạn thì "chưa rõ" | B2 (tạm), B8 (đủ) |
| 22 | Gateway nhớ mã lệnh 120 s | Không có | Gặp lại `id` trong 120 s thì đăng lại trạng thái cuối, không giao lại | B8 |
| 23 | Lệnh tới Node đã gắn | Bị bỏ ở `GsanSession.cs:147-150` (lỗi 8) | Giao truyền thông tuyến, phản hồi thành `cmd/state` | B1 |
| 24 | Giải mã gói Node ở Gateway với bảng mã có phiên bản | Giải TLV ở Station (`SensorFrameDecoder.cs:41-85`), bảng loại cứng trong mã | Truyền thông tuyến bóc tách; phần MQTT đổi bằng bảng mã JSON có phiên bản; Station chỉ đọc bản tin Gateway | B3, B6 |
| 25 | Không xếp hàng khi mất broker, chỉ giữ `join`, `cmd/state` còn hạn | Bỏ mọi thứ, kể cả kết quả bắt tay | Bỏ và đếm; giữ `join` và `cmd/state` còn hạn, gửi khi nối lại | B7, B8, B9 |
| 26 | Định danh Node duy nhất toàn hệ thống | Duy nhất trong tuyến (`L{k}-N{n}`) | Số hiệu Node do Station cấp lúc duyệt, duy nhất toàn hệ thống, không dùng lại | B9 (cần quyết định, Mục 6) |
| 27 | Cặp mã phần cứng | Một ID 32 bit | `pi_uid` + `nh_uid` (hoặc một mã, ĐQĐ 10) | B9 |
| 28 | Mất broker ở Station 10 s, Gateway im lặng 90 s | Không có ngưỡng "im lặng 90 s"; Node hạn 30 s | Theo Tệp 00 Mục 5.10 | B7 |
| 29 | Video không qua Gateway | Qua Gateway (`LineGateway/Video/*`) | Service nối thẳng RTSP (Lan Anh) | B12 |
| 30 | Bộ giả lập chạy qua Gateway thật | `SimulatedGateway` tự đóng vai Gateway | Node giả lập nói GSAN với LineGateway thật | B0 |

---

## 4. Kế hoạch theo bước

Nguyên tắc chung cho mọi bước:
- Mỗi bước là một PR nhỏ, tự gộp được, demo vẫn chạy sau khi gộp.
- Viết test trước (đỏ), rồi mã (xanh), rồi dọn.
- Mỗi bước có một kiểm E2E qua bộ giả lập (sau B0 là qua LineGateway thật).
- **Chiến lược tương thích**: thêm cờ cấu hình `Contract:Mode` ở cả hai đầu với ba giá trị `Legacy` (chỉ cây `ts/`), `Dual` (Gateway đăng cả hai cây, Station đọc cây do cờ chọn), `V1` (chỉ cây `usms/`).
- Từ B4 tới B11 hệ thống chạy `Dual`; demo dùng `Legacy` cho tới khi B5-B8 xong, rồi chuyển `V1`.
- Hoàn tác mỗi bước bằng revert PR, hoặc trả cờ về giá trị cũ nếu bước có cờ.

### B0. Bộ giả lập đi qua LineGateway thật (khung kiểm E2E)

- **Mục tiêu**: mọi kiểm E2E sau này chạy qua mã Gateway thật, không qua `SimulatedGateway`.
- **Tệp**: `NodePublisherSim/` thêm chế độ `--mode gsan` (mặc định giữ `mqtt` cũ); lớp mới `GsanNodeClient` nối TCP 9300, làm bắt tay A1/A3, gửi A7/A4, trả lời A2/A3/A5/A6; dùng lại `SimulatedNode`, `SimControlServer`.
- **Kiểu mới**: `GsanNodeClient`, `SimMode`.
- **Test trước**: `tests/LineGateway.Tests` ca tích hợp "Node giả lập GSAN gia nhập và đẩy A7 tới `ILineUplink` giả"; thêm script `scripts/e2e-gsan.ps1` dựng Mosquitto + BackendV2 + LineGateway (Windows, cổng 1883 không TLS) + NodePublisherSim chế độ gsan.
- **E2E**: Node gia nhập, dữ liệu lên Dashboard, AlertInjector ép giá trị qua `/inject` thấy cảnh báo.
- **Rủi ro**: LineGateway đọc `/etc/machine-id` (`MqttLineUplink.cs:33-35`) và mặc định TLS; cần `HardwareId`, `MqttUseTls=false` trong `appsettings.Development.json`. Thấp.
- **Hoàn tác**: chế độ mới là tuỳ chọn, xoá được.

### B1. Sửa lỗi 8: lệnh tới Node đã gắn và phản hồi lên

- **Mục tiêu**: lệnh A2/A3/A5/A6 từ PC tới được Node đã gắn; phản hồi đi lên `up/config`, `up/ack` như bộ giả lập đang làm.
- **Tệp**: `LineGateway/Gsan/GsanSession.cs` (thêm nhánh `Bound` trong `HandleDownlinkAsync` và `HandleNodeFrameAsync`).
- **Test trước** (`tests/LineGateway.Tests/GsanSessionTests.cs`): `Control_from_pc_reaches_bound_node`; `Ack_from_bound_node_is_forwarded_up`; `Broadcast_255_reaches_every_bound_node`.
- **E2E**: qua B0, bấm bật còi trên Station, Node giả lập GSAN nhận A6 và trả A6 OK, giao diện thấy "Completed". Tái hiện lỗi trước khi sửa (theo AGENTS.md).
- **Rủi ro**: định dạng phản hồi GSAN của Node thật (NodeAgent Python) có thể khác bản LAN; đối chiếu `NodeAgent/gsan_protocol.py` và chạy agent `protocol-parity-reviewer`.
- **Hoàn tác**: revert.

### B2. Sửa lỗi 9 tạm thời: Station không tự gửi lại

- **Mục tiêu**: tuân Tệp 00 Mục 5.1 ngay, trước khi có `cmd/state`.
- **Tệp**: `BackendV2/Gateway/Commands/CommandDispatcher.cs` (bỏ vòng `attempt`, bỏ `CommandMaxAttempts` khỏi `GatewayOptions.cs:50`); trạng thái `TimedOut` đổi nghĩa thành "chưa rõ" (`Unknown`); `NodeCommandsController.cs` trả nhãn "chưa rõ".
- **Test trước**: sửa `Retries_on_timeout_then_gives_up` thành `Timeout_is_reported_as_unknown_without_resend` (đếm đúng một lần publish).
- **E2E**: Node giả lập tạm dừng trả lời (`SimControlServer` thêm `/mute`), lệnh ra "chưa rõ" sau hạn, broker chỉ thấy một bản.
- **Rủi ro**: người dùng demo quen thấy lệnh tự lặp; thấp.
- **Hoàn tác**: revert.

### B3. Tạo GI trong LineGateway, chuyển bóc tách xuống Gateway (K1, K2 phần trong)

- **Mục tiêu**: tách truyền thông tuyến khỏi phần MQTT bằng giao diện GI; phần MQTT không còn biết `NodeCommand`, `WireFrame`, `GsanSession`.
- **Tệp**:
  - Mới `LineGateway/Gi/` (kiểu ở Mục 5.1): `IGatewayInterface`, `GiUp*`, `GiDown*`.
  - `LineGateway/LineComms/` (đổi tên từ `Gsan/`): `GsanSession` phát `GiRecordUp`, `GiJoinRequestUp`, `GiCommandResultUp` thay vì gọi `ILineUplink.PublishAsync`; bóc TLV A7 thành bản ghi bằng `SensorTlvCodec` (`WireProtocol/SensorTlvCodec.cs`), mỗi TLV một bản ghi kèm `TypeCode`, `Ordinal`, byte giá trị, `ts_src` từ `MetaTlv` (bỏ việc tự chèn mốc ở `GsanSession.cs:155-163`: không có mốc nguồn thì để trống).
  - Mới `LineGateway/MqttPart/` gồm `MqttGate` (từ `MqttLineUplink`), `CodeTableConverter`, `Tracker`, `GiGate`, `DurableStore`.
  - Mới `WireProtocol/CodeTable/` + tệp `code-table.v1.json` (Mục 5.3) sinh từ `SensorFrameDecoder.Profiles`, `SensorTypeByte`, `ActuatorTypeByte`.
  - `LineGateway/Contracts.cs`: `ILineUplink` bị thay bằng `IGatewayInterface`.
- **Hành vi MQTT trong bước này**: không đổi (`Legacy`); `GiGate` tạm đóng lại khung LAN từ bản ghi để Station cũ vẫn chạy. Đây là lớp tương thích, xoá ở B11.
- **Test trước**: `tests/LineGateway.Tests/Gi/` ca "A7 có ba TLV thành ba bản ghi đúng mã, đúng `ts_src`"; "A7 không có mốc nguồn thì `SourceTime` rỗng"; "lệnh `GiControl` tới phiên đúng Node"; "`CodeTableConverter` từ chối mã không có trong bảng bằng lý do `UNKNOWN_TYPE`"; giữ toàn bộ test GSAN hiện có (đổi namespace).
- **E2E**: như B0, Dashboard vẫn đủ số đo.
- **Rủi ro**: trung bình; đổi cấu trúc lớn trong LineGateway. Giảm bằng cách giữ test GSAN hiện có làm lưới an toàn.
- **Hoàn tác**: revert; chưa đổi hợp đồng MQTT nên Station không bị ảnh hưởng.

### B4. Phong bì v1.0, `boot`/`seq`, cây `usms/`, chế độ `Dual`

- **Mục tiêu**: Gateway đăng song song cây mới với khoá chung; chưa ai đọc cây mới.
- **Tệp**:
  - `WireProtocol/UsmsTopics.cs` mới (giống `GatewayTopics` nhưng theo Mục 5.2), `WireProtocol/UsmsEnvelope.cs` (khoá chung, `v`).
  - `LineGateway/MqttPart/DurableStore.cs`: `boot` tăng và ghi đĩa (ghi tệp tạm rồi đổi tên, như `LineCredentialsStore.cs:13-24`) trước bản tin đầu; `seq` dùng chung mọi chủ đề, về 0 khi `boot` tăng.
  - `LineGatewayOptions`: thêm `StationCode`, `ContractMode`.
  - `BackendV2/Gateway/Mqtt/DynamicSecurityClient.cs`: role tuyến cấp thêm ACL cây `usms/{st}/gw/{k}/...` (đăng chiều lên, đăng ký `cmd`, `registry`).
  - `GatewayProvisioningService`: phản hồi cấp tuyến kèm `stationCode` (Gateway cần để dựng chủ đề).
- **Test trước**: `tests/WireProtocol.Tests/UsmsTopicsTests.cs` (dựng, phân tích, từ chối ký tự đại diện); `DurableStoreTests` ("khởi động lại thì `boot` tăng và `seq` về 0", "ghi hỏng giữa chừng vẫn đọc được bản cũ"); test ACL bằng broker thật trong `scripts/e2e-gsan.ps1` (Gateway tuyến 1 đăng vào cây tuyến 2 bị từ chối).
- **E2E**: `mosquitto_sub -t 'usms/#' -v` thấy bản tin có `v`, `gw`, `boot`, `seq`, `ts`; demo chạy bình thường trên cây cũ.
- **Rủi ro**: băng thông gấp đôi trong `Dual` (15 Node, không đáng kể).
- **Hoàn tác**: đặt `ContractMode=Legacy`.

### B5. Cửa vào Phần 1 trên Station (đọc cây mới)

- **Mục tiêu**: Station đọc cây `usms/` khi cờ `V1`, với đủ quy tắc Phụ lục A Mục 1, 3, 5.5.
- **Tệp**:
  - Mới `BackendV2/Gateway/Ingress/GatewayIngress.cs` (thay `GatewayMessageRouter` khi `V1`), `DuplicateFilter.cs` (khoá (`gw`, `boot`, `seq`), cửa sổ 60 s, xoá theo `gw` khi `boot` đổi), `IngressCounters.cs` (bộ đếm theo kết cục), `EnvelopeParser.cs` (kiểm `v` chính, khoá bắt buộc, bỏ qua khoá lạ).
  - `MqttConnectionService.cs:181-189`: đăng ký cây theo cờ; định tuyến hàng đợi dữ liệu theo hậu tố `/data` của cây mới.
  - `SensorIngestion.cs`: thêm `HandleItemsAsync(NodeEntry, IReadOnlyList<MeasItem>, DateTimeOffset receivedAt)` nhận mục đã giải mã; đường `HandleAsync(byte[])` giữ cho `Legacy`.
- **Test trước** (`tests/BackendV2.Tests/Ingress/`): "bản lặp cùng (`gw`,`boot`,`seq`) trong 60 s bị bỏ và đếm"; "`boot` mới xoá bộ nhớ của Gateway đó"; "`v`=`2.0` bị bỏ, sinh sự kiện lệch phiên bản"; "khoá lạ bị bỏ qua"; "mục của Node chưa duyệt bị bỏ và đếm, mục khác trong cùng gói vẫn nhận"; "mốc nhận đóng một lần, không lấy `ts` của Gateway".
- **E2E**: bật `V1` ở Station, `Dual` ở Gateway; Dashboard đủ số đo; ép gửi trùng bằng công cụ `mosquitto_pub` lặp lại một gói, kiểm số mẫu ghi không tăng.
- **Rủi ro**: trung bình; hai đường cùng tồn tại. Giảm bằng cờ.
- **Hoàn tác**: cờ Station về `Legacy`.

### B6. `data` gộp ≤ 100 ms nhiều Node, `event` đi ngay, Message Expiry

- **Mục tiêu**: Tệp 06 Mục 2.3 và Phụ lục A Mục 4, 5.1.
- **Tệp**: `LineGateway/MqttPart/DataBatcher.cs` (gom `meas`, `state` mọi Node, đẩy khi đủ 100 ms 📐 hoặc gói chạm giới hạn cỡ); `EventPublisher` (đăng ngay `evt`, `ai`, mục khẩn, QoS 1, hạn sống 30 s); `MqttGate` bật MQTT v5 tường minh và đặt Message Expiry (kiểm API MQTTnet bằng tài liệu trước khi viết).
- **Phân loại sự kiện**: theo cột "ưu tiên" của bảng mã (Mục 5.3); tạm thời, radar có đối tượng trong vùng cảnh giới và mọi mã ngoại vi "đã tự kích" là `evt`; chốt với Lan Anh (C2).
- **Test trước**: dùng `FakeTimeProvider`: "ba Node gửi trong 80 ms thành một gói `data`"; "sự kiện không chờ gộp"; "gói `data` đầy trước 100 ms thì gửi sớm"; "mất broker thì bỏ và tăng bộ đếm, không xếp hàng".
- **E2E**: đo số gói/giây trên broker giảm khoảng 15 lần với 15 Node; độ trễ cảnh báo tới giao diện ≤ 1 s (Tệp 00 Mục 6.1).
- **Rủi ro**: thấp.
- **Hoàn tác**: đặt cửa sổ gộp bằng 0.

### B7. `status`, LWT, `node/{node}/link`, `linkstats`, phiên bền, sức khoẻ tuyến

- **Mục tiêu**: Phụ lục A Mục 2, 5.2-5.4, 9; Tệp 06 UC-6.4.
- **Tệp**:
  - Gateway: `MqttGate` gộp `state` + `status` thành `status` giữ lại, LWT `{"state":"offline"}` QoS 1; tắt có kiểm soát tự đăng `offline` (giữ logic `MqttLineUplink.cs:81-93`); phiên bền + keepalive 10 s; đăng `status`, mọi `link`, `join` chờ ngay sau mỗi lần nối.
  - Line comms: phát `GiLinkFactUp` khi phiên TCP mở/đóng (LAN `up`/`down`), `rs485` = `unknown` cho tới khi có M2; `GiGatewayHealthUp` (GI `ok`, M2 `unknown`).
  - Station: `DeviceHealthService`/`HealthTracker` nhận `status`, `link`; tuyến Mất khi LWT hoặc im lặng 90 s 📐; Station mất broker 10 s 📐 thì mọi tuyến Chưa biết, tạm ngưng luật "Gateway im lặng". Phần kết luận trạng thái đầy đủ năm cấp là việc H3, bước này chỉ nuôi dữ kiện.
- **Test trước**: Gateway "LWT nằm trên `status`"; "nối lại thì đăng lại toàn bộ `link`"; Station "LWT làm tuyến Mất và Node Chưa biết"; "im lặng 90 s làm tuyến Mất"; "mất broker 10 s làm mọi tuyến Chưa biết".
- **E2E**: dừng LineGateway bằng `kill -9` (LWT), dừng bằng systemd (offline tự đăng), ngắt mạng Gateway (im lặng).
- **Rủi ro**: phiên bền làm broker giữ bản QoS 1 khi Station tắt; chặn bằng Message Expiry ở B6, B8.
- **Hoàn tác**: revert; cây cũ vẫn có `state`.

### B8. `cmd` / `cmd/state`, bảng lệnh ở Gateway, ba kết cục ở Station

- **Mục tiêu**: Phụ lục A Mục 8; Tệp 06 UC-6.2; xong lỗi 9 và nền cho UC-1.3.
- **Tệp**:
  - Gateway `MqttPart/CommandTracker.cs`: nhớ `id` 120 s 📐 (gặp lại thì đăng lại trạng thái cuối); kiểm cấu trúc, Node đã duyệt, mã trong bảng mã, `until`; phân giải qua `CodeTableConverter`; giao `GiControl`; nhận `GiCommandResultUp`; đăng `cmd/state` với hạn sống bằng thời gian còn lại; lưu bền lệnh còn hạn.
  - Line comms: `GsanSession` giữ (`id` → lệnh đang chờ), gửi một lần qua LAN (chưa có đường thứ hai), báo `SENT`, rồi `DONE`/`FAILED`/`TIMEOUT` theo phản hồi; `UNREACHABLE` khi không có phiên.
  - Station: `BackendV2/Gateway/Commands/CommandService.cs` thay `CommandDispatcher` khi `V1`: cấp UUID, `until`, ghi "Đã lưu" (qua dịch vụ lưu trữ khi có), đăng, "Đã gửi" khi broker nhận, theo `cmd/state`, quá `until` + 10 s là "chưa rõ"; Service khởi động lại thì lệnh đang chờ thành "chưa rõ". `NodeCommandsController` trả 202 + `id` và đẩy tiến trình qua realtime.
- **Test trước**: Gateway "cùng `id` hai lần chỉ giao một lần"; "quá `until` trước khi giao thì `EXPIRED` với `att`=0"; "Node chưa duyệt thì `REJECTED` `NOT_APPROVED`"; "không có phiên thì `UNREACHABLE` `NO_PATH`". Station: bảng ánh xạ `st` → kết cục đúng Phụ lục A Mục 8 (mỗi dòng một ca); "không bao giờ đăng lại cùng `id`"; "`late` không đổi kết cục".
- **E2E**: bật còi có thời lượng; tắt Node giữa chừng thấy "chưa rõ"; gửi trùng `id` bằng `mosquitto_pub` thấy Node chỉ nhận một lần.
- **Phụ thuộc**: Nga (giao diện ba mức), Lan Anh (lệnh phản ứng gọi `CommandService`).
- **Rủi ro**: trung bình; đổi API lệnh từ đồng bộ sang theo dõi. Giữ API cũ trong `Legacy`.
- **Hoàn tác**: cờ.

### B9. `join` và `registry` (gia nhập theo danh sách đã duyệt)

- **Trạng thái 31/12/2026**: xong phía Station (lưu `join`, duyệt, từ chối, thu hồi, đăng `registry`, ba mức Đã lưu / Đã gửi / Đã áp).
  Chưa làm phía Gateway: LineGateway chưa gửi `join`, chưa nhận `registry`, chưa báo `reg_rev`, nên với Gateway thật mọi quyết định dừng ở Đã gửi.
  Số hiệu Node vẫn cấp theo từng tuyến (`L{k}-N{n}`), chờ quyết định về định danh toàn hệ thống.
  Thiết bị gia nhập bằng khoá A1 không nằm trong `registry` và vẫn dùng đường cũ.
- **Mục tiêu**: Phụ lục A Mục 6, 7; Tệp 06 UC-6.3.
- **Tệp**:
  - Line comms: phiên chưa duyệt giữ ở trạng thái chờ, không chuyển dữ liệu, không nhận lệnh; Node có trong danh sách thì nhận ngay; `revoked` thì đóng phiên.
  - Gateway `MqttPart`: đăng `join` (QoS 1, không hạn sống), gửi lại mỗi lần nối broker tới khi `registry` có mục; nhận `registry`, bỏ bản `rev` không lớn hơn bản đang giữ, lưu bền, giao `GiRegistryDown`, báo `reg_rev` truyền thông tuyến đang áp trong `status`.
  - Station: `RegistryPublisher` (đăng toàn bộ danh sách tuyến, giữ lại, gộp trong 1 giây, đăng lại khi khởi động và khi nối lại còn quyết định chưa gửi); ba mức Đã lưu / Đã gửi / Đã áp theo `reg_rev`. Mô hình dữ liệu Node, khối, mã phần cứng, `rev` theo Tệp 07 Mục 3.2 (việc H4).
  - `NodeJoinService`: xem quyết định về thách đố MAC ở Mục 6.
- **Test trước**: Gateway "`rev` cũ bị bỏ"; "`registry` lưu bền và giao lại khi khởi động không chờ broker"; "`join` gửi lại sau nối broker"; Station "`rev` luôn tăng kể cả sau khi đọc `reg_rev` lớn hơn từ hiện trường"; "chưa có `reg_rev` thì dừng ở Chờ xác nhận áp".
- **E2E**: Node giả lập mới chào, xuất hiện ở danh sách chờ ≤ 30 s, Admin duyệt, dữ liệu bắt đầu lên; thu hồi thì phiên đóng ngay.
- **Phụ thuộc**: ĐQĐ 2, 10, 15; mô hình dữ liệu Tệp 07; định danh Node toàn hệ thống.
- **Rủi ro**: cao nhất; đổi định danh Node và quy trình gia nhập. Làm sau cùng trong nhóm hợp đồng.
- **Hoàn tác**: cờ; giữ đường A1/MAC cũ trong `Legacy`.

### B10. `raw`, bộ đếm, phiên bản phụ

- **Mục tiêu**: Phụ lục A Mục 5.5, 10; Tệp 00 Mục 5.1 "không vứt im lặng".
- **Tệp**: Gateway `CodeTableConverter` phát `raw` (giới hạn cỡ và tần suất 📐, vượt thì chỉ đếm); `status` mang bộ đếm bỏ theo nhánh; Station lưu `raw` qua dịch vụ lưu trữ (bảng "gói lạ", Tệp 07 cụm C); `IngressCounters` công bố cho sức khoẻ; `v` phụ: khai báo hỗ trợ trong `status` (`v`), Station chỉ dùng nghĩa mới khi Gateway đã báo hỗ trợ.
- **Test trước**: "mã không có trong bảng thì một `raw` `UNKNOWN_TYPE`"; "vượt giới hạn tần suất thì chỉ đếm"; "Station lưu `raw` kèm lý do".
- **E2E**: Node giả lập gửi TLV loại 0x7E, thấy `raw` trên broker và bản ghi gói lạ.
- **Rủi ro**: thấp.
- **Hoàn tác**: revert.

### B11. Bỏ cây `ts/`, chuyển hẳn `V1`

- **Mục tiêu**: một hợp đồng duy nhất.
- **Tệp**: xoá `GatewayTopics` phần Node, `GatewayMessageRouter`, `SensorFrameDecoder` khỏi Station (chuyển hẳn về Gateway, test đi theo), `CommandDispatcher`, lớp đóng khung LAN tạm trong `GiGate`; `DynamicSecurityClient` bỏ ACL `ts/`; `SimulatedGateway` chế độ `mqtt` cũ bỏ hoặc viết lại trên `UsmsTopics`. Giữ cây cấp tuyến, chuyển thành `usms/{st}/prov/{hw}/req|resp` (phần mở rộng ngoài Phụ lục A).
- **Test trước**: chạy toàn bộ test; thêm test "Station không đăng ký `ts/#`".
- **E2E**: năm luồng tổng hợp chạy qua B0 ở `V1`.
- **Rủi ro**: thấp nếu B4-B10 đã chạy `V1` trong demo một thời gian.
- **Hoàn tác**: revert PR.

### B12. Video ra khỏi phần MQTT trên Gateway

- **Mục tiêu**: phần MQTT không có video (Phụ lục C Mục 1); giữ đường đẩy JPEG cho demo tới khi Lan Anh xong RTSP.
- **Tệp**: tách `LineGateway/Video/*` thành dự án `LineVideoBridge` (systemd `line-video-bridge.service` riêng, chỉ dùng cho demo); nó cần biết IP Node đã gắn (hiện lấy qua `NodeSessionTable.TryGetByAddress`, `VideoReceiver.cs:55`, `MetaReceiver.cs:56`), nên line comms công bố một giao diện đọc `IBoundNodeDirectory` (Node, IP) hoặc dịch vụ bridge đọc `node/{node}/link` (có `ip`) từ broker.
- **Có thể làm sớm**: sau B3, độc lập các bước khác.
- **Test trước**: chuyển `tests/LineGateway.Tests/VideoReceiverTests.cs` sang dự án mới, thêm ca "IP lấy từ `link` giữ lại".
- **E2E**: xem video trên Station như hiện nay.
- **Ra đi**: khi Lan Anh nối RTSP thẳng (Phụ lục C), tắt dịch vụ bridge; CameraPublisherSim đổi sang phát RTSP thử (việc H5).
- **Rủi ro**: thấp.
- **Hoàn tác**: revert, video quay lại trong LineGateway.

### Thứ tự và song song

1. B0 → B1 → B2 (sửa lỗi, có thể gộp trong tuần đầu).
2. B3 (lõi K1/K2), song song B12.
3. B4 → B5 → B6 → B7.
4. B8 (sau khi chốt C2 với Lan Anh và giao diện ba mức với Nga).
5. B10 (có thể ngay sau B5).
6. B9 (khi có quyết định ĐQĐ 2, 10, 15 và mô hình Tệp 07).
7. B11 sau cùng.

---

## 5. Đề xuất cụ thể (chưa chốt, Phụ lục A để ngỏ định dạng và tên)

### 5.1. Giao diện GI (C#, đề xuất)

```csharp
namespace LineGateway.Gi;

public enum LinkChannel { Lan, Rs485 }
public enum LinkState { Up, Down, Unknown }
public enum RecordKind { Measurement, BlockState, Event, EdgeAi }
public enum RecordPriority { Normal, Urgent }
public enum JoinReason { NewDevice = 1, BoardReplaced = 2, RevokedDeviceReturned = 3 }
public enum GiCommandState { Sent, Done, Failed, Rejected, Unreachable, Expired, Interrupted, Timeout }
public enum RegistryStatus { Approved, Rejected, Revoked }

/// <summary>Chiều lên: truyền thông tuyến giao mỗi bản ghi đúng một lần.</summary>
public abstract record GiUp(DateTimeOffset ReceivedAt);

public sealed record GiRecordUp(
    ushort Node,                 // số hiệu Node do Station cấp
    string Block,                // khối sinh: "nh" (mạch Nhúng), "pi", "ai", ...
    RecordKind Kind,
    ushort TypeCode,             // mã trong bảng mã của đội nhúng
    byte Ordinal,                // chỉ số khi một Node có nhiều thiết bị cùng loại
    ReadOnlyMemory<byte> Value,  // giá trị thô, phần MQTT đổi theo bảng mã
    LinkChannel FirstChannel,
    RecordPriority Priority,
    DateTimeOffset? SourceTime,  // ts_src; null nếu hạ tầng không cấp
    bool IsBackfill,             // dữ liệu bù: phần MQTT bỏ và đếm (ĐQĐ 8)
    DateTimeOffset ReceivedAt) : GiUp(ReceivedAt);

public sealed record GiCommandResultUp(
    Guid CommandId, GiCommandState State, int Attempts, int? Code, string? Reason,
    ReadOnlyMemory<byte>? Result, IReadOnlyList<GiParamResult>? Params, int? ConfigVersion,
    LinkChannel? ReplyChannel, bool Late, DateTimeOffset ReceivedAt) : GiUp(ReceivedAt);

public sealed record GiParamResult(ushort ParamCode, bool Applied, string? Reason);

public sealed record GiJoinRequestUp(
    string PiUid, string? NhUid, JoinReason Reason, ushort? PreviousNode,
    string? IpAddress, DateTimeOffset FirstHello, int HelloCount, DateTimeOffset ReceivedAt) : GiUp(ReceivedAt);

public sealed record GiLinkFactUp(
    ushort Node, LinkState Lan, LinkState Rs485,
    DateTimeOffset? LanChangedAt, DateTimeOffset? Rs485ChangedAt,
    string? IpAddress, string? UidSeenOnLan, string? UidSeenOnRs485, DateTimeOffset ReceivedAt) : GiUp(ReceivedAt);

public sealed record GiGatewayHealthUp(
    bool GiOk, LinkState M2, long? AppliedRegistryRev,
    IReadOnlyDictionary<ushort, PowerChannelState>? PowerChannels, DateTimeOffset ReceivedAt) : GiUp(ReceivedAt);

public enum PowerChannelState { On, OffByCommand, OffByProtection }

public sealed record GiLinkStatsUp(IReadOnlyList<NodeLinkStats> Nodes, TimeSpan Window, DateTimeOffset ReceivedAt) : GiUp(ReceivedAt);

public sealed record NodeLinkStats(
    ushort Node, int Records, double BothChannelsRatio, double SingleChannelWhileOtherUpRatio,
    TimeSpan MeanArrivalGap, double LanUptimeRatio, double Rs485UptimeRatio,
    int LanDrops, int Rs485Drops, int BadFrames, double CommandReplyRatio, TimeSpan CommandLatency);

/// <summary>Chiều xuống: phần MQTT đã kiểm và phân giải theo bảng mã.</summary>
public abstract record GiDown;

public sealed record GiControlDown(
    Guid CommandId, ushort Node /* 0 = Gateway */, string Block, bool IsConfig,
    ushort OpCode, ReadOnlyMemory<byte> Args, DateTimeOffset Until, int? ConfigVersion) : GiDown;

public sealed record GiRegistryDown(long Rev, IReadOnlyList<GiRegistryEntry> Entries) : GiDown;

public sealed record GiRegistryEntry(ushort Node, string PiUid, string? NhUid, RegistryStatus Status);

public interface IGatewayInterface
{
    /// <summary>Luồng chiều lên; một người đọc (phần MQTT). Mỗi bản ghi xuất hiện đúng một lần.</summary>
    ChannelReader<GiUp> Uplink { get; }

    /// <summary>Giao lệnh, cấu hình, lệnh nguồn, danh sách đã duyệt. Không chặn lâu; kết quả lệnh về qua Uplink.</summary>
    ValueTask SendAsync(GiDown message, CancellationToken ct);

    /// <summary>GI còn sống không (cho trường GI trong status).</summary>
    bool IsHealthy { get; }
}
```

Ghi chú:
- `Node` để `ushort` vì Phụ lục A Mục 4 nói số hiệu Node "duy nhất toàn hệ thống"; với quy mô 3 × 5 vẫn vừa byte, nhưng không nên khoá cứng vào byte.
- Hàng đợi chiều lên nên là `Channel` có giới hạn; đầy thì bỏ và đếm theo nhánh (Tệp 06 Mục 2.3).
- Khi đội nhúng viết truyền thông tuyến bằng ngôn ngữ khác, giao diện này ánh xạ 1-1 sang IPC (ví dụ Unix socket + Protocol Buffers); quyết định cùng đội nhúng (Phụ lục D #10).

### 5.2. Chủ đề MQTT v1.0 (đề xuất)

Gốc `usms/{station}/gw/{gw}/`, `{station}` là mã trạm (Tệp 04 Mục 2.5, ký tự `[A-Za-z0-9_-]`), `{gw}` là số tuyến.

| Chủ đề | Hướng | QoS | Giữ lại | Hạn sống |
| --- | --- | --- | --- | --- |
| `data` | lên | 0 | Không | Không |
| `event` | lên | 1 | Không | 30 s 📐 |
| `status` | lên | 0 (LWT 1) | Có | Không |
| `node/{node}/link` | lên | 0 | Có | Không |
| `linkstats` | lên | 0 | Không | Không |
| `raw` | lên | 1 | Không | 30 s 📐 |
| `join` | lên | 1 | Không | Không |
| `cmd/state` | lên | 1 | Không | Hạn còn lại của lệnh |
| `cmd` | xuống | 1 | Không | Đến `until` |
| `registry` | xuống | 1 | Có | Không |
| `usms/{station}/prov/{hw}/req`, `resp` | lên / xuống | 1 | Không | 60 s |

Dòng cuối là phần mở rộng giữ lại từ quy trình cấp tuyến hiện có, ngoài Phụ lục A, cần chủ trì xác nhận.

### 5.3. Định dạng gói v1.0 (đề xuất)

Đề xuất **JSON UTF-8 khoá ngắn** cho v1.0: dễ soi bằng `mosquitto_sub`, dễ viết bằng ngôn ngữ bất kỳ phía Gateway, đủ nhanh ở quy mô 15 Node (khoảng 1.000 mẫu/s gom thành khoảng 30 gói/s).
Nếu đo thấy chật, chuyển sang CBOR cùng cấu trúc ở phiên bản chính 2.0 (đổi mã hoá là thay đổi không tương thích theo Phụ lục A Mục 10).
Gắn User Property MQTT v5 `ct=json` để sau này phân biệt.
Mốc là số nguyên mili-giây UTC.

**Khoá chung chiều lên**: `v` (chuỗi "1.0"), `gw` (số tuyến), `boot` (số nguyên lưu bền), `seq` (số nguyên), `ts` (ms UTC lúc Gateway đăng).

`data`:

```json
{"v":"1.0","gw":1,"boot":17,"seq":40213,"ts":1766300000123,"ct":3,
 "items":[
  {"k":"meas","node":12,"blk":"nh","t":1766300000041,"ch":"lan","ts_src":1766300000010,
   "m":[{"c":1,"o":1,"val":352.5},{"c":3,"o":1,"val":28.4},{"c":4,"o":1,"val":71.0}]},
  {"k":"state","node":12,"blk":"pi","t":1766300000060,"ch":"lan","st":{"cpu_temp":54.2,"pwr":"on","err":0}}
 ]}
```

- `ct`: phiên bản bảng mã dùng để đóng gói.
- `m`: các giá trị của **cùng một lần lấy mẫu** (Phụ lục A Mục 5.1); `c` mã đại lượng, `o` chỉ số.
- Đại lượng nhiều thành phần (ví dụ nhiệt độ và độ ẩm) tách thành nhiều mã, để Station lưu dạng hẹp theo Tệp 07.

`event`:

```json
{"v":"1.0","gw":1,"boot":17,"seq":40214,"ts":1766300000130,
 "items":[
  {"k":"evt","node":12,"blk":"nh","t":1766300000120,"ch":"rs485","ts_src":1766300000100,"code":2101,"args":{"zone":1,"objects":2,"nearest_m":3.4}},
  {"k":"ai","node":12,"blk":"ai","t":1766300000125,"ch":"lan","ai":{"det":"a1f3","phase":"start","label":"person","conf":0.87,"model":"yolo-v8n-1"}}
 ]}
```

`status` (giữ lại):

```json
{"v":"1.0","gw":1,"boot":17,"seq":40215,"ts":1766300001000,
 "state":"online","sw":"1.4.0","ct":3,"up_s":86400,"gi":"ok","m2":"unknown",
 "nodes":5,"join_pending":0,"clock":"synced","reg_rev":42,
 "pwr":{"12":"on","13":"off_cmd"},
 "drop":{"no_broker":0,"backfill":0,"unapproved":3,"raw_rate":0,"queue_full":0}}
```

- LWT: `{"state":"offline"}` (không có khoá chung, Phụ lục A Mục 4).
- `reg_rev`, `pwr` chỉ có khi đã thoả thuận phiên bản phụ tương ứng (ĐQĐ 2).

`node/{node}/link` (giữ lại):

```json
{"v":"1.0","gw":1,"boot":17,"seq":40216,"ts":1766300001010,
 "lan":"up","lan_at":1766299990000,"rs485":"unknown","rs485_at":null,
 "ip":"10.0.1.12","uid_lan":"PI-00A1B2","uid_rs485":null}
```

`linkstats`:

```json
{"v":"1.0","gw":1,"boot":17,"seq":40300,"ts":1766300060000,"win_s":60,
 "nodes":[{"node":12,"rec":3600,"both":0.98,"single_other_up":0.004,"gap_ms":12,
           "lan_up":1.0,"rs485_up":0.99,"lan_drop":0,"rs485_drop":1,"bad":0,"cmd_reply":1.0,"cmd_ms":85}]}
```

`raw`:

```json
{"v":"1.0","gw":1,"boot":17,"seq":40217,"ts":1766300001020,
 "node":12,"ct":3,"reason":"UNKNOWN_TYPE","bytes":"fgEEAAAAAEA="}
```

`join`:

```json
{"v":"1.0","gw":1,"boot":17,"seq":40218,"ts":1766300001030,
 "pi_uid":"PI-00A1B2","nh_uid":"NH-7731","reason":1,"prev_node":null,
 "ip":"10.0.1.12","first":1766299000000,"hello":4}
```

`cmd` (xuống):

```json
{"v":"1.0","ts":1766300002000,
 "id":"6f1c2c6e-6a51-4c51-9b7b-0a9e2b7d4a10","node":12,"blk":"nh",
 "kind":"cmd","op":"siren.set","args":{"on":true,"dur_s":30},"until":1766300060000}
```

- `kind` là `cfg` thì kèm `cfg_ver` và `args` là map mã tham số → giá trị.
- Lệnh nguồn (ĐQĐ 12): `"node":0,"blk":"gw","op":"power.cycle","args":{"target":12}`.

`cmd/state`:

```json
{"v":"1.0","gw":1,"boot":17,"seq":40219,"ts":1766300002300,
 "id":"6f1c2c6e-6a51-4c51-9b7b-0a9e2b7d4a10","st":"DONE","att":1,"code":0,
 "reason":null,"result":null,"cfg_ver":null,"lat_ms":280,"ch":"lan","late":false}
```

`registry` (xuống, giữ lại):

```json
{"v":"1.0","ts":1766300003000,"rev":43,
 "items":[{"node":12,"pi_uid":"PI-00A1B2","nh_uid":"NH-7731","st":"approved"},
          {"node":13,"pi_uid":"PI-00A1C9","nh_uid":"NH-7790","st":"revoked"}]}
```

**Bảng mã có phiên bản** (`WireProtocol/CodeTable/code-table.v{n}.json`, đề xuất, nạp được ở cả Gateway và Station):

```json
{"ct":3,"published":"2026-12-20",
 "quantities":[
  {"c":1,"tlv":1,"name":"light","unit":"lx","decode":"f32le@0","prio":"normal"},
  {"c":2,"tlv":2,"name":"water","unit":"m","decode":"f32le@0","prio":"normal"},
  {"c":3,"tlv":3,"name":"temp","unit":"C","decode":"f32le@0","prio":"normal"},
  {"c":4,"tlv":3,"name":"hum","unit":"%","decode":"f32le@4","prio":"normal"},
  {"c":5,"tlv":4,"name":"radar_count","unit":"obj","decode":"radar.count","prio":"normal"}],
 "events":[{"code":2101,"name":"intrusion","from":"radar.in_zone","prio":"urgent"}],
 "commands":[{"op":"siren.set","blk":"nh","gsan":166,"args":{"on":"bool","dur_s":"u16 1..600"}}],
 "params":[{"code":10,"name":"sample_interval_ms","blk":"nh","range":[100,60000],"rw":true}]}
```

Mã và tên trên là ví dụ dựng từ `SensorFrameDecoder.cs:32-39`, `SensorTypeByte.cs`, `ActuatorTypeByte.cs`; bảng thật do đội nhúng cấp (Phụ lục D #11).
Cách giải `decode` cụ thể phải đối chiếu lại `SensorValues.cs` khi viết B3, vì ở đây chỉ là minh hoạ.

---

## 6. Phụ thuộc, điểm chặn, việc làm được ngay

### 6.1. Phụ thuộc

| Bên | Cần gì | Chặn bước |
| --- | --- | --- |
| Đội nhúng | Dạng và cách gọi GI, chạy chung hay tách tiến trình (Phụ lục D #10); bảng mã có phiên bản kèm bộ mẫu (#11); có kênh RS485 và M2 không, cách báo sự thật kết nối (#6); `ts_src` (#12), dấu dữ liệu bù (#8); thực thi lệnh không quá một lần ở khối đích (#3); ngưỡng mất kênh (#7) | B3 dùng giả định của ta, không chặn; B7 (`rs485`, `linkstats` thật), B9 (gia nhập ở truyền thông tuyến) |
| Bên làm Pi Node | Bản tin Edge AI (mã phát hiện ổn định, giai đoạn, nhãn, độ tin cậy, mô hình) (#24, #25) | Mục `ai` trong `event` |
| Lan Anh | C2: mục nào là `event`; Phần 2 nhận mục đã giải mã thay vì byte; lệnh phản ứng gọi `CommandService`; video RTSP thẳng | B6 (phân loại sự kiện), B8, B12 (gỡ bridge) |
| Nga | Giao diện ba mức lệnh và "chưa rõ"; proto (C1) cho lệnh theo dõi bằng `id` | B8 phía giao diện |
| Hải, việc H4 | Dịch vụ lưu trữ và mô hình Tệp 07 (điểm đo, gói lạ, lệnh, `rev` tuyến, mã phần cứng) | B8 mức "Đã lưu", B9, B10 lưu `raw` |
| Chủ trì (Phụ lục E, không có trong repo) | ĐQĐ 2 (`ts_src`, `reg_rev`, `pwr`); ĐQĐ 8 (dữ liệu bù); ĐQĐ 9 (ngưỡng 90 s, 10 s); ĐQĐ 10 (một mã phần cứng); ĐQĐ 12 (lệnh nguồn, kết quả từng tham số); ĐQĐ 15 (sau phục hồi) | B7, B8, B9 |

### 6.2. Quyết định cần thêm (phát sinh từ mã hiện có, chưa có trong thiết kế)

1. **Xác thực Node bằng thách đố MAC với khoá thiết bị** (`NodeJoinService`, `JoinProtocol.VerifyMac`): thiết kế chỉ có duyệt theo mã phần cứng. Bỏ đi là giảm bảo mật (mã phần cứng giả mạo được). Đề xuất giữ như một phiên bản phụ "xác thực thiết bị" của `join`: Station gửi thách đố qua `cmd` tới `node=0`, Gateway chuyển cho phiên chờ; cần chủ trì chấp thuận và đội nhúng xác nhận firmware giữ khoá.
2. **Số hiệu Node toàn hệ thống** thay vì theo tuyến: đổi định danh `L{k}-N{n}` trong CSDL, giao diện, camera (`DeviceIds.cs`); cần cách chuyển dữ liệu cũ (việc H4).
3. **TLS trên MQTT**: Phụ lục A chọn TCP 1883 không mã hoá; mã Gateway hiện mặc định TLS 8883. Đề xuất giữ TLS là tuỳ chọn cấu hình, mặc định theo thiết kế, ghi rõ trong Phụ lục A là "cho phép TLS".
4. **Quy trình cấp tuyến qua MQTT** (`ts/prov/...`, tài khoản Dynamic Security cấp tự động): thiết kế không có, nhưng hợp với "mỗi Gateway một tài khoản broker". Đề xuất giữ, đổi gốc thành `usms/{station}/prov/...`, ghi bổ sung vào Phụ lục A.
5. **Ai viết phần MQTT trên Gateway về lâu dài** (bảng phân công: ngôn ngữ tuỳ bên viết, code C# hiện có dùng tiếp được): đề xuất ta giữ C# và giao diện GI ở Mục 5.1.
6. **Dữ liệu đệm cũ**: `SensorFrameDecoder` hiện nhận mốc lùi tới 30 ngày (`MaxBacklog`), trái "không gửi bù" (Tệp 00 Mục 5.2, ĐQĐ 8); B3 chuyển kiểm này xuống Gateway dưới dạng dấu `IsBackfill` và bỏ có đếm.

### 6.3. Làm được ngay, không chờ ai

- B0 (bộ giả lập qua Gateway thật).
- B1 (lỗi 8), B2 (lỗi 9 tạm).
- B3 (GI và chuyển bóc tách xuống Gateway, với bảng mã dựng từ mã hiện có).
- B4, B5 (phong bì, `boot`/`seq`, bỏ bản lặp, bộ đếm, chế độ `Dual`).
- B6 phần gộp `data` (phần phân loại `event` cần chốt nhanh với Lan Anh).
- B10 (`raw`, bộ đếm).
- B12 (tách video thành dịch vụ demo riêng).

### 6.4. Chờ

- B7 phần `rs485`, `linkstats` số liệu thật: chờ đội nhúng; khung và `lan` làm ngay.
- B8: làm phía Gateway và Station ngay; chờ Nga cho phần hiển thị, ĐQĐ 12 cho lệnh nguồn và kết quả từng tham số.
- B9: chờ ĐQĐ 2, 10, 15, quyết định 6.2.1 và 6.2.2, mô hình Tệp 07.
- B11: sau khi `V1` chạy ổn trong demo.
