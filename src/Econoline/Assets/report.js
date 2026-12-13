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
    var days = D.days, n = days.length, lo = Infinity, hi = -Infinity;
    series.forEach(function (s) { s.v.forEach(function (v) { if (v < lo) lo = v; if (v > hi) hi = v; }); });
    if (opt.zero) lo = Math.min(lo, 0); if (opt.max != null) hi = Math.max(hi, opt.max);
    var sc = nice(lo, hi);
    function x(i) { return L + (W - L - R) * (n <= 1 ? 0 : i / (n - 1)); }
    function y(v) { return T + (H - T - B) * (1 - (v - sc.lo) / (sc.hi - sc.lo)); }
    var svg = el('svg', { viewBox: '0 0 ' + W + ' ' + H, role: 'img', 'aria-label': title }, card);
    for (var v = sc.lo; v <= sc.hi + sc.step / 2; v += sc.step) {
      el('line', { x1: L, x2: W - R, y1: y(v), y2: y(v), stroke: 'var(--grid)', 'stroke-width': 1 }, svg);
      el('text', { x: L - 6, y: y(v) + 4, 'text-anchor': 'end' }, svg).textContent = fmt(+v.toFixed(6)) + (opt.unit || '');
    }
    el('line', { x1: L, x2: W - R, y1: H - B, y2: H - B, stroke: 'var(--axis)', 'stroke-width': 1 }, svg);
    for (var k = 0; k <= 6; k++) { var i = Math.round((n - 1) * k / 6); el('text', { x: x(i), y: H - 8, 'text-anchor': k === 0 ? 'start' : k === 6 ? 'end' : 'middle' }, svg).textContent = 'day ' + days[i]; }
    var seen = {}, row = 0;
    (D.events || []).forEach(function (ev) {
      var i = days.indexOf(ev.day); if (i < 0 || seen[ev.day]) return; seen[ev.day] = 1;
      el('line', { x1: x(i), x2: x(i), y1: T, y2: H - B, stroke: 'var(--muted)', 'stroke-width': 1, 'stroke-dasharray': '3 3' }, svg);
      var lab = D.events.filter(function (e) { return e.day === ev.day && e.label; }).map(function (e) { return e.label; }).join(' + ');
      if (lab) { el('text', { x: x(i) + 3, y: T + 8 + (row % 3) * 11 }, svg).textContent = lab; row++; }
    });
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

    h('h2', null, 'World', root);
    if (D.events.length) table(root, ['Day', 'Event', 'What changed'], D.events.map(function (e) { return [String(e.day), e.label || e.type, e.detail]; }), 'margin-bottom:14px').className = 'events';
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
        var hn = h('h2', 'nation', g.nation.name, root);
        h('small', null, 'tariff ' + (g.nation.tariffBp / 100) + '% · borders ' + (g.nation.openBorders ? 'open' : 'closed') + ' · tariffs collected ' + money(g.nation.tariffsCollected), hn);
        var bk = g.nation.bank;
        if (bk) {
          var gb = h('div', 'grid', null, root);
          chart(gb, D, bk.name + ': savings and loans', 'Household deposits and loans to firms · ' + money(bk.lentTotal) + ' lent in all, ' + bk.defaults + ' defaults, ' + money(bk.writtenOff) + ' written off', [{ name: 'Deposits', v: bk.deposits, c: 0 }, { name: 'Loans', v: bk.loans, c: 1 }], { zero: true });
          chart(gb, D, 'Policy interest rate', 'Loans cost this plus a spread; savers earn up to this', [{ name: 'Rate', v: bk.rate, c: 2 }], { unit: '%', zero: true });
        }
      }
      g.towns.forEach(function (t) { renderTown(D, t, root); });
    });
    var f = h('footer', null, 'Generated by Econoline · deterministic integer simulation · state hash ', root);
    h('code', null, S.hash.substring(0, 16), f);
  }

  var KIND = { founded: 'New firm', expanded: 'Growth', closed: 'Closure', bankrupt: 'Bankruptcy', famine: 'Hunger', recovered: 'Recovery', bankrun: 'Bank run', event: 'Policy', loan: 'Loan' };
  function news(root, D) {
    var townName = {}; D.towns.forEach(function (t) { townName[t.id] = t.name; });
    var rows = D.news.slice().reverse().map(function (n) { return [String(n.day), KIND[n.kind] || n.kind, townName[n.town] || '', n.text]; });
    var top = rows.filter(function (r) { return r[1] !== 'Growth'; }).slice(0, 8);
    h('h3', null, 'Headlines', root);
    table(root, ['Day', 'Kind', 'Town', 'Story'], top, 'margin-bottom:6px').className = 'events news';
    var det = h('details', null, null, root); h('summary', null, 'All ' + rows.length + ' news stories', det);
    table(det, ['Day', 'Kind', 'Town', 'Story'], rows).className = 'events news';
    det.style.marginBottom = '14px';
  }

  function renderTown(D, t, root) {
    var AV = ' · 7-day average';
    h('h2', null, t.name, root).id = t.id;
    h('p', 'sub', 'Population ' + t.population + ' · workforce ' + t.workforce + ' · ' + t.firms + ' firms · needs: ' + t.needs.join(', '), root);
    var g = h('div', 'grid', null, root);
    chart(g, D, 'Retail price index', '100 = base price' + AV, t.priceIndex.map(function (p) { return { name: D.goods[p.g], v: ma(p.v), c: p.g, dash: p.g >= 8 }; }), {});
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
