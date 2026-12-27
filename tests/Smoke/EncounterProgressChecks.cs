using System;
using System.Collections;
using System.Linq;
using Hkmp.Game.Client.Entity;
using Hkmp.Game.Client.Save;
using Hkmp.Networking.Packet.Data;
using Hkmp.Util;
using HollowConnect.Core;
using UnityEngine;
using Object = UnityEngine.Object;

namespace HollowConnect.Smoke;

public sealed partial class ProgressProbe {
    private string EncounterMode => Environment.GetEnvironmentVariable("HOLLOWCONNECT_ENCOUNTER_PROGRESS") is { Length: > 0 } mode ? mode : null;
    private bool ExpectBosses => EncounterMode is "both" or "bosses";
    private bool ExpectArenas => EncounterMode is "both" or "arenas";

    private void PrepareEncounterHistory(PlayerData pd) {
        // Different existing saves. Only the host has previously consumed the
        // Silver ore. No direct writes to the receiving player's completion.
        pd.SetBool("hasLantern", host);
        pd.SetBool("hasTramPass", !host);
        pd.SetBool("hasDreamNail", true);
        pd.SetInt("xeroDefeated", host ? 0 : 1);
        pd.SetInt("galienDefeated", host ? 2 : 0);
        pd.SetInt("dreamOrbs", host ? 250 : 0); // Galien's 200 plus 50 personal essence.
        pd.SetInt("ore", 0);
        if (host) {
            if (EncounterMode == "arenas") {
                pd.SetBool("defeatedDungDefender", true);
                pd.SetBool("killedDungDefender", true);
            }
            pd.SetBool("defeatedMantisLords", true);
            pd.SetBool("colosseumSilverOpened", true);
            pd.SetBool("colosseumSilverCompleted", true);
            pd.SetBool("colosseumGoldOpened", true);
            pd.SetBool("colosseumGoldCompleted", true);
            LocalResourceClaims.TryClaim("ore:colosseumSilver", out _);
            LocalResourceClaims.TryClaim("essence:galienDefeated", out _);
            CoopMod.Statistics.SharedProgress["colosseumGoldCompleted"] = 1;
            CoopMod.Statistics.SharedProgress["defeatedMantisLords"] = 1;
        } else {
            SceneData.instance.SaveMyState(new PersistentBoolData { sceneName = "Waterways_13", id = "Battle Scene", activated = true });
        }
    }

    private void CheckEncounterSaveReplay(PlayerData pd) {
        var save = Field<SaveManager>(engine.ClientManager, "_saveManager");
        var mapping = SaveDataMapping.Instance;
        var wave = new PersistentItemKey { SceneName = "Ruins1_05", Id = "Battle Scene v2" };
        var old = new CurrentSave();
        old.SaveData[mapping.PlayerDataIndices["falseKnightDefeated"]] = EncodeUtil.EncodeSaveDataValue(true);
        old.SaveData[mapping.PlayerDataIndices["galienDefeated"]] = EncodeUtil.EncodeSaveDataValue(2);
        old.SaveData[mapping.PlayerDataIndices["colosseumGoldOpened"]] = EncodeUtil.EncodeSaveDataValue(!ExpectArenas);
        ResourceCheck(!save.IsHostingServer && !pd.GetBool("falseKnightDefeated"), "guest can receive legacy saves before False Knight");
        save.SetSaveWithData(old);
        save.UpdateSaveWithData(new SaveUpdate { SaveDataIndex = mapping.PersistentBoolIndices[wave], Value = new byte[] { 1 } });
        ResourceCheck(!pd.GetBool("falseKnightDefeated") && pd.GetInt("galienDefeated") == (ExpectBosses ? 1 : 0) &&
            pd.GetBool("colosseumGoldOpened") == ExpectArenas &&
            SceneData.instance.FindMyState(new PersistentBoolData { sceneName = wave.SceneName, id = wave.Id })?.activated != true,
            "full and incremental save replay preserve native fight, collection, registration and wave");
    }

