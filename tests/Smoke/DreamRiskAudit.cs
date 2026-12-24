using System;
using System.Collections;
using System.Linq;
using Hkmp.Game.Client.Entity;
using HutongGames.PlayMaker.Actions;
using UnityEngine;
using Object = UnityEngine.Object;

namespace HollowConnect.Smoke;

public sealed partial class ProgressProbe {
    private static string DreamAuditMode => Environment.GetEnvironmentVariable("HOLLOWCONNECT_DREAM_AUDIT");

    private static bool AssertDreamFixes => Environment.GetEnvironmentVariable("HOLLOWCONNECT_DREAM_ASSERT") == "1";

    private IEnumerator DreamAuditSync(string key) {
        Flag(role + ".audit-" + key);
        yield return Until(() => Has(ResourceOther + ".audit-" + key), "both audit " + key, 55);
    }

    // Match ChampionLifecycleChecks: establish a naturally clear blanker before
    // injecting the missed end state on the guest only. Do not repair it here.
    private IEnumerator DreamAuditWake(PlayMakerFSM wake, bool beforeInput) {
        var white = Object.FindObjectsOfType<PlayMakerFSM>().Single(f => f.name == "Blanker White" &&
            f.FsmName == "Blanker Control" && f.transform.parent.name == "HudCamera");
        var renderer = white.GetComponent<Renderer>();
        float Alpha() => renderer.sharedMaterial.color.a;
        void Sample(string phase) => Mark("AUDIT WHITE " + phase + " injected=" + !host + " wake=" + wake.ActiveStateName +
            " blanker=" + white.ActiveStateName + " enabled=" + renderer.enabled + " alpha=" + Alpha() +
            " input=" + HeroController.instance.acceptingInput + " controlLost=" + HeroController.instance.controlReqlinquished);
        if (beforeInput) {
            Sample("ready");
            yield return Until(() => Alpha() < .01f, "natural white overlay cleared before injection", 6);
            if (!host) {
                white.SendEvent("FADE IN");
                yield return Until(() => renderer.enabled && Alpha() >= .98f, "confirmed opaque guest overlay", 4);
            }
            yield return DreamAuditSync("ready");
            if (wake.ActiveStateName != "Ready") throw new Exception("Dream audit requires native Ready: " + wake.ActiveStateName);
            Sample("before-input");
        } else {
            Sample("awake");
            yield return new WaitForSecondsRealtime(5);
            Sample("after-5s");
            if (host && renderer.enabled && Alpha() > .01f) throw new Exception("Natural return white overlay stuck");
            // White Defender sets the native Fade Time to 4s. After the 1.5s
            // stable-control guard it should be ~87.5% faded at the 5s sample.
            // Only allow an already progressing native fade to finish; a
            // stuck Fade In must still fail at the original observation.
            if (AssertDreamFixes && !host && GameManager.instance.sceneName == "Waterways_15" &&
                white.ActiveStateName == "Fade Out" && Alpha() <= .2f) {
                yield return Until(() => white.ActiveStateName == "Faded Out" && Alpha() < .01f,
                    "native White Defender four-second fade completed", 1.25f);
                Sample("completed");
            }
            if (!host) Mark("AUDIT FAULT outcome=" + (renderer.enabled && Alpha() >= .98f ? "opaque" : Alpha() < .01f ? "clear" : "partial"));
            if (AssertDreamFixes && (Alpha() > .01f || wake.ActiveStateName != "Idle" ||
                !HeroController.instance.acceptingInput || HeroController.instance.controlReqlinquished))
                throw new Exception("Dream return did not restore both controls and visibility");
            yield return DreamAuditSync("observed");
        }
    }

