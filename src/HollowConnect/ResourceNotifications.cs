using System;
using System.Collections.Generic;
using System.Linq;
using HollowConnect.Core;
using HutongGames.PlayMaker.Actions;
using UnityEngine;
using Object = UnityEngine.Object;

namespace HollowConnect;

// Presentation only. Grants and source deduplication remain in ResourceShareService.
internal sealed class ResourceNotifications {
    internal const string PopupName = "HollowConnect resource notification";
    private static GameObject template;
    private static readonly Dictionary<ResourceKind, Sprite> icons = new Dictionary<ResourceKind, Sprite>();
    private static readonly Dictionary<ResourceKind, string> names = new Dictionary<ResourceKind, string>();
    private readonly Queue<string> order = new Queue<string>();
    private readonly Dictionary<string, int> pending = new Dictionary<string, int>();
    private readonly Dictionary<string, ResourceSource> sources = new Dictionary<string, ResourceSource>();
    private GameObject active;

    internal static void Preload(Dictionary<string, Dictionary<string, GameObject>> objects) {
        GameObject chest = null, shop = null, holder = null, candidate = null;
        var stage = "Tutorial_01/_Props/Chest";
        try {
            if (objects != null) {
                if (objects.TryGetValue("Tutorial_01", out var tutorial)) tutorial?.TryGetValue("_Props/Chest", out chest);
                if (objects.TryGetValue("Room_shop", out var room)) room?.TryGetValue("Shop Menu", out shop);
            }
            if (template != null) return; // A second preload must not orphan a valid template.
            if (chest == null) throw new InvalidOperationException("missing chest");
            stage += "/Item/Shiny Item (1)/Shiny Control";
            var shiny = chest.transform.Find("Item/Shiny Item (1)")?.GetComponents<PlayMakerFSM>()
                .SingleOrDefault(f => f.FsmName == "Shiny Control");
            // Other mods can rename or move the item. Only accept an unambiguous
            // replacement within our own preload, never a live pickup.
            shiny ??= chest.GetComponentsInChildren<PlayMakerFSM>(true).Single(f => f.FsmName == "Shiny Control" &&
                f.FsmStates.Any(s => s.Name == "Trink Flash"));
            stage = "Trink Flash/Relic Get Msg";
            var popup = shiny.FsmStates.Single(s => s.Name == "Trink Flash").Actions.OfType<SpawnObjectFromGlobalPool>()
                .Single(a => a.gameObject.Value != null && a.gameObject.Value.name == "Relic Get Msg").gameObject.Value;
            // Keep the template inactive from creation; no popup FSM runs during preload.
            holder = new GameObject("HollowConnect notification preload");
            holder.SetActive(false);
            candidate = Object.Instantiate(popup, holder.transform, false);
            candidate.SetActive(false);
#if HOLLOW_UNITY6
            var text = candidate.transform.Find("Text")?.GetComponent<TMProOld.TextMeshPro>();
#else
            var text = candidate.transform.Find("Text")?.GetComponent<TMPro.TextMeshPro>();
#endif
            if (text == null || candidate.transform.Find("Icon")?.GetComponent<SpriteRenderer>() == null)
                throw new InvalidOperationException("missing popup Text or Icon");
            stage = "Shiny Control/Ore or Notch";
            foreach (var kind in new[] { ResourceKind.CharmNotch, ResourceKind.PaleOre }) {
                var state = shiny.FsmStates.Single(s => s.Name == (kind == ResourceKind.PaleOre ? "Ore" : "Notch"));
                icons[kind] = (Sprite)state.Actions.OfType<SetSpriteRendererSprite>().Single().sprite.Value;
                names[kind] = state.Actions.OfType<GetLanguageString>().Single().convName.Value;
            }
            stage = "Room_shop/Shop Menu/stock";
            if (shop == null) throw new InvalidOperationException("missing shop");
            var stock = shop.GetComponent<ShopMenuStock>()?.stock ?? throw new InvalidOperationException("missing stock");
            var key = stock.First(g => g != null && g.GetComponent<ShopItemStats>()?.playerDataBoolName == "slySimpleKey");
            icons[ResourceKind.SimpleKey] = key.transform.Find("Item Sprite").GetComponent<SpriteRenderer>().sprite;
            names[ResourceKind.SimpleKey] = key.GetComponent<ShopItemStats>().nameConvo;
            foreach (var kind in new[] { ResourceKind.MaskShard, ResourceKind.VesselFragment }) {
                var item = stock.First(g => g != null && g.GetComponent<ShopItemStats>()?.specialType ==
                    (kind == ResourceKind.MaskShard ? 1 : 3));
                icons[kind] = item.transform.Find("Item Sprite").GetComponent<SpriteRenderer>().sprite;
                names[kind] = item.GetComponent<ShopItemStats>().nameConvo;
            }
            if (names.Any(pair => string.IsNullOrEmpty(pair.Value) || icons[pair.Key] == null))
                throw new InvalidOperationException("incomplete resource icon or label");
            // Publish only a complete template. No dictionary lookups from a
            // partially loaded skin are allowed during gameplay.
            candidate.transform.SetParent(null, false);
            Object.DontDestroyOnLoad(candidate);
            template = candidate;
        } catch (Exception ex) {
            if (candidate != null) Object.Destroy(candidate);
            icons.Clear(); names.Clear(); template = null;
            Hkmp.Logging.Logger.Warn($"Resource popup unavailable at {stage}: {ex.GetType().Name}: {ex.Message}; using text notifications");
        } finally {
            if (holder != null) Object.Destroy(holder);
            // Only the notification and its sprite references are retained, never a pickup or collection UI.
            Object.Destroy(chest); Object.Destroy(shop);
        }
    }

