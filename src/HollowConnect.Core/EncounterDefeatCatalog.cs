using System;
using System.Collections.Generic;
using System.Linq;

namespace HollowConnect.Core;

public enum EncounterRecord { BossFlag, BossScene, DreamWarrior, BattleScene, Trial }

// Keys in the ledger are receipts, never arbitrary PlayerData or SceneData addresses.
// Preserve existing boolean keys verbatim so an older host history remains readable.
public sealed class EncounterDefeat {
    public readonly string Key, Scene, Target, OtherScene, Prerequisite, Reward;
    public readonly EncounterRecord Record;
    public bool IsArena => Record == EncounterRecord.BattleScene || Record == EncounterRecord.Trial;
    public bool IsPersistent => Record == EncounterRecord.BattleScene || Record == EncounterRecord.BossScene;

    internal EncounterDefeat(EncounterRecord record, string scene, string target, string otherScene = null,
        string prerequisite = null, string reward = null) {
        Record = record; Scene = scene; Target = target; OtherScene = otherScene;
        Prerequisite = prerequisite; Reward = reward;
        Key = IsPersistent ? PersistentKey(scene, target) :
            record == EncounterRecord.DreamWarrior ? ":warrior:" + target : target;
    }

    internal static string PersistentKey(string scene, string id) => ":battle:" + scene + "/" + id;
    public bool Owns(string scene) => Matches(Scene, scene) || OtherScene != null && Matches(OtherScene, scene);
    private static bool Matches(string room, string scene) => room == scene ||
        scene != null && scene.StartsWith(room + "_boss", StringComparison.Ordinal);
}

public static class EncounterDefeatCatalog {
    public static readonly IReadOnlyList<EncounterDefeat> All = Build().AsReadOnly();
    private static readonly Dictionary<string, EncounterDefeat> ByKey = All.ToDictionary(x => x.Key, StringComparer.Ordinal);
    private static readonly HashSet<string> NativeFields = new HashSet<string>(
        All.Where(x => !x.IsPersistent).Select(x => x.Target), StringComparer.Ordinal) {
        "colosseumBronzeOpened", "colosseumSilverOpened", "colosseumGoldOpened"
    };
    public static EncounterDefeat Find(string key) => key != null && ByKey.TryGetValue(key, out var entry) ? entry : null;
    public static bool PreservesPlayerData(string name) => NativeFields.Contains(name);
    public static bool PreservesPersistent(string scene, string id) =>
        ByKey.ContainsKey(EncounterDefeat.PersistentKey(scene, id));

    private static List<EncounterDefeat> Build() {
        var entries = new List<EncounterDefeat>();
        void Boss(string scene, params string[] flags) {
            foreach (var flag in flags) entries.Add(new EncounterDefeat(EncounterRecord.BossFlag, scene, flag));
        }
        void Guarded(string scene, string flag, string prerequisite, string otherScene = null) =>
            entries.Add(new EncounterDefeat(EncounterRecord.BossFlag, scene, flag, otherScene, prerequisite));
        void SavedBoss(string scene, string id = "Battle Scene", string prerequisite = null) =>
            entries.Add(new EncounterDefeat(EncounterRecord.BossScene, scene, id, prerequisite: prerequisite));
        void Battle(string scene, string id = "Battle Scene") =>
            entries.Add(new EncounterDefeat(EncounterRecord.BattleScene, scene, id));
        void Warrior(string scene, string key) => entries.Add(new EncounterDefeat(EncounterRecord.DreamWarrior, scene, key));

        // Story flags, journal flags and saved battle objects are independent evidence.
        // In particular one Watcher death cannot prove the Battle Control object finished.
        Boss("Crossroads_04", "killedBigFly", "giantFlyDefeated");
        SavedBoss("Crossroads_04");
        Boss("Crossroads_09", "mawlekDefeated");
        SavedBoss("Crossroads_09"); SavedBoss("Crossroads_09", "Mawlek Body");
        Boss("Crossroads_10", "killedFalseKnight", "falseKnightDefeated");
        Boss("Fungus1_20_v02", "giantBuzzerDefeated");
        Boss("Fungus1_29", "killedMegaMossCharger", "megaMossChargerDefeated");
        entries.Add(new EncounterDefeat(EncounterRecord.BossFlag, "Fungus1_04", "killedHornet", "Deepnest_East_Hornet"));
        Guarded("Fungus1_04", "hornet1Defeated", "hasDash");
        Guarded("Deepnest_East_Hornet", "hornetOutskirtsDefeated", "hasKingsBrand");
        Boss("Fungus2_15", "killedMantisLord", "defeatedMantisLords");
        Boss("Ruins1_24", "killedMageLord", "mageLordDefeated");
        Boss("Ruins2_03", "killedBlackKnight", "watcherChandelier");
        SavedBoss("Ruins2_03", "Battle Control");
        Boss("Ruins2_11", "collectorDefeated");
        Boss("Waterways_05", "killedDungDefender", "defeatedDungDefender", "dungDefenderEncounterReady");
        Boss("Waterways_12", "killedFlukeMother", "flukeMotherDefeated");
        Boss("Abyss_19", "killedInfectedKnight");
        Boss("Hive_05", "killedHiveKnight");
        Boss("Fungus3_23", "killedTraitorLord");
        Boss("Fungus3_archive_02", "defeatedMegaJelly");
        SavedBoss("Mines_18");
        Boss("Mines_18", "defeatedMegaBeamMiner");
        Guarded("Mines_32", "defeatedMegaBeamMiner2", "defeatedMegaBeamMiner");
        SavedBoss("Mines_32", prerequisite: "defeatedMegaBeamMiner"); SavedBoss("Deepnest_32");

        // A dream victory can refresh the idle remains in its *return* room, but
        // it must never pre-empt the live dream or stand in for the story boss.
        Guarded("Dream_01_False_Knight", "falseKnightDreamDefeated", "falseKnightDefeated");
        Guarded("Dream_02_Mage_Lord", "mageLordDreamDefeated", "mageLordDefeated");
        Guarded("Dream_03_Infected_Knight", "infectedKnightDreamDefeated", "killedInfectedKnight");
        Warrior("RestingGrounds_02", "xeroDefeated"); Warrior("Cliffs_02", "aladarSlugDefeated");
        Warrior("Fungus2_32", "elderHuDefeated"); Warrior("Fungus3_40", "mumCaterpillarDefeated");
        Warrior("Fungus1_35", "noEyesDefeated"); Warrior("Deepnest_40", "galienDefeated");
        Warrior("Deepnest_East_10", "markothDefeated");

        // Only permanent Battle Control items. No enemy bodies, palace guards,
        // temporary waves, NPC choices, fee flags or Godhome challenge records.
        Battle("Crossroads_08"); Battle("Crossroads_22"); Battle("Ruins1_05", "Battle Scene v2");
        Battle("Ruins2_09"); Battle("Waterways_13"); Battle("Fungus3_05"); Battle("Fungus3_10");
        Battle("Deepnest_33", "Battle Scene v2");
        entries.Add(new EncounterDefeat(EncounterRecord.Trial, "Room_Colosseum_Bronze", "colosseumBronzeCompleted", reward: "notch:colosseumBronze"));
        entries.Add(new EncounterDefeat(EncounterRecord.Trial, "Room_Colosseum_Silver", "colosseumSilverCompleted", reward: "ore:colosseumSilver"));
        entries.Add(new EncounterDefeat(EncounterRecord.Trial, "Room_Colosseum_Gold", "colosseumGoldCompleted"));
        return entries;
    }
}
