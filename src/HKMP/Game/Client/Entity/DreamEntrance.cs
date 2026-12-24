using System.Linq;
using UnityEngine;
using UnityScenes = UnityEngine.SceneManagement.SceneManager;

namespace Hkmp.Game.Client.Entity;

// These encounters have one local entrance, not the paired dream gates.
// Keep the traversal side and the combat side distinct even on a late join.
internal static class DreamEntrance {
    private const string Tyrant = "Dream_02_Mage_Lord";
    private const string White = "Dream_04_White_Defender";
    private static PlayMakerFSM entrance;
    private static uint visit, epoch;
    private static bool pending;

    internal static void Clear() { entrance = null; pending = false; }

    private static bool Current(string scene) => entrance != null && visit == CoopContext.LocalVisit &&
        epoch == CoopContext.Epoch && entrance.gameObject.scene.name == scene &&
        entrance.gameObject.scene == UnityScenes.GetActiveScene();

    private static bool Bind(string scene) {
        if (CoopContext.Resetting || scene != CoopContext.LocalScene) return false;
        if (Current(scene)) return true;
        Clear();
        var gate = GameObject.Find(scene == Tyrant ? "Dream Gate" : "Battle Gate (1)");
        if (gate == null || gate.scene.name != scene || gate.scene != UnityScenes.GetActiveScene()) return false;
        var fsm = gate.GetComponents<PlayMakerFSM>().FirstOrDefault(f => f.FsmName == (scene == Tyrant ? "Control" : "BG Control"));
        if (fsm == null || !fsm.isActiveAndEnabled) return false;
        entrance = fsm; visit = CoopContext.LocalVisit; epoch = CoopContext.Epoch;
        return true;
    }

    private static bool Inside(string scene, HeroController hero) {
        if (hero == null || !hero.isHeroInPosition || hero.cState.dead || hero.cState.hazardDeath ||
            hero.cState.transitioning || CoopContext.LocalRescueDown?.Invoke() == true) return false;
        var delta = hero.transform.position - entrance.transform.position;
        // Tyrant's approach passes *under* the upper arena, so X alone
        // would seal the entrance while the local hero is still climbing.
        return scene == Tyrant ? delta.x < -1 && delta.y > -2 : delta.x > 1;
    }

    internal static bool SkipRemoteRoar(Entity source, HutongGames.PlayMaker.Fsm receiver) {
        if (receiver?.Name != "Roar Lock" || source == null || source.IsNativeAuthority ||
            (source.Type, source.SourceScene) is not ((EntityType.SoulTyrant, Tyrant) or (EntityType.WhiteDefender, White))) return false;
        var hero = HeroController.instance;
        return hero != null && receiver.GameObject == hero.gameObject && Bind(source.SourceScene) && !Inside(source.SourceScene, hero);
    }

    // Quick Start's CLOSE is a one-shot broadcast. Replicated combat state
    // also reaches a rejoining peer that missed the original broadcast.
    internal static void ObserveTyrant(string scene, string fsm, string state) {
        if (scene != Tyrant || fsm != "Mage Lord" || string.IsNullOrEmpty(state) ||
            state is "Pause" or "Init" or "Sleep" or "Encountered?" or "GG Enter" || !Bind(scene)) return;
        pending = entrance.ActiveStateName == "Init";
    }

    internal static void Tick() {
        if (!pending) return;
        if (CoopContext.Resetting || CoopContext.LocalScene != Tyrant || !Current(Tyrant)) { Clear(); return; }
        if (!Inside(Tyrant, HeroController.instance)) return;
        pending = false;
        // The phase-two object already has HP while dormant. Only the live
        // first body and its own gate are relevant here.
        if (entrance.isActiveAndEnabled && entrance.ActiveStateName == "Init" &&
            entrance.Fsm.ActiveState.Transitions.Any(t => t.EventName == "DREAM GATE CLOSE" && t.ToState == "Close") &&
            DreamArena.LiveBody(EntityType.SoulTyrant))
            entrance.SendEvent("DREAM GATE CLOSE");
    }
}
