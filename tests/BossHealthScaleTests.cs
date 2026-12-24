using System;
using Newtonsoft.Json;
using Hkmp.Game.Client.Entity;

internal static class BossHealthScaleTests {
    internal static void Register(Action<string, Action> test) {
        test("boss balance default curve and bounded invalid configuration", () => {
            void Equal(double a, double b) { if (Math.Abs(a - b) > 1e-6) throw new Exception(a + " != " + b); }
            Equal(BossHealthScale.Multiplier(1, .6), 1);
            Equal(BossHealthScale.Multiplier(2, .6), 1.6);
            Equal(BossHealthScale.Multiplier(3, .6), 1.96);
            Equal(BossHealthScale.Multiplier(4, .6), 2.176);
            Equal(BossHealthScale.Multiplier(256, .6), 2.5);
            Equal(BossHealthScale.Multiplier(3, .8), 2.44);
            Equal(BossHealthScale.Multiplier(4, .5), 1.875);
            Equal(BossHealthScale.Multiplier(4, 1), 4);
            Equal(BossHealthScale.Multiplier(3, 2), 7);
            Equal(BossHealthScale.Multiplier(3, 0), 1);
            Equal(BossHealthScale.Multiplier(0, .6), 1);
            Equal(BossHealthScale.Multiplier(3, double.NaN), 1);
            Equal(BossHealthScale.Multiplier(3, double.PositiveInfinity), 1);
            Equal(BossHealthScale.Multiplier(int.MaxValue, 100), 10);
        });
        test("boss balance fractional poison and armor hits cannot round to permanent immunity", () => {
            foreach (var multiplier in new[] { 1.6, 1.96, 2.176, 10d }) {
                var budget = new BossDamageBudget(); var total = 0;
                for (var i = 0; i < 10000; i++) total += budget.Scale(1, multiplier);
                if (Math.Abs(total - 10000 / multiplier) >= 1) throw new Exception("fractional damage lost");
            }
        });
        test("boss balance count changes never create negative damage or accumulate a second multiplier", () => {
            var budget = new BossDamageBudget();
            if (budget.Scale(16, 1.6) != 10 || budget.Scale(16, 1.6) != 10 || budget.Scale(0, 1.6) != 0 ||
                budget.Scale(-1, 1.6) != -1 || budget.Scale(16, 1) != 16 || budget.Scale(16, 1.6) != 10 ||
                budget.Scale(16, double.NaN) != 16 || budget.Scale(int.MaxValue, 1) != int.MaxValue)
                throw new Exception("damage bound or disabled/solo passthrough failed");
        });
        test("ordinary health defaults and legacy factor migration are independent", () => {
            var fresh = new HollowConnect.Settings();
            if (fresh.BossHealthScaling || fresh.OrdinaryEnemyHealthScaling || fresh.BossExtraHealthPerPlayer != .6f || fresh.OrdinaryExtraHealthPerPlayer != .6f)
                throw new Exception("health defaults");
            var settings = JsonConvert.DeserializeObject<HollowConnect.Settings>(@"{""BossExtraHealthPerPlayer"":0.8,""OrdinaryEnemyHealthScaling"":true}");
            if (settings.OrdinaryExtraHealthPerPlayer != .8f) throw new Exception("legacy shared factor");
            settings.BossExtraHealthPerPlayer = .2f;
            if (settings.OrdinaryExtraHealthPerPlayer != .8f) throw new Exception("factor still linked");
            settings.OrdinaryExtraHealthPerPlayer = 0;
            var restored = JsonConvert.DeserializeObject<HollowConnect.Settings>(JsonConvert.SerializeObject(settings));
            if (restored.BossHealthScaling || !restored.OrdinaryEnemyHealthScaling || restored.BossExtraHealthPerPlayer != .2f || restored.OrdinaryExtraHealthPerPlayer != 0)
                throw new Exception("explicit zero or independent toggle lost");
        });
        test("ordinary health excludes boss bodies heads gates and hazards", () => {
            foreach (EntityType type in Enum.GetValues(typeof(EntityType)))
                if (BossDefeatSignals.IsBoss(type) && BossHealthScale.IsOrdinaryEnemy(type)) throw new Exception(type.ToString());
            foreach (var type in new[] { EntityType.FalseKnightHead, EntityType.BroodingMawlekHead, EntityType.DynamicHazard,
                EntityType.BattleGate, EntityType.SporgSpore, EntityType.CombatSpawner, EntityType.CrystalGuardianLaser })
                if (BossHealthScale.IsOrdinaryEnemy(type)) throw new Exception(type.ToString());
            foreach (var type in new[] { EntityType.Gruzzer, EntityType.WanderingHusk, EntityType.CrystalHunter, EntityType.PrimalAspid })
                if (!BossHealthScale.IsOrdinaryEnemy(type)) throw new Exception(type.ToString());
        });
        test("ordinary health welcome separates flags and preserves existing room bits", () => {
            foreach (var boss in new[] { false, true }) foreach (var child in new[] { false, true }) {
                var source = new HollowConnect.Message { Kind = HollowConnect.Kind.Welcome,
                    Value = 0xfbf | HollowConnect.Message.ScalingFlags(boss, child) };
                var packet = new Hkmp.Networking.Packet.Packet(); source.WriteData(packet);
                var target = new HollowConnect.Message(); target.ReadData(new Hkmp.Networking.Packet.Packet(packet.ToArray()));
                if (target.Value != (0xfbf | (boss ? 64 : 0) | (child ? 4096 : 0)) || target.ScalesOrdinaryEnemies != child)
                    throw new Exception("room flags");
            }
        });
        test("boss balance host configuration uses existing reliable welcome layout", () => {
            var source = new HollowConnect.Message { Kind = HollowConnect.Kind.Welcome, Value = 64 | 4096, X = .6f, Y = .2f };
            var packet = new Hkmp.Networking.Packet.Packet(); source.WriteData(packet);
            var target = new HollowConnect.Message(); target.ReadData(new Hkmp.Networking.Packet.Packet(packet.ToArray()));
            if (target.Kind != source.Kind || target.Value != source.Value || target.X != source.X || target.Y != source.Y || !target.IsReliable)
                throw new Exception("host settings not preserved");
        });
    }
}
