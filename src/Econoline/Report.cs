using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace Econoline
{
    /// <summary>Writes a run's history as CSV files and a single self-contained, offline HTML report.</summary>
    public static class Report
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        /// <summary>Writes every CSV and report.html into <paramref name="dir"/>. Needs <see cref="World.KeepHistory"/> to have been on.</summary>
        public static void WriteAll(World world, string dir)
        {
            Directory.CreateDirectory(dir);
            WriteCsvs(world, dir);
            File.WriteAllText(Path.Combine(dir, "report.html"), Html(world), new UTF8Encoding(false));
        }

        public static void WriteCsvs(World world, string dir)
        {
            var h = world.History;
            Csv(dir, "prices.csv", "day,town,good,retail,wholesale,bid", h.SelectMany(d => d.Towns.SelectMany(t => t.Goods.Select(g => L(d.Day, t.Id, g.Good, g.Retail, g.Wholesale, g.Bid)))));
            Csv(dir, "stock.csv", "day,town,good,stock,target,sold,bought", h.SelectMany(d => d.Towns.SelectMany(t => t.Goods.Select(g => L(d.Day, t.Id, g.Good, g.Stock, g.Target, g.Sold, g.Bought)))));
            Csv(dir, "employment.csv", "day,town,workforce,employment_pct,public_service_pct", h.SelectMany(d => d.Towns.Select(t => L(d.Day, t.Id, t.Workforce, P(t.EmploymentBp), P(t.PublicServiceBp)))));
            Csv(dir, "wages.csv", "day,town,wage_per_hour", h.SelectMany(d => d.Towns.Select(t => L(d.Day, t.Id, t.Wage))));
            Csv(dir, "households.csv", "day,town,cohort,population,workforce,cash,cash_per_head,income,spent,discretionary,need_units,unmet_units", h.SelectMany(d => d.Towns.SelectMany(t => t.Households.Select(x => L(d.Day, t.Id, x.Id, x.Population, x.Workforce, x.Cash, x.CashPerHead, x.Income, x.Spent, x.Discretionary, x.NeedUnits, x.UnmetUnits)))));
            Csv(dir, "treasury.csv", "day,town,treasury,tax_today,public_payroll,till_cash,nation", h.SelectMany(d => d.Towns.Select(t => L(d.Day, t.Id, t.Treasury, t.TaxToday, t.PublicPayroll, t.TillCash, d.NationTreasury))));
            Csv(dir, "firms.csv", "day,firm,town,recipe,good,batches,output,minutes,revenue,cost,cash,unsold", h.SelectMany(d => d.Firms.Select(f => L(d.Day, f.Id, f.Town, f.Recipe, f.Good, f.Batches, f.Output, f.Minutes, f.Revenue, f.Cost, f.Cash, f.Unsold))));
            Csv(dir, "trades.csv", "day,trader,action,town,destination,good,quantity,unit_price,total", world.TradeLog.Select(e => L(e.Day, e.Trader, e.Action, e.Town, e.Destination ?? "", e.Good, e.Quantity, e.UnitPrice, e.Total)));
            Csv(dir, "traders.csv", "day,trader,location,destination,days_left,cash,cargo_units", h.SelectMany(d => d.Traders.Select(x => L(d.Day, x.Id, x.Location, x.Destination ?? "", x.DaysLeft, x.Cash, x.CargoUnits))));
            Csv(dir, "conservation.csv", "day,total_money,money_issued,money_ok,goods_ok,output_value,error", h.Select(d => L(d.Day, d.TotalMoney, d.MoneyIssued, d.MoneyConserved, d.GoodsConserved, d.OutputValue, d.ConservationError ?? "")));
        }

        static string P(int bp) => (bp / 100.0).ToString("0.00", Inv);

        static string L(params object[] v)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < v.Length; i++)
            {
                if (i > 0) sb.Append(',');
                string s = v[i] is IFormattable f ? f.ToString(null, Inv) : v[i]?.ToString() ?? "";
                if (v[i] is bool b) s = b ? "true" : "false";
                if (s.IndexOfAny(new[] { ',', '"', '\n' }) >= 0) s = "\"" + s.Replace("\"", "\"\"") + "\"";
                sb.Append(s);
            }
            return sb.ToString();
        }

        static void Csv(string dir, string name, string header, IEnumerable<string> lines)
        {
            using (var w = new StreamWriter(Path.Combine(dir, name), false, new UTF8Encoding(false)))
            {
                w.NewLine = "\n";
                w.WriteLine(header);
                foreach (var l in lines) w.WriteLine(l);
            }
        }

        // ------------------------------------------------------------------ HTML

        /// <summary>Builds the HTML report: all data embedded as JSON, charts drawn as inline SVG by a small inline script. No network access.</summary>
        public static string Html(World world)
        {
            var h = world.History;
            if (h.Count == 0) throw new InvalidOperationException("No history recorded: set world.KeepHistory = true before running.");
            double major = Math.Max(1, world.Definition.Currency.MinorPerMajor);
            var last = h[h.Count - 1]; var first = h[0];
            bool moneyOk = h.All(d => d.MoneyConserved), goodsOk = h.All(d => d.GoodsConserved);
            long trades = world.TradeLog.Count(e => e.Action == "buy");

            var data = new Dictionary<string, object>
            {
                ["name"] = world.Name,
                ["symbol"] = world.Definition.Currency.Symbol,
                ["days"] = h.Select(d => d.Day).ToArray(),
                ["goods"] = world.Goods.Select(g => g.Name).ToArray(),
                ["events"] = world.EventLog.GroupBy(e => e.Day).Select(g => new Dictionary<string, object> { ["day"] = g.Key, ["label"] = string.Join(" + ", g.Select(e => e.Label).Where(l => !string.IsNullOrEmpty(l))) }).ToArray(),
                ["world"] = new Dictionary<string, object>
                {
                    ["money"] = h.Select(d => d.TotalMoney / major).ToArray(),
                    ["output"] = h.Select(d => d.OutputValue / major).ToArray(),
                    ["trades"] = h.Select(d => (double)d.TradeLegsToday).ToArray(),
                    ["nation"] = h.Select(d => d.NationTreasury / major).ToArray(),
                },
                ["towns"] = world.Towns.Select((t, ti) => new Dictionary<string, object>
                {
                    ["name"] = t.Name,
                    ["priceIndex"] = world.Goods.Select(g => h.Select(d => Math.Round(d.Towns[ti].Goods[g.Index].Retail * 100.0 / g.BasePrice, 1)).ToArray()).ToArray(),
                    ["employment"] = h.Select(d => d.Towns[ti].EmploymentBp / 100.0).ToArray(),
                    ["publicService"] = h.Select(d => d.Towns[ti].PublicServiceBp / 100.0).ToArray(),
                    ["wage"] = h.Select(d => d.Towns[ti].Wage / major).ToArray(),
                    ["strata"] = t.Households.Select(x => x.Name).ToArray(),
                    ["cashPerHead"] = t.Households.Select((x, hi) => h.Select(d => d.Towns[ti].Households[hi].CashPerHead / major).ToArray()).ToArray(),
                    ["treasury"] = h.Select(d => d.Towns[ti].Treasury / major).ToArray(),
                    ["unmet"] = h.Select(d => d.Towns[ti].NeedUnits <= 0 ? 0 : Math.Round(d.Towns[ti].UnmetUnits * 100.0 / d.Towns[ti].NeedUnits, 2)).ToArray(),
                }).ToArray(),
            };
            string json = JsonSerializer.Serialize(data).Replace("</", "<\\/");

            var sb = new StringBuilder();
            sb.Append(@"<!DOCTYPE html>
<html lang=""en""><head><meta charset=""utf-8""><meta name=""viewport"" content=""width=device-width,initial-scale=1"">
<title>").Append(E(world.Name)).Append(@" · Econoline report</title>
<style>
:root{color-scheme:light;--bg:#f7f7f5;--surface:#ffffff;--text:#191919;--muted:#666666;--grid:#e6e6e6;--axis:#b3b3b3;--good:#0a7a2a;--bad:#c62828;
--s1:#257de0;--s2:#f47230;--s3:#00b894;--s4:#f2a600;--s5:#ee7fac;--s6:#008a17;--s7:#6a4ce2;--s8:#ec4647}
@media (prefers-color-scheme:dark){:root{color-scheme:dark;--bg:#111111;--surface:#191919;--text:#efefef;--muted:#9c9c9c;--grid:#2c2c2c;--axis:#555555;--good:#3ccf63;--bad:#ff6b6b;
--s1:#338ced;--s2:#e76624;--s3:#00a888;--s4:#d28e05;--s5:#e24d8b;--s6:#0aac23;--s7:#9887ef;--s8:#eb6263}}
*{box-sizing:border-box}body{margin:0;background:var(--bg);color:var(--text);font:14px/1.45 system-ui,-apple-system,""Segoe UI"",Roboto,sans-serif}
main{max-width:1180px;margin:0 auto;padding:28px 20px 60px}h1{font-size:26px;margin:0 0 4px}h2{font-size:19px;margin:36px 0 10px}
.sub{color:var(--muted);margin:0 0 20px}.tiles{display:grid;grid-template-columns:repeat(auto-fit,minmax(170px,1fr));gap:12px}
.tile{background:var(--surface);border-radius:10px;padding:14px 16px;box-shadow:0 1px 2px rgba(0,0,0,.06)}.tile b{display:block;font-size:22px;font-variant-numeric:tabular-nums}.tile span{color:var(--muted);font-size:12px}
.ok{color:var(--good)}.bad{color:var(--bad)}
.grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(360px,100%),1fr));gap:14px}
.card{background:var(--surface);border-radius:10px;padding:14px 16px 8px;box-shadow:0 1px 2px rgba(0,0,0,.06);position:relative}
.card h3{font-size:14px;margin:0}.card p{margin:2px 0 6px;color:var(--muted);font-size:12px}
.legend{display:flex;flex-wrap:wrap;gap:4px 12px;font-size:12px;color:var(--muted);margin:2px 0 4px}.legend i{display:inline-block;width:10px;height:3px;border-radius:2px;margin-right:5px;vertical-align:middle}
svg{display:block;width:100%;height:auto;overflow:visible}svg text{fill:var(--muted);font-size:11px;font-variant-numeric:tabular-nums}
.tip{position:absolute;pointer-events:none;background:var(--surface);color:var(--text);border:1px solid var(--grid);border-radius:6px;padding:6px 8px;font-size:12px;box-shadow:0 2px 8px rgba(0,0,0,.15);display:none;white-space:nowrap;z-index:2}
.tip i{display:inline-block;width:8px;height:8px;border-radius:50%;margin-right:5px}
table{border-collapse:collapse;width:100%;background:var(--surface);border-radius:10px;overflow:hidden;font-variant-numeric:tabular-nums;font-size:13px}
th,td{padding:6px 10px;text-align:right;border-bottom:1px solid var(--grid)}th:first-child,td:first-child{text-align:left}th{color:var(--muted);font-weight:600}
details{margin-top:10px}summary{cursor:pointer;color:var(--muted)}footer{margin-top:40px;color:var(--muted);font-size:12px}
</style></head><body><main>
<h1>").Append(E(world.Name)).Append(@"</h1>
<p class=""sub"">Econoline v0.1 report · ").Append(h.Count).Append(" days · ").Append(world.Towns.Count).Append(" towns · ").Append(world.Goods.Count).Append(@" goods · all values in ").Append(E(world.Definition.Currency.Name)).Append(@"s</p>
<div class=""tiles"">");
            Tile(sb, moneyOk && goodsOk ? "<span class=\"ok\">✓ conserved</span>" : "<span class=\"bad\">✗ violated</span>", "Money &amp; goods conservation");
            Tile(sb, Money(last.TotalMoney, major), "Total money (start " + Money(first.TotalMoney, major) + ")");
            Tile(sb, Money((long)h.Average(d => (double)d.OutputValue), major), "Average daily output at base prices");
            Tile(sb, trades.ToString("N0", Inv), "Trader trips");
            Tile(sb, (last.Towns.Sum(t => (long)t.EmploymentBp * t.Workforce) / Math.Max(1, last.Towns.Sum(t => (long)t.Workforce)) / 100.0).ToString("0.0", Inv) + "%", "Employment, final day");
            long need = h.Sum(d => d.Towns.Sum(t => t.NeedUnits)), unmet = h.Sum(d => d.Towns.Sum(t => t.UnmetUnits));
            Tile(sb, (need == 0 ? 100 : 100.0 - unmet * 100.0 / need).ToString("0.0", Inv) + "%", "Essential needs met, whole run");
            sb.Append("</div>\n<h2>World</h2>");
            if (world.EventLog.Count > 0)
            {
                sb.Append("<table style=\"margin-bottom:14px\"><tr><th>Day</th><th style=\"text-align:left\">Event</th><th style=\"text-align:left\">What changed</th></tr>");
                foreach (var ev in world.EventLog) sb.Append("<tr><td>").Append(ev.Day).Append("</td><td style=\"text-align:left\">").Append(E(string.IsNullOrEmpty(ev.Label) ? ev.Type : ev.Label)).Append("</td><td style=\"text-align:left\">").Append(E(ev.Detail)).Append("</td></tr>");
                sb.Append("</table>");
            }
            sb.Append("<div class=\"grid\" id=\"world\"></div>\n");
            for (int i = 0; i < world.Towns.Count; i++)
            {
                var t = last.Towns[i];
                sb.Append("<h2>").Append(E(t.Name)).Append("</h2><p class=\"sub\">Population ").Append(t.Population).Append(" · workforce ").Append(t.Workforce)
                  .Append(" · ").Append(world.Towns[i].Firms.Count).Append(" firms</p><div class=\"grid\" id=\"town").Append(i).Append("\"></div>\n");
                sb.Append("<details><summary>Final-day market table</summary><table><tr><th>Good</th><th>Retail</th><th>Bid</th><th>Stock</th><th>Target</th><th>Sold today</th></tr>");
                for (int g = 0; g < t.Goods.Count; g++)
                {
                    var x = t.Goods[g];
                    sb.Append("<tr><td>").Append(E(world.Goods[g].Name)).Append("</td><td>").Append(Money(x.Retail, major)).Append("</td><td>").Append(Money(x.Bid, major))
                      .Append("</td><td>").Append(x.Stock.ToString("N0", Inv)).Append("</td><td>").Append(x.Target.ToString("N0", Inv)).Append("</td><td>").Append(x.Sold.ToString("N0", Inv)).Append("</td></tr>");
                }
                sb.Append("</table><table style=\"margin-top:8px\"><tr><th>Stratum</th><th>People</th><th>Workers</th><th>Cash</th><th>Cash / head</th></tr>");
                foreach (var x in t.Households)
                    sb.Append("<tr><td>").Append(E(x.Name)).Append("</td><td>").Append(x.Population).Append("</td><td>").Append(x.Workforce).Append("</td><td>").Append(Money(x.Cash, major)).Append("</td><td>").Append(Money(x.CashPerHead, major)).Append("</td></tr>");
                sb.Append("</table></details>\n");
            }
            sb.Append("<footer>Generated by Econoline · deterministic integer simulation · state hash <code>").Append(world.StateHash().Substring(0, 16)).Append("</code></footer></main>\n");
            sb.Append("<script id=\"data\" type=\"application/json\">").Append(json).Append("</script>\n<script>").Append(Script).Append("</script></body></html>\n");
            return sb.ToString();
        }

        static void Tile(StringBuilder sb, string value, string label) => sb.Append("<div class=\"tile\"><b>").Append(value).Append("</b><span>").Append(label).Append("</span></div>");
        static string Money(long minor, double major) => (minor / major).ToString("N2", Inv);
        static string E(string s) => System.Net.WebUtility.HtmlEncode(s ?? "");

        const string Script = @"
(function(){
const D=JSON.parse(document.getElementById('data').textContent);
const NS='http://www.w3.org/2000/svg';
const W=560,H=220,L=52,R=14,T=10,B=26;
function el(n,a,p){const e=document.createElementNS(NS,n);for(const k in a)e.setAttribute(k,a[k]);if(p)p.appendChild(e);return e;}
function nice(lo,hi){if(hi===lo){hi=lo+1;lo=lo-1;}const span=hi-lo,step0=Math.pow(10,Math.floor(Math.log10(span/4))),m=span/4/step0,step=step0*(m<1.5?1:m<3?2:m<7?5:10);return{lo:Math.floor(lo/step)*step,hi:Math.ceil(hi/step)*step,step};}
function fmt(v){const a=Math.abs(v);if(a>=1e6)return(v/1e6).toFixed(a>=1e7?0:1)+'M';if(a>=1e4)return(v/1e3).toFixed(0)+'k';if(a>=1e3)return(v/1e3).toFixed(1)+'k';return Number.isInteger(v)?String(v):v.toFixed(a<10?2:1);}
function chart(host,title,sub,series,opt){
  opt=opt||{};const card=document.createElement('div');card.className='card';host.appendChild(card);
  card.innerHTML='<h3></h3><p></p>';card.querySelector('h3').textContent=title;card.querySelector('p').textContent=sub;
  if(series.length>1){const lg=document.createElement('div');lg.className='legend';series.forEach((s,i)=>{const sp=document.createElement('span');sp.innerHTML='<i style=""background:var(--s'+(i+1)+')""></i>';sp.appendChild(document.createTextNode(s.name));lg.appendChild(sp);});card.appendChild(lg);}
  const days=D.days,n=days.length;let lo=Infinity,hi=-Infinity;
  series.forEach(s=>s.v.forEach(v=>{if(v<lo)lo=v;if(v>hi)hi=v;}));
  if(opt.zero)lo=Math.min(lo,0);if(opt.max!=null)hi=Math.max(hi,opt.max);
  const sc=nice(lo,hi),x=i=>L+(W-L-R)*(n<=1?0:i/(n-1)),y=v=>T+(H-T-B)*(1-(v-sc.lo)/(sc.hi-sc.lo));
  const svg=el('svg',{viewBox:'0 0 '+W+' '+H,role:'img','aria-label':title},card);
  for(let v=sc.lo;v<=sc.hi+sc.step/2;v+=sc.step){el('line',{x1:L,x2:W-R,y1:y(v),y2:y(v),stroke:'var(--grid)','stroke-width':1},svg);const t=el('text',{x:L-6,y:y(v)+4,'text-anchor':'end'},svg);t.textContent=fmt(+v.toFixed(6))+(opt.unit||'');}
  el('line',{x1:L,x2:W-R,y1:H-B,y2:H-B,stroke:'var(--axis)','stroke-width':1},svg);
  const ticks=6;for(let k=0;k<=ticks;k++){const i=Math.round((n-1)*k/ticks);const t=el('text',{x:x(i),y:H-8,'text-anchor':k===0?'start':k===ticks?'end':'middle'},svg);t.textContent='day '+days[i];}
  const seen={};(D.events||[]).forEach(ev=>{const i=days.indexOf(ev.day);if(i<0||seen[ev.day])return;seen[ev.day]=1;el('line',{x1:x(i),x2:x(i),y1:T,y2:H-B,stroke:'var(--muted)','stroke-width':1,'stroke-dasharray':'3 3'},svg);const lt=el('text',{x:x(i)+3,y:T+9},svg);lt.textContent=ev.label;});
  series.forEach((s,si)=>{let d='';s.v.forEach((v,i)=>{d+=(i?'L':'M')+x(i).toFixed(1)+' '+y(v).toFixed(1);});el('path',{d,fill:'none',stroke:'var(--s'+(si+1)+')','stroke-width':2,'stroke-linejoin':'round','stroke-linecap':'round'},svg);});
  const cross=el('line',{y1:T,y2:H-B,stroke:'var(--axis)','stroke-width':1,visibility:'hidden'},svg);
  const dots=series.map((s,si)=>el('circle',{r:4,fill:'var(--s'+(si+1)+')',stroke:'var(--surface)','stroke-width':2,visibility:'hidden'},svg));
  const tip=document.createElement('div');tip.className='tip';card.appendChild(tip);
  const hit=el('rect',{x:L,y:T,width:W-L-R,height:H-T-B,fill:'transparent'},svg);
  hit.addEventListener('mousemove',ev=>{const r=svg.getBoundingClientRect(),px=(ev.clientX-r.left)*W/r.width;const i=Math.max(0,Math.min(n-1,Math.round((px-L)/(W-L-R)*(n-1))));
    cross.setAttribute('x1',x(i));cross.setAttribute('x2',x(i));cross.setAttribute('visibility','visible');
    dots.forEach((c,si)=>{c.setAttribute('cx',x(i));c.setAttribute('cy',y(series[si].v[i]));c.setAttribute('visibility','visible');});
    tip.innerHTML='<b>Day '+days[i]+'</b>';series.forEach((s,si)=>{const row=document.createElement('div');row.innerHTML='<i style=""background:var(--s'+(si+1)+')""></i>';row.appendChild(document.createTextNode(s.name+': '+fmt(s.v[i])+(opt.unit||'')));tip.appendChild(row);});
    tip.style.display='block';const cr=card.getBoundingClientRect();let left=ev.clientX-cr.left+14;if(left+tip.offsetWidth>cr.width)left=ev.clientX-cr.left-tip.offsetWidth-14;tip.style.left=left+'px';tip.style.top=(ev.clientY-cr.top+10)+'px';});
  hit.addEventListener('mouseleave',()=>{tip.style.display='none';cross.setAttribute('visibility','hidden');dots.forEach(c=>c.setAttribute('visibility','hidden'));});
}
const w=document.getElementById('world');
function ma(a){const k=7,o=[];let s=0;for(let i=0;i<a.length;i++){s+=a[i];if(i>=k)s-=a[i-k];o.push(+(s/Math.min(i+1,k)).toFixed(2));}return o;}
const AV=' · 7-day average';
chart(w,'Total money','Changes only through logged issues (e.g. stimulus)',[{name:'Money',v:D.world.money}],{zero:true});
chart(w,'Output value per day','Production valued at base prices'+AV,[{name:'Output',v:ma(D.world.output)}],{zero:true});
chart(w,'Trade legs per day','Trader purchases, sales and moves'+AV,[{name:'Legs',v:ma(D.world.trades)}],{zero:true});
if(D.world.nation.some(v=>v>0))chart(w,'National treasury','Tax share in, per-head grants out'+AV,[{name:'Nation',v:ma(D.world.nation)}],{zero:true});
D.towns.forEach((t,ti)=>{const h=document.getElementById('town'+ti);
  chart(h,'Retail price index','100 = base price'+AV,D.goods.map((g,gi)=>({name:g,v:ma(t.priceIndex[gi])})),{});
  chart(h,'Employment','Share of workforce minutes employed'+AV,[{name:'Employment',v:ma(t.employment)},{name:'Public service staffed',v:ma(t.publicService)}],{unit:'%',zero:true,max:100});
  chart(h,'Wage per hour','Set weekly from vacancies vs unemployment',[{name:'Wage',v:t.wage}],{zero:true});
  chart(h,'Household cash per head','By stratum'+AV,t.strata.map((s,si)=>({name:s,v:ma(t.cashPerHead[si])})),{zero:true});
  chart(h,'Town treasury','Taxes in; public wages, rebates out'+AV,[{name:'Treasury',v:ma(t.treasury)}],{zero:true});
  chart(h,'Unmet essential needs','Share of essential demand not bought'+AV,[{name:'Unmet',v:ma(t.unmet)}],{unit:'%',zero:true});
});
})();";
    }
}
