using System;
using System.Collections.Generic;
using System.Linq;
using Econoline;
using Xunit;

namespace Econoline.Tests
{
    /// <summary>Separate currencies: exchange, fixed rates, accounts in each money (settings.currencies).</summary>
    public class CurrencyTests
    {
        static WorldDefinition BorderWar() => TestWorlds.Plain(WorldJson.Load(System.IO.Path.Combine(ParallelTests.Root(), "samples", "border-war", "world.json")));

        static World Build(Action<WorldDefinition> setup = null, ulong seed = 3)
        {
            var d = BorderWar(); d.Events.Clear(); d.Settings.Currencies = new CurrencySettingsDefinition(); setup?.Invoke(d);
            var errors = WorldJson.Validate(d); Assert.True(errors.Count == 0, string.Join("\n", errors));
            return World.FromDefinition(d, seed);
        }

        [Fact]
        public void A_world_without_the_module_is_unchanged_by_it()
        {
            var without = TestWorlds.Build(); without.Run(120);
            var off = TestWorlds.Build(d => d.Settings.Currencies = new CurrencySettingsDefinition { Enabled = false }); off.Run(120);
            Assert.Equal(without.StateHash(), off.StateHash());
            Assert.Empty(without.Currencies);
        }

        [Fact]
        public void Money_is_conserved_in_every_currency_and_threads_do_not_matter()
        {
            World Run(int threads) { var w = Build(); w.Parallelism = threads; w.Run(200); return w; }
            var one = Run(1); var many = Run(8);
            Assert.Equal(one.StateHash(), many.StateHash());
            Assert.Equal(3, one.Currencies.Count);
            Assert.Null(one.Ledger.Check()); Assert.Null(one.LastConservationError);
            Assert.Contains(one.Ledger.FlowsToday.Keys, k => k == "import");
        }

        [Fact]
        public void Everyone_holds_the_money_of_the_place_they_are_in()
        {
            var w = Build(); w.Run(360);
            foreach (var t in w.Towns)
            {
                int c = t.Treasury.Currency;
                Assert.All(t.Families, f => Assert.Equal(c, f.Wallet.Currency));
                Assert.All(t.Firms, f => Assert.Equal(c, f.Cash.Currency));
            }
            Assert.All(w.Traders.Where(x => !x.OnRoad), x => Assert.Equal(x.Location.Treasury.Currency, x.Cash.Currency));
            Assert.Contains(w.Currencies, c => Math.Abs(w.ValueOf(c) - 100) > 0.5);
        }

        [Fact]
        public void Nations_with_the_same_currency_id_share_it()
        {
            var w = Build(d => { d.Nations[0].Currency = "joint"; d.Nations[1].Currency = "joint"; });
            Assert.Equal(2, w.Currencies.Count);
            Assert.Same(w.CurrencyOf(w.Nations[0]), w.CurrencyOf(w.Nations[1]));
            w.Run(60); Assert.Null(w.Ledger.Check());
        }

        [Fact]
        public void A_fixed_rate_holds_while_reserves_last_and_then_breaks()
        {
            World Run(int reserves)
            {
                var w = Build(d =>
                {
                    d.Nations[1].PegTo = d.Nations[0].Id; d.Settings.Currencies.ReservesBp = reserves;
                    d.Events.Add(new EventDefinition { Day = 30, Type = "stimulus", Nation = d.Nations[1].Id, Amount = 100000 }); // a flood of new money
                });
                w.Run(400); return w;
            }
            var rich = Run(1000000); var poor = Run(50);
            var held = rich.CurrencyOf(rich.Nations[1]);
            Assert.NotNull(held.PegTo); Assert.Equal(0, held.Devaluations);
            var broke = poor.CurrencyOf(poor.Nations[1]);
            Assert.Null(broke.PegTo); Assert.Equal(1, broke.Devaluations);
            Assert.Contains(poor.News, n => n.Kind == "currency" && n.Text.Contains("gives up its fixed rate") && n.Cause != null);
            // left to the market, money that buys a good deal less at home is worth less abroad too
            Assert.True(poor.ValueOf(broke) < 97, poor.ValueOf(broke).ToString());
            Assert.Null(rich.Ledger.Check()); Assert.Null(poor.Ledger.Check());
        }

        [Fact]
        public void An_order_can_fix_and_free_the_rate()
        {
            var w = Build(); w.Run(30); string a = w.Nations[0].Id, b = w.Nations[1].Id;
            w.Enact(new EventDefinition { Type = "exchangeRate", Nation = b, To = a, Goal = "peg", Bp = 8000 }); w.Run(2);
            Assert.Same(w.CurrencyOf(w.Nations[0]), w.CurrencyOf(w.Nations[1]).PegTo);
            w.Enact(new EventDefinition { Type = "exchangeRate", Nation = b, Goal = "float" }); w.Run(2);
            Assert.Null(w.CurrencyOf(w.Nations[1]).PegTo);
        }

        [Fact]
        public void Bad_settings_are_explained()
        {
            List<string> Errors(Action<WorldDefinition> setup) { var d = BorderWar(); d.Settings.Currencies = new CurrencySettingsDefinition(); setup(d); return WorldJson.Validate(d); }
            Assert.Contains(Errors(d => d.Nations[0].PegTo = "nowhere"), e => e.Contains("nowhere"));
            Assert.Contains(Errors(d => d.Nations[0].PegTo = d.Nations[0].Id), e => e.Contains("own currency"));
            Assert.Contains(Errors(d => d.Settings.Currencies.MarketDepthBp = 0), e => e.Contains("marketDepthBp"));
            Assert.Contains(Errors(d => { d.Settings.Currencies = null; d.Events.Add(new EventDefinition { Day = 1, Type = "exchangeRate", Nation = d.Nations[0].Id, Goal = "float" }); }), e => e.Contains("currencies module"));
        }

        [Fact]
        public void A_player_changes_money_before_shopping_abroad()
        {
            var w = Build(); var me = w.OpenHolder("me", 1000000); string home = w.Nations[0].Towns[0].Id, abroad = w.Nations[1].Towns[0].Id, good = w.Goods[0].Id;
            w.Run(1); w.Buy(home, good, 1, me);
            Assert.Throws<InvalidOperationException>(() => w.Buy(abroad, good, 1, me));
            w.ChangeMoney(me, w.Nations[1].Id); w.Buy(abroad, good, 1, me);
            Assert.Null(w.Ledger.Check());
        }
    }
}