    // No damage, injected FSM event or authority change. Observe the waiting
    // player before moving them through the late-entry triggers.
    private IEnumerator DreamAuditRoar(string scene, EntityManager manager, HealthManager body, Collider2D[] triggers) {
        var hero = HeroController.instance;
        var roar = hero.GetComponents<PlayMakerFSM>().Single(f => f.FsmName == "Roar Lock");
        var gate = Object.FindObjectsOfType<PlayMakerFSM>().Single(f => f.gameObject.scene.name == scene &&
            (scene == "Dream_02_Mage_Lord" ? f.name == "Dream Gate" && f.FsmName == "Control" :
                f.name == "Battle Gate (1)" && f.FsmName == "BG Control"));
        var centers = triggers.Select(t => t.bounds.center).OrderBy(p => p.y).ToArray();
        var hp = body.hp;
        bool Usable() => hero.acceptingInput && !hero.controlReqlinquished && roar.ActiveStateName == "Detect";
        void Gate(string phase) => Mark("AUDIT GATE " + phase + " " + gate.name + " state=" + gate.ActiveStateName +
            " solid=" + gate.GetComponentsInChildren<Collider2D>().Count(c => c.enabled && !c.isTrigger) +
            " hero=" + hero.transform.position + " hp=" + body.hp + " authority=" + manager.IsSceneHost);
        if (manager.IsSceneHost != host || !AliveScene(scene) || centers.Length == 0 || hp <= 0 || !body.IsInvincible)
            throw new Exception("Not an idle dream encounter: " + scene);
        yield return Until(Usable, "native input available pre-battle", 8);
        var paired = DreamAuditMode == "paired";
        bool Solid() => gate.GetComponentsInChildren<Collider2D>().Any(c => c.enabled && !c.isTrigger);
        Gate("baseline");
        if (Solid()) throw new Exception("Unexpected gate before battle: " + scene);
        if (paired && !host) {
            hero.takeNoDamage = true;
            hero.transform.position = centers.Last(); Physics2D.SyncTransforms();
        }
        yield return DreamAuditSync("waiting");
        if (host) {
            hero.takeNoDamage = true;
            hero.transform.position = centers.Last(); Physics2D.SyncTransforms();
        }
        var start = Time.realtimeSinceStartup;
        var since = -1f;
        var longest = 0f;
        var sawLock = false;
        var interrupted = false;
        var unlockedDuringRoar = false;
        string previous = null;
        while (Time.realtimeSinceStartup - start < 14f) {
            var elapsed = Time.realtimeSinceStartup - start;
            var locked = roar.ActiveStateName is "Lock Grounded" or "Lock Air";
            sawLock |= locked;
            unlockedDuringRoar |= locked && hero.acceptingInput && !hero.controlReqlinquished;
            interrupted |= !hero.acceptingInput || hero.controlReqlinquished;
            var state = "input=" + hero.acceptingInput + " controlLost=" + hero.controlReqlinquished + " roar=" + roar.ActiveStateName;
            if (previous != state) Mark("AUDIT ROAR t=" + elapsed + " " + state + " hero=" + hero.transform.position);
            previous = state;
            if (!hero.acceptingInput) {
                if (since < 0) since = elapsed;
                longest = Mathf.Max(longest, elapsed - since);
            } else since = -1f;
            yield return null;
        }
        Mark("AUDIT ROAR longestInputOff=" + longest + " recovered=" + Usable());
        Gate(paired ? "paired" : "outside");
        if (AssertDreamFixes && unlockedDuringRoar) throw new Exception("Native roar lost control before release: " + scene);
        if (AssertDreamFixes && (!Usable() || sawLock != (host || paired) || interrupted != (host || paired) || Solid() != (host || paired)))
            throw new Exception("Unexpected roar or gate for " + role + ": lock=" + sawLock + " interrupted=" + interrupted + " solid=" + Solid());
        if (host && !Solid())
            throw new Exception("No closed host gate to compare: " + scene);
        yield return DreamAuditSync("observed");
        if (!host && !paired) {
            hero.takeNoDamage = true;
            foreach (var point in centers) {
                hero.transform.position = point; Physics2D.SyncTransforms();
                Mark("AUDIT GATE late-trigger " + point);
                yield return new WaitForSecondsRealtime(.6f);
            }
        }
        yield return DreamAuditSync("late");
        yield return new WaitForSecondsRealtime(5);
        Gate("late");
        if (AssertDreamFixes && !Solid()) throw new Exception("Gate missing after local entry: " + scene);
        if (!AliveScene(scene) || manager.IsSceneHost != host || body.hp != hp || body.isDead)
            throw new Exception("Unstable control encounter: " + scene);
        yield return DreamAuditSync("finished");
    }

