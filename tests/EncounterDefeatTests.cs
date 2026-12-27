using System;
using System.Collections.Generic;
using System.Linq;
using Hkmp.Game.Client.Entity;
using Hkmp.Networking.Packet;
using HollowConnect;
using HollowConnect.Core;
using HollowConnect.Localization;

internal static class EncounterDefeatTests {
    private static void Check(bool ok, string detail) { if (!ok) throw new Exception(detail); }
    internal static void Register(Action<string, Action> test) {
        test("encounter host switches survive Welcome and respect the progress master switch", () => {
            var settings = Newtonsoft.Json.JsonConvert.DeserializeObject<Settings>("{}");
            Check(settings.ShareBossDefeats && settings.ShareArenaDefeats, "old settings");
            for (var mask = 0; mask < 8; mask++) {
                var shared = (mask & 1) != 0; var boss = (mask & 2) != 0; var arena = (mask & 4) != 0;
                var sent = new Message { Kind = Kind.Welcome, Value = (shared ? 8191 : 8190) | Message.EncounterFlags(boss, arena) };
                var packet = new Packet(); sent.WriteData(packet);
                var m = new Message(); m.ReadData(new Packet(packet.ToArray()));
                Check(m.SharesBossDefeats == (shared && boss) && m.SharesArenaDefeats == (shared && arena) &&
                    m.ScalesOrdinaryEnemies && (m.Value & 8190) == 8190, "welcome bits " + mask);
                foreach (var source in EncounterDefeatCatalog.All)
                    Check(ProgressCatalog.CanShare(source.Key, shared, false, boss, arena) == (shared && (source.IsArena ? arena : boss)), source.Key);
                Check(ProgressCatalog.CanShare("hasDash", shared, false, boss, arena) == shared, "dash");
            }
            foreach (var option in new[] { CoopMod.BossDefeatsOption, CoopMod.ArenaDefeatsOption })
                Check(CoopMod.IsRoomSetting(option) && Translation.Get(option, "EN") != option && Translation.Get(option, "JA") != option, option);
        });
        test("encounter receipts survive old slot copies and reject invented targets", () => {
            var slot = new DeathStatistics();
            foreach (var source in EncounterDefeatCatalog.All) {
                Check(source.Key.Length <= 128 && source.Target.Length != 0 && source.Scene.Length != 0 &&
                    ProgressCatalog.Limits[source.Key] == 1 && !ProgressCatalog.IsPickup(source.Key), source.Key);
                if (source.Prerequisite != null) Check(typeof(PlayerData).GetField(source.Prerequisite)?.FieldType == typeof(bool), source.Prerequisite);
                slot.SharedProgress.Add(source.Key, 1);
            }
            var copy = slot.Copy(); var ledger = new ProgressLedger(); ledger.Import(copy.SharedProgress);
            Check(ledger.Values.Count == EncounterDefeatCatalog.All.Count, "lost keys");
            foreach (var key in new[] { "killedInfectedKnight", "infectedKnightDreamDefeated", "mageLordDefeated", "dungDefenderEncounterReady",
                "colosseumGoldCompleted", ":battle:Ruins1_05/Battle Scene v2", ":battle:Ruins2_03/Battle Control" })
                Check(ledger.Get(key) == 1 && !ledger.Merge(key, 1) && !ledger.Merge(key, 2), key);
            foreach (var key in new[] { "infectedKnightDefeated", "xeroDefeated", "colosseumGoldOpened", "bossDoorStateTier5", "clothKilled",
                "defeatedNightmareGrimm", "ggCinematicEnding", ":battle:White_Palace_20/Battle Scene", ":battle:Ruins1_05/Battle Scene",
                ":battle:Ruins1_05/Heart Piece", ":warrior:guardiansDefeated", "whiteDefenderDefeats", "greyPrinceDefeated" })
                Check(!ledger.Merge(key, 1), key);
        });
        test("legacy save updates cannot bypass encounter switches or native trial registration", () => {
            foreach (var entry in EncounterDefeatCatalog.All) {
                Check(entry.IsPersistent ? EncounterDefeatCatalog.PreservesPersistent(entry.Scene, entry.Target)
                    : EncounterDefeatCatalog.PreservesPlayerData(entry.Target), entry.Key);
            }
            foreach (var trial in new[] { "Bronze", "Silver", "Gold" })
                Check(EncounterDefeatCatalog.PreservesPlayerData("colosseum" + trial + "Opened"), trial);
            Check(!EncounterDefeatCatalog.PreservesPlayerData("openedTown") &&
                !EncounterDefeatCatalog.PreservesPersistent("Ruins1_05", "Grub Bottle (1)") &&
                !EncounterDefeatCatalog.PreservesPersistent("Town", "Battle Scene"), "unrelated native update");
        });
        test("remote encounter receipts cannot mutate their own base or additive fight", () => {
            foreach (var source in EncounterDefeatCatalog.All) {
                foreach (var scene in new[] { "", source.Scene, source.Scene + "_boss", source.Scene + "_boss_defeated" })
                    Check(!EncounterDefeatRules.CanApply(source, scene, _ => true, _ => true), source.Key + " " + scene);
                Check(EncounterDefeatRules.CanApply(source, "Town", _ => true, _ => true), source.Key);
                if (source.Prerequisite != null) Check(!EncounterDefeatRules.CanOffer(source, _ => false, _ => true) &&
                    !EncounterDefeatRules.CanApply(source, "Town", _ => false, _ => true), source.Key);
            }
            Check(EncounterDefeatCatalog.Find("killedHornet").Owns("Deepnest_East_Hornet_boss"), "shared journal key");
            Check(!EncounterDefeatCatalog.Find("infectedKnightDreamDefeated").Owns("Abyss_19"), "idle return NPC");
            Check(EncounterDefeatRules.Permanent(true, false) && !EncounterDefeatRules.Permanent(true, true) &&
                !EncounterDefeatRules.Permanent(false, false), "semi-persistent reset");
        });
        test("Defender journal credit requires a live story death in the native additive scene", () => {
            bool Credit(EntityType type = EntityType.DungDefender, string room = "Waterways_05",
                string source = "Waterways_05_boss", bool snapshot = false) =>
                BossDefeatSignals.RecordsDefenderKill(type, room, source, snapshot);
            Check(Credit() && !Credit(snapshot: true) && !Credit(EntityType.DungDefenderCorpse) &&
                !Credit(EntityType.WhiteDefender) && !Credit(room: "GG_Dung_Defender") &&
                !Credit(source: "Waterways_05_boss_defeated"), "story kill scope");
        });
        test("dream warrior records share defeat stage only and match the combat directory", () => {
            var records = EncounterDefeatCatalog.All.Where(s => s.Record == EncounterRecord.DreamWarrior).ToArray();
            Check(records.Length == 7 && records.All(r => DreamWarriorSynchronizer.Keys[r.Scene] == r.Target &&
                r.Key != r.Target && ResourceCatalog.Sources.Any(s => s.ClaimInt == r.Target && s.Scene == r.Scene)), "warrior mapping");
            for (var i = -1; i <= 3; i++) Check(EncounterDefeatRules.WarriorDefeated(i) == (i == 1 || i == 2), "stage " + i);
        });
        test("trial completion waits for the actual notch or ore receipt and never invents Gold rewards", () => {
            var claims = new ResourceClaims();
            foreach (var entry in EncounterDefeatCatalog.All.Where(e => e.Record == EncounterRecord.Trial)) {
                if (entry.Reward != null) {
                    Check(!EncounterDefeatRules.CanApply(entry, "Town", _ => true, claims.Contains), entry.Key);
                    Check(claims.TryClaim(entry.Reward, out var reward) && reward.PlayerFlag == entry.Key && reward.Scene == entry.Scene, entry.Key);
                } else Check(entry.Key == "colosseumGoldCompleted", entry.Key);
                Check(EncounterDefeatRules.CanApply(entry, "Town", _ => true, claims.Contains) &&
                    !EncounterDefeatRules.CanApply(entry, entry.Scene, _ => true, claims.Contains), entry.Key);
            }
            Check(claims.Claimed.Count == 2, "invented gold receipt");
        });
    }
}
