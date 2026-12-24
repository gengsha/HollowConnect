using System;

namespace Hkmp.Game.Client.Entity;

// Pure arithmetic shared by the runtime and focused boundary checks.
internal static class BossHealthScale {
    // A HealthManager alone is not an enemy: destructible attacks, gates,
    // phase props and encounter controllers can have one too. Opt in by body.
    internal static bool IsOrdinaryEnemy(EntityType type) => type is
        EntityType.Crawlid or EntityType.Tiktik or EntityType.Vengefly or EntityType.WanderingHusk or
        EntityType.HuskBully or EntityType.HuskHornhead or EntityType.Gruzzer or EntityType.AspidHunter or
        EntityType.HuskGuard or EntityType.LeapingHusk or EntityType.AspidMother or EntityType.HuskWarrior or
        EntityType.Baldur or EntityType.ElderBaldur or EntityType.Mosscreep or EntityType.Mossfly or
        EntityType.Mosskin or EntityType.VolatileMosskin or EntityType.FoolEater or EntityType.Squit or
        EntityType.Obble or EntityType.Gulka or EntityType.Durandoo or EntityType.Duranda or EntityType.MossCharger or
        EntityType.MossKnight or EntityType.Aluba or EntityType.Uoma or EntityType.Ooma or EntityType.Ambloom or
        EntityType.Fungling or EntityType.Fungoon or EntityType.Sporg or EntityType.FungifiedHusk or EntityType.Shrumeling or
        EntityType.ShrumalWarrior or EntityType.ShrumalOgre or EntityType.MantisYouth or EntityType.MantisWarrior or
        EntityType.HuskSentry or EntityType.HeavySentry or EntityType.WingedSentry or EntityType.LanceSentry or
        EntityType.Mistake or EntityType.Folly or EntityType.SoulTwister or EntityType.HuskDandy or EntityType.CowardlyHusk or
        EntityType.GluttonousHusk or EntityType.GorgeousHusk or EntityType.GreatHuskSentry or EntityType.Belfly or
        EntityType.Pilflip or EntityType.Hwurmp or EntityType.HwurmpChild or EntityType.Bluggsac or EntityType.Flukefey or
        EntityType.Flukemon or EntityType.FlukemonBot or EntityType.FlukemonTop or EntityType.Shardmite or EntityType.Glimback or
        EntityType.CrystalHunter or EntityType.CrystalCrawler or EntityType.CrystalTurret or EntityType.HuskMiner or
        EntityType.CrystallisedHusk or EntityType.FuriousVengefly or EntityType.VolatileGruzzer or EntityType.ViolentHusk or
        EntityType.SlobberingHusk or EntityType.Dirtcarver or EntityType.CarverHatcher or EntityType.CorpseCreeper or
        EntityType.Deepling or EntityType.Deephunter or EntityType.LittleWeaver or EntityType.StalkingDevout or
        EntityType.ShadowCreeper or EntityType.LesserMawlek or EntityType.Mawlurk or EntityType.InfectedBalloon or
        EntityType.Boofly or EntityType.PrimalAspid or EntityType.Hopper or EntityType.GreatHopper or EntityType.GrubMimic or
        EntityType.Hiveling or EntityType.HiveSoldier or EntityType.HiveGuardian or EntityType.HuskHive or EntityType.SpinyHusk or
        EntityType.Loodle or EntityType.MantisPetra or EntityType.MantisTraitor or EntityType.SharpBaldur or EntityType.ArmouredSquit or
        EntityType.BattleObble or EntityType.ShieldedFool or EntityType.SturdyFool or EntityType.WingedFool or EntityType.HeavyFool or
        EntityType.VoltTwister or EntityType.Wingmould or EntityType.Kingsmould or EntityType.Sibling or EntityType.Zoteling or
        EntityType.VolatileZoteling or EntityType.GrimmkinNovice or EntityType.GrimmkinMaster or EntityType.GrimmkinNightmare or
        EntityType.HiveKnightBee or EntityType.Flukemunga or EntityType.TurretZoteling or EntityType.LankyZoteling or
        EntityType.HeadOfZote or EntityType.FlukeZoteling or EntityType.HeavyZoteling or EntityType.ColosseumMawlek or
        EntityType.ColosseumMawlekHead;

    internal static double Multiplier(int players, double parameter) {
        if (double.IsNaN(parameter) || double.IsInfinity(parameter)) return 1;
        parameter = System.Math.Round(System.Math.Max(0, System.Math.Min(4, parameter)), 6);
        var total = 1d; var term = parameter;
        for (var i = 1; i < System.Math.Min(256, players); i++) {
            total += term;
            if (total >= 10) return 10;
            term *= parameter;
        }
        return total;
    }
}

internal sealed class BossDamageBudget {
    private double remainder;
    internal int Scale(int damage, double multiplier) {
        if (damage <= 0) return damage;
        if (double.IsNaN(multiplier) || double.IsInfinity(multiplier) || multiplier <= 1) { remainder = 0; return damage; }
        var exact = damage / System.Math.Min(10, multiplier) + remainder;
        var result = (int)System.Math.Floor(exact + 1e-9);
        remainder = System.Math.Max(0, exact - result);
        return result;
    }
}
