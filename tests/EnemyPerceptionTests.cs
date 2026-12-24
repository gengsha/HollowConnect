using System;
using Hkmp.Game.Client.Entity;

internal static class EnemyPerceptionTests {
    internal static void Register(Action<string, Action> test) {
        void Expect(EntityType type, EnemyPerception expected, bool spawn = false, bool boss = false, string prefab = null) {
            var actual = EnemyPerceptionPolicy.For(type, spawn, boss, prefab);
            if (actual != expected) throw new Exception($"{type}: {actual}, expected {expected}");
        }
        test("enemy perception excludes bosses and inherited encounter authority", () => {
            foreach (EntityType type in Enum.GetValues(typeof(EntityType))) {
                Expect(type, EnemyPerception.Native, boss: true);
                if (BossDefeatSignals.IsBoss(type)) Expect(type, EnemyPerception.Native);
            }
        });
        test("enemy perception keeps progression triggers hazards and projectiles native", () => {
            foreach (var type in new[] { EntityType.CameraLockArea, EntityType.MantisThrone, EntityType.BattleGate,
                EntityType.CombatSpawner, EntityType.MantisPetraScythe, EntityType.OomaCore, EntityType.SoulOrb,
                EntityType.DynamicHazard, EntityType.GrubMimic, EntityType.Sibling, EntityType.GrimmkinSpawner,
                EntityType.SporgSpore, EntityType.ColosseumManager, (EntityType)int.MaxValue }) Expect(type, EnemyPerception.Native);
        });
        test("enemy perception distinguishes patrols traps and directed combat", () => {
            Expect(EntityType.Boofly, EnemyPerception.Activate);
            Expect(EntityType.FoolEater, EnemyPerception.Detect);
            foreach (var type in new[] { EntityType.Mosskin, EntityType.MantisWarrior, EntityType.Fungoon,
                EntityType.HiveSoldier, EntityType.Vengefly, EntityType.HuskSentry, EntityType.AspidHunter,
                EntityType.Deephunter, EntityType.Flukemon, EntityType.PrimalAspid, EntityType.LesserMawlek,
                EntityType.MantisPetra, EntityType.CrystalHunter }) Expect(type, EnemyPerception.Target);
        });
        test("enemy perception distinguishes overworld prefabs from summons and spawners", () => {
            Expect(EntityType.Folly, EnemyPerception.Target, prefab: "Mage Balloon");
            Expect(EntityType.Folly, EnemyPerception.Native, prefab: "Mage Balloon Spawner");
            Expect(EntityType.AspidHunter, EnemyPerception.Native, spawn: true);
            Expect(EntityType.CrystalHunter, EnemyPerception.Target, spawn: true);
        });
    }
}
