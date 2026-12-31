namespace LineGateway;

public sealed class LineGatewayOptions
{
    public const string Section = "LineGateway";

    /// <summary>ID phần cứng của NM, làm client id MQTT khi xin cấp tuyến (lan doc 4.4). Trống = lấy /etc/machine-id.</summary>
    public string HardwareId { get; set; } = string.Empty;

    /// <summary>Nơi lưu tuyến và tài khoản MQTT đã được cấp, để khởi động lại không phải xin duyệt lại.</summary>
    public string StatePath { get; set; } = "/var/lib/line-gateway/state.json";

    public string MqttHost { get; set; } = "10.0.0.10";
    public int MqttPort { get; set; } = 8883;
    public bool MqttUseTls { get; set; } = true;
    public string ProvisionUsername { get; set; } = "provision";
    public string? ProvisionPassword { get; set; }

    public int GsanPort { get; set; } = 9300;
    public int VideoPort { get; set; } = 6000;
    public int MetaPort { get; set; } = 6002;

    /// <summary>Gốc WS ingest camera trên PC; NM nối tới {gốc}/CAM-L{k}-N{n}/ingest.</summary>
    public string CameraIngestBaseUrl { get; set; } = "ws://10.0.0.10:5080/ws/camera";

    /// <summary>Khóa đẩy hình, phải trùng Camera:IngestKey của BackendV2; trống thì PC từ chối luồng camera.</summary>
    public string? CameraIngestKey { get; set; }

    /// <summary>Node không gửi gì quá thời gian này thì đóng kết nối (heartbeat SDD là 5 s).</summary>
    public int NodeIdleSeconds { get; set; } = 30;

    public int MaxConnections { get; set; } = 512;

    /// <summary>Hợp đồng MQTT: Legacy (chỉ ts/), Dual (cả hai cây), V1 (chỉ usms/, trừ gia nhập Node ở ts/ tới bước B9).</summary>
    public WireProtocol.Usms.ContractMode ContractMode { get; set; } = WireProtocol.Usms.ContractMode.Legacy;

    /// <summary>Mã trạm dựng chủ đề usms/{station}/...; dùng khi Station chưa gửi stationCode lúc cấp tuyến (bản cũ).</summary>
    public string StationCode { get; set; } = "ST-01";

    /// <summary>Hạn chờ phản hồi một lệnh từ Node; hết hạn là TIMEOUT, không gửi lại.</summary>
    public int CommandReplyTimeoutSeconds { get; set; } = 5;

    /// <summary>Mốc nguồn cũ hơn mức này so với lúc nhận là dữ liệu bù: phần MQTT bỏ và đếm (ĐQĐ 8, không gửi bù).</summary>
    public int BackfillThresholdSeconds { get; set; } = 60;

    /// <summary>Cửa sổ gộp <c>data</c> (Phụ lục A Mục 5.1, 📐).</summary>
    public int DataBatchMilliseconds { get; set; } = 100;

    /// <summary>Số mục tối đa một gói <c>data</c>; đầy thì gửi sớm trước khi hết cửa sổ gộp.</summary>
    public int DataBatchMaxItems { get; set; } = 200;

    /// <summary>Giới hạn tần suất <c>raw</c> mỗi phút; vượt thì chỉ đếm.</summary>
    public int RawPerMinute { get; set; } = 60;

    /// <summary>Keepalive MQTT (Phụ lục A Mục 9, 📐).</summary>
    public int MqttKeepAliveSeconds { get; set; } = 10;

    /// <summary>Broker giữ phiên bền bao lâu sau khi mất kết nối.</summary>
    public int MqttSessionExpirySeconds { get; set; } = 600;
}
