using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Econoline
{
    /// <summary>A family's share in a business that it does not run itself.</summary>
    public sealed class Stake
    {
        public Family Family { get; internal set; }
        /// <summary>Its share of the profit and of what is left at the end, in basis points. The family that runs the business has the rest.</summary>
        public int Bp { get; internal set; }
    }

    // Partners: families put their savings together to start or buy a business that none of them could pay for alone, share what it earns
    // in proportion, and leave their share to their children.
    public sealed partial class World
    {
        PartnerSettingsDefinition Q => S.Partners;
        /// <summary>Whether families can own businesses together (<c>settings.partners</c>).</summary>
        public bool PartnersOn => S.Partners != null && S.Partners.Enabled;

        /// <summary>The share of a business that belongs to a family.</summary>
        public int ShareBp(Family fam, Firm f)
        {
            int others = 0; foreach (var s in f.partners) { if (s.Family == fam) return s.Bp; others += s.Bp; }
            return fam != null && f.Owner == fam ? 10000 - others : 0;
        }

        /// <summary>The yearly return a family wants before it puts money at risk.</summary>
        long Hurdle(Family f, Town t) => Math.Max(0, (BankOf(t)?.PolicyRateBp ?? 0) - 100) + f.RiskAversionBp * 4 / 10 + 500;

        /// <summary>
        /// Who would join in: relatives first, then people the founder happens to ask. They want a better return than for a business of their own,
        /// since somebody else runs it, and keep most of their savings out of it. Nobody joins for a share too small to be worth the trouble.
        /// </summary>
        List<(Family family, long amount)> Gather(Town t, Family lead, long need, long returnBp)
        {
            var found = new List<(Family, long)>(); if (!PartnersOn || need <= 0 || t.families.Count < 2) return found;
            long left = need;
            for (int i = 0; i < Q.Asked && found.Count < Q.MaxPartners - 1 && left > 0; i++)
            {
                var f = i == 0 && lead.Kin != null && lead.Kin.Town == t ? lead.Kin : t.families[rng.Range(0, t.families.Count - 1)];
                if (f == lead || f.members.Count == 0 || found.Exists(x => x.Item1 == f) || returnBp < Hurdle(f, t) + Q.PartnerPremiumBp) continue;
                long most = Math.Min(left, f.Wealth * Q.MostOfSavingsBp / 10000 * (10000 - f.RiskAversionBp / 2) / 10000);
                if (most < Math.Min(left, need * Q.SmallestStakeBp / 10000)) continue;
                found.Add((f, most)); left -= most;
            }
            return found;
        }

        static long Sum(List<(Family family, long amount)> group) { long s = 0; foreach (var g in group) s += g.amount; return s; }

        /// <summary>Takes the partners' money and writes down their shares, next to what the family in charge has put in.</summary>
        long JoinIn(List<(Family family, long amount)> group, Account business, long leadPaid, List<Stake> stakes, string memo)
        {
            stakes.Clear(); long total = leadPaid; var paid = new List<(Family family, long amount)>();
            foreach (var (f, amount) in group) { long p = TakeFromFamily(f, business, amount, memo); if (p <= 0) continue; total += p; paid.Add((f, p)); }
            foreach (var (f, p) in paid) { int bp = (int)(p * 10000 / Math.Max(1, total)); if (bp > 0) stakes.Add(new Stake { Family = f, Bp = bp }); }
            return total - leadPaid;
        }

        /// <summary>Pays the owners of a business in proportion to their shares.</summary>
        void PayOwners(Account from, Family lead, List<Stake> partners, long amount, string memo, bool taxed)
        {
            long left = amount;
            foreach (var s in partners)
            {
                long part = amount * s.Bp / 10000; if (part <= 0 || s.Family.members.Count == 0) continue;
                if (taxed) PayOwner(from, s.Family, part, memo); else PayFamily(from, s.Family, part, memo);
                left -= part;
            }
            if (taxed) PayOwner(from, lead, left, memo); else PayFamily(from, lead, left, memo);
        }

        /// <summary>A family has ended: its shares go to its heir, or to the others. If it ran the business, the partner with the most takes over.</summary>
        Family PassOn(Family f, Family heir, Family lead, List<Stake> partners)
        {
            for (int i = partners.Count - 1; i >= 0; i--)
            {
                if (partners[i].Family != f) continue;
                var same = partners.Find(s => s.Family == heir);
                if (heir == null || heir == lead) partners.RemoveAt(i);
                else if (same != null) { same.Bp += partners[i].Bp; partners.RemoveAt(i); }
                else partners[i].Family = heir;
            }
            if (lead != f) return lead;
            if (heir != null) { partners.RemoveAll(s => s.Family == heir); return heir; }
            Stake next = null; foreach (var s in partners) if (s.Family.members.Count > 0 && (next == null || s.Bp > next.Bp)) next = s;
            if (next != null) partners.Remove(next);
            return next?.Family;
        }

        string With(List<Stake> partners) => partners.Count == 0 ? "" : ", with " + (partners.Count == 1 ? "the " + partners[0].Family.Surname + " family" : partners.Count + " other families") + " as " + (partners.Count == 1 ? "partner" : "partners");

        /// <summary>At the opening, the bigger businesses and the banks belong to several families of the class that owns them, as most real ones do.</summary>
        void InitPartners()
        {
            if (!PartnersOn) return;
            void Share(Family lead, List<Stake> stakes)
            {
                if (lead == null) return;
                var others = lead.Town.families.Where(f => f != lead && f.Origin == lead.Origin && f.members.Count > 0).OrderByDescending(f => f.Wealth).ThenBy(f => f.Number).Take(50).ToList();
                int n = Math.Min(Q.MaxPartners - 1, others.Count); if (n <= 0) return;
                for (int i = 0; i < n; i++) { int k = rng.Range(0, others.Count - 1); stakes.Add(new Stake { Family = others[k], Bp = 6000 / n }); others.RemoveAt(k); }
            }
            foreach (var t in towns) foreach (var f in t.firms) if (f.workers.Count >= Q.OpeningSharedFrom) Share(f.Owner, f.partners);
            foreach (var b in banks) Share(b.Owner, b.partners);
            foreach (var t in towns) CountStakes(t);
        }

        /// <summary>How many families have a share in a business, and how many people work in one that several families own.</summary>
        void CountStakes(Town t)
        {
            var owners = new HashSet<Family>(); long jobs = 0, shared = 0;
            foreach (var f in t.firms)
            {
                if (f.Owner != null) owners.Add(f.Owner); foreach (var s in f.partners) owners.Add(s.Family);
                jobs += f.workers.Count; if (f.partners.Count > 0) shared += f.workers.Count;
            }
            t.stakeBp = (int)(owners.Count * 10000L / Math.Max(1, t.families.Count)); t.sharedJobsBp = (int)(shared * 10000 / Math.Max(1, jobs));
        }

        void HashPartners(StringBuilder sb)
        {
            void Put(List<Stake> l) { foreach (var s in l) sb.Append(s.Family.Id).Append('.').Append(s.Bp).Append(' '); }
            foreach (var t in towns) foreach (var f in t.firms) Put(f.partners);
            foreach (var b in banks) Put(b.partners);
            foreach (var tr in traders) Put(tr.partners);
        }
    }
}
