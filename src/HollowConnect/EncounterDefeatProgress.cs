using Hkmp;
using Hkmp.Game.Client.Entity;
using Hkmp.Util;
using HollowConnect.Core;
using Scenes = UnityEngine.SceneManagement.SceneManager;

namespace HollowConnect;

public sealed partial class CoopRuntime {
    internal bool ShareBossDefeats, ShareArenaDefeats;
    private bool CanShareProgress(string key) => ProgressCatalog.CanShare(key, Shared, ShareCharms, ShareBossDefeats, ShareArenaDefeats);

    // Same-room participants still finish the trial they actually played when
    // cross-room catch-up is off. A past ore/notch alone cannot clear a wave.
    private void FinishLocalTrialReward() {
        if (!Connected || !Shared || Down || Returning || Resetting || changingScene || Observing ||
            CoopContext.LocalScene is not ("Room_Colosseum_Bronze" or "Room_Colosseum_Silver") ||
            !resources.Idle || EntityReferences.Entities == null) return;
        var key = CoopContext.LocalScene == "Room_Colosseum_Bronze" ? "colosseumBronzeCompleted" : "colosseumSilverCompleted";
        var pd = PlayerData.instance;
        if (pd.GetBool(key) || !LocalResources().Contains(EncounterDefeatCatalog.Find(key).Reward)) return;
        foreach (var entity in EntityReferences.Entities.Values) {
            if (!entity.ReachedTrialReward(key)) continue;
            pd.SetBool(key, true);
            return;
        }
    }

    private void CheckEncounterProgress() {
        if ((!ShareBossDefeats && !ShareArenaDefeats) || Down || Returning || Resetting || changingScene || Observing ||
            !resourceImported || !resources.Idle || SceneData.instance == null || BossSequenceController.IsInSequence) return;
        var scene = Scenes.GetActiveScene().name;
        var pd = PlayerData.instance;
        if (scene != CoopContext.LocalScene || SceneUtil.IsNonGameplayScene(scene) || pd.GetBool("bossRushMode") ||
            scene.StartsWith("GG_", System.StringComparison.Ordinal)) return;
        System.Func<string, bool> flag = pd.GetBool;
        System.Func<string, bool> claimed = LocalResources().Contains;
        foreach (var entry in EncounterDefeatCatalog.All) {
            if (entry.IsArena ? !ShareArenaDefeats : !ShareBossDefeats) continue;
            var received = granted.Get(entry.Key) == 1;
            if (!received && offered.ContainsKey(entry.Key)) continue;
            if (received) {
                if (EncounterDefeatRules.CanApply(entry, scene, flag, claimed))
                    ReadEncounter(entry, pd, true);
            } else if (EncounterDefeatRules.CanOffer(entry, flag, claimed) && ReadEncounter(entry, pd, false)) {
                offered[entry.Key] = 1;
                Send(new Message { Kind = Kind.ProgressOffer, Key = entry.Key, Value = 1 });
            }
        }
    }

    // The source must be present in the native save. Never infer an arena clear
    // from a zero counter, a journal kill, a resource balance or a victory ticket.
    private bool ReadEncounter(EncounterDefeat entry, PlayerData pd, bool apply) {
        if (entry.IsPersistent) {
            var key = new PersistentBoolData { sceneName = entry.Scene, id = entry.Target };
            var saved = SceneData.instance.FindMyState(key);
            if (saved != null && EncounterDefeatRules.Permanent(saved.activated, saved.semiPersistent)) return true;
            if (apply && saved?.semiPersistent != true) {
                key.activated = true;
                SceneData.instance.SaveMyState(key);
            }
        } else if (entry.Record == EncounterRecord.DreamWarrior) {
            // 1 = defeated, 2 = personally collected. No progression merge may
            // clamp a native 2 to 1 or grant the NPC's essence a second time.
            var stage = pd.GetInt(entry.Target);
            if (EncounterDefeatRules.WarriorDefeated(stage)) return true;
            if (apply && stage == 0) pd.SetInt(entry.Target, 1);
        } else {
            if (pd.GetBool(entry.Target)) return true;
            if (apply) {
                pd.SetBool(entry.Target, true);
                if (!pd.GetBool(entry.Target)) return false;
                DreamVictoryProgress.Refresh(entry.Target);
                if (entry.Target is "falseKnightDreamDefeated" or "infectedKnightDreamDefeated" or "mageLordDreamDefeated")
                    Notice("共享通关记录：" + ProgressName(entry.Target));
            }
        }
        return false;
    }
}
