using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Hkmp.Game.Client.Entity;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

namespace HollowConnect.Smoke;

public sealed partial class ColosseumProbe {
    private bool WaveTransferCase => testCase is "entrance-transfer" or "entrance-transfer-partial" or "entrance-control";

    private (Entity enemy, HealthManager health)[] WaveFighters() =>
        Field<Dictionary<ulong, Entity>>(ArenaManager, "_entities").Values
            .Where(e => e.Object.Host != null && e.Object.Host.activeInHierarchy && e.Object.Host.scene.name == ActiveScene)
            // Gold already has active, dormant actors from much later waves.
            .Where(e => trial != "Gold" || e.Type is not (EntityType.Beast or EntityType.Tamer) &&
                !(ActorWave(e.Object.Host.transform) is int future && future > wallWave))
            .Select(e => (enemy: e, health: e.Object.Host.GetComponent<HealthManager>()))
            .Where(p => p.health != null && !p.health.isDead && p.health.hp > 0)
            .OrderBy(p => p.enemy.Type == EntityType.PrimalAspid).ThenBy(p => p.enemy.Id).ToArray();

    private static bool CanDamageFighter(HealthManager h) => !h.IsInvincible && h.GetComponents<Collider2D>().Any(c => c.enabled);

    private void DefeatWaveFighter((Entity enemy, HealthManager health) target, FsmInt counter) {
        var before = counter.Value;
        var state = ArenaState("Battle Control");
        target.health.ApplyExtraDamage(target.health.hp);
        Log($"{trial.ToUpperInvariant()} DAMAGE {state} id={target.enemy.Id} type={target.enemy.Type} count={before}->{counter.Value}");
        Require(counter.Value == before - 1, "one real enemy death decrements Battle Enemies once");
    }

    private IEnumerator AdvanceToTransferWave(PlayMakerFSM battle, FsmInt counter, int destination) {
        var deadline = Time.realtimeSinceStartup + (trial == "Gold" ? 130 : 75);
        var prior = "";
        var changed = Time.realtimeSinceStartup;
        while (ArenaState("Battle Control") != "Wave " + destination) {
            var state = ArenaState("Battle Control");
            if (state != prior) {
                prior = state;
                changed = Time.realtimeSinceStartup;
                Log($"{trial} progress state={state} count={counter.Value}");
            }
            if (Time.realtimeSinceStartup > deadline || Time.realtimeSinceStartup - changed > 25) {
                SaveWallActors("wave-stalled");
                throw new TimeoutException($"{trial} stalled at {state}, count={counter.Value}, manager={ArenaState("Manager")}");
            }
            if (ArenaManager.IsSceneHost && state.StartsWith("Wave ", StringComparison.Ordinal) && int.TryParse(state.Substring(5), out wallWave)) {
                // Respect the original carry-over threshold. Gold's first wave
                // has two fighters but only one kill left before Wave 2. Later
                // cages release enemies at intervals, so fight them as they open.
                var threshold = battle.Fsm.ActiveState.Actions.OfType<IntCompare>().Single(a => a.Enabled && a.everyFrame).integer2.Value;
                var fighters = WaveFighters();
                if (trial == "Gold" && wallWave < 11 || fighters.Length == counter.Value && fighters.All(p => CanDamageFighter(p.health))) {
                    foreach (var target in fighters.Where(p => CanDamageFighter(p.health)).Take(counter.Value - threshold))
                        DefeatWaveFighter(target, counter);
                }
            }
            yield return new WaitForSecondsRealtime(.15f);
        }
        wallWave = destination;
    }

