/* Administration pages: Devices, Gallery, Configuration, Users. Synthetic data only. */
(function () {
  const { $, $$, esc, two, fmt, rel, sev, nsev, toast, dialog, shell, SEV, D } = window.UI;
  const P = window.PAGES;
  const ORD = { critical: 0, high: 1, medium: 2, offline: 3, low: 4 }; // abnormal nodes first
  const keyOf = (n) => ({ low: 'Hoạt động', medium: 'Cảnh báo', high: 'Cảnh báo', critical: 'Lỗi', offline: 'Ngoại tuyến' }[n.status]);
  const keySev = { 'Hoạt động': 'low', 'Cảnh báo': 'medium', 'Lỗi': 'critical', 'Ngoại tuyến': 'offline' };
  const restoreFocus = (sel, e, redraw) => { const p = e.target.selectionStart; redraw(); const f = $(sel); f.focus(); f.setSelectionRange(p, p); };

  /* ================= DEVICES: filterable table + detail pane + join requests ================= */
  P.devices = function (root) {
    const S = { tab: 'nodes', type: '', status: '', line: '', q: '', sel: 'dc-03', msg: null };
    const joins = [{ hw: 'A4:CF:12:9B:07:E1', at: '08:21', sug: 40 }, { hw: 'A4:CF:12:9B:11:3C', at: '08:29', sug: 41 }, { hw: 'B8:27:EB:45:22:9A', at: '08:31', sug: 42 }];
    const used = () => new Set(D.nodes.map((n, i) => i + 1));
    const rows = () => D.nodes.filter((n) => (!S.type || (S.type === 'cam' ? n.cam : !n.cam)) && (!S.status || keyOf(n) === S.status) && (!S.line || n.line === S.line) &&
      (!S.q || (n.name + n.code).toLowerCase().includes(S.q.toLowerCase()))).sort((a, b) => ORD[a.status] - ORD[b.status]);
    function draw() {
      const r = rows(), sel = D.nodes.find((n) => n.id === S.sel), cnt = (k) => D.nodes.filter((n) => keyOf(n) === k).length;
      const stat = (cap, v, k) => `<div class="tile" style="flex:1"><span class="caption">${cap}</span><span class="n">${v}</span>${k ? sev(k, cap) : ''}</div>`;
      root.innerHTML = shell('Quản lý thiết bị', 'Node, cảm biến, camera và yêu cầu tham gia mạng',
        `<div class="seg"><button data-tab="nodes" aria-pressed="${S.tab === 'nodes'}">Danh sách node</button><button data-tab="join" aria-pressed="${S.tab === 'join'}">Yêu cầu tham gia (${joins.length})</button></div><button class="btn" id="exp">Xuất báo cáo</button><button class="btn primary" id="reg">Đăng ký thiết bị</button>`,
        `${S.msg ? `<div role="status" style="border:1px solid ${S.msg.err ? '#7f2a2a' : 'var(--sev-ok)'};border-radius:6px;padding:8px 12px;color:${S.msg.err ? 'var(--sev-critical)' : 'var(--sev-ok)'}">${esc(S.msg.t)}</div>` : ''}
        ${S.tab === 'nodes' ? `<div class="tiles">${stat('Tổng node', D.nodes.length)}${stat('Hoạt động', cnt('Hoạt động'), 'low')}${stat('Cảnh báo', cnt('Cảnh báo'), 'medium')}${stat('Lỗi', cnt('Lỗi'), 'critical')}${stat('Ngoại tuyến', cnt('Ngoại tuyến'), 'offline')}</div>
          <div class="toolbar"><input class="field" id="q" placeholder="Tìm theo mã, tên hoặc vị trí" value="${esc(S.q)}" style="width:280px">
            <select class="field" id="ty"><option value="">Mọi loại</option><option value="cam" ${S.type === 'cam' ? 'selected' : ''}>Có camera</option><option value="sen" ${S.type === 'sen' ? 'selected' : ''}>Chỉ cảm biến</option></select>
            <select class="field" id="ln"><option value="">Mọi tuyến</option>${D.LINES.map((l) => `<option ${S.line === l.name ? 'selected' : ''}>${l.name}</option>`).join('')}</select>
            <div class="seg">${['', 'Hoạt động', 'Cảnh báo', 'Lỗi', 'Ngoại tuyến'].map((k) => `<button data-st="${k}" aria-pressed="${S.status === k}">${k || 'Tất cả'}</button>`).join('')}</div></div>
          <div class="cols" style="grid-template-columns:minmax(0,1fr) 380px"><section class="panel"><div class="panel-b flush" style="flex:1"><table class="grid"><thead><tr><th>Node</th><th>Tuyến</th><th>Thiết bị gắn kèm</th><th style="width:150px">Trạng thái</th></tr></thead><tbody>
            ${r.map((n) => `<tr data-n="${n.id}" aria-selected="${n.id === S.sel}"><td><b>${esc(n.name)}</b><div class="shell-sub">${n.code}</div></td><td>${esc(n.line)}</td><td><span class="chip">SEN ${n.hub ? 3 : 5}</span> ${n.cam ? '<span class="chip">CAM 1</span>' : ''}</td><td>${sev(keySev[keyOf(n)], keyOf(n))}</td></tr>`).join('') || '<tr><td colspan="4" class="empty">Không có node khớp bộ lọc.</td></tr>'}</tbody></table></div>
            <div class="panel-h" style="border-top:1px solid var(--border-subtle);border-bottom:0"><span class="shell-sub">Hiển thị ${r.length}/${D.nodes.length} node · cuộn để xem thêm</span></div></section>
          <aside class="panel">${sel ? `<div class="panel-h" style="align-items:flex-start"><div style="flex:1"><div style="font-size:18px;font-weight:600">${esc(sel.name)}</div><div class="shell-sub">${sel.code} · ${esc(sel.line)}</div><div style="margin-top:6px">${sev(keySev[keyOf(sel)], keyOf(sel))}</div></div></div>
            <div class="panel-b" style="display:flex;flex-direction:column;gap:14px;flex:1"><div><div class="caption" style="margin-bottom:6px">Cảm biến</div>${D.sensorsFor(sel).map((s) => `<div style="display:flex;justify-content:space-between;padding:5px 0;border-bottom:1px solid var(--border-subtle)"><span><span class="chip tag">${s.tag}</span> ${s.name}</span><b>${s.level === 'offline' ? '—' : s.value + ' ' + s.unit}</b></div>`).join('')}</div>
              <div><div class="caption" style="margin-bottom:6px">Camera</div>${sel.cam ? `${sel.cam} · ${sev(sel.status === 'offline' ? 'offline' : 'low', sel.status === 'offline' ? 'Offline' : 'Online')}` : '<span class="shell-sub">Không gắn camera</span>'}</div>
              <div style="flex:1"></div><div style="display:grid;grid-template-columns:1fr 1fr 1fr;gap:8px"><button class="btn" id="map">Trên bản đồ</button><button class="btn" id="edit">Chỉnh sửa</button><button class="btn danger" id="del">Xóa node</button></div></div>` : '<div class="empty">Chọn một node.</div>'}</aside></div>`
        : `<section class="panel" style="flex:1"><div class="panel-b flush"><table class="grid"><thead><tr><th>Mã phần cứng</th><th>Gửi lúc</th><th style="width:230px">Gán Node ID (1–254)</th><th style="width:230px"></th></tr></thead><tbody>
            ${joins.map((j, i) => `<tr><td><b>${j.hw}</b><div class="shell-sub">Thiết bị chưa đặt tên · chờ phê duyệt</div></td><td>${j.at} hôm nay</td><td><input class="field" data-id="${i}" value="${j.sug}" style="width:90px"> <span class="shell-sub">gợi ý: còn trống</span></td><td><button class="btn primary" data-ap="${i}">Phê duyệt</button> <button class="btn danger" data-rj="${i}">Từ chối</button></td></tr>`).join('') || '<tr><td colspan="4" class="empty">Không có yêu cầu chờ xử lý.</td></tr>'}</tbody></table></div></section>`}`);
      $$('[data-tab]', root).forEach((b) => { b.onclick = () => { S.tab = b.dataset.tab; S.msg = null; draw(); }; });
      $('#exp').onclick = () => toast('Xuất danh sách node theo bộ lọc hiện tại'); $('#reg').onclick = () => toast('Mở hộp thoại đăng ký thiết bị');
      if (S.tab === 'nodes') {
        $('#q').oninput = (e) => restoreFocus('#q', e, () => { S.q = e.target.value; draw(); });
        $('#ty').onchange = (e) => { S.type = e.target.value; draw(); }; $('#ln').onchange = (e) => { S.line = e.target.value; draw(); };
        $$('[data-st]', root).forEach((b) => { b.onclick = () => { S.status = b.dataset.st; draw(); }; });
        $$('tbody tr[data-n]', root).forEach((t) => { t.onclick = () => { S.sel = t.dataset.n; draw(); }; });
        const del = $('#del'); if (del) del.onclick = () => { const n = D.nodes.find((x) => x.id === S.sel); dialog({ title: `Xóa node ${n.code}?`, danger: true, ok: 'Xóa node', body: `<p>Thao tác này gỡ node cùng ${n.hub ? 3 : 5} cảm biến${n.cam ? ' và 1 camera' : ''} khỏi trạm. Nhập <b>${n.code}</b> để xác nhận.</p><input class="field" id="cf" style="width:100%;margin-top:8px">`, onOk: () => { if ($('#cf').value.trim() !== n.code) { $('#cf').style.borderColor = 'var(--sev-critical)'; return false; } toast('Đã xóa (minh họa, không đổi dữ liệu)'); } }); };
        const ed = $('#edit'); if (ed) ed.onclick = () => toast('Mở hộp thoại chỉnh sửa node'); const mp = $('#map'); if (mp) mp.onclick = () => { location.hash = '#/dashboard'; };
      } else {
        $$('[data-ap]', root).forEach((b) => { b.onclick = () => {
          const i = +b.dataset.ap, v = Number($(`[data-id="${i}"]`).value);
          if (!Number.isInteger(v) || v < 1 || v > 254) { S.msg = { err: true, t: 'Node ID phải là số nguyên từ 1 đến 254.' }; return draw(); }
          if (used().has(v)) { S.msg = { err: true, t: `Node ID ${v} đã được dùng. Chọn ID khác.` }; return draw(); }
          dialog({ title: 'Phê duyệt thiết bị?', ok: 'Phê duyệt', body: `<p>Gán <b>${joins[i].hw}</b> làm Node ID <b>${v}</b> và cho phép gửi dữ liệu vào trạm.</p>`, onOk: () => { joins.splice(i, 1); S.msg = { t: `Đã phê duyệt với Node ID ${v}.` }; draw(); } }); }; });
        $$('[data-rj]', root).forEach((b) => { b.onclick = () => dialog({ title: 'Từ chối yêu cầu?', danger: true, ok: 'Từ chối', body: '<p>Chọn lý do để ghi vào nhật ký:</p><select class="field" id="rs" style="width:100%"><option>Thiết bị không thuộc trạm</option><option>Trùng yêu cầu</option><option>Khác</option></select>', onOk: () => { joins.splice(+b.dataset.rj, 1); S.msg = { t: `Đã từ chối: ${$('#rs').value}.` }; draw(); } }); });
      }
    }
    draw();
  };

  /* ================= GALLERY: filter, lightbox, real pagination ================= */
  P.gallery = function (root) {
    const cams = D.cameras;
    const shots = Array.from({ length: 53 }, (_, i) => { const c = cams[i % cams.length]; return { id: i, cam: c.id, node: c.node, at: new Date(D.now - i * 47 * 60000) }; });
    const S = { cam: '', from: '2026-11-03', to: '2026-11-06', page: 1, view: null };
    const per = 20, ymd = (d) => `${d.getFullYear()}-${two(d.getMonth() + 1)}-${two(d.getDate())}`;
    const list = () => shots.filter((s) => (!S.cam || s.cam === S.cam) && ymd(s.at) >= S.from && ymd(s.at) <= S.to); // end date inclusive
    function draw() {
      const all = list(), pages = Math.max(1, Math.ceil(all.length / per)); S.page = Math.min(S.page, pages); const cur = all.slice((S.page - 1) * per, S.page * per);
      root.innerHTML = shell('Thư viện ảnh camera', `${all.length} ảnh trong khoảng đã chọn`, '',
        `<div class="toolbar"><select class="field" id="cm"><option value="">Mọi camera</option>${cams.map((c) => `<option ${S.cam === c.id ? 'selected' : ''} value="${c.id}">${c.id} · ${esc(c.name)}</option>`).join('')}</select>
          <label class="shell-sub">Từ ngày <input class="field" type="date" id="df" value="${S.from}"></label><label class="shell-sub">Đến hết ngày <input class="field" type="date" id="dt" value="${S.to}"></label>
          <button class="btn" id="rs">Đặt lại</button></div>
        <section class="panel" style="flex:1"><div class="panel-b" style="flex:1">${cur.length ? `<div style="display:grid;grid-template-columns:repeat(auto-fill,minmax(210px,1fr));gap:12px">${cur.map((s) => `<button data-v="${s.id}" style="padding:0;background:var(--bg-inset);border:1px solid var(--border);border-radius:6px;overflow:hidden;text-align:left"><div class="cam" style="height:118px;border:0;border-radius:0"><div class="view">${s.cam}</div></div><div style="padding:8px 10px;font-size:12px"><b>${s.cam}</b> · ${s.node}<div class="shell-sub">${two(s.at.getHours())}:${two(s.at.getMinutes())}:${two(s.at.getSeconds())} ${two(s.at.getDate())}/${two(s.at.getMonth() + 1)}/${s.at.getFullYear()}</div></div></button>`).join('')}</div>` : '<div class="empty">Không có ảnh nào trong khoảng thời gian đã chọn.<br>Thử đổi camera hoặc mở rộng khoảng thời gian.</div>'}</div>
          <div class="panel-h" style="border-top:1px solid var(--border-subtle);border-bottom:0;justify-content:center"><button class="btn" data-pg="${S.page - 1}" ${S.page <= 1 ? 'disabled' : ''}>Trước</button>${Array.from({ length: pages }, (_, i) => `<button class="btn ${i + 1 === S.page ? 'primary' : 'ghost'}" data-pg="${i + 1}">${i + 1}</button>`).join('')}<button class="btn" data-pg="${S.page + 1}" ${S.page >= pages ? 'disabled' : ''}>Tiếp</button></div></section>
        ${S.view !== null ? lightbox(all) : ''}`);
      $('#cm').onchange = (e) => { S.cam = e.target.value; S.page = 1; draw(); }; $('#df').onchange = (e) => { S.from = e.target.value; S.page = 1; draw(); }; $('#dt').onchange = (e) => { S.to = e.target.value; S.page = 1; draw(); };
      $('#rs').onclick = () => { Object.assign(S, { cam: '', from: '2026-11-03', to: '2026-11-06', page: 1 }); draw(); };
      $$('[data-pg]', root).forEach((b) => { b.onclick = () => { S.page = +b.dataset.pg; draw(); }; });
      $$('[data-v]', root).forEach((b) => { b.onclick = () => { S.view = +b.dataset.v; draw(); }; });
      if ($('#lbx')) { $('#lcl').onclick = () => { S.view = null; draw(); }; $('#lpr').onclick = () => step(-1, all); $('#lnx').onclick = () => step(1, all); $('#ldl').onclick = () => toast('Đã tải ảnh gốc'); }
      document.onkeydown = (e) => { if (S.view === null) return; if (e.key === 'Escape') { S.view = null; draw(); } if (e.key === 'ArrowRight') step(1, all); if (e.key === 'ArrowLeft') step(-1, all); };
    }
    function step(d, all) { const i = all.findIndex((s) => s.id === S.view) + d; if (all[i]) { S.view = all[i].id; draw(); } }
    function lightbox(all) { const s = shots.find((x) => x.id === S.view), i = all.findIndex((x) => x.id === S.view); return `<div id="lbx" style="position:fixed;inset:45px 0 0 0;background:rgba(2,5,13,.92);z-index:40;display:flex;flex-direction:column;padding:16px;gap:10px"><div class="toolbar"><b>${s.cam} · ${s.node}</b><span class="shell-sub">${fmt(s.at)} · ảnh ${i + 1}/${all.length}</span><span class="shell-spacer"></span><button class="btn" id="lpr">←</button><button class="btn" id="lnx">→</button><button class="btn" id="ldl">Tải xuống</button><button class="btn primary" id="lcl">Đóng (Esc)</button></div><div class="cam" style="flex:1"><div class="view">Ảnh gốc ${s.cam}</div></div></div>`; }
    draw();
  };

  /* ================= CONFIG: dirty tracking, diff, confirm risky change ================= */
  P.config = function (root) {
    const orig = { code: 'TRM-HN-001', name: 'Trạm Nghĩa Đô', area: 'Ba Đình', line: 'Tuyến Đội Cấn', owner: 'Trần Minh', phone: '024 3999 0001', url: 'https://center.tunnel.local' };
    let cur = { ...orig }; let savedMsg = false;
    const LBL = { code: 'Mã trạm', name: 'Tên trạm', area: 'Khu vực', line: 'Tuyến', owner: 'Người phụ trách', phone: 'Số điện thoại / Hotline', url: 'URL Trung tâm' };
    const req = ['code', 'name', 'area', 'line'];
    const err = (k) => (req.includes(k) && !cur[k].trim() ? 'Bắt buộc' : k === 'url' && !/^https?:\/\/.+/.test(cur.url) ? 'URL phải bắt đầu bằng http:// hoặc https://' : k === 'phone' && cur.phone && !/^[\d\s.+-]{8,}$/.test(cur.phone) ? 'Số điện thoại không hợp lệ' : '');
    const changed = () => Object.keys(orig).filter((k) => orig[k] !== cur[k]);
    const valid = () => Object.keys(orig).every((k) => !err(k));
    const field = (k) => `<label class="caption">${LBL[k]}${req.includes(k) ? ' *' : ''}<input class="field" data-k="${k}" value="${esc(cur[k])}" style="display:block;width:100%;margin-top:6px;font-size:14px;padding:9px;${err(k) ? 'border-color:var(--sev-critical)' : ''}"><span style="color:var(--sev-critical);font-weight:400;text-transform:none;letter-spacing:0;font-size:12px">${err(k)}</span></label>`;
    function draw() {
      const ch = changed();
      root.innerHTML = shell('Cấu hình trạm', 'Thiết lập thông tin trạm giám sát và kết nối trung tâm hệ thống', '',
        `${savedMsg ? '<div role="status" style="border:1px solid var(--sev-ok);border-radius:6px;padding:8px 12px;color:var(--sev-ok)">Đã lưu cấu hình.</div>' : ''}
        <div class="cols" style="grid-template-columns:minmax(0,720px) 360px;justify-content:start;align-content:start;flex:none">
          <div style="display:flex;flex-direction:column;gap:12px"><section class="panel"><div class="panel-h"><h2>Thông tin cơ bản</h2></div><div class="panel-b" style="display:grid;grid-template-columns:1fr 1fr;gap:14px">${field('code')}${field('name')}${field('area')}${field('line')}</div></section>
            <section class="panel"><div class="panel-h"><h2>Thông tin liên hệ</h2></div><div class="panel-b" style="display:grid;grid-template-columns:1fr 1fr;gap:14px">${field('owner')}${field('phone')}</div></section>
            <section class="panel"><div class="panel-h"><h2>Kết nối trung tâm</h2><span class="sev medium"><i>■</i>Thay đổi ảnh hưởng toàn trạm</span></div><div class="panel-b">${field('url')}</div></section></div>
          <aside class="panel" style="align-self:start"><div class="panel-h"><h2>Thay đổi chưa lưu</h2><span class="chip">${ch.length}</span></div><div class="panel-b">${ch.length ? ch.map((k) => `<div style="padding:6px 0;border-bottom:1px solid var(--border-subtle)"><div class="shell-sub">${LBL[k]}</div><div style="text-decoration:line-through;color:var(--text-3)">${esc(orig[k]) || '(trống)'}</div><div><b>${esc(cur[k]) || '(trống)'}</b></div></div>`).join('') : '<div class="empty">Chưa có thay đổi.</div>'}
            <div style="display:grid;grid-template-columns:1fr 1fr;gap:8px;margin-top:14px"><button class="btn" id="dis" ${ch.length ? '' : 'disabled'}>Hoàn tác</button><button class="btn primary" id="sv" ${ch.length && valid() ? '' : 'disabled'}>Lưu cấu hình</button></div></div></aside></div>`);
      $$('[data-k]', root).forEach((i) => { i.oninput = () => { cur[i.dataset.k] = i.value; savedMsg = false; const p = i.selectionStart, k = i.dataset.k; draw(); const f = $(`[data-k="${k}"]`); f.focus(); f.setSelectionRange(p, p); }; });
      $('#dis').onclick = () => { cur = { ...orig }; draw(); };
      $('#sv').onclick = () => {
        const done = () => { Object.assign(orig, cur); savedMsg = true; draw(); setTimeout(() => { if ($('[role=status]')) { savedMsg = false; draw(); } }, 4000); };
        if (orig.url !== cur.url) dialog({ title: 'Đổi URL Trung tâm?', ok: 'Đổi và khởi động lại kết nối', body: `<p>Toàn bộ trạm sẽ gửi dữ liệu tới <b>${esc(cur.url)}</b> thay cho <b>${esc(orig.url)}</b>. Ứng dụng sẽ tải lại.</p>`, onOk: done });
        else done();
      };
    }
    draw();
  };

  /* ================= USERS: roles matrix, inline lock, audit drawer ================= */
  P.users = function (root) {
    const S = { tab: 'users', q: '', role: '', audit: false };
    const PERMS = [['monitor', 'Xem giám sát'], ['detail', 'Xem chi tiết và điều khiển thiết bị'], ['report', 'Báo cáo và thống kê'], ['admin', 'Quản trị hệ thống']];
    const log = [['08:12', 'admin', 'Đăng nhập'], ['08:05', 'admin', 'Khóa tài khoản vthao'], ['Hôm qua 17:40', 'tminh', 'Xác nhận cảnh báo AL-1031']];
    const admins = () => D.users.filter((u) => u.role === 'Quản trị hệ thống' && u.status === 'Hoạt động').length;
    function draw() {
      const rows = D.users.filter((u) => (!S.role || u.role === S.role) && (!S.q || (u.name + u.user).toLowerCase().includes(S.q.toLowerCase())));
      root.innerHTML = shell('Quản trị người dùng', `${D.users.length} người dùng · ${D.roles.length} vai trò`,
        `<div class="seg"><button data-tab="users" aria-pressed="${S.tab === 'users'}">Người dùng</button><button data-tab="roles" aria-pressed="${S.tab === 'roles'}">Phân quyền</button></div><button class="btn" id="aud">Nhật ký thao tác</button><button class="btn primary" id="add">Thêm người dùng</button>`,
        `<div class="cols" style="grid-template-columns:minmax(0,1fr) ${S.audit ? '340px' : '0'}"><section class="panel">${S.tab === 'users' ? `<div class="panel-h"><input class="field" id="q" placeholder="Tìm tên hoặc tài khoản" value="${esc(S.q)}" style="width:260px"><select class="field" id="rl"><option value="">Mọi vai trò</option>${D.roles.map((r) => `<option ${S.role === r.name ? 'selected' : ''}>${r.name}</option>`).join('')}</select></div>
          <div class="panel-b flush" style="flex:1"><table class="grid"><thead><tr><th>Người dùng</th><th>Vai trò</th><th>Quyền</th><th>Đăng nhập gần nhất</th><th style="width:140px">Trạng thái</th><th style="width:240px"></th></tr></thead><tbody>
          ${rows.map((u) => { const role = D.roles.find((r) => r.name === u.role); return `<tr><td><span class="chip tag" style="margin-right:8px">${u.name.split(' ').map((w) => w[0]).slice(0, 2).join('')}</span><b>${esc(u.name)}</b><div class="shell-sub" style="margin-left:50px">${u.user}</div></td><td>${u.role}</td><td>${role.perms.length} quyền</td><td>${u.last}</td><td>${sev(u.status === 'Hoạt động' ? 'low' : 'offline', u.status)}</td>
            <td><button class="btn" data-lk="${u.user}">${u.status === 'Hoạt động' ? 'Khóa' : 'Mở khóa'}</button> <button class="btn" data-ed="${u.user}">Sửa</button> <button class="btn danger" data-dl="${u.user}">Xóa</button></td></tr>`; }).join('')}</tbody></table></div>`
          : `<div class="panel-h"><h2>Ma trận phân quyền</h2><span class="shell-sub">Vai trò hệ thống không sửa được</span></div><div class="panel-b flush"><table class="grid"><thead><tr><th>Quyền</th>${D.roles.map((r) => `<th style="text-align:center">${r.name}</th>`).join('')}</tr></thead><tbody>${PERMS.map(([k, l]) => `<tr><td>${l}</td>${D.roles.map((r) => `<td style="text-align:center">${r.perms.includes(k) ? '<span class="sev ok"><i>●</i>Có</span>' : '<span class="sev offline"><i>○</i>Không</span>'}</td>`).join('')}</tr>`).join('')}<tr><td><b>Số người dùng</b></td>${D.roles.map((r) => `<td style="text-align:center"><b>${D.users.filter((u) => u.role === r.name).length}</b></td>`).join('')}</tr></tbody></table></div>`}</section>
          ${S.audit ? `<aside class="panel"><div class="panel-h"><h2>Nhật ký thao tác</h2></div><div class="panel-b">${log.map(([t, u, a]) => `<div style="padding:6px 0;border-bottom:1px solid var(--border-subtle)"><div class="shell-sub">${t} · ${u}</div>${a}</div>`).join('')}</div></aside>` : '<span></span>'}</div>`);
      $$('[data-tab]', root).forEach((b) => { b.onclick = () => { S.tab = b.dataset.tab; draw(); }; });
      $('#aud').onclick = () => { S.audit = !S.audit; draw(); };
      $('#add').onclick = () => form(null);
      if (S.tab === 'users') {
        $('#q').oninput = (e) => restoreFocus('#q', e, () => { S.q = e.target.value; draw(); }); $('#rl').onchange = (e) => { S.role = e.target.value; draw(); };
        $$('[data-lk]', root).forEach((b) => { b.onclick = () => { const u = D.users.find((x) => x.user === b.dataset.lk); const lock = u.status === 'Hoạt động';
          if (lock && u.role === 'Quản trị hệ thống' && admins() <= 1) return toast('Không thể khóa quản trị viên cuối cùng đang hoạt động');
          dialog({ title: `${lock ? 'Khóa' : 'Mở khóa'} ${u.name}?`, ok: lock ? 'Khóa' : 'Mở khóa', danger: lock, body: `<p>${lock ? 'Người dùng sẽ bị đăng xuất và không thể đăng nhập.' : 'Người dùng có thể đăng nhập trở lại.'}</p>`, onOk: () => { u.status = lock ? 'Đã khóa' : 'Hoạt động'; draw(); } }); }; });
        $$('[data-ed]', root).forEach((b) => { b.onclick = () => form(D.users.find((x) => x.user === b.dataset.ed)); });
        $$('[data-dl]', root).forEach((b) => { b.onclick = () => { const u = D.users.find((x) => x.user === b.dataset.dl);
          if (u.user === 'admin') return toast('Bạn không thể xóa chính tài khoản đang đăng nhập');
          dialog({ title: `Xóa người dùng ${u.name}?`, danger: true, ok: 'Xóa người dùng', body: `<p>Tài khoản <b>${u.user}</b> (${u.role}) sẽ bị xóa vĩnh viễn. Nhật ký thao tác của người này vẫn được giữ lại.</p>`, onOk: () => { D.users.splice(D.users.indexOf(u), 1); draw(); } }); }; });
      }
    }
    function form(u) {
      dialog({ title: u ? `Sửa người dùng ${u.user}` : 'Thêm người dùng', ok: 'Lưu', body: `<div style="display:flex;flex-direction:column;gap:10px"><label class="caption">Họ tên<input class="field" id="fn" value="${u ? esc(u.name) : ''}" style="display:block;width:100%;margin-top:4px"></label>
        <label class="caption">Tài khoản<input class="field" id="fu" value="${u ? u.user : ''}" ${u ? 'disabled' : ''} style="display:block;width:100%;margin-top:4px"></label>
        <label class="caption">${u ? 'Mật khẩu mới (để trống nếu giữ nguyên)' : 'Mật khẩu (tối thiểu 6 ký tự)'}<input class="field" id="fp" type="password" style="display:block;width:100%;margin-top:4px"></label>
        <label class="caption">Vai trò<select class="field" id="fr" style="display:block;width:100%;margin-top:4px">${D.roles.map((r) => `<option ${u && u.role === r.name ? 'selected' : ''}>${r.name}</option>`).join('')}</select></label><div id="fe" role="alert" style="color:var(--sev-critical);font-size:12px"></div></div>`,
        onOk: () => { const n = $('#fn').value.trim(), id = $('#fu').value.trim(), p = $('#fp').value, e = $('#fe');
          const bad = !n ? 'Họ tên là bắt buộc.' : !id ? 'Tài khoản là bắt buộc.' : !u && D.users.some((x) => x.user === id) ? 'Tài khoản đã tồn tại.' : (!u || p) && p.length < 6 ? 'Mật khẩu tối thiểu 6 ký tự.' : '';
          if (bad) { e.textContent = bad; return false; }
          if (u) { u.name = n; u.role = $('#fr').value; } else D.users.push({ name: n, user: id, role: $('#fr').value, status: 'Hoạt động', last: 'Chưa đăng nhập' }); draw(); } });
    }
    draw();
  };
})();
