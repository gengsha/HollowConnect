using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Hkmp.Game.Client.Entity;
using UnityEngine;

namespace HollowConnect.Smoke;

public sealed partial class CoverageProbe {
    // These are decision/attack states, not merely activation or animation startup.
    private static (EntityType type, string[] states)[] MapEnemies(string scene) => scene switch {
        "Crossroads_03" => new[] { (EntityType.Vengefly, new[] { "Chase - In Sight" }), (EntityType.AspidHunter, new[] { "Fire", "Fire Dribble" }) },
        "Fungus1_05" => new[] { (EntityType.Mosskin, new[] { "Lunge" }), (EntityType.Squit, new[] { "Lunging" }) },
        "Fungus2_29" => new[] { (EntityType.ShrumalWarrior, new[] { "Roll", "Jump", "In Air" }), (EntityType.Sporg, new[] { "Fire" }) },
        "Ruins2_01" => new[] { (EntityType.HuskSentry, new[] { "Single Dash", "Single Swipe", "Trip Dash 1", "Trip Swipe 1" }),
            (EntityType.WingedSentry, new[] { "Slash" }) },
        "Deepnest_34" => new[] { (EntityType.StalkingDevout, new[] { "A 1", "A 2", "A 3", "A 4", "A 5" }) },
        "Deepnest_East_06" => new[] { (EntityType.PrimalAspid, new[] { "Fire", "Fire Dribble" }) },
        "Waterways_02" => new[] { (EntityType.Flukemon, new[] { "Chase" }) },
        "Hive_03" => new[] { (EntityType.HiveSoldier, new[] { "Zing" }) },
        "Fungus3_10" => new[] { (EntityType.MantisPetra, new[] { "Shoot" }) },
        "Abyss_17" => new[] { (EntityType.LesserMawlek, new[] { "Slash", "Spit" }) },
        _ => null
    };

    private IEnumerator MapEnemyChecks(string scene, string other, (EntityType type, string[] states)[] cases) {
        var authority = manager.IsSceneHost;
        var hero = HeroController.instance;
        var far = new Vector3(-100, 100, 0);
        hero.transform.position = far;
        Mark("MAP setup " + scene + " authority=" + authority + " types=" + string.Join(",", Entities.Values.Select(e => e.Type).Distinct()));
        foreach (var (type, expected) in cases) {
            GameObject Body(Entity e) => authority ? e.Object.Host : e.Object.Client;
            var enemy = Entities.Values.Where(e => e.Type == type && e.SourceScene == scene && Body(e) != null && Body(e).activeInHierarchy)
                .OrderBy(e => e.Id).FirstOrDefault();
            if (enemy == null || enemy.IsNativeAuthority != authority || enemy.Perception != EnemyPerception.Target)
                throw new Exception($"Missing active native {type} in {scene}: {enemy?.Id} {enemy?.Perception} {enemy?.IsNativeAuthority}");
            var go = Body(enemy);
            var fsms = Field<HostClientPair<List<PlayMakerFSM>>>(enemy, "_fsms").Host;
            var snapshots = Field<List<FsmSnapshot>>(enemy, "_fsmSnapshots");
            var index = fsms.FindIndex(f => f != null && f.FsmStates.Any(s => expected.Contains(s.Name.Trim())));
            if (index < 0) throw new Exception($"Missing attack states {type}: " + string.Join(";", fsms.Select(f => f.FsmName + ":" + string.Join(",", f.FsmStates.Select(s => s.Name)))));
            var animator = go.GetComponent<tk2dSpriteAnimator>();
            var key = type + "." + enemy.Id;
            var clips = new HashSet<string>();
            var states = new HashSet<string>();
            Mark($"MAP approach {key} {go.name} at {go.transform.position} FSM={fsms[index].FsmName}");
            Flag(role + ".ready." + key);
            yield return Until(() => Has(other + ".ready." + key), "same map enemy " + key);
            // Enter the activation perimeter before crossing a smaller Enter-only
            // wake volume, as on a normal walk. Don't inject native FSM events.
            var approach = Time.realtimeSinceStartup + 1.2f;
            while (Time.realtimeSinceStartup < approach) {
                Freeze();
                hero.transform.position = authority ? far : go.transform.position + Vector3.right * 19;
                yield return null;
            }
            var end = Time.realtimeSinceStartup + 7;
            var near = false;
            // Spore blasts can destroy the shooter during sampling. Destruction
            // is not success: both endpoints must still have recorded the attack.
            while (go != null && Time.realtimeSinceStartup < end) {
                Freeze();
                if (authority) hero.transform.position = far;
                else if (type == EntityType.Sporg) hero.transform.position = go.transform.position + go.transform.up * 6;
                else if (type == EntityType.AspidHunter) {
                    // The idle fly drifts beside a ledge. Stand on the open
                    // side instead of moving the test hero through a wall.
                    var pos = go.transform.position;
                    var right = Physics2D.Raycast(pos, Vector2.right, 5, 1 << 8);
                    var left = Physics2D.Raycast(pos, Vector2.left, 5, 1 << 8);
                    var sign = right && (!left || left.distance > right.distance) ? -1 : 1;
                    hero.transform.position = pos + Vector3.right * (sign * 4);
                } else hero.transform.position = go.transform.position + new Vector3(type is EntityType.PrimalAspid or EntityType.MantisPetra ? 5 : 1.7f, 0, 0);
                var remote = runtime.PlayerObject(runtime.Peers.Keys.Single());
                var close = authority ? remote : hero.gameObject;
                var distant = authority ? hero.gameObject : remote;
                if (close != null && distant != null && Vector2.Distance(close.transform.position, go.transform.position) < 9 &&
                    Vector2.Distance(distant.transform.position, go.transform.position) > 35) {
                    near = true;
                    states.Add((authority ? fsms[index].ActiveStateName : snapshots[index].CurrentState)?.Trim());
                    if (animator?.CurrentClip != null) clips.Add(animator.CurrentClip.name);
                }
                yield return null;
            }
            Mark($"MAP observed {key} near={near} states={string.Join(",", states)} clips={string.Join(",", clips)}");
            if (!near || !expected.Any(states.Contains) || clips.Count == 0)
                throw new Exception($"No remote-only response {scene}/{key} expected {string.Join(",", expected)}");
            hero.transform.position = far;
            Flag(role + ".sample." + key);
            yield return Until(() => Has(other + ".sample." + key), "both saw remote approach " + key);
        }
    }
}
