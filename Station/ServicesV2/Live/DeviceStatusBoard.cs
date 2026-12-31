using System;
using System.Collections.Generic;

namespace Station.ServicesV2
{
    public sealed record NodeStatusEntry(string NodeId, Liveness State);

    /// <summary>
    /// Trạng thái sống/chết của node theo BackendV2. Chưa biết (backend mất Gateway hoặc broker) và Station mất kết nối
    /// backend đều không tính là online: màn hình giám sát không được hiện "hoạt động" khi không có bằng chứng.
    /// </summary>
    public sealed class DeviceStatusBoard
    {
        private sealed record Entry(Liveness State, long Version);

        private readonly object _gate = new();
        private Dictionary<string, Entry> _nodes = new(StringComparer.OrdinalIgnoreCase);
        private long _version;
        private bool _connected;

        /// <summary>Lấy trước khi tải ảnh chụp, đưa lại cho <see cref="Resync"/>.</summary>
        public long Mark()
        {
            lock (_gate) return _version;
        }

        /// <summary>Trả về true khi trạng thái kết nối thật sự đổi.</summary>
        public bool SetConnected(bool connected)
        {
            lock (_gate)
            {
                if (_connected == connected) return false;
                _connected = connected;
                return true;
            }
        }

        public bool Apply(string nodeId, Liveness state)
        {
            lock (_gate)
            {
                var changed = !_nodes.TryGetValue(nodeId, out var known) || known.State != state;
                _nodes[nodeId] = new Entry(state, ++_version);
                return changed;
            }
        }

        /// <summary>Thay bằng ảnh chụp, trừ những node có sự kiện đến sau <paramref name="marker"/>.</summary>
        public void Resync(long marker, IEnumerable<NodeStatusEntry> snapshot)
        {
            lock (_gate)
            {
                var next = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
                foreach (var node in snapshot) next[node.NodeId] = new Entry(node.State, marker);
                foreach (var (id, entry) in _nodes)
                {
                    if (entry.Version > marker) next[id] = entry;
                }

                _nodes = next;
            }
        }

        public bool IsOnline(string nodeId)
        {
            lock (_gate)
            {
                return _connected && _nodes.TryGetValue(nodeId, out var entry) && entry.State == Liveness.Online;
            }
        }
    }
}
