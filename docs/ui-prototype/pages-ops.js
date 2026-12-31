/* Operational pages: Alerts, Analytics, Camera, Sensors. Synthetic data only. */
(function () {
  const { $, $$, esc, two, fmt, rel, sev, nsev, toast, dialog, shell, SEV, D } = window.UI;
  const P = window.PAGES;
  const NEXT = { 'Chưa xác nhận': 'Xác nhận', 'Đã xác nhận': 'Bắt đầu xử lý', 'Đang xử lý': 'Đánh dấu đã giải quyết', 'Đã giải quyết': 'Đóng sự cố' };
  const stateChip = (s) => {
    const g = { 'Chưa xác nhận': ['▲', 'critical'], 'Đã xác nhận': ['◆', 'high'], 'Đang xử lý': ['■', 'medium'], 'Đã giải quyết': ['●', 'ok'], 'Đã đóng': ['○', 'offline'] }[s];
    return `<span class="sev ${g[1]}"><i>${g[0]}</i>${s}</span>`;
  };
  const hash = (s) => { let h = 7; for (const c of s) h = (h * 31 + c.charCodeAt(0)) >>> 0; return h; };
  const lcg = (seed) => () => ((seed = (seed * 1664525 + 1013904223) % 4294967296) / 4294967296);
  const fullscreenKeys = (close) => { document.onkeydown = (e) => { if (e.key === 'Escape') close(); }; };

  /* ================= ALERTS: master-detail queue ================= */
  P.alerts = function (root) {
    const S = { sev: null, period: 7, state: '', line: '', q: '', sel: null, checked: new Set() };
    D.alerts.forEach((a) => { a.log = a.log || [{ at: a.at, who: 'Hệ thống', text: 'Phát sinh cảnh báo' }].concat(a.by ? [{ at: a.at, who: a.by, text: `Chuyển sang "${a.state}"` }] : []); });
    const open = (a) => a.state !== 'Đã giải quyết' && a.state !== 'Đã đóng';
    const inPeriod = (a) => S.period === 0 || (D.now - new Date(a.at)) / 86400000 <= S.period;
    const list = () => D.alerts.filter((a) => inPeriod(a) && (!S.sev || (S.sev === 'unack' ? a.state === 'Chưa xác nhận' : a.sev === S.sev && open(a))) &&
      (!S.state || a.state === S.state) && (!S.line || a.line === S.line) &&
      (!S.q || (a.title + a.node + a.nodeName + a.id).toLowerCase().includes(S.q.toLowerCase())))
      .sort((a, b) => {
        const ua = a.state === 'Chưa xác nhận', ub = b.state === 'Chưa xác nhận';
        return ua !== ub ? (ub ? 1 : -1) : SEV[b.sev].rank - SEV[a.sev].rank || new Date(b.at) - new Date(a.at);
      });
    const cnt = (k) => D.alerts.filter((a) => a.sev === k && open(a)).length;
    const advance = (a) => {
      const i = D.STATES.indexOf(a.state); if (i >= D.STATES.length - 1) return;
      a.state = D.STATES[i + 1]; a.by = 'Administrator'; a.log.push({ at: new Date(D.now).toISOString(), who: 'Administrator', text: `Chuyển sang "${a.state}"` });
    };
    function draw() {
      if (!S.sel) S.sel = (list()[0] || {}).id;
      const rows = list(), total = D.alerts.length;
      const tile = (k, label, n, extra = '') => `<button class="tile ${extra}" data-tile="${k}" aria-pressed="${S.sev === k}"><span class="${k === 'unack' ? 'sev critical' : 'sev ' + SEV[k].cls}"><i>${k === 'unack' ? '▲' : SEV[k].glyph}</i>${label}</span><span class="n">${n}</span></button>`;
      const sel = D.alerts.find((a) => a.id === S.sel);
      root.innerHTML = shell('Cảnh báo &amp; sự cố', 'Hàng đợi xử lý theo mức độ. Chưa xác nhận luôn nằm trên cùng.',
        `<button class="btn" id="csv">Xuất CSV</button>`,
        `<div class="tiles" style="flex-wrap:wrap">${tile('unack', 'Chưa xác nhận', D.alerts.filter((a) => a.state === 'Chưa xác nhận').length, 'critical')}${['critical', 'high', 'medium', 'low'].map((k) => tile(k, SEV[k].label + ' (đang mở)', cnt(k), SEV[k].cls)).join('')}</div>
        <div class="toolbar">
          <div class="seg" role="group" aria-label="Khoảng thời gian">${[[1, 'Hôm nay'], [7, '7 ngày'], [30, '30 ngày'], [0, 'Tất cả']].map(([v, l]) => `<button data-per="${v}" aria-pressed="${S.period === v}">${l}</button>`).join('')}</div>
          <select class="field" id="fs"><option value="">Mọi trạng thái</option>${D.STATES.map((s) => `<option ${S.state === s ? 'selected' : ''}>${s}</option>`).join('')}</select>
          <select class="field" id="fl"><option value="">Mọi tuyến</option>${D.LINES.map((l) => `<option ${S.line === l.name ? 'selected' : ''}>${l.name}</option>`).join('')}</select>
          <input class="field" id="fq" placeholder="Tìm sự cố, nút, mã…" value="${esc(S.q)}" style="width:240px">
          ${S.sev || S.state || S.line || S.q ? '<button class="btn ghost" id="clr">Xóa bộ lọc</button>' : ''}
          <span class="shell-spacer"></span>
          <button class="btn" id="bulk" ${S.checked.size ? '' : 'disabled'}>Xác nhận ${S.checked.size || ''} đã chọn</button>
        </div>
        <div class="cols" style="grid-template-columns:minmax(0,1fr) 420px">
          <section class="panel"><div class="panel-b flush" style="flex:1">${rows.length ? `<table class="grid"><thead><tr><th style="width:32px"><input type="checkbox" id="all" aria-label="Chọn tất cả"></th><th style="width:140px">Mức độ</th><th>Sự cố</th><th>Vị trí</th><th style="width:170px">Thời gian</th><th style="width:150px">Trạng thái</th><th style="width:120px"></th></tr></thead><tbody>
            ${rows.map((a) => `<tr data-id="${a.id}" class="${a.state === 'Chưa xác nhận' ? 'unack' : ''}" aria-selected="${a.id === S.sel}"><td><input type="checkbox" data-ck="${a.id}" ${S.checked.has(a.id) ? 'checked' : ''} ${a.state === 'Chưa xác nhận' ? '' : 'disabled'}></td><td>${sev(a.sev)}</td><td><b>${a.title}</b><div class="shell-sub">${a.id}</div></td><td>${esc(a.nodeName)}<div class="shell-sub">${a.node} · ${esc(a.line)}</div></td><td>${fmt(a.at)}<div class="shell-sub">${rel(a.at)}</div></td><td>${stateChip(a.state)}</td><td>${a.state === 'Chưa xác nhận' ? `<button class="btn" style="white-space:nowrap" data-ack="${a.id}">Xác nhận</button>` : ''}</td></tr>`).join('')}
            </tbody></table>` : total ? `<div class="empty">Không có cảnh báo khớp bộ lọc hiện tại.<br><button class="btn" id="clr2" style="margin-top:12px">Xóa bộ lọc</button></div>` : '<div class="empty">Chưa có cảnh báo nào. Hệ thống đang hoạt động bình thường.</div>'}</div>
            <div class="panel-h" style="border-top:1px solid var(--border-subtle);border-bottom:0"><span class="shell-sub">Hiển thị ${rows.length}/${total} cảnh báo · ↑ ↓ chọn dòng · A xác nhận</span></div></section>
          <aside class="panel">${sel ? detail(sel) : '<div class="empty">Chọn một cảnh báo để xem chi tiết.</div>'}</aside>
        </div>`);
      bind();
    }
    function detail(a) {
      const n = D.nodes.find((x) => x.code === a.node), idx = D.STATES.indexOf(a.state);
      return `<div class="panel-h" style="align-items:flex-start"><div style="flex:1">${sev(a.sev)}<div style="font-size:18px;font-weight:600;margin-top:4px">${a.title}</div><div class="shell-sub">${a.id} · ${esc(a.nodeName)} · ${fmt(a.at)}</div></div></div>
      <div class="panel-b" style="display:flex;flex-direction:column;gap:16px">
        <div><div class="caption" style="margin-bottom:8px">Tiến trình xử lý</div><div style="display:grid;grid-template-columns:repeat(5,1fr);gap:4px">${D.STATES.map((s, i) => `<div style="text-align:center;font-size:11px;color:${i <= idx ? 'var(--text)' : 'var(--text-3)'}"><div style="height:6px;border-radius:2px;background:${i <= idx ? 'var(--accent)' : 'var(--bg-inset)'};margin-bottom:4px"></div>${s}</div>`).join('')}</div></div>
        ${NEXT[a.state] ? `<button class="btn primary" id="adv" style="padding:10px">${NEXT[a.state]}</button>` : '<div class="shell-sub">Sự cố đã đóng. Không còn thao tác.</div>'}
        ${n && n.cam ? `<div><div class="caption" style="margin-bottom:8px">Camera tại thời điểm cảnh báo</div><div class="cam ${a.sev === 'critical' ? 'alarm' : ''}" style="height:170px"><div class="view">Đoạn ghi ${n.cam}</div><div class="cam-top"><span>${n.cam}</span><span>${fmt(a.at)}</span></div></div></div>` : '<div class="shell-sub">Node này không gắn camera.</div>'}
        <div><div class="caption" style="margin-bottom:8px">Cảm biến tại node</div>${D.sensorsFor(n || D.nodes[1]).slice(0, 4).map((s) => `<div style="display:flex;justify-content:space-between;padding:4px 0;border-bottom:1px solid var(--border-subtle)"><span><span class="chip tag">${s.tag}</span> ${s.name}</span>${nsev(s.level)}<b>${s.value} ${s.unit}</b></div>`).join('')}</div>
        <div><div class="caption" style="margin-bottom:8px">Nhật ký &amp; ghi chú</div>${a.log.slice().reverse().map((l) => `<div style="padding:4px 0;font-size:12px"><span style="color:var(--text-3)">${fmt(l.at)}</span> · <b>${esc(l.who)}</b> ${esc(l.text)}</div>`).join('')}
          <div style="display:flex;gap:6px;margin-top:8px"><input class="field" id="note" placeholder="Thêm ghi chú…" style="flex:1"><button class="btn" id="addnote">Thêm</button></div></div>
      </div>`;
    }
    function bind() {
      $$('[data-tile]', root).forEach((b) => { b.onclick = () => { S.sev = S.sev === b.dataset.tile ? null : b.dataset.tile; draw(); }; });
      $$('[data-per]', root).forEach((b) => { b.onclick = () => { S.period = +b.dataset.per; draw(); }; });
      $('#fs').onchange = (e) => { S.state = e.target.value; draw(); };
      $('#fl').onchange = (e) => { S.line = e.target.value; draw(); };
      $('#fq').oninput = (e) => { S.q = e.target.value; const p = e.target.selectionStart; draw(); const f = $('#fq'); f.focus(); f.setSelectionRange(p, p); };
      ['#clr', '#clr2'].forEach((id) => { const b = $(id); if (b) b.onclick = () => { Object.assign(S, { sev: null, state: '', line: '', q: '' }); draw(); }; });
      $$('tbody tr', root).forEach((r) => { r.onclick = (e) => { if (e.target.closest('button,input')) return; S.sel = r.dataset.id; draw(); }; });
      $$('[data-ack]', root).forEach((b) => { b.onclick = () => { const a = D.alerts.find((x) => x.id === b.dataset.ack); advance(a); toast(`Đã xác nhận ${a.id}`); draw(); }; });
      $$('[data-ck]', root).forEach((c) => { c.onchange = () => { c.checked ? S.checked.add(c.dataset.ck) : S.checked.delete(c.dataset.ck); draw(); }; });
      const all = $('#all'); if (all) all.onchange = () => { list().filter((a) => a.state === 'Chưa xác nhận').forEach((a) => (all.checked ? S.checked.add(a.id) : S.checked.delete(a.id))); draw(); };
      $('#bulk').onclick = () => dialog({ title: `Xác nhận ${S.checked.size} cảnh báo?`, body: '<p>Các cảnh báo đã chọn sẽ chuyển sang "Đã xác nhận" dưới tên Administrator.</p>', ok: 'Xác nhận', onOk: () => { S.checked.forEach((id) => advance(D.alerts.find((a) => a.id === id))); S.checked.clear(); draw(); } });
      const adv = $('#adv'); if (adv) adv.onclick = () => { advance(D.alerts.find((a) => a.id === S.sel)); draw(); };
      const an = $('#addnote'); if (an) an.onclick = () => { const v = $('#note').value.trim(); if (!v) return; D.alerts.find((a) => a.id === S.sel).log.push({ at: new Date(D.now).toISOString(), who: 'Administrator', text: v }); draw(); };
      $('#csv').onclick = () => {
        const csv = '﻿Mã,Mức độ,Sự cố,Nút,Tuyến,Thời gian,Trạng thái\n' + list().map((a) => [a.id, SEV[a.sev].label, a.title, a.node, a.line, a.at, a.state].join(',')).join('\n');
        const l = document.createElement('a'); l.href = URL.createObjectURL(new Blob([csv], { type: 'text/csv' })); l.download = 'canh-bao.csv'; l.click(); toast(`Đã xuất ${list().length} dòng CSV`);
      };
    }
    document.onkeydown = (e) => {
      if (['INPUT', 'SELECT', 'TEXTAREA'].includes(document.activeElement.tagName)) return;
      const rows = list(), i = rows.findIndex((a) => a.id === S.sel);
      if (e.key === 'ArrowDown' && rows[i + 1]) { S.sel = rows[i + 1].id; draw(); e.preventDefault(); }
      if (e.key === 'ArrowUp' && rows[i - 1]) { S.sel = rows[i - 1].id; draw(); e.preventDefault(); }
      if (e.key.toLowerCase() === 'a') { const a = rows[i]; if (a && a.state === 'Chưa xác nhận') { advance(a); draw(); } }
    };
    draw();
  };

  /* ================= ANALYTICS: statistics only ================= */
  P.analytics = function (root) {
    const S = { days: 7, compare: true };
    function stats(days, offset) {
      const hi = D.now - offset * 86400000, lo = hi - days * 86400000;
      return D.alerts.filter((a) => { const t = +new Date(a.at); return t > lo && t <= hi; });
    }
    function draw() {
      const cur = stats(S.days, 0), prev = stats(S.days, S.days), hasPrev = prev.length > 0;
      const delta = (c, p) => !S.compare ? '' : !hasPrev ? '<span class="shell-sub">Chưa đủ dữ liệu kỳ trước</span>' : `<span class="sev ${c > p ? 'critical' : 'ok'}"><i>${c > p ? '▲' : '▼'}</i>${c === p ? 'Không đổi' : `${Math.abs(c - p)} so với kỳ trước`}</span>`;
      const crit = cur.filter((a) => a.sev === 'critical').length, open = cur.filter((a) => a.state !== 'Đã giải quyết' && a.state !== 'Đã đóng').length;
      const kpi = (cap, v, sub) => `<div class="tile" style="flex:1"><span class="caption">${cap}</span><span class="n">${v}</span>${sub || ''}</div>`;
      const nb = S.days === 1 ? 24 : S.days, bucketMs = S.days === 1 ? 3600000 : 86400000, start = D.now - nb * bucketMs;
      const buckets = Array.from({ length: nb }, () => ({ critical: 0, high: 0, medium: 0, low: 0 }));
      cur.forEach((a) => { const i = Math.min(nb - 1, Math.floor((+new Date(a.at) - start) / bucketMs)); if (i >= 0) buckets[i][a.sev]++; });
      const mx = Math.max(1, ...buckets.map((b) => b.critical + b.high + b.medium + b.low)), bw = 800 / nb;
      const col = { critical: '#ff5252', high: '#ff8c42', medium: '#ffd166', low: '#3fcf8e' };
      const bars = buckets.map((b, i) => { let y = 190; return ['critical', 'high', 'medium', 'low'].map((k) => { const h = (b[k] / mx) * 170; y -= h; return h ? `<rect x="${i * bw + 2}" y="${y}" width="${Math.max(2, bw - 4)}" height="${h}" fill="${col[k]}"><title>${SEV[k].label}: ${b[k]}</title></rect>` : ''; }).join(''); }).join('');
      const by = {}; cur.forEach((a) => { (by[a.node] = by[a.node] || { n: 0, max: 'low', name: a.nodeName }).n++; if (SEV[a.sev].rank > SEV[by[a.node].max].rank) by[a.node].max = a.sev; });
      const top = Object.entries(by).sort((a, b) => b[1].n - a[1].n).slice(0, 7), tmax = top[0] ? top[0][1].n : 1;
      const hm = Array.from({ length: 7 }, () => Array(24).fill(0)); cur.forEach((a) => { const d = new Date(a.at); hm[(d.getDay() + 6) % 7][d.getHours()]++; });
      const hmax = Math.max(1, ...hm.flat());
      const comp = ['critical', 'high', 'medium', 'low'].map((k) => [k, cur.filter((a) => a.sev === k).length]);
      root.innerHTML = shell('Phân tích &amp; báo cáo', 'Trạm Nghĩa Đô · TRM-HN-001 · chỉ thống kê, không có thao tác xử lý',
        `<span class="chip" title="Trong sản phẩm chỉ dùng dữ liệu backend, không trộn dữ liệu giả">Dữ liệu minh họa</span><button class="btn" id="x1">Xuất Excel</button><button class="btn primary" id="x2">Xuất PDF</button>`,
        `<div class="toolbar"><div class="seg">${[[1, '24 giờ'], [7, '7 ngày'], [30, '30 ngày']].map(([v, l]) => `<button data-d="${v}" aria-pressed="${S.days === v}">${l}</button>`).join('')}</div>
          <label class="shell-sub"><input type="checkbox" id="cmp" ${S.compare ? 'checked' : ''}> So sánh kỳ trước</label>
          <select class="field"><option>Mọi tuyến</option>${D.LINES.map((l) => `<option>${l.name}</option>`).join('')}</select>
          <select class="field"><option>Mọi mức độ</option>${['critical', 'high', 'medium', 'low'].map((k) => `<option>${SEV[k].label}</option>`).join('')}</select><span class="shell-spacer"></span>
          <button class="btn ghost" data-go="alerts">Xem chi tiết trong Cảnh báo →</button></div>
        <div class="tiles">${kpi('Tổng cảnh báo', cur.length, delta(cur.length, prev.length))}${kpi('Nghiêm trọng', crit, delta(crit, prev.filter((a) => a.sev === 'critical').length))}${kpi('Đang mở', open)}${kpi('Xác nhận TB', '4 phút', '<span class="shell-sub">MTTA</span>')}${kpi('Xử lý TB', '38 phút', '<span class="shell-sub">MTTR</span>')}${kpi('Node trực tuyến', '38/39', '<span class="sev offline"><i>○</i>1 mất kết nối</span>')}</div>
        <div class="cols" style="grid-template-columns:3fr 2fr;grid-template-rows:1fr 1fr">
          <section class="panel"><div class="panel-h"><h2>Xu hướng cảnh báo</h2><span class="shell-sub">${S.days === 1 ? 'theo giờ' : 'theo ngày'} · xếp chồng theo mức độ</span></div><div class="panel-b" style="flex:1;overflow:hidden"><svg viewBox="0 0 800 210" preserveAspectRatio="none" style="width:100%;height:100%">${bars}<line x1="0" y1="190" x2="800" y2="190" stroke="#2d3545"/><text x="0" y="206" fill="#64748b" font-size="11">${S.days === 1 ? '-24 giờ' : `-${S.days} ngày`}</text><text x="800" y="206" fill="#64748b" font-size="11" text-anchor="end">Hiện tại</text><text x="0" y="12" fill="#64748b" font-size="11">tối đa ${mx}</text></svg></div></section>
          <section class="panel"><div class="panel-h"><h2>Top node phát sinh cảnh báo</h2></div><div class="panel-b">${top.map(([c, v]) => `<div style="display:grid;grid-template-columns:80px 1fr 28px 22px;gap:8px;align-items:center;margin-bottom:8px"><span class="chip tag">${c}</span><div class="bar"><span style="width:${(v.n / tmax) * 100}%;background:var(--sev-${v.max === 'low' ? 'ok' : v.max})"></span></div><b style="text-align:right">${v.n}</b><span class="sev ${SEV[v.max].cls}"><i>${SEV[v.max].glyph}</i></span></div>`).join('') || '<div class="empty">Không có dữ liệu trong kỳ.</div>'}</div></section>
          <section class="panel"><div class="panel-h"><h2>Nhịp cảnh báo theo giờ / thứ</h2><span class="shell-sub">đậm hơn = nhiều hơn</span></div><div class="panel-b"><div style="display:grid;grid-template-columns:28px repeat(24,1fr);gap:2px;font-size:10px;color:var(--text-3)"><span></span>${Array.from({ length: 24 }, (_, h) => `<span style="text-align:center">${h % 3 === 0 ? h : ''}</span>`).join('')}
            ${hm.map((r, d) => `<span style="line-height:18px">${['T2', 'T3', 'T4', 'T5', 'T6', 'T7', 'CN'][d]}</span>${r.map((v, h) => `<span title="${['T2', 'T3', 'T4', 'T5', 'T6', 'T7', 'CN'][d]} ${h}h: ${v} cảnh báo" style="height:18px;border-radius:2px;background:rgba(41,121,255,${v ? 0.15 + (v / hmax) * 0.85 : 0.04});color:#fff;text-align:center;line-height:18px">${v || ''}</span>`).join('')}`).join('')}</div>
            <div class="shell-sub" style="margin-top:8px">Thang 0 → ${hmax} cảnh báo/giờ. Số hiển thị trong ô để không phụ thuộc vào màu.</div></div></section>
          <section class="panel"><div class="panel-h"><h2>Cơ cấu mức độ</h2></div><div class="panel-b"><div style="display:flex;height:22px;border-radius:4px;overflow:hidden;margin-bottom:14px">${comp.map(([k, v]) => `<span style="flex:${v || 0.001};background:${col[k]}" title="${SEV[k].label}: ${v}"></span>`).join('')}</div>
            ${comp.map(([k, v]) => `<div style="display:flex;justify-content:space-between;padding:5px 0;border-bottom:1px solid var(--border-subtle)">${sev(k)}<span><b>${v}</b> <span class="shell-sub">${cur.length ? Math.round((v / cur.length) * 100) : 0}%</span></span></div>`).join('')}</div></section>
        </div>`);
      $$('[data-d]', root).forEach((b) => { b.onclick = () => { S.days = +b.dataset.d; draw(); }; });
      $('#cmp').onchange = (e) => { S.compare = e.target.checked; draw(); };
      $$('[data-go]', root).forEach((b) => { b.onclick = () => { location.hash = '#/' + b.dataset.go; }; });
      $('#x1').onclick = () => toast('Xuất Excel: tên trạm và mã trạm lấy từ cấu hình, không cố định'); $('#x2').onclick = () => toast('Xuất PDF (đang phát triển trong bản thật)');
    }
    draw();
  };

  /* ================= CAMERA wall ================= */
  P.camera = function (root) {
    const L = { 1: 1, 4: 2, 9: 3, 16: 4 };
    const S = { n: 4, slots: [], rec: new Set(D.cameras.filter((c) => c.rec).map((c) => c.id)), full: null, res: 'HD', side: true };
    const alarm = D.cameras.filter((c) => c.alarm && c.online);
    const fill = () => {
      S.slots = Array.from({ length: S.n }, (_, i) => S.slots[i] || null);
      alarm.forEach((a) => { if (!S.slots.includes(a.id)) S.slots[0] = a.id; });
      D.cameras.filter((c) => c.online).forEach((c) => { if (!S.slots.includes(c.id)) { const i = S.slots.indexOf(null); if (i >= 0) S.slots[i] = c.id; } });
    };
    fill();
    const tile = (id, big) => {
      if (!id) return '<div class="cam" style="border-style:dashed"><div class="view" style="background:none">Ô trống · chọn camera ở danh sách bên trái</div></div>';
      const c = D.cameras.find((x) => x.id === id);
      return `<div class="cam ${c.alarm ? 'alarm' : ''}"><div class="view">${c.online ? `Luồng ${c.id}` : 'Mất tín hiệu'}</div>
        <div class="cam-top"><span class="sev ${c.alarm ? 'critical' : c.online ? 'ok' : 'offline'}"><i>${c.alarm ? '▲' : c.online ? '●' : '○'}</i>${esc(c.name)} · ${c.id}</span><span>${c.alarm ? 'CẢNH BÁO ' : ''}<button class="btn ghost" data-clear="${id}" style="padding:2px 8px" title="Bỏ khỏi lưới">✕</button></span></div>
        <div class="cam-bot"><span>${c.online ? `${S.res} · 25 fps` : '—'}</span><span style="display:flex;gap:6px">
          <button class="btn" data-rec="${id}" style="padding:3px 8px;font-size:11px" aria-pressed="${S.rec.has(id)}">${S.rec.has(id) ? '● Đang ghi' : 'Ghi hình'}</button>
          <button class="btn" data-snap="${id}" style="padding:3px 8px;font-size:11px">Chụp ảnh</button>
          ${big ? '' : `<button class="btn" data-full="${id}" style="padding:3px 8px;font-size:11px">Phóng to</button>`}</span></div></div>`;
    };
    function draw() {
      const cols = L[S.n], online = D.cameras.filter((c) => c.online).length;
      root.innerHTML = shell('Camera giám sát', `Hoạt động ${online}/${D.cameras.length} camera`,
        `<div class="seg" role="group" aria-label="Bố cục">${Object.keys(L).map((n) => `<button data-n="${n}" aria-pressed="${S.n == n}">${L[n]}×${L[n]}</button>`).join('')}</div>`,
        `${alarm.length ? `<div style="background:#2a1215;border:1px solid var(--sev-critical);border-radius:8px;padding:8px 14px;display:flex;gap:14px;align-items:center"><span class="sev critical pulse"><i>▲</i>NGHIÊM TRỌNG</span><span><b>Phát hiện người xâm nhập</b> · ${esc(alarm[0].name)} · video vẫn phát ở ô đầu tiên</span><span class="shell-spacer"></span><button class="btn primary" data-full="${alarm[0].id}">Xem ngay</button></div>` : ''}
        <div class="cols" style="grid-template-columns:${S.side ? '260px' : '44px'} minmax(0,1fr);position:relative">
          <aside class="panel"><div class="panel-h"><h2 ${S.side ? '' : 'hidden'}>Danh sách camera</h2><span class="shell-spacer"></span><button class="btn ghost" id="side" aria-label="Thu gọn danh sách" style="padding:2px 8px">${S.side ? '«' : '»'}</button></div>
            ${S.side ? `<div class="panel-b flush" style="flex:1">${D.cameras.slice().sort((a, b) => b.alarm - a.alarm || b.online - a.online).map((c) => `<button data-add="${c.id}" style="display:flex;width:100%;gap:10px;align-items:center;padding:9px 14px;background:none;border:0;border-bottom:1px solid var(--border-subtle);text-align:left"><span class="sev ${c.alarm ? 'critical' : c.online ? 'ok' : 'offline'}"><i>${c.alarm ? '▲' : c.online ? '●' : '○'}</i></span><span style="flex:1"><div>${esc(c.name)}</div><div class="shell-sub">${c.id}${S.slots.includes(c.id) ? ' · đang xem' : ''}</div></span></button>`).join('')}</div>` : ''}</aside>
          <div style="display:grid;grid-template-columns:repeat(${cols},1fr);grid-auto-rows:1fr;gap:10px;min-height:0">${S.slots.map((id) => tile(id)).join('')}</div>
          ${S.full ? `<div style="position:absolute;inset:0;background:rgba(2,5,13,.88);padding:12px;display:flex;flex-direction:column;gap:8px"><div class="toolbar"><div class="seg">${['SD', 'VGA', 'HD'].map((r) => `<button data-res="${r}" aria-pressed="${S.res === r}">${r}</button>`).join('')}</div><span class="shell-spacer"></span><span class="shell-sub">Esc để thu nhỏ</span><button class="btn" id="unfull">Thu nhỏ</button></div><div style="flex:1;display:flex;min-height:0"><div style="flex:1;display:flex;flex-direction:column">${tile(S.full, true)}</div></div></div>` : ''}
        </div>`);
      $$('[data-n]', root).forEach((b) => { b.onclick = () => { S.n = +b.dataset.n; S.slots = S.slots.concat(Array(16).fill(null)).slice(0, S.n); fill(); draw(); }; });
      $$('[data-add]', root).forEach((b) => { b.onclick = () => { if (S.slots.includes(b.dataset.add)) return toast('Camera đã có trong lưới'); const i = S.slots.indexOf(null); if (i < 0) return toast('Lưới đã đầy, đổi bố cục lớn hơn'); S.slots[i] = b.dataset.add; draw(); }; });
      $$('[data-clear]', root).forEach((b) => { b.onclick = () => { S.slots[S.slots.indexOf(b.dataset.clear)] = null; draw(); }; });
      $$('[data-rec]', root).forEach((b) => { b.onclick = () => { S.rec.has(b.dataset.rec) ? S.rec.delete(b.dataset.rec) : S.rec.add(b.dataset.rec); draw(); }; });
      $$('[data-snap]', root).forEach((b) => { b.onclick = () => toast(`Đã lưu ảnh ${b.dataset.snap} vào Thư viện ảnh`); });
      $$('[data-full]', root).forEach((b) => { b.onclick = () => { S.full = b.dataset.full; draw(); }; });
      $$('[data-res]', root).forEach((b) => { b.onclick = () => { S.res = b.dataset.res; draw(); }; });
      const u = $('#unfull'); if (u) u.onclick = () => { S.full = null; draw(); };
      $('#side').onclick = () => { S.side = !S.side; draw(); };
      fullscreenKeys(() => { if (S.full) { S.full = null; draw(); } });
    }
    draw();
  };

  /* ================= SENSORS: live charts with thresholds ================= */
  P.sensors = function (root) {
    const all = []; D.nodes.forEach((n) => D.sensorsFor(n).forEach((s) => all.push({ ...s, node: n.code, nodeName: n.name, key: n.code + s.tag })));
    const seenOff = new Set(); // one offline card per node, not one per sensor
    const abnormal = all.filter((s) => ['critical', 'high', 'medium'].includes(s.level) || (s.level === 'offline' && !seenOff.has(s.node) && seenOff.add(s.node))).sort((a, b) => SEV[b.level].rank - SEV[a.level].rank);
    const S = { cols: 3, rows: 3, range: '1 giờ', picked: abnormal.concat(all.filter((s) => s.level === 'low')).slice(0, 9).map((s) => s.key), full: null, q: '' };
    const series = (s) => {
      const r = lcg(hash(s.key)), n = 60, out = []; let v = s.base;
      const target = typeof s.value === 'number' ? s.value : s.base;
      for (let i = 0; i < n; i++) { v += (r() - 0.5) * s.base * 0.05 + (i > 45 ? (target - v) * 0.2 : 0); out.push(Math.max(0, v)); }
      out[n - 1] = target; return out;
    };
    const chart = (s) => {
      if (s.level === 'offline') return '<div class="empty" style="height:100%;display:grid;place-items:center">Không có dữ liệu mới. Mất kết nối từ 08:12.</div>';
      const v = series(s), mx = Math.max(s.crit * 1.1, ...v), y = (x) => 100 - (x / mx) * 96;
      const pts = v.map((x, i) => `${(i / (v.length - 1)) * 300},${y(x)}`).join(' ');
      const col = s.level === 'low' ? '#60a5fa' : `var(--sev-${s.level})`;
      return `<svg viewBox="0 0 300 110" preserveAspectRatio="none" style="width:100%;height:100%">
        <line x1="0" x2="300" y1="${y(s.warn)}" y2="${y(s.warn)}" stroke="#ffd166" stroke-dasharray="4 4" stroke-width="1"/><line x1="0" x2="300" y1="${y(s.crit)}" y2="${y(s.crit)}" stroke="#ff5252" stroke-dasharray="4 4" stroke-width="1"/>
        <polyline points="${pts}" fill="none" stroke="${col}" stroke-width="2" vector-effect="non-scaling-stroke"/></svg>`;
    };
    const card = (s, big) => `<div class="panel" style="min-height:0"><div class="panel-h" style="padding:10px 14px"><span class="chip tag">${s.tag}</span><div style="flex:1;min-width:0"><div style="font-size:13px;font-weight:600">${s.name}</div><div class="shell-sub">${s.node} · ${esc(s.nodeName)}</div></div>
      <button class="btn ghost" data-big="${s.key}" style="padding:2px 8px" title="Phóng to">⤢</button><button class="btn ghost" data-rm="${s.key}" style="padding:2px 8px" title="Bỏ khỏi bảng">✕</button></div>
      <div style="padding:10px 14px;display:flex;justify-content:space-between;align-items:baseline"><span style="font-size:${big ? 48 : 30}px;font-weight:700;color:var(--${s.level === 'low' ? 'text' : 'sev-' + s.level})">${s.level === 'offline' ? '—' : s.value}<span style="font-size:14px;color:var(--text-2);font-weight:400"> ${s.unit}</span></span>${nsev(s.level)}</div>
      <div style="flex:1;min-height:60px;padding:0 14px 4px">${chart(s)}</div>
      <div class="shell-sub" style="display:flex;justify-content:space-between;padding:0 14px 10px"><span>-${S.range}</span><span><span style="color:var(--sev-medium)">┄ cảnh báo ${s.warn}</span> · <span style="color:var(--sev-critical)">┄ khẩn cấp ${s.crit}</span></span><span>Hiện tại</span></div></div>`;
    function draw() {
      const cells = S.cols * S.rows, shown = S.picked.map((k) => all.find((s) => s.key === k)).slice(0, cells);
      const byNode = {}; all.filter((s) => !S.q || (s.node + s.name + s.nodeName).toLowerCase().includes(S.q.toLowerCase())).forEach((s) => (byNode[s.node] = byNode[s.node] || []).push(s));
      const warnCount = shown.filter((s) => s.level !== 'low').length;
      root.innerHTML = shell('Giám sát cảm biến', `${shown.length}/${cells} ô đang hiển thị · ${warnCount} bất thường`,
        `<div class="seg">${[[2, 2], [3, 3], [4, 3]].map(([c, r]) => `<button data-p="${c}x${r}" aria-pressed="${S.cols === c && S.rows === r}">${c}×${r}</button>`).join('')}</div>
         <div class="seg">${['5 phút', '1 giờ', '24 giờ'].map((r) => `<button data-r="${r}" aria-pressed="${S.range === r}">${r}</button>`).join('')}</div><button class="btn" id="fillb">Lấp đầy bằng cảm biến bất thường</button>`,
        `<div class="cols" style="grid-template-columns:280px minmax(0,1fr);position:relative"><aside class="panel"><div class="panel-h"><input class="field" id="sq" placeholder="Tìm node, cảm biến…" value="${esc(S.q)}" style="flex:1"></div><div class="panel-b flush" style="flex:1">
          ${Object.entries(byNode).slice(0, 40).map(([n, ss]) => `<details ${ss.some((s) => s.level !== 'low') ? 'open' : ''} style="border-bottom:1px solid var(--border-subtle)"><summary style="padding:8px 14px;cursor:pointer;font-size:13px">${n} <span class="shell-sub">${ss.filter((s) => S.picked.includes(s.key)).length}/${ss.length} đang xem</span></summary>
            ${ss.map((s) => `<label style="display:flex;gap:8px;align-items:center;padding:5px 14px 5px 26px;font-size:13px"><input type="checkbox" data-pick="${s.key}" ${S.picked.includes(s.key) ? 'checked' : ''}><span class="chip tag">${s.tag}</span>${s.name}<span style="margin-left:auto">${nsev(s.level)}</span></label>`).join('')}</details>`).join('')}</div></aside>
          <div style="display:grid;grid-template-columns:repeat(${S.cols},1fr);grid-template-rows:repeat(${S.rows},1fr);gap:10px;min-height:0">${shown.map((s) => card(s)).join('')}${Array.from({ length: cells - shown.length }, () => '<div class="panel" style="border-style:dashed"><div class="empty">Ô trống · tick chọn cảm biến ở danh sách</div></div>').join('')}</div>
          ${S.full ? `<div style="position:absolute;inset:0;background:rgba(2,5,13,.9);padding:12px;display:flex;flex-direction:column;gap:8px"><div class="toolbar"><span class="shell-spacer"></span><span class="shell-sub">Esc để thu nhỏ</span><button class="btn" id="unfull">Thu nhỏ</button></div><div style="flex:1;display:flex;flex-direction:column;min-height:0">${card(all.find((s) => s.key === S.full), true)}</div></div>` : ''}</div>`);
      $$('[data-p]', root).forEach((b) => { b.onclick = () => { [S.cols, S.rows] = b.dataset.p.split('x').map(Number); draw(); }; });
      $$('[data-r]', root).forEach((b) => { b.onclick = () => { S.range = b.dataset.r; draw(); }; });
      $$('[data-pick]', root).forEach((c) => { c.onchange = () => { c.checked ? S.picked.push(c.dataset.pick) : (S.picked = S.picked.filter((k) => k !== c.dataset.pick)); draw(); }; });
      $$('[data-rm]', root).forEach((b) => { b.onclick = () => { S.picked = S.picked.filter((k) => k !== b.dataset.rm); draw(); }; });
      $$('[data-big]', root).forEach((b) => { b.onclick = () => { S.full = b.dataset.big; draw(); }; });
      const u = $('#unfull'); if (u) u.onclick = () => { S.full = null; draw(); };
      $('#fillb').onclick = () => { S.picked = abnormal.map((s) => s.key).concat(all.filter((s) => s.level === 'low').map((s) => s.key)).slice(0, S.cols * S.rows); draw(); };
      $('#sq').oninput = (e) => { S.q = e.target.value; const p = e.target.selectionStart; draw(); const f = $('#sq'); f.focus(); f.setSelectionRange(p, p); };
      fullscreenKeys(() => { if (S.full) { S.full = null; draw(); } });
    }
    draw();
  };
})();
