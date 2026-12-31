using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using WireProtocol.Codes;
using WireProtocol.Usms;

namespace BackendV2.Gateway.Alerts;

/// <summary>
/// Đổi mục <c>evt</c> và <c>ai</c> của hợp đồng v1.0 thành tín hiệu cảnh báo (Tệp 02 Mục 2.3): xâm nhập và Edge AI thuộc An ninh,
/// mã không có trong bảng mã là "chưa phân loại". Nội dung <c>args</c>, <c>ai</c> do hiện trường gửi nên đọc mềm: thiếu hay sai kiểu
/// thì bỏ phần đó chứ không bỏ cả tín hiệu.
/// </summary>
public static class FieldEventClassifier
{
    private const int MaxLabelLength = 32;
    private const string PhaseEnd = "end";
    private static readonly CultureInfo Vietnamese = CultureInfo.GetCultureInfo("vi-VN");

    /// <summary>Null khi mục không phải là một phát hiện mới (bản "kết thúc" của Edge AI).</summary>
    public static FieldEventRaised? Classify(NodeEntry node, UsmsItem item, DateTimeOffset at) =>
        item.Kind == UsmsValues.EdgeAi ? FromEdgeAi(node, item.Ai, at) : FromEvent(node, item, at);

    private static FieldEventRaised FromEvent(NodeEntry node, UsmsItem item, DateTimeOffset at)
    {
        var name = CodeTable.Default.Events.FirstOrDefault(e => e.Code == item.Code)?.Name;
        if (name != AlertRules.Intrusion)
        {
            var code = item.Code?.ToString(CultureInfo.InvariantCulture) ?? "không có mã";
            return new FieldEventRaised(node, AlertRules.Unclassified, item.Code, null, null, null,
                $"Sự kiện chưa phân loại ({code}) tại {Place(node)}", at);
        }

        var objects = Number(item.Args, "objects");
        var nearest = Number(item.Args, "nearest_m");
        var ordinal = Number(item.Args, "o") is { } o and >= 0 and <= byte.MaxValue ? (byte)o : (byte?)null;
        var detail = string.Join(", ", new[]
        {
            objects is { } count ? $"{count.ToString("0", Vietnamese)} đối tượng" : null,
            nearest is { } distance ? $"gần nhất {distance.ToString("0.#", Vietnamese)} m" : null
        }.OfType<string>());
        return new FieldEventRaised(node, AlertRules.Intrusion, item.Code, AlertRules.RadarKind, ordinal, objects,
            $"Phát hiện xâm nhập tại {Place(node)}{(detail.Length > 0 ? $": {detail}" : "")}", at);
    }

    private static FieldEventRaised? FromEdgeAi(NodeEntry node, JsonObject? ai, DateTimeOffset at)
    {
        if (Text(ai, "phase") == PhaseEnd)
        {
            return null;
        }

        var label = Text(ai, "label") is { Length: > 0 } text ? text[..Math.Min(text.Length, MaxLabelLength)] : "đối tượng";
        var confidence = Number(ai, "conf") is { } conf and >= 0 and <= 1 ? conf : (double?)null;
        var detail = confidence is { } c ? $" (độ tin cậy {(c * 100).ToString("0", Vietnamese)}%)" : "";
        return new FieldEventRaised(node, AlertRules.EdgeAi, null, null, null, null,
            $"Edge AI phát hiện {label} tại {Place(node)}{detail}", at);
    }

    private static string Place(NodeEntry node) => $"N{node.NodeByteId} tuyến {node.LineId}";

    private static double? Number(JsonObject? source, string key) =>
        source?[key] is JsonValue value && value.GetValueKind() == JsonValueKind.Number && value.TryGetValue<double>(out var number)
        && double.IsFinite(number)
            ? number
            : null;

    private static string? Text(JsonObject? source, string key) =>
        source?[key] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
}