    private IEnumerator EncounterProgressChecks() {
        var pd = PlayerData.instance;
        var granted = Field<ProgressLedger>(runtime, "granted");
        var manager = Field<EntityManager>(engine.ClientManager, "_entityManager");
        bool Saved(string scene, string id) => SceneData.instance.FindMyState(new PersistentBoolData { sceneName = scene, id = id })?.activated == true;
        ResourceCheck(runtime.Shared && runtime.ShareBossDefeats == ExpectBosses && runtime.ShareArenaDefeats == ExpectArenas &&
            CoopMod.Settings.ShareBossDefeats == (host == ExpectBosses) && CoopMod.Settings.ShareArenaDefeats == (host == ExpectArenas),
            "negotiated host options leave opposite guest preferences intact");
        foreach (var name in new[] { CoopMod.BossDefeatsOption, CoopMod.ArenaDefeatsOption }) {
            var entry = CoopMod.Instance.GetMenuData(null).Single(e => e.Name == name);
            var previous = entry.Loader(); entry.Saver(1 - previous);
            ResourceCheck(entry.Loader() == previous && CoopMod.ActiveRoomSettingLabel(name) ==
                ((name == CoopMod.BossDefeatsOption ? ExpectBosses : ExpectArenas) ? "开启" : "关闭"), "effective locked option " + name);
        }
        yield return Until(() => runtime.Peers.Count == 1 && pd.GetBool("hasLantern") && pd.GetBool("hasTramPass") &&
            LocalResourceClaims.Contains("ore:colosseumSilver") && LocalResourceClaims.Contains("essence:galienDefeated"), "ordinary abilities and rewards shared both ways", 20);
        yield return new WaitForSecondsRealtime(2);
        var ore = pd.GetInt("ore"); var essence = pd.GetInt("dreamOrbs"); var geo = pd.GetInt("geo");
        ResourceCheck(ore == (host ? 0 : 1) && essence == (host ? 250 : 200) && geo == 500,
            $"shared resources once; no refund or Geo charge (ore={ore}, essence={essence}, geo={geo})");
        ResourceCheck(pd.GetInt("xeroDefeated") == (!host || ExpectBosses ? 1 : 0) && pd.GetInt("galienDefeated") == (host ? 2 : ExpectBosses ? 1 : 0),
            "warrior first victory without copying personal collection");
        ResourceCheck(pd.GetBool("defeatedMantisLords") == (host || ExpectBosses) && (granted.Get("defeatedMantisLords") == 1) == ExpectBosses,
            "old host boss history follows the switch");
        ResourceCheck(Saved("Waterways_13", "Battle Scene") == (!host || ExpectArenas), "guest native wave receipt follows the switch");
        foreach (var trial in new[] { "Silver", "Gold" })
            ResourceCheck(pd.GetBool("colosseum" + trial + "Completed") == (host || ExpectArenas) &&
                pd.GetBool("colosseum" + trial + "Opened") == (host || ExpectArenas), trial + " clear and registration independent of ore grant");
        if (!host) CheckEncounterSaveReplay(pd);
        yield return ResourceBarrier("history");
        if (EncounterMode == "arenas") {
            yield return LocalDifferentProgress(host);
            ResourceCheck(granted.Get("defeatedDungDefender") == 0, "private victory never enters the room ledger");
        } else if (EncounterMode == "neither") {
            yield return DefenderBarrierChecks();
            ResourceCheck(granted.Get("defeatedDungDefender") == 0 && granted.Get("killedDungDefender") == 0 &&
                pd.GetBool("defeatedDungDefender") && pd.GetBool("killedDungDefender"),
                "matched native victory without a permanent progress grant");
        }
        if (EncounterMode != "both") yield break;

        // Introduce older host receipts only after the guest owns the matching
        // live room. The guest must retain its native encounter until departure.
        const string wave = ":battle:Ruins1_05/Battle Scene v2";
        if (!host) {
            GameManager.instance.BeginSceneTransition(new GameManager.SceneLoadInfo { SceneName = "Ruins1_05", EntryGateName = "right2",
                Visualization = GameManager.SceneLoadVisualizations.Default, WaitForSceneTransitionCameraFade = true });
            yield return Until(() => AliveScene("Ruins1_05") && engine.ClientManager.SceneSnapshotReady, "guest enters Ruins1_05");
            Freeze();
            var battle = Object.FindObjectsOfType<PlayMakerFSM>(true).Single(f => f.gameObject.scene.name == "Ruins1_05" && f.FsmName == "Battle Control");
            ResourceCheck(manager.IsSceneHost && battle.name == "Battle Scene v2" && battle.GetComponent<PersistentBoolItem>() is { semiPersistent: false },
                "native wave controller " + battle.name + "/" + battle.ActiveStateName);
            Flag("guest.wave-loaded");
            yield return Until(() => granted.Get(wave) == 1, "wave grant received while in room", 10);
            yield return new WaitForSecondsRealtime(1.3f);
            ResourceCheck(!Saved("Ruins1_05", "Battle Scene v2") && battle.ActiveStateName != "End", "no premature wave write or gate clear");
            Enter("Crossroads_10");
            yield return Until(() => AliveScene("Crossroads_10") && engine.ClientManager.SceneSnapshotReady && manager.IsSceneHost &&
                EntityReferences.Entities.Values.Any(e => e.Type == EntityType.FalseKnight && e.SourceScene == "Crossroads_10_boss"), "native False Knight in additive scene");
            Freeze();
            yield return Until(() => Saved("Ruins1_05", "Battle Scene v2"), "wave applied after leaving", 10);
            Flag("guest.boss-loaded");
            yield return Until(() => granted.Get("falseKnightDefeated") == 1, "boss grant received during visit", 10);
            yield return new WaitForSecondsRealtime(1.3f);
            ResourceCheck(!pd.GetBool("falseKnightDefeated") && !pd.GetBool("killedFalseKnight") &&
                EntityReferences.Entities.Values.Any(e => e.Type == EntityType.FalseKnight && e.Object.Host.GetComponent<HealthManager>() is { isDead: false, hp: > 0 }),
                "remote history leaves the actual encounter alive");
            Enter("Town");
            yield return Until(() => AliveScene("Town") && pd.GetBool("falseKnightDefeated") && pd.GetBool("killedFalseKnight"), "boss history applies after leaving", 14);
            ResourceCheck(!pd.GetBool("falseKnightDreamDefeated") && !pd.GetBool("falseKnightOrbsCollected"), "no invented dream or reward");
        } else {
            yield return Until(() => Has("guest.wave-loaded"), "guest wave preflight");
            CoopMod.Statistics.SharedProgress[wave] = 1;
            yield return Until(() => Has("guest.boss-loaded"), "guest boss preflight");
            CoopMod.Statistics.SharedProgress["falseKnightDefeated"] = 1;
            CoopMod.Statistics.SharedProgress["killedFalseKnight"] = 1;
        }
        yield return ResourceBarrier("deferral", 30);
    }
}
