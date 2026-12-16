using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Econoline
{
    // Education and technology. Schools are as good as their staffing; young people decide whether to study on, by what it costs them and
    // what it should earn them; people out of work can retrain. Every business has its own know-how: it improves by research, copies better
    // practice it can see, and takes it along when somebody leaves to start up alone.
    public sealed partial class World
    {
        KnowledgeSettingsDefinition K => S.Knowledge;
        /// <summary>Whether education and technology are simulated (<c>settings.knowledge</c>).</summary>
        public bool KnowledgeOn => S.Knowledge != null && S.Knowledge.Enabled;

        void InitKnowledge()
        {
            if (!KnowledgeOn) return;
            int n = 0; foreach (var r in recipes.Values) r.slot = n++;
            foreach (var t in towns)
            {
                t.practice = new long[n]; t.bestPractice = new long[n]; t.heardPractice = new long[n]; t.collegeFeeBp = K.CollegeFeeBp;
                for (int i = 0; i < n; i++) t.practice[i] = t.bestPractice[i] = t.heardPractice[i] = 10000;
                foreach (var f in t.families) foreach (var p in f.members)
                        if (p.AgeYears >= S.AdultAge + K.CollegeYears && rng.Chance((long)K.OpeningGraduatesBp * p.SkillBp / 10000)) p.Graduate = true;
            }
        }

        /// <summary>At the opening firms differ in how well they work, as real ones do. Called before they plan their first day.</summary>
        void OpeningKnowHow(Firm f) { if (KnowledgeOn && f.Recipe != null) f.KnowHowBp = Math.Max(5000, rng.Trait(10000, K.OpeningSpreadBp)); }

        /// <summary>A new business starts with the usual practice in town, or with what its founders learnt where they worked before.</summary>
        void FoundersKnowHow(Firm f, Family founder)
        {
            if (!KnowledgeOn || f.Recipe == null || f.Town.practice == null) return;
            long know = f.Town.practice[f.Recipe.slot];
            if (founder != null) foreach (var p in founder.members)
                {
                    if (p.Employer != null && p.Employer.Recipe == f.Recipe) know = Math.Max(know, p.Employer.KnowHowBp);
                    else if (p.knows == f.Recipe) know = Math.Max(know, p.knowsBp);
                }
            f.KnowHowBp = (int)know;
        }

        // ---------------------------------------------------------------- education

        /// <summary>What a child learns in a month at school: teachers are part of the public staff, and more children to a teacher learn somewhat less.</summary>
        int SchoolMonth(Town t) => KnowledgeOn ? (int)((long)S.EducationSkillPerYearBp * (5000 + t.schoolBp / 2) / 120000) : S.EducationSkillPerYearBp / 12;

        long CollegeFeePerMonth(Town t) => DailyWage(t.Wage) * 30 * t.collegeFeeBp / 10000;

        /// <summary>
        /// Somebody has come of age: study on, or look for work? Studying costs the fees and the pay they could have had, and should raise their
        /// pay for the rest of their working life, more for those who learn easily. The family must be able to carry it.
        /// </summary>
        bool StudiesOn(Person p, Town t)
        {
            if (K.CollegeYears <= 0) return false;
            var f = p.Family; long fee = CollegeFeePerMonth(t) * 12, year = DailyWage(t.Wage) * 360 * (10000 - t.IncomeTaxBp) / 10000 * (10000 - t.UnemploymentBp) / 10000;
            // can they live on what the others bring in, with savings making up the rest?
            long spare = (f.ExpectedIncome - f.needSpendEma) * 360 * K.CollegeYears + f.Wealth * 2 / 3;
            if (spare < fee * K.CollegeYears) return false;
            long rate = Math.Max(100, LongRate(BankOf(t)) + f.RiskAversionBp / 20); // what the money could earn, and two or three points more the less they like a risk
            double r = rate / 10000.0, years = S.RetirementAge - S.AdultAge - K.CollegeYears, annuity = (1 - Math.Pow(1 + r, -years)) / r * Math.Pow(1 + r, -K.CollegeYears);
            double cost = (double)(year + fee) * K.CollegeYears * (1 - r * K.CollegeYears / 2), gain = year * (K.CollegeSkillPerYearBp / 10000.0) * K.CollegeYears * Math.Min(2.0, p.SkillBp / 10000.0) * annuity;
            return gain > cost;
        }

        /// <summary>A month at college.</summary>
        void Study(Person p, Town t)
        {
            var f = p.Family; long month = CollegeFeePerMonth(t), fee = p.feesDue + month;
            if (f.Cash < fee && fee <= month * 3) { p.feesDue = fee; fee = 0; } // a college waits a while for its money
            else p.feesDue = 0;
            if (f.Cash < fee) { p.studyMonths = 0; p.WantsWork = true; p.DroppedOut = true; t.droppedOut++; return; }
            if (fee > 0) { Ledger.Transfer(f.Wallet, t.Treasury, fee, "college fee"); f.spentToday += fee; }
            p.SkillBp += (int)((long)K.CollegeSkillPerYearBp * p.SkillBp / 120000);
            if (--p.studyMonths > 0) return;
            p.Graduate = true; p.WantsWork = true; t.graduated++;
            p.ReservationWage = Math.Max(t.MinWage, t.Wage);
        }

        /// <summary>A course for somebody out of work for months: it keeps their skills alive and adds to them, if they can pay for it.</summary>
        bool Retrain(Person p, Town t)
        {
            if (K.RetrainPerMonthBp <= 0 || p.UnemployedDays < 90) return false;
            long fee = CollegeFeePerMonth(t); var f = p.Family;
            if (f.Wealth < f.needSpendEma * 60 + fee * 6 || f.Cash < fee || !rng.Chance(K.RetrainPerMonthBp)) return false;
            if (fee > 0) { Ledger.Transfer(f.Wallet, t.Treasury, fee, "college fee"); f.spentToday += fee; }
            p.SkillBp += (int)((long)K.CollegeSkillPerYearBp * p.SkillBp / 120000); t.retrained++;
            return true;
        }

        // ---------------------------------------------------------------- technology

        void KnowledgeMonth()
        {
            EachTown(Practice);
            foreach (var t in towns) Array.Copy(t.bestPractice, t.heardPractice, t.bestPractice.Length);
            // word travels with the goods: what is done in the towns a road or a sea lane leads to can be copied too
            foreach (var r in routes)
                if (!r.Closed(Day)) for (int i = 0; i < r.A.bestPractice.Length; i++)
                    {
                        r.A.heardPractice[i] = Math.Max(r.A.heardPractice[i], r.B.bestPractice[i]);
                        r.B.heardPractice[i] = Math.Max(r.B.heardPractice[i], r.A.bestPractice[i]);
                    }
            EachTown(t => { foreach (var f in t.firms) if (f.Open && f.Kind == FirmKind.Producer) Improve(f); });
            foreach (var t in towns)
            {
                int b = t.schoolBp < 6000 ? 1 : 0;
                if (b > t.mood.Schools) Say(t.Nation, t, "schools", "Schools in " + t.Name + " are short of teachers: " + Near(t.schoolBp) + " of what the children need.", With("the town employs " + t.Public.workers.Count + (t.Public.workers.Count == 1 ? " person" : " people") + " in all its services", Root(t, "demand", "taxes")));
                t.mood.Schools = t.schoolBp > 7500 ? 0 : Math.Max(b, t.mood.Schools);
                foreach (var f in t.breakthroughs)
                    Say(t.Nation, t, "invention", f.Name + " in " + t.Name + " found a much better way to make " + f.Recipe.MainOutput.Name.ToLowerInvariant() + ".", f.researchBp >= 100 ? Near(f.researchBp) + " of its work goes into research" : "a lucky idea on the shop floor");
                t.breakthroughs.Clear();
            }
        }

        /// <summary>How well each kind of work is done in a town, and how its schools are staffed.</summary>
        void Practice(Town t)
        {
            var workers = new long[t.practice.Length]; var sum = new long[t.practice.Length];
            for (int i = 0; i < t.bestPractice.Length; i++) t.bestPractice[i] = 0;
            foreach (var f in t.firms)
            {
                if (!f.Open || f.Kind != FirmKind.Producer || f.workers.Count == 0) continue;
                int i = f.Recipe.slot; workers[i] += f.workers.Count; sum[i] += (long)f.KnowHowBp * f.workers.Count; t.bestPractice[i] = Math.Max(t.bestPractice[i], f.KnowHowBp);
            }
            long all = 0, people = 0;
            for (int i = 0; i < sum.Length; i++)
            {
                if (workers[i] > 0) { t.practice[i] = sum[i] / workers[i]; all += sum[i]; people += workers[i]; }
                t.bestPractice[i] = Math.Max(t.bestPractice[i], t.practice[i]); // a craft nobody practises any more is not forgotten at once
            }
            if (people > 0) t.knowHowBp = all / people;
            int pupils = 0, adults = 0, graduates = 0, students = 0;
            foreach (var f in t.families) foreach (var p in f.members)
                {
                    int age = p.AgeYears;
                    if (age >= S.SchoolStartAge && age < S.SchoolEndAge) pupils++;
                    else if (age >= S.AdultAge) { adults++; if (p.Graduate) graduates++; if (p.studyMonths > 0) students++; }
                }
            t.graduatesBp = adults == 0 ? 0 : graduates * 10000 / adults; t.students = students;
            long places = (long)t.Public.workers.Count * K.TeacherShareBp / 10000 * K.PupilsPerTeacher;
            int now = pupils == 0 ? 10000 : (int)Math.Min(12000, places * 10000 / pupils);
            t.schoolBp = Day <= 30 ? now : (t.schoolBp * 3 + now) / 4;
        }

        /// <summary>A month of a business getting better at what it does: what its research finds, and what it picks up from others.</summary>
        void Improve(Firm f)
        {
            var t = f.Town; int n = f.workers.Count; if (n == 0) return;
            // research is paid for out of profit: about 2% of the work at a healthy margin (what rich countries spend), none at a loss
            long margin = f.revenueEma <= 0 ? 0 : f.profitEma * 10000 / f.revenueEma;
            long want = n < K.ResearchMinWorkers || margin <= 0 || f.Cash.Balance < f.wageBillEma * 30 ? 0 : Math.Min(K.ResearchBp * 3L, K.ResearchBp * margin / 1000);
            if (t.researchSupportBp > 0 && n >= K.ResearchMinWorkers)
            {
                // the state carries part of the cost, so the same money buys more of it
                want = want * 10000 / Math.Max(2000, 10000 - t.researchSupportBp);
                long grant = f.wageBillEma * 30 * f.researchBp / 10000 * t.researchSupportBp / 10000;
                if (grant > 0 && t.Treasury.Balance > grant * 4) { Ledger.Transfer(t.Treasury, f.Cash, grant, "research grant"); t.publicPayToday += grant; }
            }
            f.researchBp = (int)((f.researchBp * 3L + want) / 4);
            long skill = 0; int graduates = 0; foreach (var w in f.workers) { skill += w.SkillBp; if (w.Graduate) graduates++; }
            long talent = skill / n * (5000 + 15000L * graduates / n) / 10000; // graduates are about a third of a rich country's workers: there this comes to 10,000
            if (f.researchBp > 0 && rng.Chance(K.IdeasPerYearBp * f.researchBp / Math.Max(1, K.ResearchBp) * talent / 10000 / 12))
            {
                long step = rng.Range(K.IdeaGainBp / 2, K.IdeaGainBp * 3 / 2);
                if (rng.Chance(K.BreakthroughBp)) { step *= 5; t.breakthroughs.Add(f); }
                f.KnowHowBp += (int)(f.KnowHowBp * step / 10000); f.ideas++;
            }
            // better ways of working spread: fast within a town, half as fast from the towns it trades with
            long near = t.bestPractice[f.Recipe.slot], far = t.heardPractice[f.Recipe.slot], gap = Math.Max(near - f.KnowHowBp, (far - f.KnowHowBp) / 2);
            if (gap > 0) f.learnCarry += gap * K.DiffusionPerYearBp / 12 * Math.Min(15000, skill / n) / 10000;
            f.KnowHowBp += (int)(f.learnCarry / 10000); f.learnCarry %= 10000;
        }

        void HashKnowledge(StringBuilder sb)
        {
            foreach (var t in towns)
            {
                sb.Append(t.schoolBp).Append('.').Append(t.collegeFeeBp).Append('.').Append(t.researchSupportBp);
                foreach (var x in t.practice) sb.Append('.').Append(x);
                foreach (var f in t.firms) sb.Append(f.KnowHowBp).Append('.').Append(f.researchBp).Append('.').Append(f.learnCarry).Append(' ');
                foreach (var f in t.families) foreach (var p in f.members) if (p.studyMonths > 0 || p.Graduate) sb.Append(p.Id).Append(p.feesDue).Append('.').Append(p.studyMonths).Append(p.Graduate ? 'g' : 's');
            }
        }
    }
}