    internal void Enqueue(ResourceSource source) {
        if (source == null) return;
        var key = source.Kind == ResourceKind.UniqueKey ? source.Id : source.Kind.ToString();
        if (!pending.ContainsKey(key)) { pending[key] = 0; sources[key] = source; order.Enqueue(key); }
        pending[key] += source.Kind == ResourceKind.DreamEssence ? source.Amount : 1;
    }

    internal void Clear() {
        order.Clear(); pending.Clear(); sources.Clear(); nextText = 0;
        if (active != null) Object.Destroy(active);
        active = null;
    }

    private float nextText;
    internal string Tick(bool ready) {
        // The original Relic Msg FSM fades out and recycles itself. Wait for it
        // before displaying the next kind; a full catch-up never drops awards.
        if (active != null && active.activeSelf) return null;
        if (active != null) Object.Destroy(active);
        active = null;
        if (!ready || order.Count == 0 || template == null && Time.unscaledTime < nextText) return null;
        var key = order.Dequeue(); var source = sources[key]; var kind = source.Kind;
        var count = pending[key]; pending.Remove(key); sources.Remove(key);
        if (template == null) {
            nextText = Time.unscaledTime + 3;
            return FallbackText(source, count);
        }
        active = Object.Instantiate(template);
        active.name = PopupName;
        Object.DontDestroyOnLoad(active);
        var text = kind == ResourceKind.Grub ? Hkmp.Ui.Localize.T("共享幼虫") : kind == ResourceKind.DreamEssence ? Hkmp.Ui.Localize.T("共享梦境精华") :
            kind == ResourceKind.UniqueKey ? KeyName(source.InventoryFlag) : Language.Language.Get(names[kind], "UI");
#if HOLLOW_UNITY6
        active.transform.Find("Text").GetComponent<TMProOld.TextMeshPro>().text = text + (count > 1 ? " ×" + count : "");
#else
        active.transform.Find("Text").GetComponent<TMPro.TextMeshPro>().text = text + (count > 1 ? " ×" + count : "");
#endif
        var icon = active.transform.Find("Icon").GetComponent<SpriteRenderer>();
        icon.enabled = icons.TryGetValue(kind, out var sprite);
        icon.sprite = sprite; icon.sortingOrder = 1;
        active.SetActive(true);
        return null;
    }
    internal static string FallbackText(ResourceSource source, int count) {
        var label = source.Kind == ResourceKind.UniqueKey ? KeyName(source.InventoryFlag) : Hkmp.Ui.Localize.T(source.Kind switch {
            ResourceKind.CharmNotch => "共享护符槽", ResourceKind.MaskShard => "共享面具碎片",
            ResourceKind.VesselFragment => "共享容器碎片", ResourceKind.PaleOre => "共享苍白矿石",
            ResourceKind.SimpleKey => "共享简单钥匙", ResourceKind.Grub => "共享幼虫",
            ResourceKind.DreamEssence => "共享梦境精华", _ => "共享资源"
        });
        return label + (count > 1 ? " ×" + count : "");
    }
    private static string KeyName(string flag) => flag == "hasCityKey" ? Hkmp.Ui.Localize.T("共享城市纹章") : flag == "hasWhiteKey" ? Hkmp.Ui.Localize.T("共享典雅的钥匙") :
        flag == "hasLoveKey" ? Hkmp.Ui.Localize.T("共享爱之钥") : Hkmp.Ui.Localize.T("共享店主的钥匙");
}
