// Econoline Live: plays a world day by day. The page asks the local server for days and sends orders; the server keeps the world.
(function () {
  var NS = 'http://www.w3.org/2000/svg', W = 900, H = 560;
  function $(id) { return document.getElementById(id); }
  function el(n, a, p) { var e = document.createElementNS(NS, n); for (var k in a) e.setAttribute(k, a[k]); if (p) p.appendChild(e); return e; }
  function h(tag, cls, text, parent) { var e = document.createElement(tag); if (cls) e.className = cls; if (text != null) e.textContent = text; if (parent) parent.appendChild(e); return e; }
  function slot(i) { return 'var(--s' + (i % 8 + 1) + ')'; }
  function n0(v) { return Math.round(v).toLocaleString('en-US'); }

  var MEASURE = {
    unemployment: ['Unemployment', '%', 'Share of the workforce without a job'], unmet: ['Needs going unmet', '%', 'Share of what people need that went unbought'],
    inflation: ['Inflation', '%', 'Consumer prices against a year earlier'], cpi: ['Consumer prices', '', 'Opening level = 100'], wage: ['Hourly pay', '', 'Average offer'],
    wealthPerHead: ['Savings per person', '', 'Cash and bank deposits'], outputPerHead: ['Output per person', '', 'Daily production at opening prices'], firms: ['Firms in business', '', 'Open firms and shops'],
    population: ['People', '', 'Living here today'], treasury: ['Public purse', '', 'Nation and town treasuries'], publicDebt: ['Public debt', '', 'Owed to the bank'], soldiers: ['Soldiers', '', 'Under arms']
  }; // a world's switched-on modules add theirs when it starts
  var NOISY = { unemployment: 1, unmet: 1, outputPerHead: 1 };
  var CHARTS = ['unemployment', 'cpi', 'unmet', 'wage', 'wealthPerHead', 'firms'];
  var KIND = { policy: 'Government', election: 'Election', strike: 'Strike', homes: 'Housing', currency: 'Exchange', invention: 'Invention', schools: 'Schools', default: 'Default', prices: 'Prices', jobs: 'Jobs', famine: 'Hunger', recovered: 'Recovery', goal: 'Goal', bankrun: 'Bank run', event: 'Policy', random: 'Nature', war: 'War', battle: 'Battle', captured: 'Captured', seized: 'Seized', destroyed: 'Destroyed',
    founded: 'New firm', closed: 'Closure', bankrupt: 'Bankruptcy', sold: 'Takeover' };
  var BUSINESS = { founded: 1, closed: 1, bankrupt: 1, sold: 1, destroyed: 1, seized: 1 };
  var SPEEDS = [['1 day/s', 1, 1000], ['5', 1, 200], ['20', 4, 200], ['Fast', 10, 0]];

  var getWorld, showErrors, openReport;                       // given by the Studio
  var id = null, map = null, st = null, rows = [], news = [], pos = {}, playing = false, busy = false, speed = 1, timer = null;
  var shade = 'unemployment', sel = null, tab = 'news', newsKind = 'big', found = null, chartsAt = 0, act = 'tax', gen = 0;

  function post(action, body) {
    var mine = gen;
    return fetch('/api/live/' + action, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(Object.assign({ id: id }, body || {})) })
      .then(function (r) { return r.json().then(function (j) { if (!r.ok) throw new Error((j.errors || ['Something went wrong']).join(' ')); if (mine !== gen) throw new Error(''); return j; }); });
  }
  function fail(e) { pause(); if (e.message) showErrors([e.message]); }

  // ------------------------------------------------------------------ running
  function start() {
    pause(); gen++; id = null; busy = false; var w = getWorld(); if (!w) return;
    $('liveBody').style.opacity = .5; rows = []; news = []; sel = null; found = null; showErrors([]);
    post('start', { world: w.def, seed: w.seed }).then(function (j) {
      id = j.id; map = j.map; map.extra = []; map.info.forEach(function (m) { MEASURE[m.name] = [m.title, m.unit, m.note]; if (m.module) map.extra.push(m.name); }); if (map.measures.indexOf(shade) < 0) shade = 'unemployment'; place(); take(j.state); buildShell(); draw(true); $('liveBody').style.opacity = 1;
    }).catch(function (e) { $('liveBody').style.opacity = 1; fail(e); });
  }
  function take(s) {
    st = s; rows = rows.concat(s.rows); if (rows.length > 7300) rows = rows.slice(-7300);
    news = news.concat(s.news); if (news.length > 6000) news = news.slice(-6000);
  }
  function step(days) {
    if (busy || !id) return Promise.resolve(); busy = true; var mine = gen;
    return post('step', { days: days }).then(function (s) { busy = false; take(s); draw(days > 20); }).catch(function (e) { if (mine === gen) busy = false; fail(e); });
  }
  function tick() {
    if (!playing) return; var t0 = performance.now(), sp = SPEEDS[speed];
    step(sp[1]).then(function () { if (playing) timer = setTimeout(tick, Math.max(15, sp[2] - (performance.now() - t0))); });
  }
  function play() { if (!id || playing) return; playing = true; button(); tick(); }
  function pause() { playing = false; clearTimeout(timer); button(); }
  function button() { var b = $('play'); if (b) { b.textContent = playing ? '❚❚ Pause' : '▶ Play'; b.setAttribute('aria-pressed', playing); } }

  // ------------------------------------------------------------------ where towns go on the map
  // Given positions are used as they are; otherwise towns are spread so that distances on the page follow distances by road and sea.
  function place() {
    var T = map.towns, n = T.length, P = [], i, j, k; pos = {};
    if (n && T.every(function (t) { return t.x != null && t.y != null; })) P = T.map(function (t) { return [t.x, t.y]; });
    else {
      var D = T.map(function (_, a) { return T.map(function (_, b) { return a === b ? 0 : Infinity; }); }), at = {}; T.forEach(function (t, i) { at[t.id] = i; });
      map.routes.forEach(function (r) { var a = at[r.a], b = at[r.b], d = Math.pow(Math.max(5, r.km), .6); if (d < D[a][b]) D[a][b] = D[b][a] = d; });
      for (k = 0; k < n; k++) for (i = 0; i < n; i++) for (j = 0; j < n; j++) if (D[i][k] + D[k][j] < D[i][j]) D[i][j] = D[i][k] + D[k][j];
      var far = 1; D.forEach(function (r) { r.forEach(function (d) { if (isFinite(d) && d > far) far = d; }); });
      D = D.map(function (r) { return r.map(function (d) { return isFinite(d) ? d : far * 1.2; }); });
      for (i = 0; i < n; i++) P.push([Math.cos(i * 2.4) * far / 2 * Math.sqrt((i + 1) / n), Math.sin(i * 2.4) * far / 2 * Math.sqrt((i + 1) / n)]);
      for (var it = 0; it < 400; it++) {
        var Q = []; for (i = 0; i < n; i++) {
          var sx = 0, sy = 0, sw = 0;
          for (j = 0; j < n; j++) if (j !== i) { var dx = P[i][0] - P[j][0], dy = P[i][1] - P[j][1], len = Math.hypot(dx, dy) || 1e-6, w = 1 / (D[i][j] * D[i][j]); sx += w * (P[j][0] + D[i][j] * dx / len); sy += w * (P[j][1] + D[i][j] * dy / len); sw += w; }
          Q.push(sw ? [sx / sw, sy / sw] : P[i]);
        }
        P = Q;
      }
      // turn the layout so its long side lies across the page
      var mx = 0, my = 0, xx = 0, yy = 0, xy = 0; P.forEach(function (p) { mx += p[0] / n; my += p[1] / n; }); P.forEach(function (p) { xx += (p[0] - mx) * (p[0] - mx); yy += (p[1] - my) * (p[1] - my); xy += (p[0] - mx) * (p[1] - my); });
      var a = -.5 * Math.atan2(2 * xy, xx - yy); P = P.map(function (p) { var x = p[0] - mx, y = p[1] - my; return [x * Math.cos(a) - y * Math.sin(a), x * Math.sin(a) + y * Math.cos(a)]; });
    }
    var x0 = Infinity, x1 = -Infinity, y0 = Infinity, y1 = -Infinity; P.forEach(function (p) { x0 = Math.min(x0, p[0]); x1 = Math.max(x1, p[0]); y0 = Math.min(y0, p[1]); y1 = Math.max(y1, p[1]); });
    var s = Math.min((W - 190) / Math.max(1e-6, x1 - x0), (H - 130) / Math.max(1e-6, y1 - y0)), sx1 = Math.min((W - 190) / Math.max(1e-6, x1 - x0), s * 1.5), sy1 = Math.min((H - 130) / Math.max(1e-6, y1 - y0), s * 1.5);
    P = P.map(function (p) { return [W / 2 + (p[0] - (x0 + x1) / 2) * sx1, H / 2 - 8 + (p[1] - (y0 + y1) / 2) * sy1]; });
    for (it = 0; it < 80; it++) for (i = 0; i < n; i++) for (j = 0; j < i; j++) { // labels need room
      var ex = P[i][0] - P[j][0], ey = (P[i][1] - P[j][1]) * 1.25, l = Math.hypot(ex, ey) || 1, need = 104; if (l >= need) continue;
      var push = (need - l) / 2 / l; P[i][0] += ex * push; P[j][0] -= ex * push; P[i][1] += (ey || 1) * push * .8; P[j][1] -= (ey || 1) * push * .8;
    }
    T.forEach(function (t, i) { pos[t.id] = [Math.max(60, Math.min(W - 60, P[i][0])), Math.max(34, Math.min(H - 60, P[i][1]))]; });
  }

  // ------------------------------------------------------------------ numbers
  function mi(m) { return map.measures.indexOf(m); }
  function nationAt(i) { return map.nations.findIndex(function (n) { return n.id === st.towns[i].nation; }); }
  function value(row, where, m) { // where: null = the world, {n: index} or {t: index}
    var a = where == null ? row.world : where.n != null ? row.nations[where.n] : row.towns[where.t]; return a[mi(m)];
  }
  function recent(where, m) { var k = NOISY[m] ? Math.min(7, rows.length) : 1, s = 0; for (var i = rows.length - k; i < rows.length; i++) s += value(rows[i], where, m); return s / k; }
  function show(m, v) { var u = MEASURE[m][1]; if (m === 'population' || m === 'firms' || m === 'treasury' || m === 'publicDebt' || m === 'soldiers') return n0(v); return (Math.abs(v) >= 1000 ? n0(v) : v.toFixed(u === '%' || m === 'cpi' ? 1 : 2)) + u; }
  function date(day) { var y = map.startYear, d = Math.max(0, day - 1), m = ['January', 'February', 'March', 'April', 'May', 'June', 'July', 'August', 'September', 'October', 'November', 'December']; return m[Math.floor(d / 30) % 12] + ' ' + (d % 30 + 1) + (y ? ', ' + (y + Math.floor(d / 360)) : ', year ' + (Math.floor(d / 360) + 1)); }
  function nameOf(t) { var x = map.towns.find(function (y) { return y.id === t; }) || map.nations.find(function (y) { return y.id === t; }); return x ? x.name : t; }

  // ------------------------------------------------------------------ page
  function buildShell() {
    var b = $('liveBody'); b.innerHTML = '';
    var t = h('div', 'transport', null, b);
    var p = h('button', 'play', '▶ Play', t); p.id = 'play'; p.title = 'Space'; p.onclick = function () { playing ? pause() : play(); };
    var seg = h('span', 'seg', null, t); seg.setAttribute('role', 'group'); seg.setAttribute('aria-label', 'Speed');
    SPEEDS.forEach(function (s, i) { var x = h('button', null, s[0], seg); x.setAttribute('aria-pressed', i === speed); x.title = i === 3 ? 'As fast as it runs' : s[1] * 1000 / s[2] + ' days a second'; x.onclick = function () { speed = i; Array.prototype.forEach.call(seg.children, function (c, k) { c.setAttribute('aria-pressed', k === i); }); }; });
    h('button', null, '+1 day', t).onclick = function () { pause(); step(1); };
    h('button', null, '+30 days', t).onclick = function () { pause(); step(30); };
    h('span', 'date', null, t).id = 'date';
    var r = h('button', 'push', 'Start again', t); r.onclick = start;
    var o = h('button', null, 'Open as report', t); o.title = 'Runs the same days and orders again and shows the full report'; o.onclick = function () { pause(); openReport(st.orders, st.day); };
    h('div', 'goals', null, b).id = 'goals';
    var s = h('div', 'stage', null, b), left = h('div', 'pane', null, s); left.id = 'mapPane';
    var mh = h('div', 'maphead', null, left), lab = h('label', null, 'Shade towns by ', mh), pick = h('select', null, null, lab);
    ['unemployment', 'unmet', 'inflation', 'cpi', 'wage', 'wealthPerHead', 'outputPerHead', 'population', 'firms'].concat(map.extra).forEach(function (m) { var x = h('option', null, MEASURE[m][0], pick); x.value = m; x.selected = m === shade; });
    pick.onchange = function () { shade = pick.value; drawMap(); };
    var sc = h('span', 'scale', null, mh); h('span', null, '', sc).id = 'lo'; h('i', null, null, sc); h('span', null, '', sc).id = 'hi';
    h('div', null, null, left).id = 'liveMap'; h('div', 'mapkey', null, left).id = 'mapkey';
    var side = h('div', 'pane side', null, s), tabs = h('div', 'tabs', null, side); tabs.setAttribute('role', 'tablist');
    [['news', 'News'], ['act', 'Act'], ['follow', 'People']].forEach(function (x) { var y = h('button', null, x[1], tabs); y.setAttribute('role', 'tab'); y.dataset.tab = x[0]; y.onclick = function () { tab = x[0]; drawSide(true); }; });
    h('div', 'tabbody', null, side).id = 'tabbody';
    h('div', 'placebar', null, b).id = 'placebar'; h('div', 'tiles live-tiles', null, b).id = 'tiles'; h('div', 'grid', null, b).id = 'charts';
    button(); buildMap(); drawSide(true);
  }

  function draw(force) {
    if (!st) return;
    $('date').textContent = st.day === 0 ? 'Day 0' : date(st.day); h('small', null, 'day ' + st.day, $('date'));
    drawGoals(); drawMap(); drawSide(false); drawPlace();
    var now = performance.now();
    if (force || (now - chartsAt > 700 && !$('charts').matches(':hover'))) { chartsAt = now; drawCharts(); }
  }

  function drawGoals() {
    var g = $('goals'); g.innerHTML = '';
    st.goals.forEach(function (x) {
      var c = h('div', 'goal ' + x.status, null, g), u = MEASURE[x.measure]; h('b', null, x.label, c);
      var lim = (x.min != null ? 'at least ' + x.min : '') + (x.min != null && x.max != null ? ', ' : '') + (x.max != null ? 'at most ' + x.max : '') + u[1];
      h('span', null, u[0] + (x.town || x.nation ? ' in ' + nameOf(x.town || x.nation) : '') + ': ' + (st.day ? show(x.measure, x.value) : '–') + ' (' + lim + '), ' + (x.status === 'running' ? Math.max(0, x.until - st.day) + ' days left' : 'day ' + x.decided), c);
      var t = h('div', 'track', null, c); h('i', null, null, t).style.width = (x.status !== 'running' ? 100 : Math.min(100, st.day * 100 / Math.max(1, x.until))) + '%';
    });
  }

  // ------------------------------------------------------------------ map
  var nodes, roads, moving;
  function buildMap() {
    var box = $('liveMap'); box.innerHTML = ''; var svg = el('svg', { viewBox: '0 0 ' + W + ' ' + H, role: 'group', 'aria-label': 'Map of towns and the roads and sea lanes between them' }, box);
    var gr = el('g', {}, svg); moving = el('g', {}, svg); var gn = el('g', {}, svg);
    roads = map.routes.map(function (r) { var a = pos[r.a], b = pos[r.b], l = el('line', { x1: a[0], y1: a[1], x2: b[0], y2: b[1], 'stroke-linecap': 'round' }, gr); el('title', {}, l).textContent = nameOf(r.a) + ' – ' + nameOf(r.b) + ', ' + r.km + ' km' + (r.sea ? ' by sea' : ''); return l; });
    nodes = map.towns.map(function (t, i) {
      var p = pos[t.id], g = el('g', { class: 'node', tabindex: 0, role: 'button', transform: 'translate(' + p[0] + ' ' + p[1] + ')' }, gn);
      var x = { g: g, halo: el('circle', { class: 'halo', fill: 'none' }, g), base: el('circle', { fill: 'var(--surface)' }, g), fill: el('circle', { 'stroke-width': 4 }, g), occ: el('circle', { fill: 'none', 'stroke-width': 3, 'stroke-dasharray': '5 4' }, g), clash: el('circle', { class: 'clash', fill: 'none', stroke: 'var(--bad)', 'stroke-width': 3, r: 24 }, g), name: el('text', { 'text-anchor': 'middle' }, g), val: el('text', { 'text-anchor': 'middle', class: 'val' }, g), tip: el('title', {}, g) };
      x.name.textContent = t.name; function go() { choose(sel && sel.t === i ? null : { t: i }); }
      g.addEventListener('click', go); g.addEventListener('keydown', function (e) { if (e.key === 'Enter') go(); }); return x;
    });
    var key = $('mapkey'); key.innerHTML = '';
    map.nations.forEach(function (n, i) { var s = h('button', null, null, key); s.style.cssText = 'border:0;padding:0;background:none;font-size:12px'; var d = h('i', null, null, s); d.style.borderColor = slot(i); s.appendChild(document.createTextNode(n.name)); s.title = 'Show ' + n.name; s.onclick = function () { choose(sel && sel.n === i ? null : { n: i }); }; });
    h('span', null, '● lorry  ·  ■ ship  ·  dashed line: sea lane  ·  red line: closed', key);
  }
  function drawMap() {
    if (!nodes) return; var vals = map.towns.map(function (_, i) { return recent({ t: i }, shade); }), lo = Math.min.apply(null, vals), hi = Math.max.apply(null, vals);
    if (MEASURE[shade][1] === '%') { lo = Math.min(0, lo); hi = Math.max(shade === 'unmet' ? 5 : 10, hi); } if (hi - lo < 1e-9) hi = lo + 1;
    $('lo').textContent = show(shade, lo); $('hi').textContent = show(shade, hi);
    var big = Math.max.apply(null, map.towns.map(function (_, i) { return recent({ t: i }, 'population'); }));
    nodes.forEach(function (x, i) {
      var t = st.towns[i], r = 9 + 17 * Math.sqrt(recent({ t: i }, 'population') / Math.max(1, big)), c = nationAt(i), k = Math.round(100 * (vals[i] - lo) / (hi - lo));
      x.base.setAttribute('r', r); x.fill.setAttribute('r', r); x.fill.setAttribute('fill', 'color-mix(in oklab, var(--text) ' + k + '%, var(--surface))'); x.fill.setAttribute('stroke', c < 0 ? 'var(--axis)' : slot(c));
      x.halo.setAttribute('r', r + 7); x.g.classList.toggle('sel', !!(sel && (sel.t === i || (sel.n != null && sel.n === c))));
      var o = t.occupiedBy ? map.nations.findIndex(function (n) { return n.id === t.occupiedBy; }) : -1; x.occ.setAttribute('visibility', o < 0 ? 'hidden' : 'visible'); x.occ.setAttribute('r', r + 5); if (o >= 0) x.occ.setAttribute('stroke', slot(o));
      x.clash.setAttribute('visibility', t.battle || t.besieged ? 'visible' : 'hidden');
      x.name.setAttribute('y', r + 18); x.val.setAttribute('y', r + 33); x.val.textContent = show(shade, vals[i]);
      x.tip.textContent = map.towns[i].name + (c < 0 ? '' : ', ' + map.nations[c].name) + '\n' + n0(recent({ t: i }, 'population')) + ' people\n' + MEASURE[shade][0] + ': ' + show(shade, vals[i]) + (o >= 0 ? '\nOccupied by ' + map.nations[o].name : '') + (t.besieged ? '\nUnder siege' : t.battle ? '\nFighting today' : '');
    });
    roads.forEach(function (l, i) { var shut = st.closed.indexOf(i) >= 0, sea = map.routes[i].sea; l.setAttribute('stroke', shut ? 'var(--bad)' : 'var(--axis)'); l.setAttribute('stroke-width', sea ? 1.5 : 2.5); l.setAttribute('stroke-opacity', shut ? .9 : .55); if (sea || shut) l.setAttribute('stroke-dasharray', shut ? '2 7' : '7 6'); else l.removeAttribute('stroke-dasharray'); });
    moving.innerHTML = '';
    st.carriers.slice(0, 250).forEach(function (c) {
      var a = pos[c.from], b = pos[c.to], x = a[0] + (b[0] - a[0]) * c.part, y = a[1] + (b[1] - a[1]) * c.part, e;
      var look = { fill: c.load ? 'var(--text)' : 'var(--surface)', stroke: 'var(--text)', 'stroke-width': 1 };
      e = c.sea ? el('rect', Object.assign({ x: x - 4, y: y - 4, width: 8, height: 8 }, look), moving) : el('circle', Object.assign({ cx: x, cy: y, r: 3.2 }, look), moving);
      el('title', {}, e).textContent = (c.load || 'empty') + ', ' + nameOf(c.from) + ' to ' + nameOf(c.to);
    });
    st.armies.forEach(function (a) {
      var p = pos[a.at], q = a.to && a.marching ? pos[a.to] : p, x = p[0] + (q[0] - p[0]) * .3 + (a.marching ? 0 : 26), y = p[1] + (q[1] - p[1]) * .3 - (a.marching ? 0 : 26), i = map.nations.findIndex(function (n) { return n.id === a.nation; });
      var g = el('g', { class: 'army' }, moving); el('path', { d: 'M' + x + ' ' + (y - 9) + 'l9 9l-9 9l-9 -9z', fill: slot(i), stroke: 'var(--surface)', 'stroke-width': 2 }, g); el('text', { x: x + 12, y: y + 4 }, g).textContent = n0(a.size);
      el('title', {}, g).textContent = a.name + ': ' + n0(a.size) + ' soldiers' + (a.battle ? ', fighting' : a.marching ? ', marching to ' + nameOf(a.to) : '');
    });
  }

  // ------------------------------------------------------------------ the chosen place: tiles and charts
  function choose(w) { sel = w; drawMap(); drawPlace(); drawCharts(); if (tab === 'news') drawSide(true); }
  function label() { return sel == null ? map.name : sel.n != null ? map.nations[sel.n].name : map.towns[sel.t].name; }
  function drawPlace() {
    var b = $('placebar'); b.innerHTML = ''; h('h2', null, label(), b);
    if (sel) h('button', null, 'Back to the whole world', b).onclick = function () { choose(null); }; else h('span', 'empty', 'Click a town or a nation on the map to look closer.', b);
    var at = sel == null ? (map.nations.length === 1 ? 0 : -1) : sel.n != null ? sel.n : nationAt(sel.t), gov = at >= 0 ? st.nations[at] : null;
    if (gov && gov.money) h('p', 'gov', gov.money.name + ': worth ' + gov.money.worth + ' abroad (100 at the start), ' + (gov.money.heldTo ? 'held to the ' + gov.money.heldTo : 'floating'));
    if (gov && gov.party) h('p', 'gov', gov.party + (sel && sel.n == null ? ' governs ' + map.nations[at].name : ' in office') + (gov.runsItself ? '' : ', taking orders from you') + ' · next election ' + date(gov.election) + (gov.worries.length ? ' · main worries: ' + gov.worries.map(function (w) { return w.what + ' ' + w.pct + '%'; }).join(', ') : ''), b);
    var t = $('tiles'); t.innerHTML = '';
    ['population', 'unemployment', 'inflation', 'unmet', 'wage', 'wealthPerHead', 'treasury'].concat(map.politics ? ['approval'] : []).forEach(function (m) {
      var x = h('div', 'tile', null, t), v = recent(sel, m); h('b', null, show(m, v), x); h('span', null, MEASURE[m][0], x);
      var k = rows.length - 91; if (k >= 0) { var d = v - value(rows[k], sel, m); h('small', null, (d > 0 ? '+' : d < 0 ? '−' : '±') + show(m, Math.abs(d)).replace('%', ' pts') + ' in 90 days', x); }
    });
  }
  function drawCharts() {
    var host = $('charts'); host.innerHTML = ''; if (rows.length < 3) { h('p', 'empty', 'Press Play: charts fill in as the days go by.', host); return; }
    var every = Math.max(1, Math.ceil(rows.length / 360)), at = []; for (var i = (rows.length - 1) % every; i < rows.length; i += every) at.push(i);
    var lines; // which lines to compare: nations, a nation's towns, or a town against its nation
    if (sel && sel.t != null) { lines = [{ name: map.towns[sel.t].name, w: sel, c: 0 }]; var n = nationAt(sel.t); if (n >= 0) lines.push({ name: map.nations[n].name, w: { n: n }, c: 1, dash: true }); }
    else if (sel || map.nations.length < 2) lines = map.towns.map(function (t, i) { return { name: t.name, w: { t: i }, c: i, size: recent({ t: i }, 'population'), n: nationAt(i) }; }).filter(function (l) { return !sel || l.n === sel.n; }).sort(function (a, b) { return b.size - a.size; }).slice(0, 8).map(function (l, i, all) { l.c = all.map(function (x) { return x.w.t; }).sort(function (a, b) { return a - b; }).indexOf(l.w.t); return l; });
    else lines = map.nations.map(function (n, i) { return { name: n.name, w: { n: i }, c: i }; }).slice(0, 8);
    var D = { days: at.map(function (i) { return rows[i].day; }), events: [] };
    st.orders.forEach(function (o) { var d = D.days.reduce(function (a, b) { return Math.abs(b - o.day) < Math.abs(a - o.day) ? b : a; }); if (Math.abs(d - o.day) <= every) D.events.push({ day: d, label: o.label || (spec(o.type) || [0, o.type])[1] }); });
    CHARTS.concat(map.extra).forEach(function (m) {
      Econoline.chart(host, D, MEASURE[m][0], MEASURE[m][2] + (NOISY[m] ? ' · 7-day average' : ''), lines.map(function (l) {
        return { name: l.name, c: l.c, dash: l.dash, v: at.map(function (i) { if (!NOISY[m]) return value(rows[i], l.w, m); var s = 0, k = 0; for (var j = Math.max(0, i - 6); j <= i; j++) { s += value(rows[j], l.w, m); k++; } return s / k; }) };
      }), { unit: MEASURE[m][1], zero: m !== 'cpi' });
    });
  }

  // ------------------------------------------------------------------ side tabs
  function drawSide(force) {
    Array.prototype.forEach.call(document.querySelectorAll('.tabs button'), function (b) { b.setAttribute('aria-selected', b.dataset.tab === tab); });
    var b = $('tabbody');
    if (tab === 'news') { if (force || st.news.length) drawNews(b); } else if (tab === 'act') { if (force) drawAct(b); else drawNow(); } else { if (force) drawFollow(b); else drawLives(); }
  }
  function drawNews(b) {
    var top = force0(b); var f = h('div', 'chips', null, b);
    [['big', 'Headlines'], ['business', 'Business'], ['all', 'Everything']].forEach(function (x) { var c = h('button', 'chip pick', x[1], f); c.setAttribute('aria-pressed', newsKind === x[0]); c.onclick = function () { newsKind = x[0]; drawNews(b); }; });
    if (sel) h('span', 'empty', 'About ' + label(), f);
    var list = []; for (var i = news.length - 1; i >= 0 && list.length < 120; i--) {
      var n = news[i]; if (newsKind === 'big' ? BUSINESS[n.kind] : newsKind === 'business' ? !BUSINESS[n.kind] : false) continue;
      if (sel && sel.t != null && n.town !== map.towns[sel.t].id) continue; if (sel && sel.n != null && n.nation !== map.nations[sel.n].id) continue; list.push(n);
    }
    if (!list.length) { h('p', 'empty', st.day ? 'Nothing to report yet.' : 'News appears here once the world starts moving.', b); return; }
    var ul = h('ul', 'feed', null, b); list.forEach(function (n) { var li = h('li', null, null, ul), t = h('time', null, null, li); h('b', null, KIND[n.kind] || n.kind, t); t.appendChild(document.createTextNode('day ' + n.day)); var d = h('div', null, null, li); h('p', null, n.text, d); if (n.cause) h('p', 'why', n.cause, d); });
    b.scrollTop = top;
  }
  function force0(b) { var t = b.scrollTop; b.innerHTML = ''; return t; }

  // what can be ordered: [id, label, scope, fields]. Scopes: town (or nation, or everyone), nation, pair, road, route town.
  var DAYS = ['days', 'For how many days', 180];
  var ACTS = [
    ['Money and taxes', [
      ['tax', 'Income tax', 'any', [['incomeTaxBp', 'New rate (%)', 20, 'pc']], 'incomeTaxBp'], ['sales', 'Sales tax', 'any', [['salesTaxBp', 'New rate (%)', 10, 'pc']], 'salesTaxBp', 'tax'],
      ['interestRate', 'Interest rate', 'nation', [['bp', 'New yearly rate (%)', 5, 'pc']], 'rateBp'], ['stimulus', 'Pay everyone money', 'any', [['amount', 'New money per person', 50, 'money']]]]],
    ['Work and welfare', [
      ['minWage', 'Minimum wage', 'any', [['amount', 'Per hour', 5, 'money']], 'minWage'], ['benefit', 'Unemployment benefit', 'any', [['amount', 'Per day', 10, 'money']], 'benefit'], ['pension', 'Pension', 'any', [['amount', 'Per day', 10, 'money']], 'pension'],
      ['familySupport', 'Support for poor families', 'any', [['amount', 'Per person per day', 3, 'money']], 'support'], ['publicService', 'Public services', 'any', [['amount', 'Minutes of work per resident per day', 30]], 'service']]],
    ['Currencies', [
      ['exchangeRate', 'Fix or free the exchange rate', 'pair', [['goal', 'Rate', 'peg', [{ id: 'peg', name: 'Hold it fixed to the other nation\'s money' }, { id: 'float', name: 'Let it float' }]], ['bp', 'Fixed at, as % of today\'s rate', 100, 'pc']]]], 'currencies'],
    ['Politics', [
      ['election', 'Hold an election now', 'nation', []], ['govern', 'Who decides policy', 'nation', [['amount', 'Decisions', 1, [{ id: '1', name: 'The government decides for itself' }, { id: '0', name: 'Only you decide' }]]], 'runsItself']], 'politics'],
    ['Housing', [
      ['rentCap', 'Cap on rent rises', 'any', [['amount', 'Most a rent may rise in a year (%)', 2, 'pc']], 'rentCapBp'], ['propertyTax', 'Property tax', 'any', [['bp', 'Share of a home\'s value a year (%)', 1, 'pc']], 'propertyTaxBp'],
      ['buildHomes', 'Build homes to let', 'any', [['amount', 'Homes per town', 50]]]], 'housing'],
    ['Education and research', [
      ['collegeFee', 'College fees', 'any', [['bp', 'A year\'s fee as % of a year\'s pay', 0, 'pc']], 'collegeFeeBp'], ['researchSupport', 'Pay towards research', 'any', [['bp', 'Share of the cost the state pays (%)', 30, 'pc']], 'researchSupportBp']], 'knowledge'],
    ['Trade and prices', [
      ['tariff', 'Tariff on imports', 'nation', [['bp', 'New rate (%)', 10, 'pc']], 'tariffBp'], ['borders', 'Open or close the borders', 'nation', [['amount', 'Borders', 0, 'yes']], 'openBorders'], ['embargo', 'Embargo', 'pair', [DAYS]], ['closeRoute', 'Close a road', 'road', [DAYS]],
      ['priceCap', 'Price cap', 'any', [['good'], ['amount', 'Highest price (0 lifts it)', 5, 'money']]], ['ration', 'Ration a good', 'any', [['good'], ['amount', 'Units per person per day (0 lifts it)', 0.5, 'milli']]], ['exportPrice', 'Export price', 'nation', [['good'], ['amount', 'Price abroad (0 lifts it)', 10, 'money']]]]],
    ['Shocks', [
      ['yield', 'Change output', 'any', [['recipe'], ['bp', 'Output as % of normal', 50, 'pc'], DAYS]], ['productivity', 'Lasting change in productivity', 'world', [['recipe'], ['bp', 'New level as % of today', 120, 'pc']]], ['population', 'Epidemic or influx', 'any', [['bp', 'People as % of today', 95, 'pc']]]]],
    ['War', [
      ['mobilize', 'Call up soldiers', 'nation', [['bp', 'Share of the workforce (%)', 8, 'pc']], 'draftBp'], ['demobilize', 'Send soldiers home', 'nation', []], ['war', 'Declare war', 'pair', [['goal', 'Aim', 'conquer', ['raid', 'siege', 'conquer']]]], ['offensive', 'March on a town', 'march', [['goal', 'Aim', 'conquer', ['raid', 'siege', 'conquer']]]],
      ['peace', 'Make peace', 'pair', [['amount', 'Reparations paid by the first', 0, 'money'], ['days', 'Paid over days', 360]]], ['blockade', 'Blockade', 'pair', [['bp', 'Cargoes stopped (%)', 70, 'pc'], DAYS]],
      ['warFinance', 'How the war is paid for', 'nation', [['goal', 'Method', 'bonds', ['tax', 'bonds', 'print']]]]]]
  ];
  function spec(k) { var s; ACTS.forEach(function (g) { g[1].forEach(function (a) { if (a[0] === k) s = a; }); }); return s; }
  function options(sel, list, blank) { if (blank != null) h('option', null, blank, sel).value = ''; list.forEach(function (x) { h('option', null, x.name || x, sel).value = x.id || x; }); return sel; }
  function field(form, name, label, make) { var l = h('label', null, label, form), e = make(l); e.name = name; return e; }
  function drawAct(b) {
    b.innerHTML = ''; var form = h('form', 'form', null, b); form.id = 'actForm'; form.noValidate = true;
    field(form, 'what', 'What to do', function (l) {
      var s = h('select', null, null, l); ACTS.forEach(function (g) { if (g[0] === 'War' && (!map.war || !map.nations.length) || g[2] && !map[g[2]]) return; var o = h('optgroup', null, null, s); o.label = g[0]; g[1].forEach(function (a) { if (!map.nations.length && a[2] !== 'any' && a[2] !== 'road' && a[2] !== 'world') return; var x = h('option', null, a[1], o); x.value = a[0]; x.selected = a[0] === act; }); });
      s.onchange = function () { act = s.value; drawAct(b); }; return s;
    });
    var a = spec(act), scope = a[2], N = map.nations, T = map.towns;
    if (scope === 'any') field(form, 'where', 'Where', function (l) { var s = h('select', null, null, l); if (T.length > 1) h('option', null, 'Everywhere', s).value = ''; if (N.length) { var o = h('optgroup', null, null, s); o.label = 'Nations'; N.forEach(function (n) { h('option', null, n.name, o).value = 'n:' + n.id; }); } var p = h('optgroup', null, null, s); p.label = 'Towns'; T.forEach(function (t) { h('option', null, t.name, p).value = 't:' + t.id; }); if (sel) s.value = sel.n != null ? 'n:' + N[sel.n].id : 't:' + T[sel.t].id; s.onchange = drawNow; return s; });
    if (scope === 'nation' || scope === 'march') field(form, 'nation', scope === 'march' ? 'Whose army' : 'Nation', function (l) { var s = options(h('select', null, null, l), N); if (sel && sel.n != null) s.value = N[sel.n].id; s.onchange = drawNow; return s; });
    if (scope === 'march') field(form, 'town', 'Town', function (l) { return options(h('select', null, null, l), T); });
    if (scope === 'pair') { field(form, 'from', act === 'embargo' ? 'Who stops selling' : act === 'peace' ? 'First nation' : 'Who', function (l) { return options(h('select', null, null, l), N); }); field(form, 'to', act === 'peace' ? 'Second nation' : 'Against', function (l) { var s = options(h('select', null, null, l), N); s.selectedIndex = 1; return s; }); }
    if (scope === 'road') field(form, 'road', 'Road', function (l) { return options(h('select', null, null, l), map.routes.map(function (r, i) { return { id: 'r' + i, name: nameOf(r.a) + ' – ' + nameOf(r.b) + (r.sea ? ' (sea)' : '') }; })); });
    a[3].forEach(function (f) {
      if (f[0] === 'good') return field(form, 'good', 'Good', function (l) { return options(h('select', null, null, l), map.goods); });
      if (f[0] === 'recipe') return field(form, 'recipe', 'Trade', function (l) { return options(h('select', null, null, l), map.recipes, 'All'); });
      field(form, f[0], f[1], function (l) {
        if (Array.isArray(f[3])) { var s = options(h('select', null, null, l), f[3]); s.value = f[2]; return s; }
        if (f[3] === 'yes') return options(h('select', null, null, l), [{ id: '1', name: 'Open' }, { id: '0', name: 'Closed' }]);
        var i = h('input', null, null, l); i.type = 'number'; i.min = 0; i.step = 'any'; i.value = f[2]; return i;
      });
    });
    h('p', 'now', '', form).id = 'actNow';
    h('button', 'primary', 'Order it', form).type = 'submit';
    form.onsubmit = function (e) {
      e.preventDefault(); var v = {}, minor = (map.currency && map.currency.minorPerMajor) || 100; Array.prototype.forEach.call(form.elements, function (x) { if (x.name) v[x.name] = x.value; });
      var ev = { type: a[5] || a[0] }; if (v.where) ev[v.where[0] === 'n' ? 'nation' : 'town'] = v.where.slice(2); ['nation', 'town', 'from', 'to', 'good', 'recipe', 'goal'].forEach(function (k) { if (v[k]) ev[k] = v[k]; });
      if (v.road) { var r = map.routes[+v.road.slice(1)]; ev.from = r.a; ev.to = r.b; }
      if (ev.type === 'exchangeRate') { ev.nation = ev.from; delete ev.from; } // only one side acts
      a[3].forEach(function (f) { if (v[f[0]] == null || f[0] === 'good' || f[0] === 'recipe' || f[0] === 'goal') return; ev[f[0]] = Math.round(+v[f[0]] * (f[3] === 'pc' ? 100 : f[3] === 'milli' ? 1000 : f[3] === 'money' ? minor : 1)); });
      post('order', { event: ev }).then(function (s) { showErrors([]); take(s); $('actNow').textContent = 'Ordered. It takes effect tomorrow' + (playing ? '.' : ': press Play.'); drawOrders(); }).catch(function (x) { if (x.message) showErrors([x.message]); });
    };
    h('ul', 'orders', null, b).id = 'orders'; drawNow(); drawOrders();
  }
  function drawNow() {
    var form = $('actForm'), p = $('actNow'); if (!form || !p) return; var a = spec(act), k = a[4]; if (!k) return; var el0 = form.elements;
    var list = a[2] === 'nation' ? st.nations.filter(function (n) { return n.id === el0.nation.value; }) : st.towns.filter(function (t) { var w = el0.where.value; return !w || (w[0] === 'n' ? t.nation === w.slice(2) : t.id === w.slice(2)); });
    var seen = {}; list.forEach(function (x) { var v = x[k]; if (v == null) return; seen[k === 'openBorders' ? (v ? 'open' : 'closed') : k === 'runsItself' ? (v ? 'the government decides' : 'you decide') : /Bp$/.test(k) ? (v < 0 ? 'none' : v / 100 + '%') : k === 'service' ? String(v) : Econoline.money(v)] = 1; });
    var all = Object.keys(seen); p.textContent = all.length ? 'Now: ' + all.slice(0, 5).join(', ') + (all.length > 5 ? '…' : '') : '';
  }
  function drawOrders() { var u = $('orders'); if (!u) return; u.innerHTML = ''; st.orders.slice().reverse().forEach(function (o) { h('li', null, 'Day ' + o.day + ': ' + (o.label || (spec(o.type) || [0, o.type])[1]) + [o.nation, o.town, o.from, o.to].filter(Boolean).map(function (x) { return ' · ' + nameOf(x); }).join('') + (o.good ? ' · ' + o.good : ''), u); }); }

  function drawFollow(b) {
    b.innerHTML = ''; var f = h('form', 'finder', null, b);
    var k = options(h('select', null, null, f), [{ id: 'any', name: 'Anyone' }, { id: 'jobless', name: 'Looking for work' }, { id: 'owner', name: 'Business owners' }, { id: 'poor', name: 'The poorest' }, { id: 'rich', name: 'The richest' }, { id: 'student', name: 'Children at school' }, { id: 'soldier', name: 'Soldiers' }]); k.setAttribute('aria-label', 'Who');
    var t = options(h('select', null, null, f), map.towns, 'Any town'); t.setAttribute('aria-label', 'Town'); if (sel && sel.t != null) t.value = map.towns[sel.t].id;
    var n = h('input', null, null, f); n.placeholder = 'Name (optional)'; n.setAttribute('aria-label', 'Name'); h('button', null, 'Find people', f);
    f.onsubmit = function (e) { e.preventDefault(); post('find', { kind: k.value, town: t.value || null, name: n.value }).then(function (j) { found = j.people; drawFound(); }).catch(fail); };
    h('div', null, null, b).id = 'found'; h('div', null, null, b).id = 'lives'; drawFound(); drawLives();
  }
  function drawFound() {
    var b = $('found'); if (!b) return; b.innerHTML = ''; if (!found) return; if (!found.length) { h('p', 'empty', 'Nobody fits that description today.', b); return; }
    found.forEach(function (p) { var r = h('div', 'person', null, b), s = h('span', null, null, r); s.appendChild(document.createTextNode(p.name + ', ' + p.age)); h('small', null, p.town + ' · ' + p.work + ' · family of ' + p.family + ' with ' + Econoline.money(p.savings), s); h('button', null, 'Follow', r).onclick = function () { post('follow', { person: p.id }).then(function (x) { showErrors([]); take(x); found = null; drawFound(); drawLives(); }).catch(function (x) { if (x.message) showErrors([x.message]); }); }; });
  }
  function drawLives() {
    var b = $('lives'); if (!b) return; var tops = Array.prototype.map.call(b.querySelectorAll('ol'), function (o) { return o.scrollTop; }); b.innerHTML = '';
    if (!st.lives.length) { h('p', 'empty', 'Pick someone and watch their life: work, family, business, hard times. Following people changes nothing in the world.', b); return; }
    st.lives.forEach(function (l, i) {
      var c = h('section', 'life', null, b), hd = h('header', null, null, c); h('b', null, l.name + ', ' + l.age, hd);
      h('button', null, 'Stop', hd).onclick = function () { post('follow', { person: l.id, stop: true }).then(function (x) { take(x); drawLives(); }).catch(fail); };
      h('p', null, (l.alive ? l.work.charAt(0).toUpperCase() + l.work.slice(1) : 'Died') + ' · ' + l.town_name + ' · ' + (l.cls || ''), c);
      h('p', null, 'Savings ' + Econoline.money(l.savings) + ' · income ' + Econoline.money(l.income) + ' a day' + (l.hunger >= 10 ? ' · going without ' + l.hunger + '% of what they need' : ''), c);
      if (l.family.length) h('p', null, 'With ' + l.family.map(function (m) { return m.name + (m.partner ? ' (partner)' : '') + ', ' + m.age; }).join('; '), c);
      if (l.home) h('p', null, l.home.charAt(0).toUpperCase() + l.home.slice(1), c);
      if (l.studies || l.degree) h('p', null, l.studies ? 'Studying at college' : 'Has a degree', c);
      if (l.approves >= 0) h('p', null, l.approves >= 60 ? 'Pleased with the government' : l.approves >= 40 ? 'In two minds about the government' : 'Fed up with the government', c);
      if (l.firms.length) h('p', null, 'Owns ' + l.firms.slice(0, 4).join(', ') + (l.firms.length > 4 ? ' and ' + (l.firms.length - 4) + ' more' : ''), c);
      var o = h('ol', null, null, c); l.story.slice().reverse().forEach(function (s) { var li = h('li', null, null, o); h('time', null, 'day ' + s.day, li); h('span', null, s.text, li); }); if (tops[i]) o.scrollTop = tops[i];
    });
  }

  document.addEventListener('keydown', function (e) { if (e.code !== 'Space' || !document.body.classList.contains('live') || /INPUT|SELECT|TEXTAREA|BUTTON|SUMMARY/.test(e.target.tagName)) return; e.preventDefault(); playing ? pause() : play(); });
  window.EconolineLive = { init: function (o) { getWorld = o.world; showErrors = o.errors; openReport = o.report; }, start: start, pause: pause, started: function () { return !!id; } };
})();