    private IEnumerator WaveTransfer() {
        var initial = role == first;
        var peer = host ? "guest" : "host";
        var transfer = testCase != "entrance-control";
        var partialClear = testCase == "entrance-transfer-partial";
        var gold = trial == "Gold";
        var targetWave = gold && !partialClear ? 15 : 11;
        var finalWave = gold ? 17 : 13;
        var population = gold ? 3 : 4;
        var label = trial.ToUpperInvariant();
        var battle = ArenaEntity.Object.Host.GetComponents<PlayMakerFSM>().SingleOrDefault(f => f.FsmName == "Battle Control");
        Require((gold || trial == "Silver") && In("Room_Colosseum_" + trial) && runtime.Shared && !runtime.LinkedHealthRuleEnabled &&
            ArenaManager.IsSceneHost == initial && battle != null && battle.gameObject.scene.name == ActiveScene,
            $"shared {trial} Battle Control in {ActiveScene}, first={first} authority={ArenaManager.IsSceneHost}");
        var counter = battle.FsmVariables.FindFsmInt("Battle Enemies");
        var wave = battle.FsmStates.Single(s => s.Name == "Wave " + targetWave);
        var original = wave.Actions.ToArray();
        var hasCounterAction = gold && partialClear
            ? original.OfType<SetIntValue>().Any(a => a.Enabled && !a.everyFrame && a.intValue.Value == population)
            : original.OfType<IntAdd>().Any(a => a.Enabled && !a.everyFrame && a.add.Value == 2);
        Require(counter != null && hasCounterAction && original.OfType<IntCompare>().Any(a => a.Enabled && a.everyFrame &&
            a.integer2.Value == 0 && a.equal?.Name == "WAVE END"), wave.Name + " has a one-shot count and a continuous native end condition");
        void TraceEntry(FsmState state) {
            if (state == wave) Log($"{label} ENTER {state.Name} started={battle.Fsm.Started} count={counter.Value} actions=" +
                string.Join(",", state.Actions.Where(a => a.Enabled).Select(a => a.GetType().Name)));
        }
        battle.Fsm.StateChanged += TraceEntry;
        yield return AdvanceToTransferWave(battle, counter, targetWave);
        if (initial) {
            yield return Until(() => WaveFighters().Count(p => CanDamageFighter(p.health)) == population, $"{wave.Name} has {population} hittable fighters", 10);
            var fighters = WaveFighters();
            Require(counter.Value == population && fighters.Length == population, "all fighters accounted for before departure");
            if (!gold) Require(fighters.Count(p => p.enemy.Type == EntityType.PrimalAspid) == 1 &&
                fighters.Count(p => p.enemy.Type == EntityType.VolatileGruzzer) == 3, "one Aspid and three Gruzzers in native Wave 11");
            if (!gold && partialClear) {
                // A bursting Gruzzer can kill another fighter while the player
                // is returning. Count only deaths witnessed by the old owner.
                foreach (var (enemy, health) in fighters.Skip(1)) {
                    health.OnDeath += () => {
                        Log($"SILVER additional native death id={enemy.Id} type={enemy.Type} count={counter.Value}");
                        Flag("silver.extra-death." + enemy.Id);
                    };
                }
            }
            if (partialClear) DefeatWaveFighter(fighters[0], counter);
            if (gold) File.WriteAllLines(Path.Combine(root, "gold-fighters.txt"), WaveFighters().Select(p => p.enemy.Id.ToString()));
        }
        var remaining = partialClear ? population - 1 : population;
        yield return Until(() => counter.Value == remaining, $"{wave.Name} snapshot has {remaining} enemies", 10);
        Require(ArenaManager.IsSceneHost == initial && battle.Fsm.Started == initial, "only the initial authority has started Battle Control");
        Flag(role + ".ready" + targetWave);
        yield return Until(() => Has(peer + ".ready" + targetWave), "both endpoints ready in " + wave.Name);
        if (transfer && initial) {
            battle.Fsm.StateChanged -= TraceEntry;
            var hero = HeroController.instance;
            var pressed = false;
            runtime.KeyPressed = key => key == CoopMod.Settings.GiveUpKey && !pressed && (pressed = true);
            PlayerData.instance.SetInt("health", 0);
            hero.StartCoroutine((IEnumerator)typeof(HeroController).GetMethod("Die", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(hero, null));
            yield return Until(() => runtime.Down || runtime.Returning, "initial authority enters personal death", 8);
            yield return Until(() => !runtime.Down && !runtime.Returning && !runtime.Resetting && ActiveScene == "Room_Colosseum_02" &&
                HeroController.instance.isHeroInPosition && !GameManager.instance.IsInSceneTransition, "formal death returns to the trial checkpoint", 45);
            Require(runtime.Connected && PlayerData.instance.GetBool("soulLimited"), "departed player stays connected with native death penalty");
            Flag(role + ".returned");
            yield return Until(() => Has(peer + ".wave" + finalWave), "survivor reached Wave " + finalWave, gold ? 90 : 50);
            yield break;
        }
        if (transfer) yield return Until(() => ArenaManager.IsSceneHost && battle.isActiveAndEnabled && battle.Fsm.Started,
            "survivor takes authority and starts the restored native Battle Control", 38);
        else yield return new WaitForSecondsRealtime(4);
        battle.Fsm.StateChanged -= TraceEntry;
        var authority = initial || transfer;
        if (!gold && partialClear) {
            remaining -= Directory.GetFiles(root, "silver.extra-death.*").Length;
            Log($"SILVER partial expected={remaining} live=" + string.Join(",", WaveFighters().Select(p => p.enemy.Id)));
            SaveWallActors("silver-partial");
            Require(remaining > 0 && WaveFighters().Length == remaining, "takeover population matches all witnessed deaths");
        }
        Log($"{label} RESUME authority={ArenaManager.IsSceneHost} state={ArenaState("Battle Control")} count={counter.Value} started={battle.Fsm.Started}");
        Require(ArenaManager.IsSceneHost == authority && ArenaState("Battle Control") == wave.Name && counter.Value == remaining &&
            wave.Actions.SequenceEqual(original), wave.Name + " retains its count and original action list after startup");
        if (!transfer) {
            Flag(role + ".count-checked");
            yield return Until(() => Has(peer + ".count-checked"), "both endpoints observe unchanged count before control kills");
        }
        if (authority) {
            SaveWallActors(trial.ToLowerInvariant() + "-resume");
            yield return Until(() => WaveFighters().Count(p => CanDamageFighter(p.health)) == remaining, "live fighters match the snapshot", 8);
            var live = WaveFighters();
            if (gold) Require(live.Select(p => p.enemy.Id.ToString()).SequenceEqual(File.ReadAllLines(Path.Combine(root, "gold-fighters.txt"))),
                "same Gold fighter identities before and after the handoff boundary");
            foreach (var target in live) {
                Require(battle.ActiveStateName == wave.Name && CanDamageFighter(target.health), wave.Name + " still active before each kill");
                DefeatWaveFighter(target, counter);
                yield return new WaitForSecondsRealtime(.2f);
            }
            SaveWallActors(trial.ToLowerInvariant() + "-clear");
            Require(counter.Value == 0 && WaveFighters().Length == 0, wave.Name + " clears with zero enemies and zero count");
        }
        if (gold) yield return GoldAfterClear(battle, counter, targetWave, authority);
        else yield return SilverAfterClear(counter, authority);
        Require(runtime.Connected && In("Room_Colosseum_" + trial) && !runtime.Resetting && ArenaManager.IsSceneHost == authority &&
            !PlayerData.instance.GetBool("colosseum" + trial + "Completed"), "trial continues with local input and no completion grant");
        Flag(role + ".wave" + finalWave);
        yield return Until(() => Has(peer + (transfer ? ".returned" : ".wave" + finalWave)), $"both {trial} endpoints observed");
        if (gold && !transfer) {
            // The authority's file marker can arrive before the cage's UDP
            // activation. Sample on the first visible replica, even if its
            // flight state or target is missing; neither is a wait condition.
            bool AspidVisible() => Field<Dictionary<ulong, Entity>>(ArenaManager, "_entities").Values.Any(e =>
                e.Type == EntityType.PrimalAspid && e.Object.Client != null && e.Object.Client.activeInHierarchy);
            if (!authority && !AspidVisible())
                yield return Until(AspidVisible, "Wave 17 first active Aspid replica after the authority's spawn", 3);
            TraceGoldControlExit();
        }
    }

    private bool goldFlightSynced, goldFlightRestored;

    private void TraceGoldControlExit() {
        // At the existing Wave 17 rendezvous the follower sees replicas. Its
        // native enemies are still inactive until Disconnect restores them.
        var authority = ArenaManager.IsSceneHost;
        foreach (var enemy in Field<Dictionary<ulong, Entity>>(ArenaManager, "_entities").Values) {
            var native = enemy.Object.Host;
            var visible = authority ? native : enemy.Object.Client;
            if (native == null || visible == null || !visible.activeInHierarchy || native.GetComponent<HealthManager>() == null ||
                enemy.Type is EntityType.Beast or EntityType.Tamer || ActorWave(native.transform) > wallWave) continue;
            var fsms = Field<HostClientPair<List<PlayMakerFSM>>>(enemy, "_fsms");
            var snapshots = Field<List<FsmSnapshot>>(enemy, "_fsmSnapshots");
            Log($"GOLD EXIT id={enemy.Id} type={enemy.Type} native={native.name} active={native.activeInHierarchy} " +
                $"visible={visible.name} states=" + string.Join(",", fsms.Host.Select((f, i) =>
                    f == null ? "destroyed" : $"{f.FsmName}:[native={f.ActiveStateName},snapshot={snapshots[i].CurrentState}]")));
            var index = fsms.Host.FindIndex(f => f != null && f.FsmName == "spitter");
            if (enemy.Type != EntityType.PrimalAspid || index < 0) continue;
            var spitter = fsms.Host[index];
            var snapshot = snapshots[index];
            bool TraceFlight(string phase, FsmState state) {
                if (state == null) return false;
                foreach (var fly in state.Actions.OfType<DistanceFly>().Where(a => a.Enabled)) {
                    var variables = spitter.FsmVariables.GameObjectVariables;
                    Log($"GOLD FLIGHT {phase} id={enemy.Id} started={spitter.Fsm.Started} state={state.Name} " +
                        $"snapshot={snapshot.CurrentState} target={fly.target?.Name}:{Describe(fly.target)} hero={Describe(HeroController.instance)} " +
                        "objects=" + string.Join(",", variables.Select((v, i) =>
                            $"{v.Name}:{Describe(v)} snapshot='{snapshot.Objects.ElementAtOrDefault(i)?.Replace("\n", "|") ?? "<unset>"}'")));
                    var slot = Array.FindIndex(variables, v => ReferenceEquals(v, fly.target));
                    return slot >= 0 && snapshot.Objects.ElementAtOrDefault(slot) == "hero" &&
                        HeroController.instance != null && fly.target?.Value == HeroController.instance.gameObject;
                }
                return false;
            }
            var flight = spitter.FsmStates.FirstOrDefault(s => s.Name == snapshot.CurrentState);
            goldFlightSynced = TraceFlight("before-disconnect", flight);
            if (!authority) {
                void OnRestore(FsmState state) {
                    spitter.Fsm.StateChanged -= OnRestore;
                    goldFlightRestored = TraceFlight("native-entry", state) && ReferenceEquals(state, flight);
                }
                spitter.Fsm.StateChanged += OnRestore;
            }
        }
    }

    private void CheckGoldControlExit() {
        // Assert only after normal disconnect, so a failure cannot skip or
        // interrupt the native restore that originally threw in DoBuzz.
        Require(goldFlightSynced, "Wave 17 Aspid flight snapshot and target both reference the local knight");
        if (role != first) Require(goldFlightRestored, "native Aspid resumes the synced flight with a live knight target");
    }

    private IEnumerator SilverAfterClear(FsmInt counter, bool authority) {
        yield return Until(() => ArenaState("Battle Control") == "Arena 4", "native Wave 11 end transitions to Arena 4", 10);
        yield return Until(() => ArenaState("Battle Control") == "Wave 12" && counter.Value > 0, "native Wave 12 adds enemies", 12);
        if (authority) {
            yield return Until(() => WaveFighters().Any(p => CanDamageFighter(p.health)), "Wave 12 spawns a hittable enemy", 10);
            DefeatWaveFighter(WaveFighters().Single(), counter);
        }
        yield return Until(() => ArenaState("Battle Control") == "Wave 13" && counter.Value > 0, "native Wave 13 adds enemies", 15);
    }

    private IEnumerator ClearGoldBatches(FsmInt counter) {
        // The last Squit is released by a later cage. Check each real spawn
        // and its decrement instead of requiring all three colliders at once.
        var defeated = new HashSet<ulong>();
        var deadline = Time.realtimeSinceStartup + 12;
        var last = "";
        while (defeated.Count < 3) {
            var fighters = WaveFighters();
            var observed = $"count={counter.Value} live=" + string.Join(",", fighters.Select(p =>
                $"{p.enemy.Id}:{p.enemy.Type}:hp={p.health.hp}:hittable={CanDamageFighter(p.health)}:owner={Field<GameObject>(p.health, "battleScene")?.name}"));
            if (last != observed) { Log("GOLD Wave 16 " + observed); last = observed; }
            if (Time.realtimeSinceStartup > deadline || ArenaState("Battle Control") != "Wave 16") {
                SaveGoldActors("wave16-stalled");
                SaveWallActors("gold-wave16-stalled");
                foreach (var fsm in ArenaEntity.Object.Host.GetComponentsInChildren<PlayMakerFSM>(true).Where(f => ActorWave(f.transform) == 16)) {
                    Log($"GOLD Wave 16 {WallPath(fsm.transform)}/{fsm.FsmName}={fsm.ActiveStateName} active={fsm.isActiveAndEnabled} " +
                        string.Join(",", fsm.FsmVariables.GameObjectVariables.Select(v => $"{v.Name}={v.Value?.name}:{v.Value?.activeInHierarchy}")));
                }
                throw new TimeoutException($"Gold {ArenaState("Battle Control")} after {defeated.Count} Wave 16 kills, {observed}");
            }
            foreach (var fighter in fighters.Where(p => CanDamageFighter(p.health))) {
                Require(defeated.Add(fighter.enemy.Id), "distinct native Wave 16 fighter");
                DefeatWaveFighter(fighter, counter);
            }
            yield return new WaitForSecondsRealtime(.12f);
        }
        Require(defeated.Count == 3 && counter.Value == 0 && WaveFighters().Length == 0, "Wave 16 releases and clears both batches");
    }

    private IEnumerator GoldAfterClear(PlayMakerFSM battle, FsmInt counter, int targetWave, bool authority) {
        if (targetWave == 11) {
            yield return Until(() => ArenaState("Battle Control") == "Wave 12" && counter.Value == 2, "native Wave 12 after Gold hopper cleanup", 12);
            yield return AdvanceToTransferWave(battle, counter, 15);
            if (authority) {
                yield return Until(() => WaveFighters().Count(p => CanDamageFighter(p.health)) == 3, "Wave 15 adds two fighters to one survivor", 10);
                foreach (var fighter in WaveFighters()) DefeatWaveFighter(fighter, counter);
            }
        }
        yield return Until(() => ArenaState("Battle Control") == "Garpedes 1" && counter.Value == 0, "native Garpedes 1 after Wave 15", 10);
        yield return Until(() => ArenaState("Battle Control") == "Wave 16" && counter.Value == 3, "native Wave 16 starts after Garpedes", 15);
        wallWave = 16;
        if (authority) yield return ClearGoldBatches(counter);
        yield return Until(() => ArenaState("Battle Control") == "Wave 17" && counter.Value == 3, "native Wave 17 adds enemies", 15);
        wallWave = 17;
        if (authority) {
            yield return Until(() => WaveFighters().Any(p => CanDamageFighter(p.health)), "Wave 17 spawns a hittable enemy", 10);
            SaveWallActors("gold-next");
        }
    }
}
