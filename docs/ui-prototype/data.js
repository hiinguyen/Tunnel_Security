/* Synthetic demo data for the prototype. Nothing here is real station data. */
(function () {
  // Deterministic RNG so every reload looks the same.
  let seed = 20260611;
  const rnd = () => ((seed = (seed * 1664525 + 1013904223) % 4294967296) / 4294967296);
  const pick = (arr) => arr[Math.floor(rnd() * arr.length)];
  const int = (a, b) => a + Math.floor(rnd() * (b - a + 1));

  // One shape per level so severity never depends on hue alone.
  const SEV = {
    critical: { label: 'Nghiêm trọng', glyph: '▲', cls: 'critical', rank: 4 },
    high: { label: 'Cao', glyph: '◆', cls: 'high', rank: 3 },
    medium: { label: 'Trung bình', glyph: '■', cls: 'medium', rank: 2 },
    low: { label: 'Thấp', glyph: '●', cls: 'ok', rank: 1 },
    offline: { label: 'Mất kết nối', glyph: '○', cls: 'offline', rank: 0 },
  };

  const LINES = [
    { id: 'HHT', name: 'Tuyến Hoàng Hoa Thám', count: 10 },
    { id: 'DC', name: 'Tuyến Đội Cấn', count: 9 },
    { id: 'PDP', name: 'Tuyến Phan Đình Phùng', count: 10 },
    { id: 'KM', name: 'Tuyến Kim Mã', count: 8 },
  ];
  const PLACES = {
    HHT: ['Hố ga Hoàng Hoa Thám'], DC: ['Hố ga Đội Cấn'], PDP: ['Hố ga Phan Đình Phùng'], KM: ['Hố ga Kim Mã'],
  };

  const nodes = [{ id: 'hub-01', code: 'HUB-BD', name: 'Trạm Trung Tâm Ba Đình', line: 'Trạm điều khiển chính', hub: true, status: 'low', cam: 'CAM-HUB' }];
  LINES.forEach((l) => {
    for (let i = 1; i <= l.count; i++) {
      const n = String(i).padStart(2, '0');
      nodes.push({
        id: `${l.id.toLowerCase()}-${n}`, code: `${l.id}-${n}`, name: `${PLACES[l.id][0]} ${i}`,
        line: l.name, hub: false, status: 'low', cam: i % 3 === 1 ? `CAM-${l.id}${n}` : null,
      });
    }
  });
  // A few nodes in non-normal states so the map and tables have something to show.
  const setStatus = (code, s) => { nodes.find((n) => n.code === code).status = s; };
  setStatus('DC-03', 'critical'); nodes.find((n) => n.code === 'DC-03').cam = 'CAM-DC03'; setStatus('PDP-05', 'high'); setStatus('HHT-07', 'medium'); setStatus('KM-04', 'offline');

  const SENSOR_SETS = [
    { tag: 'TEMP', name: 'Nhiệt độ', unit: '°C', base: 27, warn: 35, crit: 45 },
    { tag: 'HUM', name: 'Độ ẩm', unit: '%', base: 70, warn: 85, crit: 95 },
    { tag: 'LVL', name: 'Mực nước', unit: 'cm', base: 18, warn: 60, crit: 90 },
    { tag: 'RAD', name: 'Radar hiện diện', unit: 'đối tượng', base: 0, warn: 1, crit: 2 },
    { tag: 'PIR', name: 'Hồng ngoại', unit: '', base: 0, warn: 1, crit: 1 },
  ];
  function sensorsFor(node) {
    return SENSOR_SETS.slice(0, node.hub ? 3 : 5).map((s) => {
      let value = s.base + (rnd() - 0.5) * s.base * 0.2;
      if (node.code === 'DC-03' && s.tag === 'RAD') value = 2;
      if (node.code === 'PDP-05' && s.tag === 'TEMP') value = 38.6;
      if (node.code === 'HHT-07' && s.tag === 'HUM') value = 88;
      let level = value >= s.crit ? 'critical' : value >= s.warn ? 'high' : 'low';
      if (node.status === 'offline') level = 'offline';
      return { ...s, value: s.tag === 'RAD' || s.tag === 'PIR' ? Math.round(value) : Math.round(value * 10) / 10, level };
    });
  }

  // Alerts: state machine Chưa xác nhận -> Đã xác nhận -> Đang xử lý -> Đã giải quyết -> Đã đóng
  const STATES = ['Chưa xác nhận', 'Đã xác nhận', 'Đang xử lý', 'Đã giải quyết', 'Đã đóng'];
  const TITLES = {
    critical: ['Phát hiện người xâm nhập', 'Khí độc vượt ngưỡng', 'Mực nước dâng nhanh'],
    high: ['Nhiệt độ vượt ngưỡng cao', 'Rung động bất thường', 'Camera mất tín hiệu'],
    medium: ['Độ ẩm tăng cao', 'Pin node dưới 20%', 'Tín hiệu RSSI yếu'],
    low: ['Node kết nối lại', 'Đồng bộ dữ liệu chậm'],
  };
  const now = new Date('2026-11-06T08:34:10+07:00').getTime();
  const alerts = [];
  const sevPool = ['critical', 'high', 'high', 'medium', 'medium', 'medium', 'low', 'low'];
  for (let i = 0; i < 46; i++) {
    const sev = pick(sevPool);
    const node = nodes[int(1, nodes.length - 1)];
    const ageMin = i < 4 ? int(1, 25) : int(30, 60 * 24 * 12);
    let state = i < 6 ? 'Chưa xác nhận' : pick(['Chưa xác nhận', 'Đã xác nhận', 'Đang xử lý', 'Đã giải quyết', 'Đã đóng', 'Đã giải quyết']);
    if (ageMin > 60 * 24 * 2 && (state === 'Chưa xác nhận')) state = 'Đã giải quyết';
    alerts.push({
      id: `AL-${String(1046 - i)}`, sev, title: pick(TITLES[sev]), node: node.code, nodeName: node.name,
      line: node.line, at: new Date(now - ageMin * 60000).toISOString(), state,
      by: state === 'Chưa xác nhận' ? null : pick(['Admin', 'Trần Minh', 'Lê Hạnh']),
    });
  }
  // Pin one scenario that ties to the map: DC-03 intrusion with a camera.
  alerts.unshift({
    id: 'AL-1047', sev: 'critical', title: 'Phát hiện người xâm nhập', node: 'DC-03', nodeName: 'Hố ga Đội Cấn 3',
    line: 'Tuyến Đội Cấn', at: new Date(now - 2 * 60000).toISOString(), state: 'Chưa xác nhận', by: null,
  });
  alerts.sort((a, b) => new Date(b.at) - new Date(a.at));

  const cameras = nodes.filter((n) => n.cam).map((n) => ({
    id: n.cam, node: n.code, name: n.name, online: n.status !== 'offline', rec: n.status !== 'offline',
    alarm: n.status === 'critical',
  }));

  const users = [
    { name: 'Administrator', user: 'admin', role: 'Quản trị hệ thống', status: 'Hoạt động', last: '08:12 hôm nay' },
    { name: 'Trần Minh', user: 'tminh', role: 'Trực giám sát', status: 'Hoạt động', last: '07:58 hôm nay' },
    { name: 'Lê Hạnh', user: 'lhanh', role: 'Trực giám sát', status: 'Hoạt động', last: 'Hôm qua 22:40' },
    { name: 'Phạm Quốc', user: 'pquoc', role: 'Phân tích báo cáo', status: 'Hoạt động', last: '03/11 16:05' },
    { name: 'Vũ Thảo', user: 'vthao', role: 'Phân tích báo cáo', status: 'Đã khóa', last: '19/10 09:30' },
  ];
  const roles = [
    { name: 'Quản trị hệ thống', perms: ['monitor', 'detail', 'report', 'admin'] },
    { name: 'Trực giám sát', perms: ['monitor', 'detail'] },
    { name: 'Phân tích báo cáo', perms: ['monitor', 'report'] },
  ];

  window.DEMO = { SEV, LINES, nodes, sensorsFor, alerts, STATES, cameras, users, roles, now, SENSOR_SETS, rnd, int, pick };
})();
