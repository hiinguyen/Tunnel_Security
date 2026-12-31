/* Prototype runtime: helpers, router, Login and Dashboard. Pages register into window.PAGES. */
(function () {
  const D = window.DEMO;
  const SEV = D.SEV;
  window.PAGES = window.PAGES || {};

  const $ = (s, r = document) => r.querySelector(s);
  const $$ = (s, r = document) => Array.from(r.querySelectorAll(s));
  const esc = (s) => String(s).replace(/[&<>"]/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]));
  const two = (n) => String(n).padStart(2, '0');
  const fmt = (iso) => { const d = new Date(iso); return `${two(d.getHours())}:${two(d.getMinutes())}:${two(d.getSeconds())} ${two(d.getDate())}/${two(d.getMonth() + 1)}`; };
  const rel = (iso) => {
    const m = Math.max(0, Math.round((D.now - new Date(iso)) / 60000));
    if (m < 1) return 'vừa xong';
    if (m < 60) return `${m} phút trước`;
    if (m < 1440) return `${Math.floor(m / 60)} giờ trước`;
    return `${Math.floor(m / 1440)} ngày trước`;
  };
  const sev = (k, label) => `<span class="sev ${SEV[k].cls}"><i aria-hidden="true">${SEV[k].glyph}</i>${label || SEV[k].label}</span>`;
  // Node/sensor state: the lowest level means "normal", not a low-severity alert.
  const nsev = (k) => sev(k, k === 'low' ? 'Bình thường' : undefined);

  /* ---------- shared UI helpers ---------- */
  function toast(msg) {
    let t = $('#toast');
    if (!t) {
      t = document.createElement('div'); t.id = 'toast';
      t.style.cssText = 'position:fixed;left:50%;bottom:28px;transform:translateX(-50%);background:#1c222d;border:1px solid #2d3545;border-radius:6px;padding:10px 16px;font-size:13px;z-index:60;box-shadow:0 8px 24px rgba(0,0,0,.5)';
      document.body.appendChild(t);
    }
    t.textContent = msg; t.style.display = 'block';
    clearTimeout(t._h); t._h = setTimeout(() => { t.style.display = 'none'; }, 2600);
  }
  function dialog({ title, body, ok = 'Xác nhận', danger = false, onOk, cancel = 'Hủy' }) {
    const s = $('#scrim');
    s.innerHTML = `<div class="dialog" role="dialog" aria-modal="true" aria-label="${esc(title)}"><h3>${esc(title)}</h3><div>${body}</div>
      <div class="row"><button class="btn ghost" data-x>${cancel}</button><button class="btn ${danger ? 'danger' : 'primary'}" data-ok>${ok}</button></div></div>`;
    s.classList.add('open');
    const close = () => s.classList.remove('open');
    $('[data-x]', s).onclick = close;
    $('[data-ok]', s).onclick = () => { if (!onOk || onOk(s) !== false) close(); };
    $('[data-ok]', s).focus();
  }
  document.addEventListener('keydown', (e) => { if (e.key === 'Escape') $('#scrim').classList.remove('open'); });

  /* Module shell shared by every secondary-monitor page. */
  function shell(title, sub, actions, body) {
    return `<div class="window">
      <header class="shell-head">
        <div><h1 class="shell-title">${title}</h1><div class="shell-sub">${sub}</div></div>
        <div class="shell-spacer"></div>${actions || ''}
        <span class="live" title="Thời điểm nhận dữ liệu gần nhất"><span class="sev ok"><i>●</i></span>Cập nhật <span data-fresh>1</span>s trước</span>
        <span class="clock" data-clock></span>
      </header>${body}</div>`;
  }
  window.UI = { $, $$, esc, two, fmt, rel, sev, nsev, toast, dialog, shell, SEV, D };

  /* ---------- LOGIN ---------- */
  PAGES.login = function (root) {
    root.innerHTML = `<div class="window" style="padding:0;display:grid;grid-template-columns:2fr 3fr">
      <aside style="background:var(--bg-monitoring);padding:56px;display:flex;flex-direction:column;justify-content:space-between;border-right:1px solid var(--border-subtle)">
        <div><div class="caption">Trung tâm điều hành</div>
          <h1 style="font-size:36px;line-height:1.2;margin:12px 0">Hệ thống giám sát<br>cống ngầm</h1>
          <p style="color:var(--text-2);max-width:380px">Giám sát vận hành, cảnh báo sự cố và điều phối trạm theo thời gian thực.</p></div>
        <dl class="kv" style="max-width:320px"><dt>Trạm</dt><dd>TRM-HN-001 · Nghĩa Đô</dd><dt>Máy chủ</dt><dd><span class="sev ok"><i>●</i>Sẵn sàng</span></dd><dt>Phiên bản</dt><dd>2.6.0</dd></dl>
      </aside>
      <main style="display:grid;place-items:center">
        <form id="lf" style="width:400px;display:flex;flex-direction:column;gap:14px" novalidate>
          <div><h2 style="font-size:24px;font-weight:600">Đăng nhập hệ thống</h2><p class="shell-sub" style="margin-top:4px">Dùng tài khoản được cấp để truy cập trung tâm điều hành.</p></div>
          <div id="lerr" role="alert" style="display:none;border:1px solid #7f2a2a;border-radius:6px;padding:10px 12px;color:var(--sev-critical);font-size:13px"></div>
          <label class="caption">Tài khoản<input class="field" id="lu" autocomplete="username" style="display:block;width:100%;margin-top:6px;font-size:14px;padding:10px"></label>
          <label class="caption">Mật khẩu<span style="display:flex;gap:6px;margin-top:6px"><input class="field" id="lp" type="password" autocomplete="current-password" style="flex:1;font-size:14px;padding:10px"><button type="button" class="btn ghost" id="lshow">Hiện</button></span></label>
          <button class="btn primary" id="lgo" style="padding:11px;font-size:14px">Đăng nhập</button>
          <p class="shell-sub">Nhấn Enter để đăng nhập. Sai 5 lần liên tiếp sẽ khóa tài khoản 5 phút. (Demo: admin / admin)</p>
        </form></main></div>`;
    let tries = 0;
    $('#lshow').onclick = () => { const p = $('#lp'); const h = p.type === 'password'; p.type = h ? 'text' : 'password'; $('#lshow').textContent = h ? 'Ẩn' : 'Hiện'; };
    $('#lf').onsubmit = (e) => {
      e.preventDefault();
      const u = $('#lu').value.trim(), p = $('#lp').value, err = $('#lerr');
      const fail = (m) => { err.textContent = m; err.style.display = 'block'; };
      if (!u || !p) return fail('Vui lòng nhập đầy đủ tài khoản và mật khẩu.');
      if (u !== 'admin' || p !== 'admin') { tries++; return fail(`Sai tài khoản hoặc mật khẩu. Còn ${5 - tries} lần thử.`); }
      location.hash = '#/dashboard';
    };
    $('#lu').focus();
  };

  /* ---------- DASHBOARD: full-screen map + node drawer ---------- */
  PAGES.dashboard = function (root) {
    const counts = { critical: 0, high: 0, medium: 0 };
    D.alerts.forEach((a) => { if (a.state === 'Chưa xác nhận' && counts[a.sev] !== undefined) counts[a.sev]++; });
    const unack = D.alerts.filter((a) => a.state === 'Chưa xác nhận').length;
    // Geometry: hub in the middle, one polyline per line fanning out.
    const W = 1000, H = 560, hub = { x: 520, y: 250 };
    const dirs = { HHT: [-1, -0.28], DC: [-1, 0.12], PDP: [1, -0.08], KM: [-0.35, 1] };
    const pos = { 'hub-01': hub };
    D.LINES.forEach((l) => {
      const [dx, dy] = dirs[l.id], len = Math.hypot(dx, dy);
      for (let i = 1; i <= l.count; i++) {
        const t = 70 + i * 44, wob = Math.sin(i * 1.7) * 9;
        pos[`${l.id.toLowerCase()}-${two(i)}`] = { x: hub.x + (dx / len) * t, y: hub.y + (dy / len) * t + wob };
      }
    });
    const lineSvg = D.LINES.map((l) => {
      const pts = [`${hub.x},${hub.y}`].concat(D.nodes.filter((n) => n.line === l.name).map((n) => `${pos[n.id].x},${pos[n.id].y}`));
      return `<polyline points="${pts.join(' ')}" fill="none" stroke="#2d4a7a" stroke-width="3" stroke-linejoin="round"/>`;
    }).join('');
    const shape = (n, p) => {
      const c = { critical: '#ff5252', high: '#ff8c42', medium: '#ffd166', low: '#3fcf8e', offline: '#7b7e85' }[n.status];
      const g = `data-node="${n.id}" style="cursor:pointer"`;
      if (n.hub) return `<g ${g}><circle cx="${p.x}" cy="${p.y}" r="17" fill="#2979ff" stroke="#fff" stroke-width="3"/><text x="${p.x}" y="${p.y - 26}" fill="#fff" font-size="13" font-weight="700" text-anchor="middle">Trạm Ba Đình</text></g>`;
      let m;
      if (n.status === 'critical') m = `<polygon points="${p.x},${p.y - 11} ${p.x + 10},${p.y + 8} ${p.x - 10},${p.y + 8}" fill="${c}" stroke="#0f172a" stroke-width="2"/>`;
      else if (n.status === 'high') m = `<polygon points="${p.x},${p.y - 11} ${p.x + 10},${p.y} ${p.x},${p.y + 11} ${p.x - 10},${p.y}" fill="${c}" stroke="#0f172a" stroke-width="2"/>`;
      else if (n.status === 'medium') m = `<rect x="${p.x - 8}" y="${p.y - 8}" width="16" height="16" fill="${c}" stroke="#0f172a" stroke-width="2"/>`;
      else if (n.status === 'offline') m = `<circle cx="${p.x}" cy="${p.y}" r="7" fill="none" stroke="${c}" stroke-width="3"/>`;
      else m = `<circle cx="${p.x}" cy="${p.y}" r="7" fill="${c}" stroke="#0f172a" stroke-width="2"/>`;
      const lab = n.status === 'low' ? '' : `<text x="${p.x}" y="${p.y + 34}" fill="#e6eef3" font-size="11" font-weight="600" text-anchor="middle">${n.code}</text>`;
      return `<g ${g}><circle cx="${p.x}" cy="${p.y}" r="18" fill="transparent"/>${m}${n.status === 'critical' ? `<circle class="pulse" cx="${p.x}" cy="${p.y}" r="19" fill="none" stroke="#ff5252" stroke-width="2"/>` : ''}${lab}</g>`;
    };
    const nodeSvg = D.nodes.map((n) => shape(n, pos[n.id])).join('');
    const launch = [['alerts', 'Cảnh báo'], ['analytics', 'Thống kê'], ['sensors', 'Giám sát dữ liệu'], ['camera', 'Camera'], ['devices', 'Thiết bị']]
      .map(([k, l]) => `<button class="btn" data-open="${k}" title="Mở trên cửa sổ riêng (tự chuyển sang màn hình khác)">${l} <span style="color:var(--text-3)">↗</span></button>`).join('');
    const tile = (k, n) => `<button class="tile ${SEV[k].cls}" data-open="alerts" style="min-width:96px;padding:6px 12px" title="Mở Cảnh báo, lọc ${SEV[k].label}"><span class="sev ${SEV[k].cls}"><i>${SEV[k].glyph}</i>${SEV[k].label}</span><span class="n" style="font-size:20px">${n}</span></button>`;
    root.innerHTML = `<div class="window">
      <header class="shell-head">
        <div><span class="shell-sub">TRM-HN-001</span> <b style="font-size:22px;font-weight:600;margin:0 10px">Trạm Nghĩa Đô</b><span class="sev ok" style="border:1px solid var(--sev-ok);border-radius:4px;padding:3px 10px"><i>●</i>Đã kết nối</span></div>
        <div class="tiles" aria-label="Cảnh báo chưa xác nhận">${tile('critical', counts.critical)}${tile('high', counts.high)}${tile('medium', counts.medium)}</div>
        <div class="toolbar">${launch}</div><div class="shell-spacer"></div>
        <span class="clock" data-clock></span><button class="btn ghost" title="Tài khoản">AD · Administrator ▾</button>
      </header>
      <div style="position:relative;flex:1;min-height:0;border:1px solid var(--border);border-radius:8px;overflow:hidden;background:#0b1224">
        <svg id="map" viewBox="0 0 ${W} ${H}" preserveAspectRatio="xMidYMid slice" style="width:100%;height:100%;display:block">
          <defs><pattern id="g" width="40" height="40" patternUnits="userSpaceOnUse"><path d="M40 0H0V40" fill="none" stroke="#111b33" stroke-width="1"/></pattern></defs>
          <rect width="${W}" height="${H}" fill="url(#g)"/>${lineSvg}${nodeSvg}<circle id="ring" r="22" fill="rgba(41,121,255,.15)" stroke="#2979ff" stroke-width="2.5" style="display:none"/></svg>
        <div style="position:absolute;left:12px;bottom:12px;background:rgba(15,21,38,.92);border:1px solid var(--border);border-radius:6px;padding:8px 12px;display:flex;gap:14px;font-size:12px">
          ${['low', 'medium', 'high', 'critical', 'offline'].map((k) => nsev(k)).join('')}</div>
        <aside id="drawer" style="display:none;position:absolute;top:12px;right:12px;bottom:12px;width:400px"></aside>
        <div id="banner" ${unack ? '' : 'hidden'} style="position:absolute;left:50%;bottom:12px;transform:translateX(-50%);background:#2a1215;border:1px solid var(--sev-critical);border-radius:8px;padding:10px 14px;display:flex;gap:14px;align-items:center;font-size:13px">
          <span class="sev critical pulse"><i>▲</i>Nghiêm trọng</span><span><b>Phát hiện người xâm nhập</b> · Hố ga Đội Cấn 3 · 2 phút trước</span>
          <button class="btn primary" id="bgo">Xem node</button><button class="btn" data-open="alerts">Mở cảnh báo</button></div>
      </div></div>`;
    const drawer = $('#drawer'), ring = $('#ring');
    function closeDrawer() { drawer.style.display = 'none'; ring.style.display = 'none'; }
    function openNode(id) {
      const n = D.nodes.find((x) => x.id === id), p = pos[id];
      ring.setAttribute('cx', p.x); ring.setAttribute('cy', p.y); ring.style.display = 'block';
      const ss = D.sensorsFor(n);
      drawer.innerHTML = `<div class="panel" style="height:100%;background:var(--bg-panel)">
        <div class="panel-h" style="align-items:flex-start"><div style="flex:1"><div style="font-size:20px;font-weight:600">${esc(n.name)} ${n.hub ? '<span class="chip hub">HUB</span>' : ''}</div>
          <div class="shell-sub">${n.code} · ${esc(n.line)}</div><div style="margin-top:6px">${nsev(n.status)}</div></div>
          <button class="btn ghost" id="dclose" title="Đóng (Esc)">✕</button></div>
        <div class="panel-b" style="display:flex;flex-direction:column;gap:18px;flex:1">
          <section><div class="caption" style="margin-bottom:8px">Cảm biến</div><div style="display:flex;flex-direction:column;gap:6px">
            ${ss.map((s) => `<div style="display:grid;grid-template-columns:44px 1fr auto;gap:10px;align-items:center;background:var(--bg-inset);border:1px solid var(--border-subtle);border-radius:6px;padding:8px 10px">
              <span class="chip tag">${s.tag}</span><div><div>${s.name}</div>${nsev(s.level)}</div>
              <div style="font-size:22px;font-weight:700;color:var(--${s.level === 'low' ? 'text' : 'sev-' + s.level})">${s.level === 'offline' ? '—' : s.value}<span style="font-size:12px;color:var(--text-2);font-weight:400"> ${s.unit}</span></div></div>`).join('')}</div></section>
          <section><div class="caption" style="margin-bottom:8px">Camera</div>${n.cam ? `<div class="cam ${n.status === 'critical' ? 'alarm' : ''}" style="height:210px"><div class="view">Luồng trực tiếp · ${n.cam}</div><div class="cam-top"><span>${n.cam}</span><span class="sev ${n.status === 'offline' ? 'offline' : 'ok'}"><i>${n.status === 'offline' ? '○' : '●'}</i>${n.status === 'offline' ? 'Offline' : 'Online'}</span></div><div class="cam-bot"><span>08:34:10</span><span class="sev critical"><i>●</i>REC</span></div></div>` : '<div class="empty" style="border:1px dashed var(--border);border-radius:6px">Node này không gắn camera.</div>'}</section>
          <div style="flex:1"></div>
          <div style="display:grid;grid-template-columns:1fr 1fr;gap:8px"><button class="btn" id="dpb" ${n.cam ? '' : 'disabled'}>Xem lại camera</button><button class="btn primary" id="dmg">Quản lý thiết bị</button></div>
        </div></div>`;
      drawer.style.display = 'block';
      $('#dclose').onclick = closeDrawer;
      $('#dmg').onclick = () => { location.hash = '#/devices'; };
      $('#dpb').onclick = () => toast(`Mở playback ${n.cam}`);
    }
    $$('[data-node]', root).forEach((g) => { g.onclick = () => openNode(g.dataset.node); });
    $$('[data-open]', root).forEach((b) => { b.onclick = () => { location.hash = '#/' + b.dataset.open; }; });
    const bgo = $('#bgo'); if (bgo) bgo.onclick = () => openNode('dc-03');
    document.onkeydown = (e) => { if (e.key === 'Escape') closeDrawer(); };
  };

  /* ---------- router + clock ---------- */
  const ORDER = [['login', 'Đăng nhập', ''], ['dashboard', 'Dashboard', 'M1'], ['alerts', 'Cảnh báo', 'M2'], ['analytics', 'Thống kê', 'M2'],
    ['sensors', 'Giám sát dữ liệu', 'M2'], ['camera', 'Camera', 'M3'], ['gallery', 'Thư viện ảnh', 'M3'], ['devices', 'Thiết bị', 'M2'],
    ['config', 'Cấu hình', 'M2'], ['users', 'Người dùng', 'M2'], ['multi', 'Xem đa màn hình', '']];
  function route() {
    const key = (location.hash.replace('#/', '') || 'dashboard').split('?')[0];
    const embedded = location.hash.includes('embed');
    $('.proto-bar').style.display = embedded ? 'none' : '';
    $('#stage').style.height = embedded ? '100vh' : '';
    $$('.proto-tab').forEach((t) => t.setAttribute('aria-selected', t.dataset.k === key));
    const root = $('#stage');
    document.onkeydown = null; window.onresize = null;
    if (key === 'multi') return window.renderMulti(root);
    (PAGES[key] || PAGES.dashboard)(root);
  }
  window.renderMulti = function (root) {
    const frame = (k, l) => `<div style="display:flex;flex-direction:column;gap:6px;min-width:0"><div class="shell-sub" style="padding-left:4px">${l}</div>
      <div style="aspect-ratio:16/9;border:1px solid var(--border);border-radius:6px;overflow:hidden;position:relative;background:#000"><iframe src="index.html#/${k}?embed" style="width:1920px;height:1080px;border:0;transform-origin:0 0;position:absolute" data-scale></iframe></div></div>`;
    root.innerHTML = `<div class="window"><div class="shell-head"><div><h1 class="shell-title">Mô phỏng 3 màn hình</h1><div class="shell-sub">Mỗi màn hình là một cửa sổ độc lập. Dashboard giữ ở màn hình 1, các trang chi tiết tự mở sang màn hình khác.</div></div></div>
      <div style="display:grid;grid-template-columns:repeat(3,1fr);gap:12px;align-content:start">${frame('dashboard', 'Màn hình 1 · Dashboard')}${frame('alerts', 'Màn hình 2 · Cảnh báo')}${frame('camera', 'Màn hình 3 · Camera')}</div></div>`;
    const fit = () => $$('[data-scale]', root).forEach((f) => { f.style.transform = `scale(${f.parentElement.clientWidth / 1920})`; });
    fit(); window.onresize = fit;
  };
  function boot() {
    $('.proto-tabs').innerHTML = ORDER.map(([k, l, m]) => `<button class="proto-tab" data-k="${k}" aria-selected="false">${l}${m ? `<span class="mon">${m}</span>` : ''}</button>`).join('');
    $$('.proto-tab').forEach((t) => { t.onclick = () => { location.hash = '#/' + t.dataset.k; }; });
    window.addEventListener('hashchange', route);
    let s = 0;
    setInterval(() => {
      s++; const d = new Date(D.now + s * 1000);
      $$('[data-clock]').forEach((c) => { c.textContent = `${two(d.getDate())}/${two(d.getMonth() + 1)}/${d.getFullYear()}  ${two(d.getHours())}:${two(d.getMinutes())}:${two(d.getSeconds())}`; });
      $$('[data-fresh]').forEach((f) => { f.textContent = 1 + (s % 3); });
    }, 1000);
    route();
  }
  document.addEventListener('DOMContentLoaded', () => setTimeout(boot, 0));
})();
