namespace Hkmp.Game.Client.Entity;

// Cumulative permissions: activating a patrol must not also let a remote
// player trigger its unrelated interactions or redirect its movement.
internal enum EnemyPerception { Native, Activate, Detect, Target }

internal static class EnemyPerceptionPolicy {
    internal static EnemyPerception For(EntityType type, bool spawned, bool bossScope, string prefab) {
        if (bossScope) return EnemyPerception.Native;
        // Preserve the established behaviour of the original shared families,
        // including their existing dynamic variants.
        if (type is EntityType.WanderingHusk or EntityType.HuskBully or EntityType.HuskHornhead or
            EntityType.LeapingHusk or EntityType.HuskWarrior or EntityType.MantisWarrior or EntityType.MantisYouth or
            EntityType.HuskMiner or EntityType.CrystallisedHusk or EntityType.CrystalHunter or EntityType.CrystalCrawler or
            EntityType.CrystalTurret or EntityType.Shardmite or EntityType.Glimback) return EnemyPerception.Target;
        // A summon can reuse an overworld prefab but belongs to its encounter.
        if (spawned || prefab == "Mage Balloon Spawner") return EnemyPerception.Native;
        return type switch {
            // Fixed patrols / contact damage. No new player tags or aim reads.
            EntityType.Crawlid or EntityType.Tiktik or EntityType.Gruzzer or EntityType.Durandoo or
            EntityType.Duranda or EntityType.Ambloom or EntityType.Uoma or EntityType.ShadowCreeper or
            EntityType.Boofly => EnemyPerception.Activate,

            // Fixed traps and hiding creatures use their own native volume.
            EntityType.FoolEater or EntityType.Mosscreep or EntityType.Hwurmp => EnemyPerception.Detect,

            // Walkers, sentries and melee ambushes.
            EntityType.HuskGuard or EntityType.Baldur or EntityType.Mosskin or EntityType.VolatileMosskin or
            EntityType.MossCharger or EntityType.MossKnight or EntityType.FungifiedHusk or EntityType.Shrumeling or
            EntityType.ShrumalWarrior or EntityType.ShrumalOgre or EntityType.HuskSentry or EntityType.HeavySentry or
            EntityType.GreatHuskSentry or EntityType.HuskDandy or EntityType.CowardlyHusk or EntityType.GluttonousHusk or
            EntityType.Mistake or EntityType.Pilflip or EntityType.Flukemon or EntityType.Flukemunga or
            EntityType.ViolentHusk or EntityType.Dirtcarver or EntityType.CorpseCreeper or EntityType.Deepling or
            EntityType.StalkingDevout or EntityType.LesserMawlek or EntityType.Hopper or EntityType.GreatHopper or
            EntityType.HuskHive or EntityType.Loodle or EntityType.MantisTraitor => EnemyPerception.Target,

            // Flying pursuit and diving attacks.
            EntityType.Vengefly or EntityType.AspidMother or EntityType.Mossfly or EntityType.Squit or
            EntityType.Fungling or EntityType.WingedSentry or EntityType.Folly or EntityType.Belfly or
            EntityType.Flukefey or EntityType.FuriousVengefly or EntityType.VolatileGruzzer or EntityType.CarverHatcher or
            EntityType.LittleWeaver or EntityType.InfectedBalloon or EntityType.HiveSoldier or
            EntityType.HiveGuardian => EnemyPerception.Target,

            // Ranged attackers, not their projectiles, spawners or death effects.
            EntityType.AspidHunter or EntityType.Obble or EntityType.Gulka or EntityType.Fungoon or EntityType.Sporg or
            EntityType.LanceSentry or EntityType.SoulTwister or EntityType.SlobberingHusk or EntityType.Deephunter or
            EntityType.Mawlurk or EntityType.PrimalAspid or EntityType.SpinyHusk or EntityType.MantisPetra => EnemyPerception.Target,
            _ => EnemyPerception.Native
        };
    }
}
