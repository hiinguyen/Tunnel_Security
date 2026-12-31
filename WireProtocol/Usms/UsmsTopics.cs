using System.Text.RegularExpressions;

namespace WireProtocol.Usms
{
    /// <summary>Loại chủ đề trong cây <c>usms/{station}/gw/{gw}/...</c> (Phụ lục A, Kế hoạch refactor Mục 5.2).</summary>
    public enum UsmsTopicKind
    {
        Data,
        Event,
        Status,
        NodeLink,
        LinkStats,
        Raw,
        Join,
        CommandState,
        Command,
        Registry
    }

    /// <summary>Chủ đề đã phân tích; <see cref="Node"/> chỉ có ở <c>node/{node}/link</c>.</summary>
    public readonly record struct UsmsTopicAddress(UsmsTopicKind Kind, string Station, int Gateway, ushort? Node);

    /// <summary>
    /// Cây chủ đề hợp đồng v1.0 giữa phần MQTT trên Pi Gateway và Station. Theo tuyến, không theo Node:
    /// mọi Node của một tuyến đi chung một chủ đề <c>data</c>, Node nằm trong từng mục của gói.
    /// Dùng chung cho LineGateway, BackendV2 và bộ giả lập để không bên nào lệch tên chủ đề.
    /// </summary>
    public static partial class UsmsTopics
    {
        public const string Root = "usms";
        public const int MinGateway = 1;
        public const int MaxGateway = 254;

        private const string GatewaySegment = "gw";

        public static string Data(string station, int gw) => Build(station, gw, "data");

        public static string Event(string station, int gw) => Build(station, gw, "event");

        public static string Status(string station, int gw) => Build(station, gw, "status");

        public static string NodeLink(string station, int gw, ushort node) => Build(station, gw, $"node/{node}/link");

        public static string LinkStats(string station, int gw) => Build(station, gw, "linkstats");

        public static string Raw(string station, int gw) => Build(station, gw, "raw");

        public static string Join(string station, int gw) => Build(station, gw, "join");

        public static string CommandState(string station, int gw) => Build(station, gw, "cmd/state");

        public static string Command(string station, int gw) => Build(station, gw, "cmd");

        public static string Registry(string station, int gw) => Build(station, gw, "registry");

        /// <summary>Filter cho Station: mọi bản tin của mọi Gateway thuộc trạm (kể cả chiều xuống do chính Station đăng).</summary>
        public static string StationFilter(string station) => $"{Root}/{CheckStation(station)}/{GatewaySegment}/+/#";

        /// <summary>Gốc chủ đề của một Gateway, dùng cho ACL broker: <c>usms/{st}/gw/{k}/</c>.</summary>
        public static string GatewayPrefix(string station, int gw) => $"{Root}/{CheckStation(station)}/{GatewaySegment}/{CheckGateway(gw)}/";

        /// <summary>Chiều lên do Gateway đăng; ngược lại là chiều xuống do Station đăng.</summary>
        public static bool IsUplink(UsmsTopicKind kind) => kind is not (UsmsTopicKind.Command or UsmsTopicKind.Registry);

        public static bool IsValidStationCode(string? station) => station is not null && StationPattern().IsMatch(station);

        public static bool TryParse(string topic, out UsmsTopicAddress address)
        {
            address = default;
            var parts = topic.Split('/');
            if (parts.Length < 5 || parts[0] != Root || parts[2] != GatewaySegment || !IsValidStationCode(parts[1])
                || !TryParseGateway(parts[3], out var gw))
            {
                return false;
            }

            var station = parts[1];
            if (parts.Length == 5)
            {
                UsmsTopicKind? kind = parts[4] switch
                {
                    "data" => UsmsTopicKind.Data,
                    "event" => UsmsTopicKind.Event,
                    "status" => UsmsTopicKind.Status,
                    "linkstats" => UsmsTopicKind.LinkStats,
                    "raw" => UsmsTopicKind.Raw,
                    "join" => UsmsTopicKind.Join,
                    "cmd" => UsmsTopicKind.Command,
                    "registry" => UsmsTopicKind.Registry,
                    _ => null
                };
                if (kind is null)
                {
                    return false;
                }

                address = new UsmsTopicAddress(kind.Value, station, gw, null);
                return true;
            }

            if (parts.Length == 6 && parts[4] == "cmd" && parts[5] == "state")
            {
                address = new UsmsTopicAddress(UsmsTopicKind.CommandState, station, gw, null);
                return true;
            }

            if (parts.Length == 7 && parts[4] == "node" && parts[6] == "link"
                && ushort.TryParse(parts[5], out var node) && parts[5] == node.ToString())
            {
                address = new UsmsTopicAddress(UsmsTopicKind.NodeLink, station, gw, node);
                return true;
            }

            return false;
        }

        private static string Build(string station, int gw, string suffix) => $"{GatewayPrefix(station, gw)}{suffix}";

        private static bool TryParseGateway(string segment, out int gw) =>
            int.TryParse(segment, out gw) && segment == gw.ToString() && gw is >= MinGateway and <= MaxGateway;

        private static string CheckStation(string station) =>
            IsValidStationCode(station)
                ? station
                : throw new ArgumentException($"Invalid station code '{station}'", nameof(station));

        private static int CheckGateway(int gw) =>
            gw is >= MinGateway and <= MaxGateway
                ? gw
                : throw new ArgumentOutOfRangeException(nameof(gw), gw, $"Gateway must be {MinGateway}..{MaxGateway}");

        // Tệp 04 Mục 2.5: mã trạm chỉ gồm [A-Za-z0-9_-]; không cho '/', '+', '#' để không phá cây hoặc thành wildcard.
        [GeneratedRegex("^[A-Za-z0-9_-]{1,32}$")]
        private static partial Regex StationPattern();
    }
}
