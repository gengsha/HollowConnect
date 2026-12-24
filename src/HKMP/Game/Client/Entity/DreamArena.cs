using System;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Hkmp.Game.Client.Entity;

// Dream traversal is personal. A remote intro or an authority change can send
// CLOSE while the local hero is still on the platforms above the fight.
internal static class DreamArena {
    private const string Kin = "Dream_03_Infected_Knight";
    private const string Champion = "Dream_01_False_Knight";
    private static PlayMakerFSM[] gates;
    private static bool pending;
    private static uint visit, epoch;

    internal static void Clear() { gates = null; pending = false; DreamEntrance.Clear(); }

    private static bool Inside() {
        var hero = HeroController.instance;
        if (hero == null || !hero.isHeroInPosition || hero.cState.dead || hero.cState.hazardDeath ||
            hero.cState.transitioning || CoopContext.LocalRescueDown?.Invoke() == true) return false;
        var p = hero.transform.position;
        var left = gates[0].transform.position; var right = gates[1].transform.position;
        return p.x > left.x + 1 && p.x < right.x - 1 && p.y > left.y - 6 && p.y < left.y + 8;
    }

    internal static bool Defer(HutongGames.PlayMaker.Fsm receiver, string signal) {
        if (signal is not ("DREAM GATE CLOSE" or "DREAM GATE OPEN") || receiver?.Name != "Control" ||
            CoopContext.LocalScene is not (Kin or Champion)) return false;
        var go = receiver.GameObject;
        if (go == null || go.scene.name != CoopContext.LocalScene || !go.name.StartsWith("Dream Gate", StringComparison.Ordinal)) return false;
        if (signal == "DREAM GATE OPEN") { Clear(); return false; }
        if (CoopContext.Resetting || EntityReferences.Entities == null || EntityReferences.Entities.Count == 0) return false;
        if (gates != null && (visit != CoopContext.LocalVisit || epoch != CoopContext.Epoch || gates[0] == null || gates[1] == null)) Clear();
        if (gates == null) {
            var pair = Object.FindObjectsOfType<PlayMakerFSM>().Where(f => f.gameObject.scene == go.scene &&
                f.FsmName == "Control" && f.name.StartsWith("Dream Gate", StringComparison.Ordinal) &&
                f.FsmStates.Any(s => s.Name == "Init" && s.Transitions.Any(t => t.EventName == signal && t.ToState == "Close")))
                .OrderBy(f => f.transform.position.x).ToArray();
            if (pair.Length != 2 || Mathf.Abs(pair[0].transform.position.y - pair[1].transform.position.y) > 2) return false;
            gates = pair; visit = CoopContext.LocalVisit; epoch = CoopContext.Epoch;
        }
        if (go != gates[0].gameObject && go != gates[1].gameObject || Inside()) return false;
        pending = true;
        return true;
    }

    internal static void Tick() {
        DreamEntrance.Tick();
        if (!pending) return;
        if (CoopContext.Resetting || visit != CoopContext.LocalVisit || epoch != CoopContext.Epoch ||
            gates[0] == null || gates[1] == null || gates[0].gameObject.scene.name != CoopContext.LocalScene ||
            gates[0].gameObject.scene != UnityEngine.SceneManagement.SceneManager.GetActiveScene()) { Clear(); return; }
        if (!Inside()) return;
        pending = false;
        // Never close after a completed encounter, or activate a dormant boss.
        var expected = CoopContext.LocalScene == Kin ? EntityType.LostKin : EntityType.FalseKnight;
        if (!LiveBody(expected)) return;
        foreach (var gate in gates) if (gate.ActiveStateName == "Init") gate.SendEvent("DREAM GATE CLOSE");
    }

    internal static bool LiveBody(EntityType type) {
        if (EntityReferences.Entities == null) return false;
        foreach (var e in EntityReferences.Entities.Values) {
            if (e.Type != type || e.SourceScene != CoopContext.LocalScene) continue;
            var body = e.IsNativeAuthority ? e.Object.Host : e.Object.Client;
            if (body != null && body.activeInHierarchy && body.GetComponent<HealthManager>() is { isDead: false, hp: > 0 }) return true;
        }
        return false;
    }

    // The pre-instantiated corpse is a separate synchronized entity. Its
    // active bit alone must not start the native death outro during takeover.
    internal static bool ContradictsLiveKin() => CoopContext.LocalScene == Kin && LiveBody(EntityType.LostKin);
}
