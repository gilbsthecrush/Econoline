using System;
using System.Collections.Generic;

namespace Econoline
{
    /// <summary>What kind of party owns an account.</summary>
    public enum AccountKind { Household, Firm, Till, Treasury, Nation, Trader, Player, Bank, Army }

    /// <summary>A cash balance with a single owner. Balances only change through <see cref="Ledger"/>.</summary>
    public sealed class Account
    {
        internal Account(int index, string id, AccountKind kind) { Index = index; Id = id; Kind = kind; }
        internal readonly int Index;
        public string Id { get; }
        public AccountKind Kind { get; }
        /// <summary>Cash in minor units. Never negative.</summary>
        public long Balance { get; internal set; }
        public override string ToString() => Id + " = " + Balance;
    }

    /// <summary>Thrown when money or goods would be created, destroyed or overdrawn outside a logged channel.</summary>
    public sealed class ConservationException : Exception
    {
        public ConservationException(string message) : base(message) { }
    }

    /// <summary>
    /// The single book of all money. Money moves only by <see cref="Transfer"/>; it enters only by
    /// <see cref="Issue"/> and leaves only by <see cref="Retire"/> (both logged). Sum of balances always equals <see cref="TotalIssued"/>.
    /// </summary>
    public sealed class Ledger
    {
        readonly List<Account> accounts = new List<Account>();
        readonly Dictionary<string, Account> byId = new Dictionary<string, Account>();
        readonly Dictionary<string, long> flowsToday = new Dictionary<string, long>();

        public IReadOnlyList<Account> Accounts => accounts;
        public long TotalIssued { get; private set; }
        /// <summary>Money moved today, by memo (e.g. "wage", "retail").</summary>
        public IReadOnlyDictionary<string, long> FlowsToday => flowsToday;
        public List<string> IssueLog { get; } = new List<string>();

        public Account Open(string id, AccountKind kind)
        {
            if (byId.ContainsKey(id)) throw new ArgumentException("Account already exists: " + id);
            var a = new Account(accounts.Count, id, kind);
            accounts.Add(a); byId[id] = a; return a;
        }

        public Account Find(string id) => byId.TryGetValue(id, out var a) ? a : null;

