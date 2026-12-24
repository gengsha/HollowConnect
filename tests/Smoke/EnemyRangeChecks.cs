using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Hkmp.Game.Client.Entity;
using UnityEngine;

namespace HollowConnect.Smoke;

public sealed partial class CoverageProbe {
    private IEnumerator EnemyRangeChecks(string scene, string other, bool verify) {
        var hero = HeroController.instance;
        var types = scene switch {
            "Crossroads_04" => new[] { EntityType.WanderingHusk, EntityType.HuskBully, EntityType.HuskHornhead },
            "Crossroads_15" => new[] { EntityType.HuskWarrior },
            "Crossroads_19" => new[] { EntityType.LeapingHusk },
            "Fungus2_15" => new[] { EntityType.MantisWarrior, EntityType.MantisYouth },
            _ => throw new ArgumentException("No enemy fixture for " + scene)
        };
        if (scene == "Fungus2_15" && PlayerData.instance.GetBool("defeatedMantisLords"))
            throw new Exception("Hostile Mantis fixture requires undefeated Lords");
        Mark("ENEMY setup authority=" + manager.IsSceneHost + " respect=" + PlayerData.instance.GetBool("defeatedMantisLords") +
            " entities=" + string.Join(",", Entities.Values.Select(e => e.Type).Distinct()));
        foreach (var type in types) {
            var enemy = Entities.Values.Where(e => e.Type == type).OrderBy(e => e.Id).FirstOrDefault();
            if (enemy == null) throw new Exception("Missing " + type + " in " + scene);
            var go = manager.IsSceneHost ? enemy.Object.Host : enemy.Object.Client;
            if (enemy.IsNativeAuthority != manager.IsSceneHost || go == null || !go.activeInHierarchy || go.scene.name != scene)
                throw new Exception("Unexpected ownership or inactive " + type + " in " + scene + " id=" + enemy.Id);
            if (!verify && manager.IsSceneHost) Dump(go);
            var states = new HashSet<string>();
            var clips = new HashSet<string>();
            var animator = go.GetComponent<tk2dSpriteAnimator>();
            var fsms = go.GetComponents<PlayMakerFSM>();
            Mark("ENEMY start " + type + " id=" + enemy.Id + " pos=" + go.transform.position);
            Flag(role + ".ready." + type);
            yield return Until(() => Has(other + ".ready." + type), "both ready " + type);
            var end = Time.realtimeSinceStartup + 5;
            while (Time.realtimeSinceStartup < end) {
                Freeze();
                if (!manager.IsSceneHost) hero.transform.position = go.transform.position + new Vector3(1.7f, 0, 0);
                clips.Add(animator.CurrentClip?.name);
                foreach (var f in fsms) states.Add(f.FsmName + "/" + f.ActiveStateName);
                yield return null;
            }
            Mark("ENEMY observed " + type + " pos=" + go.transform.position + " states=" + string.Join(",", states) + " clips=" + string.Join(",", clips));
            // Replicas replay animations rather than running the host's decision FSM.
            var (attack, clip) = type switch {
                EntityType.MantisWarrior => ("Mantis/Attack 1", "Attack 1"),
                EntityType.MantisYouth => ("Mantis Flyer/Attack", "Attack"),
                EntityType.LeapingHusk => ("Zombie Leap/Lunge", "Attack"),
                EntityType.HuskWarrior when clips.Contains("Attack3 L1") => ("ZombieShieldControl/A3 Lunge 1", "Attack3 L1"),
                EntityType.HuskWarrior => ("ZombieShieldControl/Attack1 Lunge", "Attack1 L"),
                _ => ("Zombie Swipe/Lunge", "Attack Lunge")
            };
            if (verify && (!clips.Contains(clip) || manager.IsSceneHost &&
                (!states.Contains(attack) || Vector2.Distance(hero.transform.position, go.transform.position) < 35)))
                throw new Exception("Remote-only approach failed for " + type + " expected " + attack + " and " + clip);
            hero.transform.position = new Vector3(100, 100, 0);
            Flag(role + ".sample." + type);
            yield return Until(() => Has(other + ".sample." + type), "both sampled " + type);
        }
    }
}

public sealed partial class RescueProbe {
    // Run after native two-phase victory. Re-enter so the warrior reads the
    // earned progression flag in Init; don't set that flag or force a state.
    private IEnumerator MantisRespectChecks() {
        var peer = host ? "guest" : "host";
        var authority = role == Environment.GetEnvironmentVariable("HOLLOWCONNECT_STORY_GATE_AUTHORITY");
        yield return RuleEnter("Crossroads_04");
        Flag(role + ".respect.left");
        yield return Until(() => Has(peer + ".respect.left"), "both left Mantis village");
        if (!authority) yield return Until(() => Has(peer + ".respect.in"), "authority reentered first");
        yield return RuleEnter("Fungus2_15", "top1");
        var hero = HeroController.instance;
        hero.AffectedByGravity(false);
        hero.transform.position = new Vector3(100, 100, 0);
        Flag(role + ".respect.in");
        yield return Until(() => Has(peer + ".respect.in"), "both reentered Mantis village");
        var warrior = EntityReferences.Entities.Values.Where(e => e.Type == EntityType.MantisWarrior).OrderBy(e => e.Id).First();
        Check(warrior.IsNativeAuthority == authority && PlayerData.instance.GetBool("defeatedMantisLords"), "earned Mantis respect on reentry");
        var go = authority ? warrior.Object.Host : warrior.Object.Client;
        var fsm = go.GetComponents<PlayMakerFSM>().Single(f => f.FsmName == "Mantis");
        var anim = go.GetComponent<tk2dSpriteAnimator>();
        var states = new HashSet<string>();
        var clips = new HashSet<string>();
        var end = Time.realtimeSinceStartup + 5;
        while (Time.realtimeSinceStartup < end) {
            hero.GetComponent<Rigidbody2D>().velocity = Vector2.zero;
            if (!authority) hero.transform.position = go.transform.position + new Vector3(1.7f, 0, 0);
            states.Add(fsm.ActiveStateName);
            clips.Add(anim.CurrentClip?.name);
            yield return null;
        }
        Log("MANTIS RESPECT states=" + string.Join(",", states) + " clips=" + string.Join(",", clips));
        Check((!authority || states.Contains("Bow")) && !clips.Any(c => c != null && c.StartsWith("Attack")), "remote approach after victory stays friendly");
        Flag(role + ".respect.checked");
        yield return Until(() => Has(peer + ".respect.checked"), "both checked respect");
    }
}
