# Chạy BackendV2 như dịch vụ Windows

## Cài và nâng cấp

Cần PowerShell 7.3 trở lên, mở bằng quyền Administrator, và .NET SDK nếu publish từ mã nguồn.

```powershell
./scripts/backend-service/install.ps1
```

Lần đầu script hỏi ba mật khẩu: tài khoản `admin` của Station, tài khoản MQTT của BackendV2, và tài khoản MQTT `provision`.
JWT secret và khóa camera được sinh ngẫu nhiên.
Chạy lại script là nâng cấp: cấu hình và dữ liệu có sẵn được giữ nguyên.

Mặc định dùng SQLite.
Muốn dùng SQL Server và TimescaleDB thì truyền cả `-SqlServerConnection` và `-TimescaleConnection`.
Tài khoản dịch vụ phải được cấp quyền trên CSDL, hoặc chuỗi kết nối dùng tài khoản SQL.
Khi cài theo cách này, migration tự chạy lúc khởi động (`Database:AutoMigrate`).

## Kết quả sau khi cài

| Mục | Giá trị |
|---|---|
| Tên dịch vụ | `TunnelSecurityBackend` |
| Tài khoản | `NT SERVICE\TunnelSecurityBackend`, không có quyền quản trị |
| Khởi động | Tự động (trễ), không cần ai đăng nhập Windows |
| Khi lỗi | Tự chạy lại sau 5 giây, 15 giây, rồi mỗi 60 giây |
| Chương trình | `C:\Program Files\TunnelSecurity\Backend` |
| Cấu hình | `appsettings.Production.json` trong thư mục chương trình, chỉ quản trị viên và dịch vụ đọc được |
| Dữ liệu | `C:\ProgramData\TunnelSecurity\Backend` (CSDL SQLite, khóa mã hóa, clip) |
| Log | Event Viewer, Windows Logs, Application, nguồn `BackendV2` (từ mức Warning) |

Script không mở tường lửa và không cài broker MQTT.
Thư mục `keys` mất thì không giải mã được khóa thiết bị, nên sao lưu cùng CSDL.
Các khóa này được mã hóa theo máy bằng DPAPI, không dùng được trên máy khác.

## Khóa camera

Lấy `Camera:IngestKey` trong tệp cấu hình rồi đặt cùng giá trị cho LineGateway (`CameraIngestKey`) và Pi đẩy hình trực tiếp (`CAMERA_INGEST_KEY`).

## Gỡ

```powershell
./scripts/backend-service/uninstall.ps1
```

Chương trình, cấu hình và dữ liệu được giữ lại.