        /// <summary>Creates money. The only way the money supply grows; every call is logged.</summary>
        public void Issue(Account to, long amount, string reason)
        {
            if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount));
            if (amount == 0) return;
            to.Balance = checked(to.Balance + amount);
            TotalIssued = checked(TotalIssued + amount);
            if (IssueLog.Count < 100000) IssueLog.Add(reason + ": " + amount + " to " + to.Id);
        }

        /// <summary>
        /// Destroys money: the only way the money supply shrinks (a bank loan repaid retires the credit money its issue created).
        /// Every call is logged.
        /// </summary>
        public void Retire(Account from, long amount, string reason)
        {
            if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount));
            if (amount == 0) return;
            if (from.Balance < amount) throw new ConservationException("Retire overdraft: " + from.Id + " has " + from.Balance + ", tried to retire " + amount + " (" + reason + ")");
            from.Balance -= amount;
            TotalIssued -= amount; TotalRetired += amount;
            if (IssueLog.Count < 100000) IssueLog.Add("retired " + reason + ": " + amount + " from " + from.Id);
        }

        /// <summary>Money destroyed so far by <see cref="Retire"/>.</summary>
        public long TotalRetired { get; private set; }

        /// <summary>Moves cash between two owners. Throws if the payer cannot cover it.</summary>
        public void Transfer(Account from, Account to, long amount, string memo)
        {
            if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount), "Negative transfer " + memo);
            if (amount == 0 || from == to) return;
            if (from.Balance < amount) throw new ConservationException("Overdraft: " + from.Id + " has " + from.Balance + ", tried to pay " + amount + " (" + memo + ")");
            from.Balance -= amount;
            to.Balance = checked(to.Balance + amount);
            flowsToday[memo] = (flowsToday.TryGetValue(memo, out var v) ? v : 0) + amount;
        }

        internal void ResetFlows() => flowsToday.Clear();

        /// <summary>Recounts every balance. Returns null when money is conserved, else a description of the fault.</summary>
        public string Check()
        {
            long sum = 0;
            foreach (var a in accounts)
            {
                if (a.Balance < 0) return "Negative balance: " + a;
                sum = checked(sum + a.Balance);
            }
            return sum == TotalIssued ? null : "Money not conserved: balances " + sum + " vs issued " + TotalIssued;
        }

        public long TotalMoney() { long s = 0; foreach (var a in accounts) s += a.Balance; return s; }
    }

    /// <summary>Goods held by one owner, indexed by good.</summary>
    public sealed class Stockpile
    {
        internal Stockpile(string owner, int goods) { Owner = owner; units = new long[goods]; }
        internal readonly long[] units;
        public string Owner { get; }
        public long this[int good] => units[good];
    }

    /// <summary>
    /// The book of all goods. Goods appear only by <see cref="Produce"/>, vanish only by <see cref="Consume"/>,
    /// and otherwise move between stockpiles.
    /// </summary>
    public sealed class GoodsLedger
    {
        readonly int goods;
        readonly List<Stockpile> piles = new List<Stockpile>();
        internal readonly long[] Opening, Produced, Consumed;

        public GoodsLedger(int goodCount)
        {
            goods = goodCount; Opening = new long[goods]; Produced = new long[goods]; Consumed = new long[goods];
        }

        public IReadOnlyList<Stockpile> Piles => piles;

        public Stockpile Open(string owner) { var p = new Stockpile(owner, goods); piles.Add(p); return p; }

        internal void Seed(Stockpile p, int good, long qty)
        {
            if (qty < 0) throw new ArgumentOutOfRangeException(nameof(qty));
            p.units[good] += qty; Opening[good] += qty;
        }

        public void Move(Stockpile from, Stockpile to, int good, long qty)
        {
            if (qty < 0) throw new ArgumentOutOfRangeException(nameof(qty));
            if (qty == 0 || from == to) return;
            if (from.units[good] < qty) throw new ConservationException("Goods overdraft: " + from.Owner + " has " + from.units[good] + " of good #" + good + ", tried to move " + qty);
            from.units[good] -= qty; to.units[good] += qty;
        }

        public void Produce(Stockpile to, int good, long qty)
        {
            if (qty < 0) throw new ArgumentOutOfRangeException(nameof(qty));
            to.units[good] += qty; Produced[good] += qty;
        }

        public void Consume(Stockpile from, int good, long qty)
        {
            if (qty < 0) throw new ArgumentOutOfRangeException(nameof(qty));
            if (from.units[good] < qty) throw new ConservationException("Goods overdraft on consume: " + from.Owner);
            from.units[good] -= qty; Consumed[good] += qty;
        }

        public long Total(int good) { long s = 0; foreach (var p in piles) s += p.units[good]; return s; }
        /// <summary>Units of a good produced since the start.</summary>
        public long ProducedTotal(int good) => Produced[good];
        /// <summary>Units of a good consumed since the start.</summary>
        public long ConsumedTotal(int good) => Consumed[good];
        public long OpeningTotal(int good) => Opening[good];

        /// <summary>Returns null when every good balances: held = opening + produced - consumed.</summary>
        public string Check()
        {
            for (int g = 0; g < goods; g++)
            {
                long held = 0;
                foreach (var p in piles) { if (p.units[g] < 0) return "Negative stock of good #" + g + " at " + p.Owner; held += p.units[g]; }
                if (held != Opening[g] + Produced[g] - Consumed[g]) return "Good #" + g + " not conserved: held " + held + " vs " + (Opening[g] + Produced[g] - Consumed[g]);
            }
            return null;
        }
    }

    /// <summary>Small deterministic RNG (SplitMix64). Same seed, same sequence, on every platform.</summary>
    public sealed class Rng
    {
        ulong state;
        public Rng(ulong seed) { state = seed; }
        public ulong State => state;
        public ulong Next()
        {
            ulong z = state += 0x9E3779B97F4A7C15UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }
        /// <summary>Uniform integer in [min, max] inclusive.</summary>
        public int Range(int min, int max) => max <= min ? min : min + (int)(Next() % (ulong)(max - min + 1));
        /// <summary>Uniform integer in 0..9999.</summary>
        public int Bp() => (int)(Next() % 10000UL);
        /// <summary>True with probability bp/10000.</summary>
        public bool Chance(long bp) => bp > 0 && (bp >= 10000 || (long)(Next() % 10000UL) < bp);
        /// <summary>True with probability ppm/1,000,000.</summary>
        public bool ChancePpm(long ppm) => ppm > 0 && (ppm >= 1000000 || (long)(Next() % 1000000UL) < ppm);
        /// <summary>Triangular draw around <paramref name="mean"/>: mean x (1 +/- spreadBp), never negative.</summary>
        public int Trait(int mean, int spreadBp) { long d = (long)(Bp() + Bp() - 9999); return (int)System.Math.Max(0, mean + (long)mean * spreadBp / 10000 * d / 10000); }
        /// <summary>Picks a random element.</summary>
        public T Pick<T>(System.Collections.Generic.IReadOnlyList<T> list) => list[Range(0, list.Count - 1)];
    }
}
