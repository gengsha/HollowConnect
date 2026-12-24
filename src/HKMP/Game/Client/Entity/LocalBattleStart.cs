using System.Linq;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

namespace Hkmp.Game.Client.Entity;

// A peer can enter a local arena before the scene authority does. Start the
// native battle simulation there, retaining entrance doors/camera until that
// player's own hero enters. Enemy activation, timers and counters stay native.
internal sealed class LocalBattleStart {
    private readonly PlayMakerFSM battle;
    private readonly Collider2D trigger;
    private readonly FsmEvent start;
    private readonly FsmState entry;
    private readonly PlayMakerFSM wake;
    private readonly string wakeSignal;
    private readonly string wakeState;
    private readonly SendEventByName waveStart;
    private readonly SendEventByName collectorWake;
    private bool wakeFinished;
    private FsmStateAction[] presentation;
    private bool pendingPresentation;

    private LocalBattleStart(PlayMakerFSM battle, Collider2D trigger, FsmEvent start, FsmState entry,
        PlayMakerFSM wake = null, SendEventByName waveStart = null, SendEventByName collectorWake = null) {
        this.battle = battle; this.trigger = trigger; this.start = start; this.entry = entry;
        this.wake = wake; this.waveStart = waveStart;
        this.collectorWake = collectorWake;
    }
    private LocalBattleStart(PlayMakerFSM battle, PlayMakerFSM wake, string signal, string wakeState = null) {
        this.battle = battle; this.wake = wake; wakeSignal = signal; this.wakeState = wakeState;
    }
    // The first-wave entity carries the request. The wave controller is
    // still needed before that enemy activates and after it has been killed.
    internal bool UsesSceneController => waveStart != null || collectorWake != null;
    internal static bool IsGardenScene(string scene) => scene is "Fungus3_05" or "Fungus3_10";

    private static LocalBattleStart FindGardenStart(GameObject anchor, EntityType type) {
        // One native anchor per room, the only child of its first wave.
        if (!(anchor.scene.name == "Fungus3_05" && type == EntityType.MantisPetraSummon && anchor.name == "Dragonfly Summon" ||
              anchor.scene.name == "Fungus3_10" && type == EntityType.MantisTraitor && anchor.name == "Mantis Heavy")) return null;
        var wave = anchor.transform.parent;
        var controller = wave == null ? null : wave.parent;
        if (wave == null || wave.name != "Wave 1" || controller == null || controller.name != "Battle Scene" ||
            controller.gameObject.scene != anchor.scene || !LocalBattleCompletion.IsLocal(controller.gameObject)) return null;
        var battle = controller.gameObject.LocateMyFSM("Battle Control");
        if (battle == null || battle.GetComponent<Collider2D>() is not { isTrigger: true } trigger) return null;
        var init = battle.FsmStates.FirstOrDefault(s => s.Name == "Init");
        var entry = battle.FsmStates.FirstOrDefault(s => s.Name == "Wave 1");
        var collision = init?.Actions.OfType<Trigger2dEvent>().FirstOrDefault(a => a.Enabled &&
            a.trigger == PlayMakerUnity2d.Trigger2DType.OnTriggerEnter2D && a.sendEvent?.Name == "HIT");
        var summon = entry?.Actions.OfType<SendEventByName>().FirstOrDefault(a => a.Enabled && !a.everyFrame &&
            a.sendEvent.Value == "SUMMON" && a.delay.Value < .001f && a.eventTarget?.target == FsmEventTarget.EventTarget.GameObject &&
            a.eventTarget.sendToChildren.Value);
        return collision != null && summon != null && init.Transitions.Any(t => t.EventName == "HIT" && t.ToState == entry.Name)
            ? new LocalBattleStart(battle, trigger, collision.sendEvent, entry, waveStart: summon) : null;
    }
    // Staged sentries wait off-map. Only the native controller knows how to
    // position them and which later waves use activation instead of SPAWN.
    // Bind one stable original child, never a clone or an arbitrary room enemy.
    private static LocalBattleStart FindSpawnWave(GameObject anchor) {
        var wave = anchor.transform.parent;
        if (wave == null || wave.name != "Wave 1" || anchor.transform.GetSiblingIndex() != 0 ||
            wave.parent == null || anchor.GetComponent<HealthManager>() == null) return null;
        var controller = wave.parent.gameObject;
        if (!LocalBattleCompletion.IsLocal(controller)) return null;
        var battle = controller.LocateMyFSM("Battle Control");
        if (battle == null || battle.GetComponent<Collider2D>() is not { isTrigger: true } trigger) return null;
        var entry = battle.FsmStates.FirstOrDefault(s => s.Name == wave.name);
        if (entry == null || !entry.Actions.OfType<SetIntValue>().Any(a => a.Enabled &&
                a.intVariable?.Name == "Battle Enemies" && a.intValue.Value > 0) ||
            !entry.Actions.OfType<SetPosition>().Any(a => a.Enabled && !a.everyFrame)) return null;
        var signals = entry.Actions.OfType<SendEventByName>().Where(a => a.Enabled && !a.everyFrame && a.delay.Value < .001f);
        var spawn = signals.FirstOrDefault(a => a.sendEvent.Value == "BATTLE SPAWN");
        if (spawn == null || !signals.Any(a => a.sendEvent.Value == "BG CLOSE")) return null;
        foreach (var state in battle.FsmStates) {
            var collision = state.Actions.OfType<Trigger2dEvent>().FirstOrDefault(a => a.Enabled &&
                a.trigger == PlayMakerUnity2d.Trigger2DType.OnTriggerEnter2D && a.sendEvent != null &&
                state.Transitions.Any(t => t.EventName == a.sendEvent.Name && t.ToState == entry.Name));
            if (collision != null) return new LocalBattleStart(battle, trigger, collision.sendEvent, entry, waveStart: spawn);
        }
        return null;
    }

