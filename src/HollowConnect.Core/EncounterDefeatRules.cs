using System;

namespace HollowConnect.Core;

public static class EncounterDefeatRules {
    public static bool CanOffer(EncounterDefeat entry, Func<string, bool> flag, Func<string, bool> claimed) =>
        (entry.Prerequisite == null || flag(entry.Prerequisite)) && (entry.Reward == null || claimed(entry.Reward));

    // Never write a remote save over an active controller. A local trial's
    // terminal pickup is handled separately by its original reward controller.
    public static bool CanApply(EncounterDefeat entry, string scene, Func<string, bool> flag, Func<string, bool> claimed) =>
        !string.IsNullOrEmpty(scene) && !entry.Owns(scene) && CanOffer(entry, flag, claimed);

    public static bool Permanent(bool active, bool semiPersistent) => active && !semiPersistent;
    public static bool WarriorDefeated(int stage) => stage == 1 || stage == 2;
}
