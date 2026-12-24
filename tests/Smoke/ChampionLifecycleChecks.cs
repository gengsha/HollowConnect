using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Hkmp.Game.Client.Entity;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

namespace HollowConnect.Smoke;

public sealed partial class ProgressProbe {
    private bool RepeatChampion => Environment.GetEnvironmentVariable("HOLLOWCONNECT_CHAMPION_REPEAT") == "1";
    private IEnumerator RepeatChampionFalls() {
        const string scene = "Dream_01_False_Knight";
        for (var i = 0; i < 2; i++) {
            var hero = HeroController.instance;
            var trigger = UnityEngine.Object.FindObjectsOfType<Collider2D>().First(c => c.gameObject.scene.name == scene &&
                c.name == "Battle Scene" && c.isTrigger && c.enabled && c.gameObject.activeInHierarchy);
            StartCoroutine(ObserveChampionHazards(EntityReferences.Entities));
            hero.transform.position = trigger.bounds.center;
            hero.GetComponent<Rigidbody2D>().velocity = Vector2.zero;
            yield return Until(() => EntityReferences.Entities.Values.Any(e => e.Type == EntityType.FalseKnight &&
                !(e.IsNativeAuthority ? e.Object.Host : e.Object.Client).GetComponent<HealthManager>().IsInvincible), "native fight started before fall");
            yield return new WaitForSecondsRealtime(3);
            hero.transform.position = new Vector3(45, -3, 0);
            yield return Until(() => GameManager.instance.sceneName == "Crossroads_10", "native fall returns from champion", 20);
            var wake = hero.GetComponents<PlayMakerFSM>().Single(f => f.FsmName == "Dream Return");
            yield return Until(() => wake.ActiveStateName == "Ready", "champion fall wake waits for input", 20);
            wake.Fsm.Event(wake.Fsm.ActiveState.Actions.OfType<ListenForJump>().Single().wasPressed);
            yield return Until(() => AliveScene("Crossroads_10"), "champion fall restores control", 20);
            var pd = PlayerData.instance;
            if (pd.GetBool("falseKnightDreamDefeated") || pd.GetBool("falseKnightOrbsCollected") ||
                EntityReferences.Entities.Values.Any(e => e.SourceScene == scene)) throw new Exception("Champion fall leaked a victory or dream entities");
            Flag(role + ".fall-" + i);
            yield return Until(() => Has(ResourceOther + ".fall-" + i), "both fell without victory");
            if (!host) yield return Until(() => Has("host.retry-" + i), "authority starts next visit");
            GameManager.instance.BeginSceneTransition(new GameManager.SceneLoadInfo { SceneName = scene, EntryGateName = "door1",
                Visualization = GameManager.SceneLoadVisualizations.Default, WaitForSceneTransitionCameraFade = true });
            yield return Until(() => AliveScene(scene) && engine.ClientManager.SceneSnapshotReady, "champion retry ready", 30);
            Flag(role + ".retry-" + i);
            yield return Until(() => Has(ResourceOther + ".retry-" + i), "both ready for next visit");
        }
    }
    private IEnumerator ChampionLifecycle() {
        var manager = Field<EntityManager>(engine.ClientManager, "_entityManager");
        var entities = Field<Dictionary<ulong, Entity>>(manager, "_entities");
        var bodyEntity = entities.Values.Single(e => e.Type == EntityType.FalseKnight);
        var headEntity = entities.Values.Single(e => e.Type == EntityType.FalseKnightHead);
        var initialOrbs = PlayerData.instance.GetInt("dreamOrbs");
        Mark("CHAMPION registered body=" + bodyEntity.Id + " head=" + headEntity.Id + " initialOrbs=" + initialOrbs);
        Flag(role + ".champion-parts");
        yield return Until(() => Has((host ? "guest" : "host") + ".champion-parts"), "both registered champion body and head");
        if (manager.IsSceneHost) {
            var body = bodyEntity.Object.Host.GetComponent<HealthManager>();
            var head = headEntity.Object.Host.GetComponent<HealthManager>();
            var control = body.GetComponents<PlayMakerFSM>().Single(f => f.FsmName == "FalseyControl");
            var previous = ""; var opened = false;
            var deadline = Time.realtimeSinceStartup + 110;
            while (GameManager.instance.sceneName == "Dream_01_False_Knight" && Time.realtimeSinceStartup < deadline) {
                var state = control.ActiveStateName;
                if (state != previous) { Mark("CHAMPION native state=" + state + " bodyHP=" + body.hp + " headHP=" + head.hp); previous = state; }
                if (state == "Opened" || state == "Opened 2") opened = true;
                if (state == "Set PlayerData" || state == "Death Anim Start" || state == "Steam" || state == "Ready" || state == "Dream Return" || state == "Blow") break;
                if (head.gameObject.activeInHierarchy && head.hp > 0 && !head.IsInvincible) head.ApplyExtraDamage(head.hp);
                // Let native recovery and rage finish before the next armor
                // break; forcing damage during Idle Pause skips its counter.
                else if (state == "Idle" && body.gameObject.activeInHierarchy && body.hp > 0 && !body.IsInvincible) body.ApplyExtraDamage(body.hp);
                yield return new WaitForSecondsRealtime(.2f);
            }
            if (!opened || Time.realtimeSinceStartup >= deadline) throw new Exception("Champion native armor/head phases did not reach final death");
            Mark("PASS champion native armor/head phases reach terminal animation");
        }
        yield return Until(() => GameManager.instance.sceneName == "Crossroads_10", "champion native dream return loads personal room", 100);
        var wake = HeroController.instance.GetComponents<PlayMakerFSM>().Single(f => f.FsmName == "Dream Return");
        yield return Until(() => wake.ActiveStateName == "Ready", "native dream wake waits for player input", 20);
        TraceDreamBlankers("ready");
        Dump(wake);
        var white = UnityEngine.Object.FindObjectsOfType<PlayMakerFSM>().Single(f => f.name == "Blanker White" &&
            f.FsmName == "Blanker Control" && f.transform.parent.name == "HudCamera");
        var renderer = white.GetComponent<Renderer>();
        if (RepeatChampion) {
            // Recreate the missed fade-out before input, not after the
            // recovery window. The mod must never wake the hero for us.
            yield return Until(() => white.ActiveStateName == "Faded Out" && renderer.sharedMaterial.color.a < .01f,
                "original return fade finishes before fault injection", 5);
            white.SendEvent("FADE IN");
            yield return Until(() => renderer.sharedMaterial.color.a >= .98f, "injected opaque dream white overlay", 4);
            yield return new WaitForSecondsRealtime(2);
            if (wake.ActiveStateName != "Ready" || renderer.sharedMaterial.color.a < .98f)
                throw new Exception("Overlay recovery bypassed the native wake input");
        }
        // Native rematch return deliberately stays prostrate until a button press.
        wake.Fsm.Event(wake.Fsm.ActiveState.Actions.OfType<ListenForJump>().Single().wasPressed);
        yield return Until(() => AliveScene("Crossroads_10"), "champion native wake input restores personal control", 20);
        TraceDreamBlankers("awake");
        if (RepeatChampion) {
            if (renderer.sharedMaterial.color.a < .98f) throw new Exception("Expected a stuck overlay on return");
            yield return Until(() => renderer.sharedMaterial.color.a < .01f && white.ActiveStateName == "Faded Out",
                "only native dream blanker recovered", 6);
        } else if (renderer.sharedMaterial.color.a > .01f) throw new Exception("Native white overlay did not clear");
        foreach (var f in UnityEngine.Object.FindObjectsOfType<PlayMakerFSM>(true).Where(f => f.gameObject.scene.name.StartsWith("Crossroads_10", StringComparison.Ordinal) &&
            (f.name.IndexOf("Ghost", StringComparison.OrdinalIgnoreCase) >= 0 || f.FsmStates.SelectMany(s => s.Actions).Any(a =>
                a is SetPlayerDataBool b && b.boolName.Value == "falseKnightOrbsCollected" ||
                a is PlayerDataIntAdd i && i.intName.Value == "dreamOrbs")))) {
            Mark("CHAMPION reward FSM " + f.name + "/" + f.FsmName + " active=" + f.gameObject.activeInHierarchy + " state=" + f.ActiveStateName);
            Dump(f);
        }
        var rewardNpc = UnityEngine.Object.FindObjectsOfType<PlayMakerFSM>(true).Single(f => f.name == "Ghost False Knight NPC" && f.FsmName == "Conversation Control");
        if (host || RepeatChampion) {
            if (!rewardNpc.gameObject.activeInHierarchy) throw new Exception("Unclaimed champion reward ghost is absent");
            var control = rewardNpc.GetComponents<PlayMakerFSM>().Single(f => f.FsmName == "npc_control");
            HeroController.instance.transform.position = rewardNpc.transform.position + Vector3.right;
            Freeze();
            Physics2D.SyncTransforms();
            yield return Until(() => control.ActiveStateName == "In Range", "native champion spirit interaction range", 10);
            control.Fsm.Event(control.Fsm.ActiveState.Actions.OfType<ListenForUp>().Single().wasPressed);
            yield return Until(() => rewardNpc.ActiveStateName == "Defeated", "native champion spirit reward conversation", 10);
            rewardNpc.SendEvent("CONVO_FINISH");
        } else if (rewardNpc.gameObject.activeInHierarchy) throw new Exception("Claimed champion spirit became interactive again");
        // A previously claimed guest republishes its saved receipt to the host
        // before combat; the native conversation must not grant a second 300.
        var expected = RepeatChampion ? initialOrbs + 300 : host ? 300 : 230;
        yield return Until(() => PlayerData.instance.GetInt("dreamOrbs") == expected && PlayerData.instance.GetBool("falseKnightOrbsCollected"),
            "champion personal essence history expected=" + expected, 30);
        yield return Until(() => HeroController.instance.acceptingInput && !HeroController.instance.controlReqlinquished &&
            !PlayerData.instance.GetBool("disablePause"), "native champion reward conversation releases control", 10);
        Flag(role + ".champion-returned");
        yield return Until(() => Has((host ? "guest" : "host") + ".champion-returned"), "both native champion returns complete");
        yield return new WaitForSecondsRealtime(2);
        if (PlayerData.instance.GetInt("dreamOrbs") != expected || !PlayerData.instance.GetBool("falseKnightOrbsCollected") ||
            (!host && !RepeatChampion && rewardNpc.gameObject.activeInHierarchy))
            throw new Exception("Champion personal reward changed after teammate finished claiming");
        Mark("PASS champion personal reward stable after both claims; orbs=" + expected);
    }