    internal static LocalBattleStart Find(GameObject boss, EntityType type) {
        if (type == EntityType.TheCollector && boss.scene.name == "Ruins2_11_boss" && CoopContext.LocalScene == "Ruins2_11") {
            // Story Collector is a child activated by the tower controller.
            // Godhome uses a different entrance and does not use this binding.
            var tower = boss.transform.parent?.GetComponent<Collider2D>();
            var controller = tower != null && tower.name == "Battle Scene" && tower.isTrigger &&
                             LocalBattleCompletion.IsLocal(tower.gameObject) ? tower.gameObject.LocateMyFSM("Control") : null;
            var control = boss.LocateMyFSM("Control");
            var init = controller?.FsmStates.FirstOrDefault(s => s.Name == "Init");
            var start = controller?.FsmStates.FirstOrDefault(s => s.Name == "Start");
            var hit = init?.Actions.OfType<Trigger2dEvent>().SingleOrDefault(a => a.Enabled &&
                a.trigger == PlayMakerUnity2d.Trigger2DType.OnTriggerEnter2D && a.sendEvent?.Name == "HIT");
            var signal = start?.Actions.OfType<SendEventByName>().SingleOrDefault(a => a.Enabled && !a.everyFrame &&
                a.sendEvent.Value == "WAKE" && a.delay.Value < .001f);
            if (hit != null && signal != null && init.Transitions.Any(t => t.EventName == "HIT" && t.ToState == "Start") &&
                control?.FsmStates.Any(s => s.Name == "Sleep" && s.Transitions.Any(t => t.EventName == "WAKE")) == true) {
                return new LocalBattleStart(controller, tower, hit.sendEvent, start, control, collectorWake: signal);
            }
        }
        var spawnWave = FindSpawnWave(boss);
        if (spawnWave != null) return spawnWave;
        if (IsGardenScene(boss.scene.name)) {
            var garden = FindGardenStart(boss, type);
            if (garden != null) return garden;
        }
        if (type == EntityType.MossKnight && boss.scene.name == "Fungus1_32" && boss.name == "Moss Knight B") {
            var control = boss.LocateMyFSM("Moss Knight Control");
            var mossBattle = boss.scene.GetRootGameObjects().FirstOrDefault(o => o.name == "Battle Scene v2")?.LocateMyFSM("Battle Control");
            // Only the arena's first knight needs this broadcast. Its native
            // controller and gates can still wait for the local player's entry.
            if (mossBattle != null && LocalBattleCompletion.IsLocal(mossBattle.gameObject) &&
                control != null && control.FsmStates.Any(s => s.Name == "Sleep" && s.Transitions.Any(t => t.EventName == "BATTLE START")))
                return new LocalBattleStart(mossBattle, control, "BATTLE START", "Sleep");
        }
        // The Waterways controller lives in the main scene; its boss lives
        // in the additive scene. DUNG START follows a native 1.5s intro wait.
        // Forward only that emitted wake, never the other player's gate/intro.
        if (type == EntityType.DungDefender && boss.scene.name == "Waterways_05_boss" &&
            CoopContext.LocalScene == "Waterways_05") {
            var wake = boss.GetComponents<PlayMakerFSM>().SingleOrDefault(f => f.FsmName == "Dung Defender" &&
                f.FsmStates.Any(s => s.Transitions.Any(t => t.EventName == "DUNG START")));
            var controllers = UnityEngine.Object.FindObjectsOfType<PlayMakerFSM>(true).Where(f =>
                f.gameObject.scene.name == CoopContext.LocalScene && f.FsmName == "Battle Scene" &&
                LocalBattleCompletion.IsLocal(f.gameObject) && f.GetComponent<Collider2D>() is { isTrigger: true } &&
                f.FsmStates.SelectMany(s => s.Actions).OfType<SendEventByName>().Any(a => a.Enabled &&
                    !a.everyFrame && a.sendEvent.Value == "DUNG START" && a.delay.Value < .001f &&
                    a.eventTarget.target == FsmEventTarget.EventTarget.BroadcastAll)).ToArray();
            if (wake != null && controllers.Length == 1) return new LocalBattleStart(controllers[0], wake, "DUNG START");
        }
        if (!BossDefeatSignals.IsBoss(type) || !boss.GetComponents<PlayMakerFSM>()
            .Any(f => f.FsmStates.Any(s => s.Transitions.Any(t => t.EventName == "BATTLE START")))) return null;
        var candidates = UnityEngine.Object.FindObjectsOfType<PlayMakerFSM>(true).Where(f =>
            f.gameObject.scene == boss.scene && f.FsmName == "Battle Control" && LocalBattleCompletion.IsLocal(f.gameObject) &&
            f.GetComponent<Collider2D>() is { isTrigger: true }).ToArray();
        if (candidates.Length != 1) return null;
        var battle = candidates[0];
        foreach (var state in battle.FsmStates) {
            foreach (var action in state.Actions.OfType<Trigger2dEvent>().Where(a => a.Enabled &&
                a.trigger == PlayMakerUnity2d.Trigger2DType.OnTriggerEnter2D && a.sendEvent != null)) {
                var transition = state.Transitions.FirstOrDefault(t => t.EventName == action.sendEvent.Name);
                var entered = battle.FsmStates.FirstOrDefault(s => s.Name == transition?.ToState);
                if (entered == null || !entered.Actions.OfType<SendEventByName>().Any(a => a.Enabled &&
                    a.sendEvent.Value == "BATTLE START" && a.delay.Value < .001f &&
                    a.eventTarget.target == FsmEventTarget.EventTarget.BroadcastAll)) continue;
                // Only support the immediate native entry boundary. Do not
                // defer asynchronous actions or arbitrary progression logic.
                var shadeWake = type == EntityType.SoulWarrior && boss.scene.name == "Ruins1_31b"
                    ? boss.GetComponents<PlayMakerFSM>().SingleOrDefault(f => f.FsmName == "Mage Knight" &&
                        f.FsmStates.Any(s => s.Name == "Sleep" && s.Transitions.Any(t => t.EventName == "BATTLE START")))
                    : null;
                return new LocalBattleStart(battle, battle.GetComponent<Collider2D>(), action.sendEvent, entered, shadeWake);
            }
        }
        return null;
    }
    internal bool Matches(FsmStateAction action) => battle != null && ReferenceEquals(battle.Fsm, action.Fsm) &&
        (waveStart != null ? ReferenceEquals(waveStart, action) : collectorWake != null ? ReferenceEquals(collectorWake, action) : action is SendEventByName send &&
            send.sendEvent.Value == (wakeSignal ?? "BATTLE START") && (wakeState == null || action.State.Name == "Start"));
    private bool LocalHeroInside() {
        var hero = HeroController.instance;
        return hero != null && hero.gameObject.activeInHierarchy && trigger != null && trigger.enabled &&
            trigger.OverlapPoint(hero.transform.position);
    }
    private bool NativeCombatStarted() => collectorWake != null ? battle.ActiveStateName == "Start" :
        battle.ActiveStateName == "Battling" && battle.FsmVariables.FindFsmInt("Battle Enemies") is { Value: > 0 };

