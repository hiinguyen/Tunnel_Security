using System.Text.Json;
using WireProtocol.Usms;

namespace BackendV2.Gateway.Ingress;

public enum EnvelopeOutcome
{
    Ok,

    /// <summary>JSON hỏng, gốc không phải đối tượng, hoặc khoá chung sai kiểu.</summary>
    Undecodable,

    /// <summary>Thiếu một trong <c>v</c>, <c>gw</c>, <c>boot</c>, <c>seq</c>, <c>ts</c>.</summary>
    MissingKey,

    /// <summary>Phiên bản chính của <c>v</c> khác phiên bản Station hiểu.</summary>
    VersionMismatch,

    /// <summary><c>gw</c> trong gói khác <c>gw</c> trong topic.</summary>
    GatewayMismatch
}

/// <summary>Khoá chung đã đọc từ phong bì. Mốc <see cref="Ts"/> là giờ Gateway, chỉ để chẩn đoán, không bao giờ làm mốc đo.</summary>
public readonly record struct EnvelopeInfo(string Version, int Major, int Minor, int Gateway, long Boot, long Seq, long Ts);

/// <summary>
/// Kiểm phong bì v1.0 (Phụ lục A Mục 4 và 10) bằng <see cref="JsonDocument"/>, không dựng kiểu: chỉ cần năm khoá chung,
/// khoá lạ bỏ qua. Thứ tự kiểm: thiếu <c>v</c>; phiên bản chính (gói v2 có thể đổi cả khoá chung nên báo lệch phiên bản,
/// không báo thiếu khoá); thiếu khoá còn lại; <c>gw</c> khác topic.
/// </summary>
public static class EnvelopeParser
{
    /// <summary>Mở payload; false nếu không phải JSON hợp lệ có gốc là đối tượng. Người gọi phải Dispose.</summary>
    public static bool TryOpen(ReadOnlyMemory<byte> payload, out JsonDocument? document)
    {
        document = null;
        try
        {
            var parsed = JsonDocument.Parse(payload);
            if (parsed.RootElement.ValueKind != JsonValueKind.Object)
            {
                parsed.Dispose();
                return false;
            }

            document = parsed;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    public static bool HasAnyCommonKey(JsonElement root) =>
        root.TryGetProperty("v", out _) || root.TryGetProperty("gw", out _) || root.TryGetProperty("boot", out _)
        || root.TryGetProperty("seq", out _) || root.TryGetProperty("ts", out _);

    public static EnvelopeOutcome Validate(JsonElement root, int topicGateway, out EnvelopeInfo info)
    {
        info = default;
        if (!TryGet(root, "v", out var versionElement))
        {
            return EnvelopeOutcome.MissingKey;
        }

        if (versionElement.ValueKind != JsonValueKind.String)
        {
            return EnvelopeOutcome.Undecodable;
        }

        var version = versionElement.GetString();
        if (!UsmsVersion.IsCompatible(version))
        {
            return EnvelopeOutcome.VersionMismatch;
        }

        if (!TryGet(root, "gw", out var gwElement) || !TryGet(root, "boot", out var bootElement)
            || !TryGet(root, "seq", out var seqElement) || !TryGet(root, "ts", out var tsElement))
        {
            return EnvelopeOutcome.MissingKey;
        }

        // TryGet* ném lỗi nếu phần tử không phải số, nên kiểm kiểu trước.
        var gw = 0;
        long boot = 0, seq = 0, ts = 0;
        if (gwElement.ValueKind != JsonValueKind.Number || bootElement.ValueKind != JsonValueKind.Number
            || seqElement.ValueKind != JsonValueKind.Number || tsElement.ValueKind != JsonValueKind.Number
            || !gwElement.TryGetInt32(out gw) || !bootElement.TryGetInt64(out boot)
            || !seqElement.TryGetInt64(out seq) || !tsElement.TryGetInt64(out ts))
        {
            return EnvelopeOutcome.Undecodable;
        }

        UsmsVersion.TryParse(version, out var major, out var minor);
        info = new EnvelopeInfo(version!, major, minor, gw, boot, seq, ts);
        return gw == topicGateway ? EnvelopeOutcome.Ok : EnvelopeOutcome.GatewayMismatch;
    }

    private static bool TryGet(JsonElement root, string name, out JsonElement value) =>
        root.TryGetProperty(name, out value) && value.ValueKind != JsonValueKind.Null;
}