    private IEnumerator ObserveChampionHazards(Dictionary<ulong, Entity> entities) {
        var frames = new List<float>(); var unique = new HashSet<ulong>(); var names = new HashSet<string>();
        int peak = 0, dormant = 0;
        while (GameManager.instance.sceneName == "Dream_01_False_Knight") {
            var count = 0; var inactive = 0;
            foreach (var entity in entities.Values) {
                if (entity.Type != EntityType.DynamicHazard) continue;
                unique.Add(entity.Id); count++;
                var go = entity.IsNativeAuthority ? entity.Object.Host : entity.Object.Client;
                if (go == null || !go.activeInHierarchy) inactive++;
                if (go != null) names.Add(go.name);
            }
            peak = Math.Max(peak, count); dormant = Math.Max(dormant, inactive);
            frames.Add(Time.unscaledDeltaTime * 1000);
            yield return null;
        }
        frames.Sort();
        if (frames.Count != 0) Mark("CHAMPION METRICS hazards=" + unique.Count + " peak=" + peak + " inactivePeak=" + dormant +
            " frames=" + frames.Count + " medianMs=" + frames[frames.Count/2] + " p95Ms=" + frames[frames.Count*95/100] +
            " p99Ms=" + frames[frames.Count*99/100] + " prefabs=" + string.Join(",", names.Take(15)));
    }

    private void TraceDreamBlankers(string phase) {
        foreach (var f in UnityEngine.Object.FindObjectsOfType<PlayMakerFSM>(true).Where(f => f.FsmName == "Blanker Control" || f.FsmName == "CameraFade")) {
            var renderer = f.GetComponent<Renderer>();
            Mark("BLANKER " + phase + " " + f.name + " parent=" + f.transform.parent?.name + " state=" + f.ActiveStateName + " active=" +
                f.gameObject.activeInHierarchy + " visible=" + renderer?.enabled + " sprite=" + f.GetComponent<tk2dBaseSprite>()?.color +
                " color=" + (renderer != null && renderer.sharedMaterial != null && renderer.sharedMaterial.HasProperty("_Color") ? renderer.sharedMaterial.color.ToString() : "-"));
            if (phase == "ready") Dump(f);
        }
    }
}
