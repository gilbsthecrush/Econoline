// Econoline report renderer: draws a run (the JSON from Report.Data) as tiles, tables and inline SVG charts.
// Shared by report.html and the Studio. No dependencies, no network.
(function () {
  var NS = 'http://www.w3.org/2000/svg';
  var W = 560, H = 220, L = 52, R = 14, T = 12, B = 26;
  function el(n, a, p) { var e = document.createElementNS(NS, n); for (var k in a) e.setAttribute(k, a[k]); if (p) p.appendChild(e); return e; }
  function h(tag, cls, text, parent) { var e = document.createElement(tag); if (cls) e.className = cls; if (text != null) e.textContent = text; if (parent) parent.appendChild(e); return e; }
  function nice(lo, hi) {
    if (!isFinite(lo) || !isFinite(hi)) { lo = 0; hi = 1; }
    if (hi === lo) { hi = lo + 1; lo = lo - 1; }
    var span = hi - lo, step0 = Math.pow(10, Math.floor(Math.log10(span / 4))), m = span / 4 / step0;
    var step = step0 * (m < 1.5 ? 1 : m < 3 ? 2 : m < 7 ? 5 : 10);
    return { lo: Math.floor(lo / step) * step, hi: Math.ceil(hi / step) * step, step: step };
  }
  function fmt(v) {
    var a = Math.abs(v);
    if (a >= 1e6) return (v / 1e6).toFixed(a >= 1e7 ? 0 : 1) + 'M';
    if (a >= 1e4) return (v / 1e3).toFixed(0) + 'k';
    if (a >= 1e3) return (v / 1e3).toFixed(1) + 'k';
    return Number.isInteger(v) ? String(v) : v.toFixed(a < 10 ? 2 : 1);
  }
  function money(v) { return Number(v).toLocaleString('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 }); }
  function ma(a) { var k = 7, o = [], s = 0; for (var i = 0; i < a.length; i++) { s += a[i]; if (i >= k) s -= a[i - k]; o.push(+(s / Math.min(i + 1, k)).toFixed(2)); } return o; }
  function slot(i) { return 'var(--s' + (i % 8 + 1) + ')'; }

  function chart(host, D, title, sub, series, opt) {
    opt = opt || {};
    var card = h('div', 'card', null, host);
    h('h3', null, title, card); h('p', null, sub, card);
    if (series.length > 1) {
      var lg = h('div', 'legend', null, card);
      series.forEach(function (s, i) {
        var sp = h('span', null, null, lg), sw = h('i', s.dash ? 'dash' : null, null, sp);
        if (s.dash) sw.style.borderColor = slot(s.c); else sw.style.background = slot(s.c);
        sp.appendChild(document.createTextNode(s.name));
      });
    }
    if (opt.band) { var key = h('span', null, null, lg), box = h('i', 'band', null, key); box.style.background = slot(opt.band.c); key.appendChild(document.createTextNode(opt.band.name)); }
    var days = D.days, n = days.length, lo = Infinity, hi = -Infinity;
    series.forEach(function (s) { s.v.forEach(function (v) { if (v < lo) lo = v; if (v > hi) hi = v; }); });
    if (opt.band) { opt.band.low.forEach(function (v) { if (v < lo) lo = v; }); opt.band.high.forEach(function (v) { if (v > hi) hi = v; }); }
    if (opt.zero) lo = Math.min(lo, 0); if (opt.max != null) hi = Math.max(hi, opt.max);
    var sc = nice(lo, hi);
    function x(i) { return L + (W - L - R) * (n <= 1 ? 0 : i / (n - 1)); }
    function y(v) { return T + (H - T - B) * (1 - (v - sc.lo) / (sc.hi - sc.lo)); }
    var svg = el('svg', { viewBox: '0 0 ' + W + ' ' + H, role: 'img', 'aria-label': title }, card);
    var band = opt.band;
    for (var v = sc.lo; v <= sc.hi + sc.step / 2; v += sc.step) {
      el('line', { x1: L, x2: W - R, y1: y(v), y2: y(v), stroke: 'var(--grid)', 'stroke-width': 1 }, svg);
      el('text', { x: L - 6, y: y(v) + 4, 'text-anchor': 'end' }, svg).textContent = fmt(+v.toFixed(6)) + (opt.unit || '');
    }
    el('line', { x1: L, x2: W - R, y1: H - B, y2: H - B, stroke: 'var(--axis)', 'stroke-width': 1 }, svg);
    for (var k = 0; k <= 6; k++) { var i = Math.round((n - 1) * k / 6); el('text', { x: x(i), y: H - 8, 'text-anchor': k === 0 ? 'start' : k === 6 ? 'end' : 'middle' }, svg).textContent = 'day ' + days[i]; }
    // front-line marker: each war shaded across every chart, with a solid bar along the top
    ((D.war && D.war.wars) || []).forEach(function (w) {
      var a = days.indexOf(w.start), b = days.indexOf(w.end); if (a < 0) a = w.start < days[0] ? 0 : -1; if (b < 0) b = n - 1; if (a < 0) return;
      var band = el('rect', { x: x(a), y: T, width: Math.max(1, x(b) - x(a)), height: H - T - B, fill: 'var(--bad)', 'fill-opacity': 0.07 }, svg);
      el('rect', { x: x(a), y: T - 3, width: Math.max(1, x(b) - x(a)), height: 3, fill: 'var(--bad)', 'fill-opacity': 0.55 }, svg);
      var t = el('title', {}, band); t.textContent = 'War: ' + w.attacker + ' against ' + w.defender + ', day ' + w.start + (w.ongoing ? ' onwards' : '-' + w.end);
    });
    var seen = {}, row = 0;
    // what the world file or a scenario planned is marked; chance events and what governments decide are in the table and the news
    var marks = (D.events || []).filter(function (e) { return e.planned; });
    marks.forEach(function (ev) {
      var i = days.indexOf(ev.day); if (i < 0 || seen[ev.day]) return; seen[ev.day] = 1;
      el('line', { x1: x(i), x2: x(i), y1: T, y2: H - B, stroke: 'var(--muted)', 'stroke-width': 1, 'stroke-dasharray': '3 3' }, svg);
      var lab = marks.filter(function (e) { return e.day === ev.day && e.label; }).map(function (e) { return e.label; });
      if (!lab.length) return;
      var late = x(i) > W * 0.6, tx = el('text', { x: x(i) + (late ? -3 : 3), y: T + 8 + (row % 3) * 11, 'text-anchor': late ? 'end' : 'start' }, svg); row++;
      tx.textContent = lab.length > 2 ? lab[0] + ' and ' + (lab.length - 1) + ' more' : lab.join(' + '); el('title', {}, tx).textContent = lab.join(', ');
    });
    if (band) { // the range the runs fall in, drawn under the lines
      var up = band.high.map(function (v, i) { return (i ? 'L' : 'M') + x(i).toFixed(1) + ' ' + y(v).toFixed(1); }).join('');
      var down = band.low.map(function (v, i) { return 'L' + x(i).toFixed(1) + ' ' + y(v).toFixed(1); }).reverse().join('');
      el('path', { d: up + down + 'Z', fill: slot(band.c), 'fill-opacity': 0.18, stroke: 'none' }, svg);
    }
    series.forEach(function (s) {
      var d = ''; s.v.forEach(function (v, i) { d += (i ? 'L' : 'M') + x(i).toFixed(1) + ' ' + y(v).toFixed(1); });
      var a = { d: d, fill: 'none', stroke: slot(s.c), 'stroke-width': 2, 'stroke-linejoin': 'round', 'stroke-linecap': 'round' };
      if (s.dash) a['stroke-dasharray'] = '6 4';
      el('path', a, svg);
    });
    var cross = el('line', { y1: T, y2: H - B, stroke: 'var(--axis)', 'stroke-width': 1, visibility: 'hidden' }, svg);
    var dots = series.map(function (s) { return el('circle', { r: 4, fill: slot(s.c), stroke: 'var(--surface)', 'stroke-width': 2, visibility: 'hidden' }, svg); });
    var tip = h('div', 'tip', null, card);
    var hit = el('rect', { x: L, y: T, width: W - L - R, height: H - T - B, fill: 'transparent' }, svg);
    hit.addEventListener('mousemove', function (ev) {
      var r = svg.getBoundingClientRect(), px = (ev.clientX - r.left) * W / r.width;
      var i = Math.max(0, Math.min(n - 1, Math.round((px - L) / (W - L - R) * (n - 1))));
      cross.setAttribute('x1', x(i)); cross.setAttribute('x2', x(i)); cross.setAttribute('visibility', 'visible');
      dots.forEach(function (c, si) { c.setAttribute('cx', x(i)); c.setAttribute('cy', y(series[si].v[i])); c.setAttribute('visibility', 'visible'); });
      tip.innerHTML = ''; h('b', null, 'Day ' + days[i], tip);
      series.forEach(function (s) { var row = h('div', null, null, tip), dot = h('i', null, null, row); dot.style.background = slot(s.c); row.appendChild(document.createTextNode(s.name + ': ' + fmt(s.v[i]) + (opt.unit || ''))); });
      if (band) h('div', null, band.name + ': ' + fmt(band.low[i]) + (opt.unit || '') + ' to ' + fmt(band.high[i]) + (opt.unit || ''), tip);
      tip.style.display = 'block';
      var cr = card.getBoundingClientRect(), left = ev.clientX - cr.left + 14;
      if (left + tip.offsetWidth > cr.width) left = ev.clientX - cr.left - tip.offsetWidth - 14;
      tip.style.left = left + 'px'; tip.style.top = (ev.clientY - cr.top + 10) + 'px';
    });
    hit.addEventListener('mouseleave', function () { tip.style.display = 'none'; cross.setAttribute('visibility', 'hidden'); dots.forEach(function (c) { c.setAttribute('visibility', 'hidden'); }); });
  }

  function tile(host, value, label, cls) { var t = h('div', 'tile', null, host), b = h('b', cls, value, t); h('span', null, label, t); return t; }

  function table(host, head, rows, style) {
    var tb = h('table', null, null, host); if (style) tb.setAttribute('style', style);
    var tr = h('tr', null, null, tb); head.forEach(function (c) { h('th', null, c, tr); });
    rows.forEach(function (r) { var row = h('tr', null, null, tb); r.forEach(function (c) { h('td', null, c, row); }); });
    return tb;
  }

  // ---------------------------------------------------------------- nations compared
  // Remembered across re-renders (the Studio re-runs on every change).
  var hidden = {}, openTowns = {};
  var MEASURES = [
    { k: 'unemployment', name: 'Unemployment', unit: '%', sub: 'Share of the workforce without a job', smooth: true, worse: 1, zero: true },
    { k: 'inflation', name: 'Inflation', unit: '%', sub: 'Consumer prices against a year earlier; best is closest to 2%', target: 2 },
    { k: 'cpi', name: 'Consumer prices', unit: '', sub: 'Population-weighted price index, start = 100', worse: 1 },
    { k: 'wage', name: 'Wage per hour', unit: '', sub: 'Average pay, weighted by workforce', worse: -1, zero: true },
    { k: 'outputPerHead', name: 'Output per head', unit: '', sub: 'Daily production per person at base prices (real output)', smooth: true, worse: -1, zero: true },
    { k: 'wealthPerHead', name: 'Savings per head', unit: '', sub: 'Household cash and bank deposits per person', worse: -1, zero: true },
    { k: 'unmet', name: 'Unmet essential needs', unit: '%', sub: 'Share of essential demand that went unbought', smooth: true, worse: 1, zero: true },
    { k: 'publicDebt', name: 'Public debt', unit: '', sub: 'Owed by the nation and its towns to the bank', worse: 1, zero: true },
    { k: 'firms', name: 'Firms in business', unit: '', sub: 'Entry, growth, closure and bankruptcy', worse: -1, zero: true },
    { k: 'gini', name: 'Wealth inequality (Gini)', unit: '', sub: '0 = equal, 1 = one group holds everything', worse: 1, zero: true },
  ];
  function spark(host, v, c) {
    var w = 72, hh = 20, lo = Math.min.apply(null, v), hi = Math.max.apply(null, v); if (hi === lo) { hi += 1; lo -= 1; }
    var svg = el('svg', { viewBox: '0 0 ' + w + ' ' + hh, width: w, height: hh, class: 'spark', 'aria-hidden': 'true' }, host);
    var step = Math.max(1, Math.floor(v.length / 120)), d = '';
    for (var i = 0; i < v.length; i += step) d += (i ? 'L' : 'M') + (i * (w - 2) / Math.max(1, v.length - 1) + 1).toFixed(1) + ' ' + (hh - 2 - (v[i] - lo) / (hi - lo) * (hh - 4)).toFixed(1);
    el('path', { d: d, fill: 'none', stroke: slot(c), 'stroke-width': 1.5, 'stroke-linejoin': 'round' }, svg);
  }
  function num(v, unit) { return (Math.abs(v) >= 1000 ? fmt(v) : (+v).toFixed(Math.abs(v) < 10 ? 2 : 1)) + (unit || ''); }

  function nationsCompared(D, root) {
    var sec = h('section', 'compare-nations', null, root); sec.id = 'nations-compared';
    var head = h('h2', null, 'Nations compared', sec);
    h('small', null, 'click a nation to hide or show it everywhere in this section', head);
    var chips = h('div', 'chips', null, sec);
    D.nations.forEach(function (n, i) {
      var b = h('button', 'chip' + (hidden[n.id] ? ' off' : ''), null, chips), dot = h('i', null, null, b);
      dot.style.background = slot(i); b.appendChild(document.createTextNode(n.name));
      b.addEventListener('click', function () { hidden[n.id] = !hidden[n.id]; var y = window.scrollY; var at = sec.nextSibling; sec.remove(); var fresh = nationsCompared(D, root); root.insertBefore(fresh, at); window.scrollTo(0, y); });
    });
    var shown = D.nations.map(function (n, i) { return { n: n, i: i }; }).filter(function (x) { return !hidden[x.n.id]; });
    // scorecard: final value, change since day 1, and the path in between
    var last = D.days.length - 1;
    var tb = h('table', 'scorecard', null, sec), tr = h('tr', null, null, tb);
    h('th', null, 'Final day ' + D.days[last], tr); h('th', null, 'People', tr);
    MEASURES.forEach(function (m) { h('th', null, m.name, tr); });
    shown.forEach(function (x) {
      var row = h('tr', null, null, tb), first = h('td', null, null, row), dot = h('i', 'dot', null, first);
      dot.style.background = slot(x.i); var a = h('a', null, x.n.name, first); a.href = '#nation-' + x.n.id;
      h('td', null, x.n.population[last].toLocaleString('en-US'), row);
      MEASURES.forEach(function (m) {
        var v = x.n.series[m.k], td = h('td', null, null, row);
        var end = m.smooth ? ma(v)[last] : v[last], start = v[0], dv = end - start;
        // lower "badness" is better: distance from a target (inflation), else the value signed by which way is worse
        var bad = function (z) { return m.target != null ? Math.abs(z - m.target) : z * m.worse; };
        var vals = shown.map(function (y) { var s = y.n.series[m.k]; return bad(m.smooth ? ma(s)[last] : s[last]); });
        var best = Math.min.apply(null, vals), worst = Math.max.apply(null, vals), me = bad(end);
        var b = h('b', shown.length > 1 && me === best && best !== worst ? 'best' : shown.length > 1 && me === worst && best !== worst ? 'worst' : null, num(end, m.unit), td);
        var ch = h('span', 'chg ' + (Math.abs(dv) < 1e-9 || bad(end) === bad(start) ? '' : bad(end) > bad(start) ? 'bad' : 'ok'), (dv > 0 ? '▲ ' : dv < 0 ? '▼ ' : '') + num(Math.abs(dv), m.unit === '%' ? ' pt' : ''), td);
        ch.title = 'Change since day ' + D.days[0];
        spark(td, m.smooth ? ma(v) : v, x.i);
      });
    });
    h('p', 'note', 'Bold green = best of the nations shown, red = worst. Arrows give the change since day ' + D.days[0] + ', coloured by whether it is good or bad news.', sec);
    // one chart per measure, one line per nation, same colour for a nation everywhere
    var g = h('div', 'grid compact', null, sec);
    MEASURES.forEach(function (m) {
      chart(g, D, m.name, m.sub + (m.smooth ? ' · 7-day average' : ''), shown.map(function (x) { var v = x.n.series[m.k]; return { name: x.n.name, v: m.smooth ? ma(v) : v, c: x.i }; }), { unit: m.unit, zero: m.zero });
    });
    return sec;
  }

  // ---------------------------------------------------------------- many seeds: what is likely, what was luck
  var rangeArea = null;
  function rangeSection(D, root) {
    var Rg = D.ranges, last = D.days.length - 1, sec = h('section', 'compare-nations', null, root); sec.id = 'ranges';
    var head = h('h2', null, 'Likely range', sec);
    h('small', null, Rg.runs + ' runs with different luck, seeds ' + Rg.firstSeed + ' to ' + (Rg.firstSeed + Rg.runs - 1), head);
    var area = Rg.areas.filter(function (a) { return a.id === rangeArea; })[0] || Rg.areas[0];
    if (Rg.areas.length > 2) {
      var chips = h('div', 'chips', null, sec);
      Rg.areas.forEach(function (a) {
        var b = h('button', 'chip pick', a.name, chips); b.setAttribute('aria-pressed', a === area ? 'true' : 'false');
        b.addEventListener('click', function () { rangeArea = a.id; var y = window.scrollY, at = sec.nextSibling; sec.remove(); root.insertBefore(rangeSection(D, root), at); window.scrollTo(0, y); });
      });
    }
    var ms = MEASURES.concat([{ k: 'population', name: 'Population', unit: '', sub: 'Births, deaths and migration' }], Rg.extras || []), one = 'This run (seed ' + Rg.firstSeed + ')';
    table(sec, ['Final day, ' + area.name, 'Typical (median)', '8 in 10 runs', 'Lowest', 'Highest', one], ms.map(function (m) {
      var q = area.measures[m.k], f = function (v) { return Math.abs(v) >= 1000 ? Math.round(v).toLocaleString('en-US') : num(v, m.unit); };
      return [m.name, f(q.middle[last]), f(q.low[last]) + ' to ' + f(q.high[last]), f(Math.min.apply(null, q.final)), f(Math.max.apply(null, q.final)), f(q.first[last])];
    }), 'margin-bottom:6px');
    h('p', 'note', 'A difference smaller than the shaded range can be luck. Compare two policies by whether their ranges move apart, not by one run. Everything below this section is the run with seed ' + Rg.firstSeed + '.', sec);
    // only what the world file or a scenario planned happens in every run; chance events and wars differ from seed to seed
    var P = { days: D.days, events: D.events.filter(function (e) { return e.planned; }) };
    var g = h('div', 'grid compact', null, sec);
    ms.forEach(function (m) {
      var q = area.measures[m.k];
      chart(g, P, m.name, m.sub + (m.smooth ? ' · 7-day average' : ''), [{ name: 'Typical (median)', v: q.middle, c: 0 }, { name: one, v: q.first, c: 1, dash: true }], { unit: m.unit, zero: m.zero, band: { low: q.low, high: q.high, c: 0, name: '8 in 10 runs' } });
    });
    return sec;
  }

  function townTable(D, towns, host) {
    var last = D.days.length - 1, tb = h('table', 'towns', null, host), tr = h('tr', null, null, tb);
    ['Town', 'People', 'Unemployment', 'Inflation', 'Wage / h', 'Unmet needs', 'Firms', ''].forEach(function (c) { h('th', null, c, tr); });
    towns.forEach(function (t) {
      var row = h('tr', null, null, tb), a = h('a', null, t.name, h('td', null, null, row)); a.href = '#' + t.id;
      a.addEventListener('click', function () { openTowns[t.id] = true; var d = document.getElementById(t.id); if (d) d.open = true; });
      h('td', null, t.population.toLocaleString('en-US'), row);
      var u = t.unemploymentRate ? ma(t.unemploymentRate)[last] : 100 - t.employment[last];
      h('td', u >= 15 ? 'bad' : null, u.toFixed(1) + '%', row);
      var inf = t.inflation ? t.inflation[last] : 0; h('td', Math.abs(inf) >= 10 ? 'bad' : null, inf.toFixed(1) + '%', row);
      h('td', null, t.wage[last].toFixed(2), row);
      var un = ma(t.unmet)[last]; h('td', un >= 5 ? 'bad' : null, un.toFixed(1) + '%', row);
      h('td', null, String(t.firms), row);
      var sp = h('td', null, null, row); spark(sp, ma(t.unemploymentRate || t.employment), 0); sp.title = 'Unemployment over the run';
    });
  }

  // ---------------------------------------------------------------- war
  function warSection(D, root) {
    var Wd = D.war, AV = ' · 7-day average';
    var sec = h('section', 'war', null, root); sec.id = 'war';
    var head = h('h2', null, 'War', sec);
    var on = Wd.wars.filter(function (w) { return w.ongoing; }).length;
    h('small', null, Wd.wars.length ? Wd.wars.length + (Wd.wars.length === 1 ? ' war' : ' wars') + (on ? ', ' + on + ' still going' : ', all ended') + ' · shaded red on every chart' : 'armies in peacetime', head);
    var armed = Wd.nations.map(function (n, i) { return { n: n, i: i }; }).filter(function (x) { return x.n.soldiers.some(function (v) { return v > 0; }) || x.n.final.civilianDeaths > 0 || x.n.final.refugees > 0; });
    var tb = h('table', 'scorecard', null, sec), tr = h('tr', null, null, tb);
    ['Nation', 'Towns', 'Soldiers now', 'Called up', 'Killed', 'Wounded', 'Deserted', 'Civilians killed', 'Refugees', 'Spent on war', 'Money printed', 'War bonds', 'Bank debt', 'Reparations', 'Army at'].forEach(function (c) { h('th', null, c, tr); });
    armed.forEach(function (x) {
      var f = x.n.final, row = h('tr', null, null, tb), first = h('td', null, null, row), dot = h('i', 'dot', null, first);
      dot.style.background = slot(x.i); first.appendChild(document.createTextNode(x.n.name));
      [String(f.towns), f.soldiers.toLocaleString('en-US'), f.drafted.toLocaleString('en-US'), f.killed.toLocaleString('en-US'), f.wounded.toLocaleString('en-US'), f.deserted.toLocaleString('en-US'),
        f.civilianDeaths.toLocaleString('en-US'), f.refugees.toLocaleString('en-US'), money(f.spent), money(f.printed), money(f.bonds), money(f.publicDebt),
        f.reparationsPaid > 0 ? 'paid ' + money(f.reparationsPaid) : f.reparationsReceived > 0 ? 'got ' + money(f.reparationsReceived) : '-', f.location || '-'].forEach(function (v) { h('td', null, v, row); });
    });
    h('p', 'note', 'Soldiers are drafted from the workforce and paid by their nation; their pay goes home to their families. Wounded soldiers go home with lower skill; the dead are lost to their families and to the labour force for good.', sec);
    var g = h('div', 'grid compact', null, sec);
    function lines(k, smooth) { return armed.map(function (x) { var v = x.n[k]; return { name: x.n.name, v: smooth ? ma(v) : v, c: x.i }; }); }
    chart(g, D, 'Under arms', 'Soldiers as a share of the labour force (US 1944: about 25%)', lines('soldiersPct'), { unit: '%', zero: true });
    chart(g, D, 'Military spending', 'Army pay and purchases as a share of output' + AV + ' (US 1944: about 40% of GDP)', lines('spendingShare', true), { unit: '%', zero: true });
    chart(g, D, 'Army morale', 'Falls with defeats, hunger and unpaid wages; an army below 30% retreats', lines('morale'), { unit: '%', zero: true, max: 100 });
    chart(g, D, 'Army supplies', 'Share of rations reaching the soldiers; a cut supply line starves an army', lines('supply'), { unit: '%', zero: true, max: 100 });
    chart(g, D, 'Soldiers killed', 'Cumulative', lines('killed'), { zero: true });
    chart(g, D, 'Civilians killed', 'Cumulative: shelling, sieges and townspeople who took up arms', lines('civilianDeaths'), { zero: true });
    chart(g, D, 'Refugees', 'People who fled fighting, cumulative', lines('refugees'), { zero: true });
    chart(g, D, 'War debt', 'Owed to the bank and to holders of war bonds', lines('warDebt'), { zero: true });
    chart(g, D, 'Money printed for war', 'Cumulative new money issued to pay the army', lines('printed'), { zero: true });
    var hit = Wd.towns.filter(function (t) { return t.battleDays > 0 || t.refugeesIn > 0 || t.refugeesOut > 0 || t.occupiedBy; });
    if (hit.length) table(sec, ['Town', 'Held by', 'Days of fighting', 'Fled', 'Took in', 'Civilians killed', 'Firms destroyed', 'Goods destroyed'],
      hit.map(function (t) { return [t.name, t.occupiedBy ? t.occupiedBy + ' (occupying ' + t.nation + ')' : t.nation || '-', String(t.battleDays), t.refugeesOut.toLocaleString('en-US'), t.refugeesIn.toLocaleString('en-US'), t.civilianDeaths.toLocaleString('en-US'), String(t.firmsDestroyed), money(t.damage)]; }), 'margin-top:14px');
    if (Wd.news.length) table(sec, ['Day', 'What happened'], Wd.news.slice(0, 60).map(function (e) { return [String(e.day), e.text]; }), 'margin-top:14px').className = 'events';
    return sec;
  }

  // a switched-on module (housing, politics, ...): one chart per measure, a line per nation, or per town in a one-nation world
  function moduleSection(D, root, m) {
    var sec = h('section', null, null, root); sec.id = 'module-' + m.title.toLowerCase(); h('h2', null, m.title, sec);
    var byTown = D.nations.length < 2, g = h('div', 'grid compact', null, sec);
    m.measures.forEach(function (x) {
      var rows = byTown ? x.towns : x.nations, who = byTown ? D.towns : D.nations, lines = rows.map(function (v, i) { return { name: who[i].name, v: v, c: i }; }).filter(function (l) { return l.v.some(function (v) { return v !== 0; }); });
      if (lines.length > 8) lines = [{ name: 'World', v: x.world, c: 0 }];
      if (lines.length) chart(g, D, x.title, x.note, lines, { unit: x.unit, zero: x.unit === '%' });
    });
    if (m.table && m.table.rows.length) table(sec, m.table.columns, m.table.rows, 'margin-top:14px').className = 'events';
  }

  function render(D, root) {
    root.innerHTML = '';
    var S = D.summary, AV = ' · 7-day average';
    h('h1', null, D.name, root);
    h('p', 'sub', 'Econoline report · ' + D.days.length + ' days · ' + D.towns.length + ' towns · ' + D.nations.length + ' nations · ' + D.goods.length + ' goods · values in ' + D.currency + 's', root);
    var tiles = h('div', 'tiles', null, root);
    tile(tiles, S.moneyOk && S.goodsOk ? '✓ conserved' : '✗ violated', 'Money & goods conservation', S.moneyOk && S.goodsOk ? 'ok' : 'bad');
    tile(tiles, money(S.totalMoney), 'Total money (start ' + money(S.startMoney) + ')');
    tile(tiles, money(S.avgOutput), 'Average daily output at base prices');
    tile(tiles, S.population.toLocaleString('en-US'), 'Population (start ' + S.startPopulation.toLocaleString('en-US') + ')');
    tile(tiles, S.trips.toLocaleString('en-US'), 'Trader trips');
    tile(tiles, S.employment.toFixed(1) + '%', 'Employment, final day');
    tile(tiles, S.needsMet.toFixed(1) + '%', 'Essential needs met, whole run');
    if (S.firms != null) tile(tiles, String(S.firms), 'Firms in business (' + S.firmsOpened + ' opened, ' + S.firmsClosed + ' closed)');
    if (S.gini != null) tile(tiles, S.gini.toFixed(2), 'Wealth inequality, Gini (start ' + S.startGini.toFixed(2) + ')');

    if (D.ranges && D.nations.length < 2) rangeSection(D, root);
    if (D.nations.length > 1) {
      var nav = h('nav', 'jump', 'Jump to: ', root);
      (D.ranges ? [['ranges', 'Likely range']] : []).concat([['nations-compared', 'Nations compared']]).concat(D.war ? [['war', 'War']] : []).concat((D.modules || []).map(function (m) { return ['module-' + m.title.toLowerCase(), m.title]; })).concat([['world', 'World']]).concat(D.nations.map(function (n) { return ['nation-' + n.id, n.name]; })).forEach(function (x) { var a = h('a', null, x[1], nav); a.href = '#' + x[0]; });
      if (D.ranges) rangeSection(D, root);
      nationsCompared(D, root);
    }
    if (D.war) warSection(D, root);
    (D.modules || []).forEach(function (m) { moduleSection(D, root, m); });

    h('h2', null, 'World', root).id = 'world';
    if (D.events.length) table(root, ['Day', 'Event', 'What changed'], D.events.map(function (e) { return [String(e.day), e.label || e.type, e.detail]; }), 'margin-bottom:14px').className = 'events';
    if (D.goals && D.goals.length) { h('h3', null, 'Goals', root); table(root, ['Goal', 'Result', 'Final value'], D.goals.map(function (g) { return [g.label, g.status === 'running' ? 'still running' : (g.status === 'met' ? 'met' : 'lost') + ' on day ' + g.day, String(g.value)]; }), 'margin-bottom:14px').className = 'events'; }
    if (D.news && D.news.length) news(root, D);
    var w = h('div', 'grid', null, root);
    chart(w, D, 'Total money', 'Changes only through logged issues (e.g. stimulus)', [{ name: 'Money', v: D.world.money, c: 0 }], { zero: true });
    chart(w, D, 'Output value per day', 'Production valued at base prices' + AV, [{ name: 'Output', v: ma(D.world.output), c: 0 }], { zero: true });
    chart(w, D, 'Trade legs per day', 'Trader purchases, sales and moves' + AV, [{ name: 'Legs', v: ma(D.world.trades), c: 0 }], { zero: true });
    if (D.nations.length) {
      chart(w, D, 'Population by nation', 'Births, deaths and migration', D.nations.map(function (n, i) { return { name: n.name, v: n.population, c: i }; }), {});
      if (D.nations.length > 1) chart(w, D, 'Tariff revenue per day', 'Duties on imports from the other nation' + AV, D.nations.map(function (n, i) { return { name: n.name, v: ma(n.tariffs), c: i }; }), { zero: true });
      else chart(w, D, 'National treasury', 'Tax share in, per-head grants to towns out (surplus above the reserve is granted every payday)', D.nations.map(function (n, i) { return { name: n.name, v: n.treasury, c: i }; }), { zero: true });
    } else {
      chart(w, D, 'Population', 'Births, deaths and migration', [{ name: 'People', v: D.world.population, c: 0 }], {});
    }
    if (D.world.gini) chart(w, D, 'Wealth inequality', 'Gini of cash and savings per head across all strata: 0 = equal, 1 = one group holds everything', [{ name: 'Gini', v: D.world.gini, c: 0 }], { zero: true });
    if (D.world.firms) chart(w, D, 'Firms in business', 'Entrepreneurs open firms where goods are short and profitable; firms close after long losses or bankruptcy', [{ name: 'Firms', v: D.world.firms, c: 0 }], { zero: true });

    var groups = D.nations.length ? D.nations.map(function (n) { return { nation: n, towns: D.towns.filter(function (t) { return t.nation === n.id; }) }; }) : [];
    var loose = D.towns.filter(function (t) { return !t.nation || !D.nations.some(function (n) { return n.id === t.nation; }); });
    if (loose.length) groups.push({ nation: null, towns: loose });
    groups.forEach(function (g) {
      if (g.nation) {
        var hn = h('h2', 'nation', g.nation.name, root); hn.id = 'nation-' + g.nation.id;
        h('small', null, 'tariff ' + (g.nation.tariffBp / 100) + '% · borders ' + (g.nation.openBorders ? 'open' : 'closed') + ' · tariffs collected ' + money(g.nation.tariffsCollected), hn);
        var bk = g.nation.bank;
        if (bk) {
          var gb = h('div', 'grid', null, root);
          chart(gb, D, bk.name + ': savings and loans', 'Household deposits and loans to firms · ' + money(bk.lentTotal) + ' lent in all, ' + bk.defaults + ' defaults, ' + money(bk.writtenOff) + ' written off', [{ name: 'Deposits', v: bk.deposits, c: 0 }, { name: 'Loans', v: bk.loans, c: 1 }], { zero: true });
          chart(gb, D, 'Policy interest rate', 'Loans cost this plus a spread; savers earn up to this', [{ name: 'Rate', v: bk.rate, c: 2 }], { unit: '%', zero: true });
        }
      }
      if (g.towns.length) townTable(D, g.towns, root);
      g.towns.forEach(function (t) { renderTown(D, t, root); });
    });
    var f = h('footer', null, 'Generated by Econoline · deterministic integer simulation · state hash ', root);
    h('code', null, S.hash.substring(0, 16), f);
  }

  var KIND = { policy: 'Government', election: 'Election', strike: 'Strike', homes: 'Housing', prices: 'Prices', jobs: 'Jobs', famine: 'Hunger', recovered: 'Recovery', goal: 'Goal', bankrun: 'Bank run', event: 'Policy', random: 'Nature', war: 'War', battle: 'Battle', captured: 'Captured', seized: 'Seized', destroyed: 'Destroyed', founded: 'New firm', closed: 'Closure', bankrupt: 'Bankruptcy', sold: 'Takeover' };
  var BUSINESS = { founded: 1, closed: 1, bankrupt: 1, sold: 1, seized: 1 };
  function news(root, D) {
    var townName = {}; D.towns.forEach(function (t) { townName[t.id] = t.name; });
    var row = function (n) { return [String(n.day), KIND[n.kind] || n.kind, townName[n.town] || '', n.text, n.cause || '']; }, head = ['Day', 'Kind', 'Town', 'Story', 'Why'];
    var rows = D.news.slice().reverse().map(row), top = D.news.filter(function (n) { return !BUSINESS[n.kind]; }).reverse().slice(0, 12).map(row);
    h('h3', null, 'Headlines', root);
    table(root, head, top, 'margin-bottom:6px').className = 'events news';
    var det = h('details', null, null, root); h('summary', null, 'All ' + rows.length + ' news stories', det);
    table(det, head, rows).className = 'events news';
    det.style.marginBottom = '14px';
  }

  function renderTown(D, t, outer) {
    var AV = ' · 7-day average';
    var root = h('details', 'town', null, outer); root.id = t.id;
    root.open = openTowns[t.id] != null ? openTowns[t.id] : D.towns.length <= 3;
    root.addEventListener('toggle', function () { openTowns[t.id] = root.open; });
    var sm = h('summary', null, null, root); h('b', null, t.name, sm);
    h('span', null, 'Population ' + t.population + ' · workforce ' + t.workforce + ' · ' + t.firms + ' firms · needs: ' + t.needs.join(', '), sm);
    var g = h('div', 'grid', null, root);
    chart(g, D, 'Retail price index', '100 = base price' + AV, t.priceIndex.map(function (p) { return { name: D.goods[p.g], v: ma(p.v), c: p.g, dash: p.g >= 8 }; }), {});
    if (t.unemploymentRate) chart(g, D, 'Unemployment and inflation', 'Unemployment (7-day average) and consumer prices against a year earlier', [{ name: 'Unemployment', v: ma(t.unemploymentRate), c: 0 }, { name: 'Inflation', v: t.inflation, c: 1 }], { unit: '%' });
    chart(g, D, 'Employment', 'Share of workforce minutes employed' + AV, [{ name: 'Employment', v: ma(t.employment), c: 0 }, { name: 'Public service staffed', v: ma(t.publicService), c: 1 }], { unit: '%', zero: true, max: 100 });
    chart(g, D, 'Wage per hour', 'Set weekly from vacancies vs unemployment', [{ name: 'Wage', v: t.wage, c: 0 }], { zero: true });
    chart(g, D, 'Household cash per head', 'By stratum' + AV, t.strata.map(function (s, i) { return { name: s, v: ma(t.cashPerHead[i]), c: i }; }), { zero: true });
    chart(g, D, 'Population by stratum', 'Births, deaths, migration and social mobility', t.strata.map(function (s, i) { return { name: s, v: t.strataPop[i], c: i }; }), { zero: true });
    chart(g, D, 'Town treasury', 'Taxes and tariffs in; public wages, rebates out' + AV, [{ name: 'Treasury', v: ma(t.treasury), c: 0 }], { zero: true });
    chart(g, D, 'Unmet essential needs', 'Share of essential demand not bought' + AV, [{ name: 'Unmet', v: ma(t.unmet), c: 0 }], { unit: '%', zero: true });
    if (t.firmCount) chart(g, D, 'Firms', 'Firms open in town (entry, exit, bankruptcy)', [{ name: 'Firms', v: t.firmCount, c: 0 }], { zero: true });
    var det = h('details', null, null, root); h('summary', null, 'Final-day tables', det);
    table(det, ['Good', 'Retail', 'Bid', 'Stock', 'Target', 'Sold today'], t.final.goods.map(function (x) { return [x.name, money(x.retail), money(x.bid), x.stock.toLocaleString('en-US'), x.target.toLocaleString('en-US'), x.sold.toLocaleString('en-US')]; }));
    if (t.final.firms) table(det, ['Firm', 'Makes', 'Workers', 'Equipment', 'Output ×', 'Busy', 'Cash', 'Debt', 'Since day'], t.final.firms.map(function (f) { return [f.name, f.good, String(f.workers), String(f.equipment), (f.productivity / 100).toFixed(2), f.utilisation.toFixed(0) + '%', money(f.cash), f.debt ? money(f.debt) : '-', String(f.founded)]; }), 'margin-top:8px');
    table(det, ['Stratum', 'People', 'Workers', 'Cash', 'Cash / head', 'Born', 'Died', 'Moved in', 'Moved out', 'Rose', 'Fell'], t.final.strata.map(function (x) { return [x.name, String(x.population), String(x.workforce), money(x.cash), money(x.cashPerHead), String(x.births), String(x.deaths), String(x.migratedIn), String(x.migratedOut), String(x.movedUp), String(x.movedDown)]; }), 'margin-top:8px');
  }

  window.Econoline = { render: render, chart: chart, money: money };
})();
