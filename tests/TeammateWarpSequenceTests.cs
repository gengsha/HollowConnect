using System;
using System.Linq;
using HollowConnect;

internal static class TeammateWarpSequenceTests {
    internal static void Register(Action<string, Action> test) {
        void Check(bool value) { if (!value) throw new Exception("teammate warp sequence invariant"); }
        test("F3 sequence targets the only teammate in a two-player room", () => {
            var sequence = new TeammateWarpSequence(new Random(7));
            sequence.Prepare(new ushort[] { 42 });
            Check(sequence.Count == 1 && sequence.CurrentTarget == 42);
            Check(!sequence.Complete(41) && sequence.Count == 1);
            Check(sequence.Complete(42) && sequence.Count == 0);
            sequence.Prepare(new ushort[] { 42 });
            Check(sequence.Count == 1 && sequence.CurrentTarget == 42);
        });
        test("F3 sequence visits each teammate once and appends arrivals", () => {
            var sequence = new TeammateWarpSequence(new Random(11));
            sequence.Prepare(new ushort[] { 2, 3 });
            var round = sequence.Targets.ToArray();
            Check(round.Length == 2 && round.Distinct().Count() == 2 && round.Contains((ushort)2) && round.Contains((ushort)3));
            Check(sequence.Complete(round[0]));
            sequence.Prepare(new ushort[] { 3, 2, 4 });
            Check(sequence.Targets.SequenceEqual(new[] { round[1], (ushort)4 }));
            Check(sequence.Complete(round[1]) && sequence.Complete(4) && sequence.Count == 0);
            sequence.Prepare(new ushort[] { 2, 3, 4 });
            Check(sequence.Count == 3 && sequence.Targets.Distinct().Count() == 3);
        });
        test("F3 sequence removes departed teammates without skipping remaining targets", () => {
            var sequence = new TeammateWarpSequence(new Random(13));
            sequence.Prepare(new ushort[] { 2, 3, 4 });
            Check(sequence.Complete(sequence.CurrentTarget));
            var remaining = sequence.Targets.ToArray();
            var departed = remaining[0];
            sequence.Prepare(remaining.Skip(1));
            Check(sequence.Targets.SequenceEqual(remaining.Skip(1)) && !sequence.Targets.Contains(departed));
        });
    }
}