# Third-party mod compatibility

This matrix describes compatibility with HollowConnect 0.3.5 development builds on **Legacy 1.5.78.11833 only**. Unity6 is explicitly out of scope for this modpack: its bundled third-party DLLs are Legacy builds and must not be installed into Unity6. A mod is only marked verified when its behavior has a targeted runtime check; loading a DLL alone is not sufficient.

| Mod | Status | Scope / notes |
|---|---|---|
| Benchwarp | Verified (Legacy) | Safe respawn/door warp is guarded; shared-health rooms reject respawn warp. |
| Enemy HP Bar | Verified (Legacy) | Late-join enemy max/current HP is corrected by the entity compatibility bridge. |
| MapChanger | Verified (Legacy) | Map location and teammate icon integration. |
| MapChangerMod 1.3.10 + DebugMod 1.4.9-0-CN-H | Incompatible (player logs) | Repeated `MissingFieldException` for `DebugMod.GlobalSettings.binds` in `MapChanger.Input.DebugModKeyInputSource` can flood `Player.log` and stall frames. Disable the incompatible DebugMod and restart before retesting. HollowConnect warns on this signature; it does not patch either mod or suppress errors. |
| Vanilla Map Mod | Verified (Legacy) | Full-map pins coexist with teammate icons. |
| AdditionalMaps | Verified (Legacy) | Additional map layers preserve teammate locations. |
| QoL | Adapted (scoped) | Dreamer absorption skip is disabled while connected; tested InfinitePoP path remains native. |
| Custom Knight | Verified (Legacy scoped) | PNG atlas skin discovery and remote display; videos/scenes/scripts remain Custom Knight-owned. |
| HkmpPouch | Out of scope | Deliberately not adapted or required by HollowConnect. Remove it unless another mod explicitly depends on it. |
| CompassAlwaysOn | Verified (Legacy load) | Only changes local compass visibility; no shared progression state identified. |
| GatheringSwarmAlwaysOn | Verified (Legacy load) | Only changes local swarm behavior; pickup authority remains native. |
| MoreSaves | Verified (Legacy load/slot isolation) | Save-slot selection is local; HollowConnect validates profileID and PlayerData before recovery/save work. |
| SFCore | Verified (Legacy load/interop) | Framework dependency loads cleanly; no shared progression state to bridge. |
| MagicUI | Verified (Legacy load/interop) | UI dependency loads cleanly; UI state remains local. |
| Satchel | Loaded in Legacy pack run; dependency behavior not independently verified | Charm/inventory framework; custom-cost behavior has a dedicated 1.5.78 check. |
| Vasi | Verified (Legacy load/interop) | Framework dependency loads cleanly; no shared gameplay state to bridge. |
| ItemChanger | Verified (Legacy load/interop) | Item placement remains local/native; no automatic progression merge. |
| ConnectionMetadataInjector | Verified (Legacy load/interop) | Metadata dependency loads cleanly; connection metadata remains optional/local. |
| HKMirror | Verified (Legacy load/interop) | Reflection/data dependency loads cleanly; no direct network state to bridge. |

## HkmpPouch scope

HkmpPouch is intentionally excluded from this adaptation target. HollowConnect does not depend on it and does not claim to adapt its custom event protocol.

## Supported game profile

For this pack, use the Legacy game and Legacy HollowConnect package. Do not mix the pack's DLLs with Unity6. Unity6 compatibility is intentionally not claimed, will not be tested, and is not a release gate for this pack.




## Verification boundary

The Legacy pack fixture (with HkmpPouch removed) verifies the mods that participate in the tested gameplay paths and confirms the other bundled DLLs do not prevent startup. It verifies that all six framework/dependency assemblies load in both Legacy clients and do not interfere with the HollowConnect room, while their standalone feature APIs remain owned by the respective mods.
