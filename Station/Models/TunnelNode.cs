namespace Station.Models
{
    public class TunnelNode
    {
        public string NodeId { get; set; } = string.Empty;
        public string NodeName { get; set; } = string.Empty;
        public string LineId { get; set; } = string.Empty;
        public string LineName { get; set; } = string.Empty;

        /// <summary>Node đang liên lạc được. Nguồn không theo dõi trạng thái node (mock) giữ mặc định true.</summary>
        public bool IsOnline { get; set; } = true;
    }
}