    // Ruins1_31b is bound to the native Mage Knight Sleep transition above.
    // If the one-shot start observation was missed on a replica, its local
    // controller can still prove the encounter really began. No activation
    // or counter change is performed here, and a terminal boss cannot retry.
    internal bool CanRecoverShadeSoulRequest() => wake != null && wakeSignal == null &&
        wake.gameObject.scene.name == "Ruins1_31b" && battle != null && battle.isActiveAndEnabled &&
        NativeCombatStarted() && wake.GetComponent<HealthManager>() is { isDead: false, hp: > 0 };

    internal void ResumeDormantBoss() {
        if (wakeFinished || wakeSignal != null || battle == null || !battle.isActiveAndEnabled || !NativeCombatStarted() ||
            wake == null || !wake.isActiveAndEnabled || wake.ActiveStateName != "Sleep" ||
            wake.GetComponent<HealthManager>() is not { isDead: false, hp: > 0 }) return;

        // The local controller already crossed its native combat boundary.
        // Deliver a missed event when the authoritative boss becomes ready.
        wakeFinished = true;
        wake.SendEvent(collectorWake != null ? "WAKE" : "BATTLE START");
    }

    internal void Tick() {
        if (wakeSignal != null) {
            // Accepted requests and takeover receipts may repeat. Only the
            // native dormant transition consumes this event; never rewind AI.
            if (wakeFinished || !wake.enabled || !wake.gameObject.activeInHierarchy ||
                wake.Fsm.ActiveState == null || wake.ActiveStateName == "Init") return;
            if (wakeState != null && (wake.ActiveStateName != wakeState ||
                wake.GetComponent<HealthManager>() is not { isDead: false, hp: > 0 })) return;
            wakeFinished = true;
            if (wake.Fsm.ActiveState.Transitions.Any(t => t.EventName == wakeSignal)) wake.SendEvent(wakeSignal);
            return;
        }
        if (battle == null || !battle.enabled || !battle.gameObject.activeInHierarchy) return;
        if (pendingPresentation) {
            var counter = battle.FsmVariables.FindFsmInt("Battle Enemies");
            // Counters legitimately reach zero between waves.
            if (collectorWake != null ? !NativeCombatStarted() :
                waveStart != null ? battle.ActiveStateName is "End Pause" or "End Wait" or "End" : counter == null || counter.Value <= 0) {
                pendingPresentation = false;
                return;
            }
            if (!LocalHeroInside()) return;
            pendingPresentation = false;
            foreach (var action in presentation) action.OnEnter();
            return;
        }
        if (battle.Fsm.ActiveState?.Transitions.Any(t => t.EventName == start.Name) != true) return;
        // Native Init resolves camera GameObject variables after entities
        // are constructed; classify their actual targets at entry time.
        presentation = entry.Actions.Where(a => a.Enabled &&
            (a is SendEventByName send && send.sendEvent.Value == "BG CLOSE" && send.delay.Value < .001f ||
             a is ActivateGameObject activate && activate.activate.Value &&
             battle.Fsm.GetOwnerDefaultTarget(activate.gameObject)?.GetComponent<CameraLockArea>() != null)).ToArray();
        var defer = !LocalHeroInside();
        if (defer) foreach (var action in presentation) action.Enabled = false;
        try {
            battle.SendEvent(start.Name);
            pendingPresentation = defer;
        } finally {
            if (defer) foreach (var action in presentation) action.Enabled = true;
        }
    }
}
