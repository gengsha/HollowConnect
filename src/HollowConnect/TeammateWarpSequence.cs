using System;
using System.Collections.Generic;
using System.Linq;

namespace HollowConnect;

internal sealed class TeammateWarpSequence {
    private readonly Random random;
    private readonly List<ushort> order = new();
    private readonly HashSet<ushort> members = new();
    private bool started;

    internal TeammateWarpSequence(Random random) => this.random = random ?? throw new ArgumentNullException(nameof(random));
    internal int Count => order.Count;
    internal ushort CurrentTarget => order[0];
    internal IReadOnlyList<ushort> Targets => order;

    internal void Prepare(IEnumerable<ushort> available) {
        var ids = available.Distinct().OrderBy(id => id).ToArray();
        if (!started) {
            StartRound(ids);
            return;
        }
        var current = new HashSet<ushort>(ids);
        foreach (var departed in members.Where(id => !current.Contains(id)).ToArray()) {
            members.Remove(departed);
            order.Remove(departed);
        }
        var added = ids.Where(id => !members.Contains(id)).ToList();
        Shuffle(added);
        foreach (var id in added) {
            members.Add(id);
            order.Add(id);
        }
        if (order.Count == 0 && ids.Length != 0) StartRound(ids);
    }

    internal bool Complete(ushort target) {
        if (order.Count == 0 || order[0] != target) return false;
        order.RemoveAt(0);
        return true;
    }

    internal void Clear() {
        order.Clear();
        members.Clear();
        started = false;
    }

    private void StartRound(IEnumerable<ushort> available) {
        order.Clear();
        members.Clear();
        order.AddRange(available);
        Shuffle(order);
        foreach (var id in order) members.Add(id);
        started = order.Count != 0;
    }

    private void Shuffle(IList<ushort> values) {
        for (var i = values.Count - 1; i > 0; i--) {
            var j = random.Next(i + 1);
            (values[i], values[j]) = (values[j], values[i]);
        }
    }
}