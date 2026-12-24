using System;
using System.Collections;
using System.Linq;
using Hkmp.Game.Client.Entity;
using HollowConnect.Core;
using HutongGames.PlayMaker.Actions;
using UnityEngine;
using Object = UnityEngine.Object;

namespace HollowConnect.Smoke;

public sealed partial class ProgressProbe {
    private IEnumerator LostKinTransfer(EntityManager manager, HealthManager boss, int orbs) {
        const string scene = "Dream_03_Infected_Knight";
        var pd = PlayerData.instance;
        var hero = HeroController.instance;
        var gates = Object.FindObjectsOfType<PlayMakerFSM>().Where(f => f.gameObject.scene.name == scene &&
            f.name.StartsWith("Dream Gate", StringComparison.Ordinal) && f.FsmName == "Control").OrderBy(f => f.transform.position.x).ToArray();
        if (gates.Length != 2 || manager.IsSceneHost != host || !boss.gameObject.activeInHierarchy || boss.hp <= 0 ||
            pd.GetBool("infectedKnightDreamDefeated") || pd.GetBool("infectedKnightOrbsCollected")) throw new Exception("Bad kin transfer preflight");
        void Trace(string step) {
            Mark("KIN TRANSFER " + step + " hero=" + hero.transform.position + " authority=" + manager.IsSceneHost + " gates=" +
                string.Join(",", gates.Where(f => f != null).Select(f => f.transform.position + "/" + f.ActiveStateName)) + " entities=" +
                string.Join(",", EntityReferences.Entities.Values.Where(e => e.Type is EntityType.LostKin or EntityType.LostKinCorpse or EntityType.BrokenVessel)
                .Select(e => e.Type + "=" + e.Id + "/" + e.Object.Host?.activeSelf + "/" + e.Object.Client?.activeSelf + "/hp=" + e.Object.Host?.GetComponent<HealthManager>()?.hp + "/" + e.Object.Host?.GetComponent<PlayMakerFSM>()?.ActiveStateName)));
        }
        void AssertUnclaimed() {
            if (pd.GetBool("infectedKnightDreamDefeated") || pd.GetBool("infectedKnightOrbsCollected") || pd.GetInt("dreamOrbs") != orbs)
                throw new Exception("Living boss yielded a defeat flag or essence");
        }
        IEnumerator FallAndWake() {
            hero.transform.position = new Vector3(hero.transform.position.x, -3, 0);
            yield return Until(() => GameManager.instance.sceneName == "Abyss_19", "fall catcher returns participant without a kill", 20);
            var wake = hero.GetComponents<PlayMakerFSM>().Single(f => f.FsmName == "Dream Return");
            yield return Until(() => wake.ActiveStateName == "Ready", "fall return ready", 20);
            wake.Fsm.Event(wake.Fsm.ActiveState.Actions.OfType<ListenForJump>().Single().wasPressed);
            yield return Until(() => AliveScene("Abyss_19"), "participant woke from fall", 20);
            AssertUnclaimed();
        }
        Trace("start"); Freeze();
        if (!host) {
            hero.transform.position = gates[0].transform.position + Vector3.left * 4;
            Physics2D.SyncTransforms(); Flag("kin.outside");
        } else {
            yield return Until(() => Has("kin.outside"), "guest outside dream gates");
            hero.transform.position = boss.transform.position + Vector3.left * 4;
            Physics2D.SyncTransforms();
        }
        yield return Until(() => !boss.IsInvincible && boss.hp > 0, "live kin fight before transfer", 20);
        yield return new WaitForSecondsRealtime(1);
        Trace("battle");
        if (!host) {
            // Fault injection: a native broadcast arrives early, followed by
            // an inconsistent active bit on the dormant replica corpse.
            foreach (var gate in gates) gate.SendEvent("DREAM GATE CLOSE");
            if (gates.Any(g => g.ActiveStateName != "Init")) throw new Exception("Closed before local arena entry");
            var corpse = EntityReferences.Entities.Values.Single(e => e.Type == EntityType.LostKinCorpse);
            corpse.UpdateIsActive(true);
            BossDefeatSignals.ApplyLocalDefeatRecord(corpse.Type, scene, new[] { "infectedKnightDreamDefeated" });
            AssertUnclaimed();
            pd.SetBool("infectedKnightDreamDefeated", true);
            AssertUnclaimed();
            Flag("kin.stale");
        }
        if (host) {
            yield return Until(() => Has("kin.stale"), "stale corpse and early close delivered");
            if (!gates.All(g => g.ActiveStateName == "Closed")) throw new Exception("Native battle did not close both gates");
            yield return FallAndWake();
            GameManager.instance.BeginSceneTransition(new GameManager.SceneLoadInfo { SceneName = scene, EntryGateName = "door1",
                Visualization = GameManager.SceneLoadVisualizations.Default, WaitForSceneTransitionCameraFade = true });
            yield return Until(() => AliveScene(scene) && engine.ClientManager.SceneSnapshotReady, "former authority rejoined", 30);
            Freeze(); Flag("kin.former-returned");
        } else {
            yield return Until(() => manager.IsSceneHost, "outside player takes over live fight", 15);
            Trace("takeover"); AssertUnclaimed();
            if (EntityReferences.Entities.Values.Single(e => e.Type == EntityType.LostKinCorpse).Object.Host.activeSelf)
                throw new Exception("Takeover activated the live boss corpse");
            hero.transform.position = (gates[0].transform.position + gates[1].transform.position) / 2;
            Physics2D.SyncTransforms();
            yield return Until(() => gates.All(g => g.ActiveStateName == "Closed"), "both local gates close only after entry", 5);
            yield return Until(() => Has("kin.former-returned"), "original authority re-enters", 50);
        }
        yield return new WaitForSecondsRealtime(10);
        Trace("rejoined"); AssertUnclaimed();
        var body = EntityReferences.Entities.Values.Single(e => e.Type == EntityType.LostKin);
        var live = (manager.IsSceneHost ? body.Object.Host : body.Object.Client).GetComponent<HealthManager>();
        if (live.isDead || live.hp <= 0 || !live.gameObject.activeInHierarchy) throw new Exception("Lost live boss on transfer");
        Flag(role + ".kin-no-win");
        yield return Until(() => Has((host ? "guest" : "host") + ".kin-no-win"), "both endpoints retained live boss and no reward");
        // The returning player is back on the upper platforms. Match the
        // report's second ordering: outside participant falls first, then
        // the new authority loses the attempt without killing the boss.
        if (!host) yield return Until(() => Has("host.kin-fell"), "outside participant returned first", 35);
        yield return FallAndWake();
        Flag(role + ".kin-fell");
        yield return Until(() => Has(ResourceOther + ".kin-fell"), "both woke without victory", 35);
        yield return new WaitForSecondsRealtime(2);
        AssertUnclaimed();
        var remains = Object.FindObjectsOfType<PlayMakerFSM>().Single(f => f.name == "IK Remains" && f.FsmName == "Control");
        var entrance = remains.FsmVariables.GetFsmGameObject("Dream Enter").Value;
        if (entrance == null || !entrance.activeInHierarchy || remains.ActiveStateName == "Off")
            throw new Exception("Defeat-free return disabled Lost Kin rematch: " + remains.ActiveStateName);
        Mark("PASS both Lost Kin exits leave the rematch available and grant no essence");
        CheckMissingPopup();
    }

    private void CheckMissingPopup() {
        // Keep this independent of the installed UI mods. Restore the native
        // template after simulating a missing popup, even on a failed check.
        var field = typeof(ResourceNotifications).GetField("template", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        var original = field.GetValue(null);
        ResourceNotifications.Preload(null);
        try {
            field.SetValue(null, null);
            var popup = new ResourceNotifications();
            popup.Enqueue(ResourceCatalog.Sources.First(x => x.Kind == ResourceKind.DreamEssence && x.Amount == 300));
            if (popup.Tick(false) != null || popup.Tick(true) != Hkmp.Ui.Localize.T("共享梦境精华") + " ×300")
                throw new Exception("Missing or premature fallback text");
            var city = ResourceCatalog.Sources.First(x => x.Kind == ResourceKind.UniqueKey && x.InventoryFlag == "hasCityKey");
            popup.Enqueue(city);
            if (popup.Tick(true) != null || ResourceNotifications.FallbackText(city, 1) != Hkmp.Ui.Localize.T("共享城市纹章"))
                throw new Exception("Overlapping or incorrectly labeled fallback text");
            Mark("PASS missing resource preloads fall back to localized, non-overlapping text");
        } finally { field.SetValue(null, original); }
    }
}
