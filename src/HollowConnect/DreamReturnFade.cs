using HollowConnect.Core;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace HollowConnect;

public sealed partial class CoopRuntime {
    private string dreamReturnRoom;
    private float dreamReturnDeadline, stableWakeSince;

    private void ObserveDreamReturn(Scene from, Scene to) {
        dreamReturnRoom = null;
        // Only these story dreams share the verified Dream Return / white
        // blanker sequence. Godhome, arbitrary warps and other fades stay native.
        if (!Connected || (from.name, to.name) is not (
            ("Dream_01_False_Knight", "Crossroads_10") or
            ("Dream_02_Mage_Lord", "Ruins1_24") or
            ("Dream_03_Infected_Knight", "Abyss_19") or
            ("Dream_04_White_Defender", "Waterways_15") or
            ("Dream_Mighty_Zote", "Room_Bretta_Basement"))) return;
        dreamReturnRoom = to.name;
        stableWakeSince = 0;
        dreamReturnDeadline = Time.time + 30;
    }

    // The dream's own Prostrate state normally sends FADE OUT. If that
    // one-shot signal was missed, retry it only on the native white HUD
    // blanker, after the wake FSM has returned control. Never skip Ready,
    // dismiss a menu/cutscene, change camera state or force a scene load.
    private void TickDreamReturnFade() {
        if (dreamReturnRoom == null) return;
        var gm = GameManager.instance; var hero = HeroController.instance;
        if (!Connected || gm == null || gm.sceneName != dreamReturnRoom || Time.time > dreamReturnDeadline) {
            dreamReturnRoom = null; return;
        }
        if (gm.IsInSceneTransition || !gm.HasFinishedEnteringScene || gm.isPaused || !Playable || Down || Returning ||
            Resetting || changingScene || hero == null || !hero.isHeroInPosition || !hero.acceptingInput ||
            hero.controlReqlinquished || hero.cState.dead || hero.cState.hazardDeath || hero.cState.transitioning) {
            stableWakeSince = 0; return;
        }
        if (stableWakeSince == 0) stableWakeSince = Time.time;
        if (Time.time - stableWakeSince < 1.5f) return;
        dreamReturnRoom = null;
        if (hero.GetComponents<PlayMakerFSM>().FirstOrDefault(f => f.FsmName == "Dream Return")?.ActiveStateName != "Idle") return;
        var white = GameCameras.instance?.hudCamera?.transform.Find("Blanker White");
        if (white == null || white.GetComponent<Renderer>() is not { enabled: true } renderer ||
            renderer.sharedMaterial == null || !renderer.sharedMaterial.HasProperty("_Color") || renderer.sharedMaterial.color.a < .98f) return;
        var control = white.GetComponents<PlayMakerFSM>().FirstOrDefault(f => f.isActiveAndEnabled && f.FsmName == "Blanker Control");
        if (control == null || control.ActiveStateName != "Fade In" ||
            !control.Fsm.ActiveState.Transitions.Any(t => t.EventName == "FADE OUT" && t.ToState == "Fade Out")) return;
        control.SendEvent("FADE OUT");
        DebugEvent("dream-return-fade-retry", DebugEventSeverity.Warning);
        CoopMod.Instance?.Log("Retried stuck dream return white fade in " + gm.sceneName);
    }
}
