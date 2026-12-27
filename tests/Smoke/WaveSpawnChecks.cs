using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Hkmp.Game.Client.Entity;
using UnityEngine;

namespace HollowConnect.Smoke;

public sealed partial class ProgressProbe {
    // Exercise native triggers and death receipts, never inject spawn or gate events.
    private IEnumerator WaveSpawnChecks() {
        var (scene, gate, outside, inside, counts) = WaveSpawnCase switch {
            "city" => ("Ruins2_09", "bot1", new Vector2(10, 5), new Vector2(35, 5), new[] { 2, 2, 3, 3 }),
            "water" => ("Waterways_13", "left1", new Vector2(45, 66), new Vector2(71, 67), new[] { 2, 2, 2 }),
            "cycle" or "host" or "peer" => ("Ruins1_05", "right2", new Vector2(9, 152.5f), new Vector2(23, 152.5f), new[] { 1, 2 }),
            _ => throw new System.ArgumentException("Unknown wave spawn case " + WaveSpawnCase)
        };
        var manager = Field<EntityManager>(engine.ClientManager, "_entityManager");
        var cycle = WaveSpawnCase == "cycle";
        var authority = cycle ? !host : host;
        var initiator = WaveSpawnCase == "host" ? host : !authority;
        yield return Until(() => runtime.Peers.Count == 1 && AliveScene("Town"), "both peers ready", 25);
        if (Has(role + ".failed")) yield break;
        if (!authority) yield return Until(() => Has("wave.outside"), "authority in scene first", 25);
        PlayMakerFSM battle = null;
        PlayMakerFSM[] gates = null;
        bool Blocks(PlayMakerFSM f) => f.GetComponentsInChildren<Collider2D>(true)
            .Any(c => c.enabled && !c.isTrigger && c.gameObject.activeInHierarchy);
        // Waterways has a third, initially locked exit. It must open at End,
        // but unlike the two entrances it must not open before the battle.
        bool EntranceReady() => gates.All(g => Blocks(g) == (scene == "Waterways_13" && g.name == "Battle Gate (1)" &&
            g.FsmVariables.FindFsmBool("Start Closed")?.Value == true));
        void Position(Vector2 pos) {
            Freeze(); HeroController.instance.transform.position = pos; Physics2D.SyncTransforms();
        }
        IEnumerator Visit(string entry, bool expectedAuthority) {
            GameManager.instance.BeginSceneTransition(new GameManager.SceneLoadInfo { SceneName = scene, EntryGateName = entry,
                Visualization = GameManager.SceneLoadVisualizations.Default, WaitForSceneTransitionCameraFade = true });
            yield return Until(() => AliveScene(scene) && engine.ClientManager.SceneSnapshotReady, "entered " + scene, 18);
            Position(outside);
            var fs = Object.FindObjectsOfType<PlayMakerFSM>(true).Where(f => f.gameObject.scene.name == scene).ToArray();
            battle = fs.Single(f => f.FsmName == "Battle Control");
            gates = fs.Where(f => f.FsmName == "BG Control").ToArray();
            Mark($"WAVE {scene} authority={manager.IsSceneHost} state={battle.ActiveStateName} gates={gates.Length} trigger={battle.GetComponent<Collider2D>()?.bounds}");
            ResourceCheck(manager.IsSceneHost == expectedAuthority && gates.Length == (scene == "Waterways_13" ? 3 : 2) &&
                !battle.GetComponent<Collider2D>().OverlapPoint(outside), "native outside position and gate count");
            yield return new WaitForSecondsRealtime(.4f);
            ResourceCheck(EntranceReady(), "native entrance gates open and exit in its initial state");
        }
        yield return Visit(gate, authority);
        if (authority) Flag("wave.outside");
        if (initiator) {
            Position(inside);
            yield return Until(() => battle.ActiveStateName == "Wave 1" && gates.All(Blocks), "native local gates close");
            Flag("wave.triggered");
        } else yield return Until(() => Has("wave.triggered"), "other player entered arena", 20);
        Entity[] Live(int n) => EntityReferences.Entities.Values.Where(e => e.Object.Host != null &&
            e.Object.Host.transform.parent == battle.transform.Find("Wave " + n) &&
            (manager.IsSceneHost ? e.Object.Host : e.Object.Client) is { activeInHierarchy: true } body &&
            body.GetComponent<HealthManager>() is { hp: > 0, isDead: false } &&
            Mathf.Abs(body.transform.position.x - inside.x) < 30 && Mathf.Abs(body.transform.position.y - inside.y) < 20).ToArray();
        if (!initiator && authority) {
            yield return Until(() => battle.ActiveStateName == "Wave 1" && Live(1).Length == counts[0],
                "authority spawns first wave for peer outside own trigger", 9);
            ResourceCheck(EntranceReady(), "outside authority keeps its entrance open");
            if (cycle) {
                Enter("Ruins1_09");
                yield return Until(() => AliveScene("Ruins1_09") && engine.ClientManager.SceneSnapshotReady, "side trip", 15);
                yield return new WaitForSecondsRealtime(1);
                yield return Visit("top1", false);
            }
        }
        if (!initiator) Position(inside);
        yield return Until(() => gates.All(Blocks) && Live(1).Length == counts[0], "first wave and closed gates on both clients", 15);
        yield return ResourceBarrier("first-wave", 25);
        ResourceCheck(manager.IsSceneHost == host, "expected authority after entry or takeover");
        var counter = battle.FsmVariables.FindFsmInt("Battle Enemies");
        var killed = new HashSet<ulong>();
        for (var n = 1; n <= counts.Length; n++) {
            var state = "Wave " + n;
            yield return Until(() => battle.ActiveStateName == state && counter.Value == counts[n-1] && Live(n).Length == counts[n-1],
                scene + " native live enemies and counter " + state, 12);
            if (Has(role + ".failed")) { Mark($"WAVE stuck {battle.ActiveStateName} counter={counter.Value} live={Live(n).Length}"); yield break; }
            yield return ResourceBarrier("wave-ready-" + n, 15);
            if (host) {
                yield return new WaitForSecondsRealtime(.8f);
                foreach (var e in Live(n)) {
                    ResourceCheck(killed.Add(e.Id), "unique wave enemy " + e.Id);
                    var health = e.Object.Host.GetComponent<HealthManager>();
                    health.ApplyExtraDamage(health.hp);
                }
            }
        }
        yield return Until(() => battle.ActiveStateName == "End" && counter.Value == 0 && !gates.Any(Blocks),
            "native End, zero remaining and all gate colliders open", 15);
        if (host) ResourceCheck(killed.Count == counts.Sum(), "all staged enemies killed once");
        yield return ResourceBarrier("waves-end");
        if (System.Environment.GetEnvironmentVariable("HOLLOWCONNECT_WAVE_PERSISTENCE") == "1") {
            var item = battle.GetComponent<PersistentBoolItem>();
            ResourceCheck(item != null && !item.semiPersistent, "native permanent wave item on " + battle.name);
            var key = new PersistentBoolData { sceneName = scene, id = battle.name };
            Mark($"WAVE receipt {item.persistentBoolData.sceneName}/{item.persistentBoolData.id}, active={item.persistentBoolData.activated}");
            Enter("Town");
            yield return Until(() => AliveScene("Town"), "native wave room exit");
            ResourceCheck(SceneData.instance.FindMyState(key) is { activated: true, semiPersistent: false },
                "native permanent wave receipt after exit " + scene + "/" + key.id);
            yield return ResourceBarrier("waves-persistent");
        }
    }
}
