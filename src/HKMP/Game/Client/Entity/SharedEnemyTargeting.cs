using System;
using System.Collections.Generic;
using System.Reflection;
using HutongGames.PlayMaker.Actions;
using Mono.Cecil;
using Mono.Cecil.Cil;
using MonoMod.Cil;
using MonoMod.RuntimeDetour;
using UnityEngine;

namespace Hkmp.Game.Client.Entity;

// Keep the native range, raycast and attack actions. Only supported enemies'
// perception may read another living player; replicas and local progression do
// not acquire new triggers or persist remote avatars in native FSM variables.
internal static class SharedEnemyTargeting {
    private static readonly List<ILHook> Hooks = new();
    internal static ActiveRegion NativeRegion;

    internal static void AddActivationRegion(GameObject player) {
        NativeRegion = UnityEngine.Object.FindObjectOfType<ActiveRegion>();
        var source = NativeRegion == null ? null : NativeRegion.GetComponent<BoxCollider2D>();
        if (source == null) return;
        // The game's camera region is 50x35 in Legacy. Reuse its actual size
        // on both engines; the remote player's camera is not simulated here.
        var region = new GameObject("Shared enemy activation region") { layer = source.gameObject.layer };
        region.transform.SetParent(player.transform, false);
        var box = region.AddComponent<BoxCollider2D>();
        var scale = source.transform.lossyScale;
        box.size = Vector2.Scale(source.size, new Vector2(Mathf.Abs(scale.x), Mathf.Abs(scale.y)));
        box.offset = source.offset;
        box.isTrigger = true;
        region.AddComponent<RemoteEnemyActivationRegion>();
    }

    private static Entity Authority(GameObject owner, EnemyPerception required) {
        if (CoopContext.Resetting || CoopContext.LocalWorldOnly || owner == null) return null;
        var e = EntityReferences.Owner(owner);
        if (e == null || e.Perception < required || !e.IsNativeAuthority || e.BossTargetScope ||
            EntityReferences.IsReplica(owner) || EntityReferences.Entities == null ||
            !EntityReferences.Entities.TryGetValue(e.Id, out var live) || live != e) return null;
        return e;
    }

    internal static bool CanActivate(GameObject owner) => Authority(owner, EnemyPerception.Activate) != null;

    internal static GameObject Target(GameObject owner) {
        // Vision, facing and attack range children must measure from the same
        // body, even if a native FSM detached its range object during Init.
        var e = Authority(owner, EnemyPerception.Target);
        return e == null ? null : CoopContext.NearestEnemyTarget?.Invoke(e.Object.Host);
    }

    internal static void Register() {
        if (Hooks.Count != 0) return;
        try {
            // Zombie Swipe requires BOTH CheckAlertRange and GetCanSeeHero.
            // Redirect only the hero end of the native ray, retaining its origin,
            // terrain mask, distance, and native alert-volume short circuit.
            var update = typeof(LineOfSightDetector).GetMethod("Update", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                ?? throw new MissingMethodException(nameof(LineOfSightDetector), "Update");
            Hooks.Add(new ILHook(update, il => {
                var cursor = new ILCursor(il);
                cursor.GotoNext(MoveType.After,
                    i => i.MatchLdloc(out var index) && il.Body.Variables[index].VariableType.FullName == typeof(HeroController).FullName,
                    i => i.MatchCallOrCallvirt<UnityEngine.Component>("get_transform"));
                cursor.Emit(OpCodes.Ldarg_0);
                cursor.EmitDelegate<Func<Transform, LineOfSightDetector, Transform>>(SightTarget);
            }));
            foreach (var method in new[] { "DoTriggerEnter2D", "DoTriggerStay2D", "DoTriggerExit2D" }) {
                var target = typeof(Trigger2dEvent).GetMethod(method, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                    ?? throw new MissingMethodException(typeof(Trigger2dEvent).FullName, method);
                Hooks.Add(new ILHook(target, il => {
                    var cursor = new ILCursor(il);
                    cursor.GotoNext(MoveType.After, i => i.OpCode == OpCodes.Callvirt && i.Operand is MethodReference m &&
                        m.DeclaringType.FullName == typeof(GameObject).FullName && m.Name == "get_tag");
                    cursor.Emit(OpCodes.Ldarg_0);
                    cursor.Emit(OpCodes.Ldarg_1);
                    cursor.EmitDelegate<Func<string, Trigger2dEvent, Collider2D, string>>(PlayerTag);
                }));
            }
        } catch { Unregister(); throw; }
    }

    private static Transform SightTarget(Transform original, LineOfSightDetector detector) {
        var target = Target(detector.gameObject);
        return target != null ? target.transform : original;
    }

    private static string PlayerTag(string original, Trigger2dEvent action, Collider2D collider) {
        if (action.collideTag.Value != "Player" || collider == null || collider.gameObject.layer != 9 ||
            Authority(action.Fsm?.GameObject, EnemyPerception.Detect) == null) return original;
        var id = CoopContext.AttackSourcePlayer?.Invoke(collider.gameObject) ?? -1;
        // Match the player's body, never their spells, attacks or a spectator.
        return id >= 0 && CoopContext.BossTargetObject?.Invoke(id) == collider.gameObject ? "Player" : original;
    }

    internal static void Unregister() {
        foreach (var hook in Hooks) hook.Dispose();
        Hooks.Clear();
        NativeRegion = null;
    }
}

internal sealed class RemoteEnemyActivationRegion : MonoBehaviour {
    private void OnTriggerEnter2D(Collider2D other) {
        if (other == null || !SharedEnemyTargeting.CanActivate(other.gameObject)) return;
        var id = CoopContext.AttackSourcePlayer?.Invoke(gameObject) ?? -1;
        if (id < 0 || CoopContext.BossTargetObject?.Invoke(id) != transform.parent.gameObject) return;
        var source = SharedEnemyTargeting.NativeRegion;
        if (source == null) SharedEnemyTargeting.NativeRegion = source = UnityEngine.Object.FindObjectOfType<ActiveRegion>();
        var activator = other.GetComponent<FSMActivator>();
        if (source == null || activator == null) return;
        // The native region owns the coroutine, so a departing remote avatar
        // cannot interrupt an enemy halfway through its native activation.
        if (source.staggeredActivation) source.StartCoroutine(activator.ActivateStaggered());
        else activator.Activate();
    }
}
