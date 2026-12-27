using System;
using System.Collections.Generic;
using System.Linq;

namespace HollowConnect.Core;

// A victory is scoped to the room visits present when the authority reports
// it. The client captures its current DownSerial when this notice arrives,
// after its own reliable Down; no ordering across two players is assumed.
public sealed class BossVictoryRecovery {
    private sealed class Victory {
        internal uint Round;
        internal string Scene;
        internal double Expires;
        internal Dictionary<ushort, uint> Visits;
        internal readonly Dictionary<ushort, uint> Revived = new Dictionary<ushort, uint>();
        internal readonly HashSet<ushort> Settled = new HashSet<ushort>();
    }
    private readonly Dictionary<uint, Victory> victories = new Dictionary<uint, Victory>();
    private uint next;
    public uint Open(uint round, string scene, IDictionary<ushort, uint> visits, double now) {
        foreach (var key in victories.Where(p => p.Value.Expires < now || p.Value.Round != round).Select(p => p.Key).ToArray()) victories.Remove(key);
        if (string.IsNullOrEmpty(scene) || visits == null || visits.Count == 0 || victories.Count >= 128) return 0;
        var token = ++next;
        if (token == 0) token = ++next;
        victories[token] = new Victory { Round = round, Scene = scene, Visits = new Dictionary<ushort, uint>(visits), Expires = now + 15 };
        return token;
    }
    public bool Revive(Party party, ushort id, uint round, uint token, uint serial, string scene, uint visit, double now,
        out ushort survivor, Func<ushort, uint, bool> occupiesVisit = null) {
        survivor = 0;
        if (!victories.TryGetValue(token, out var victory) || victory.Round != round || victory.Scene != scene ||
            now > victory.Expires || victory.Settled.Contains(id) || !victory.Visits.TryGetValue(id, out var expected) || expected != visit) return false;
        // Two distinct reports can race the same Down. Settle the later request
        // without granting another revive or treating an unrelated Alive as proof.
        if (!party.Resetting && party.Round == round && party.Members.TryGetValue(id, out var member) &&
            member.Life == Life.Alive && member.DownSerial == serial && member.Scene == scene &&
            victories.Values.Any(v => v.Round == round && v.Scene == scene && v.Expires >= now &&
                v.Visits.TryGetValue(id, out var priorVisit) && priorVisit == visit &&
                v.Revived.TryGetValue(id, out var priorSerial) && priorSerial == serial)) {
            victory.Settled.Add(id);
            return false;
        }
        foreach (var participant in victory.Visits.OrderBy(p => p.Key)) {
            if (participant.Key == id || victory.Revived.ContainsKey(participant.Key) ||
                occupiesVisit != null && !occupiesVisit(participant.Key, participant.Value) ||
                !party.ReviveAfterBoss(id, round, serial, scene, participant.Key, now)) continue;
            survivor = participant.Key; victory.Revived.Add(id, serial); victory.Settled.Add(id); return true;
        }
        return false;
    }
    public bool Acknowledge(uint round, uint token, ushort id, string scene, uint visit, double now) {
        if (!victories.TryGetValue(token, out var victory) || victory.Round != round || victory.Scene != scene ||
            now > victory.Expires || !victory.Visits.TryGetValue(id, out var expected) || expected != visit) return false;
        victory.Settled.Add(id); return true;
    }
    public bool IsSettled(uint token, ushort id) => victories.TryGetValue(token, out var victory) && victory.Settled.Contains(id);
}