    private IEnumerator DreamAuditTransfer(string scene, EntityManager manager, HealthManager original, Vector3 trigger) {
        var hero = HeroController.instance;
        var pd = PlayerData.instance;
        var phase2 = DreamAuditMode == "phase2";
        var type = phase2 ? EntityType.SoulTyrantPhase2 : DreamBodyType(scene);
        var counter = scene == "Dream_Mighty_Zote" ? "greyPrinceDefeats" : "whiteDefenderDefeats";
        var orbs = pd.GetInt("dreamOrbs");
        var victories = pd.GetInt(counter);
        HealthManager Body() {
            var e = EntityReferences.Entities.Values.Single(x => x.Type == type && x.SourceScene == scene &&
                x.Object.Host != null && x.Object.Host.GetComponent<HealthManager>() != null);
            return (e.IsNativeAuthority ? e.Object.Host : e.Object.Client).GetComponent<HealthManager>();
        }
        void Unclaimed(string phase) {
            Mark("AUDIT PROGRESS " + phase + " defeat=" + pd.GetBool(DreamDefeatKey(scene)) + " claimed=" + pd.GetBool(DreamCollectedKey(scene)) +
                " orbs=" + pd.GetInt("dreamOrbs") + " wins=" + pd.GetInt(counter));
            if (pd.GetBool(DreamDefeatKey(scene)) || pd.GetBool(DreamCollectedKey(scene)) || pd.GetInt("dreamOrbs") != orbs || pd.GetInt(counter) != victories)
                throw new Exception("Premature progression " + scene + "/" + phase);
        }
        void Snapshot(string phase) {
            var body = Body();
            Mark("AUDIT BODY " + phase + " type=" + type + " authority=" + manager.IsSceneHost + " hero=" + hero.transform.position +
                " trigger=" + trigger + " pos=" + body.transform.position + " hp=" + body.hp + " invincible=" + body.IsInvincible +
                " active=" + body.gameObject.activeInHierarchy + " dead=" + body.isDead + " input=" + hero.acceptingInput +
                " states=" + string.Join(",", body.GetComponents<PlayMakerFSM>().Select(f => f.FsmName + ":" + f.ActiveStateName)));
            int checkedGates = 0;
            foreach (var f in Object.FindObjectsOfType<PlayMakerFSM>().Where(f => f.gameObject.scene.name == scene &&
                (f.name.StartsWith("Dream Gate", StringComparison.Ordinal) || f.name.StartsWith("Battle Gate", StringComparison.Ordinal) ||
                f.name == "CamLock Battle" || f.name == "Audience" || f.name == "Battle Scene"))) {
                var blocking = f.GetComponentsInChildren<Collider2D>().Where(c => c.enabled && !c.isTrigger).ToArray();
                Mark("AUDIT GATE " + phase + " " + f.name + "/" + f.FsmName + " state=" + f.ActiveStateName + " pos=" + f.transform.position +
                    " solid=" + blocking.Length + " bounds=" + string.Join(";", blocking.Select(c => c.bounds.ToString())));
                if (!AssertDreamFixes || phase is not ("rejoined" or "final")) continue;
                var relevant = phase2 ? f.FsmName == "Control2" && f.name.StartsWith("Dream Gate Phase 2", StringComparison.Ordinal) :
                    scene == "Dream_02_Mage_Lord" ? f.name == "Dream Gate" && f.FsmName == "Control" :
                    scene == "Dream_04_White_Defender" && f.name == "Battle Gate (1)" && f.FsmName == "BG Control";
                if (!relevant) continue;
                checkedGates++;
                if ((blocking.Length != 0) != (phase == "final")) throw new Exception("Incorrect local gate " + f.name + " at " + phase);
            }
            if (AssertDreamFixes && phase is ("rejoined" or "final") && scene != "Dream_Mighty_Zote" && checkedGates != (phase2 ? 4 : 1))
                throw new Exception("Missing expected gate(s): " + checkedGates);
            Unclaimed(phase);
        }
        if (host != manager.IsSceneHost || !AliveScene(scene) || !original.gameObject.activeInHierarchy || original.hp <= 17)
            throw new Exception("Invalid authority or native dream entry: " + scene);
        Freeze(); Snapshot("entry");
        yield return DreamAuditSync("outside");
        if (host) {
            hero.transform.position = trigger; Physics2D.SyncTransforms();
            yield return Until(() => !original.IsInvincible && original.hp > 0 && original.gameObject.activeInHierarchy,
                "native first phase vulnerable", 30);
            if (phase2) {
                original.ApplyExtraDamage(original.hp);
                yield return Until(() => Body().gameObject.activeInHierarchy && !Body().IsInvincible && Body().hp > 0, "second phase vulnerable", 40);
            }
            Flag("host.audit-active");
        } else yield return Until(() => Has("host.audit-active"), "authority started battle", 80);
        yield return new WaitForSecondsRealtime(2);
        Snapshot("before-hit");
        var baseline = Body().hp;
        yield return DreamAuditSync("armed");
        if (host) {
            yield return Until(() => !Body().IsInvincible, "vulnerable before first hit", 20);
            Body().ApplyExtraDamage(17);
            Snapshot("hit");
        }
        yield return Until(() => Body().hp == baseline - 17, "nonlethal hit converged before transfer", 9);
        yield return new WaitForSecondsRealtime(2);
        Snapshot("late-peer");
        yield return DreamAuditSync("first-hit");
        if (host) {
            if (scene == "Dream_Mighty_Zote") {
                Enter("Town");
                yield return Until(() => AliveScene("Town"), "Zote authority changed room", 25);
            } else {
                var catcher = Object.FindObjectsOfType<PlayMakerFSM>().Single(f => f.gameObject.scene.name == scene && f.name == "Dream Fall Catcher" && f.FsmName == "Control");
                Mark("AUDIT FALL state=" + catcher.ActiveStateName);
                hero.transform.position = new Vector3(hero.transform.position.x, -3, 0);
                yield return Until(() => GameManager.instance.sceneName == DreamReturnRoom(scene), "native fall return", 20);
                var wake = hero.GetComponents<PlayMakerFSM>().Single(f => f.FsmName == "Dream Return");
                yield return Until(() => wake.ActiveStateName == "Ready", "fall wake ready", 20);
                wake.Fsm.Event(wake.Fsm.ActiveState.Actions.OfType<ListenForJump>().Single().wasPressed);
                yield return Until(() => AliveScene(DreamReturnRoom(scene)), "fall control restored", 20);
            }
            Unclaimed("away");
            yield return Until(() => Has("guest.audit-takeover"), "authority transfer before reentry", 30);
            GameManager.instance.BeginSceneTransition(new GameManager.SceneLoadInfo { SceneName = scene,
                EntryGateName = scene == "Dream_04_White_Defender" ? "dreamGate" : "door1",
                Visualization = GameManager.SceneLoadVisualizations.Default, WaitForSceneTransitionCameraFade = true });
            yield return Until(() => AliveScene(scene) && engine.ClientManager.SceneSnapshotReady, "former authority rejoined", 40);
            Freeze();
        } else {
            yield return Until(() => manager.IsSceneHost, "outside player becomes authority", 25);
            yield return new WaitForSecondsRealtime(2);
            Snapshot("takeover");
            Flag("guest.audit-takeover");
        }
        yield return DreamAuditSync("rejoined");
        yield return new WaitForSecondsRealtime(2);
        Snapshot("rejoined");
        var live = Body();
        if (manager.IsSceneHost == host || live.hp != baseline - 17 || live.isDead || !live.gameObject.activeInHierarchy)
            throw new Exception("Boss lost, reset, or authority changed on reentry");
        // Position inside to test local closure and damage, not manual traversal.
        hero.transform.position = phase2 ? live.transform.position + Vector3.left * 4 : trigger;
        Physics2D.SyncTransforms();
        yield return DreamAuditSync("inside");
        yield return new WaitForSecondsRealtime(3);
        Snapshot("inside");
        if (!host) {
            yield return Until(() => !live.IsInvincible, "vulnerable after authority transfer", 15);
            live.ApplyExtraDamage(13);
        }
        yield return Until(() => live.hp == baseline - 30, "second hit converged from new authority", 10);
        yield return new WaitForSecondsRealtime(2);
        Snapshot("final");
        if (live.hp != baseline - 30 || live.isDead || !live.gameObject.activeInHierarchy) throw new Exception("Unstable live boss after takeover");
        yield return DreamAuditSync("finished");
    }
}
