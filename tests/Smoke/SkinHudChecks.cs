using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Hkmp.Game.Client.Skin;
using UnityEngine;

namespace HollowConnect.Smoke;

public sealed partial class ProgressProbe {
    private IEnumerator<object> SkinHudChecks() {
        ResourceCheck(!runtime.Connected, "HUD fixture starts offline");
        OpenSkinFixture();
        SelectFromSkinMenu("");
        var player = PlayerData.instance;
        var capacity = player.maxHealth;
        var hero = HeroController.instance;
        var firstMask = WhiteMasks.Single(f => f.FsmVariables.FindFsmInt("Health Number").Value == 1);
        var renderer = firstMask.transform.Find("Idle").GetComponent<Renderer>();
        var native = renderer.sharedMaterial.mainTexture;
        var samples = (Environment.GetEnvironmentVariable("HOLLOWCONNECT_SKIN_HUD_SAMPLES") ?? "死亡细胞|仅角色").Split('|');
        ResourceCheck(!SkinChoiceIds.Contains("仅HUD"), "a HUD-only legacy pack is not listed on Unity6");
        var deadline = Time.realtimeSinceStartup + 28;
        while (!MasksMatch(capacity, capacity) && Time.realtimeSinceStartup < deadline) yield return null;
        ResourceCheck(MasksMatch(capacity, capacity), "native mask entrance animation ends at full health");
        var firstVanilla = true;
        foreach (var id in new[] { "" }.Concat(samples).Append("")) {
            SelectFromSkinMenu(id);
            var label = id.Length != 0 ? id : firstVanilla ? "vanilla" : "restored";
            firstVanilla = false;
            yield return new WaitForSecondsRealtime(.8f);
            if (id.Length != 0) {
                var expected = AtlasSkinPacks.GetTexture(id, "Knight.png");
                ResourceCheck(expected != null && hero.GetComponent<Renderer>().sharedMaterial.mainTexture == expected,
                    label + " keeps its custom character");
            }
            ResourceCheck(MasksMatch(capacity, capacity) && renderer.sharedMaterial.mainTexture == native,
                label + " renders the native full masks");
            yield return new WaitForEndOfFrame();
            CaptureSkinHud(label + "-full");

            hero.takeNoDamage = false;
            hero.TakeDamage(null, GlobalEnums.CollisionSide.left, 1, 1);
            yield return new WaitForSecondsRealtime(1.2f);
            ResourceCheck(player.health == capacity - 1 && MasksMatch(capacity, capacity - 1) && renderer.sharedMaterial.mainTexture == native,
                label + " empty mask follows native damage");
            yield return new WaitForEndOfFrame();
            CaptureSkinHud(label + "-hurt");

            hero.AddHealth(1);
            yield return new WaitForSecondsRealtime(1.6f);
            ResourceCheck(player.health == capacity && MasksMatch(capacity, capacity), label + " healing refills the mask");
        }
        ResourceCheck(!runtime.Connected, "HUD fixture stays offline");
    }

    private void CaptureSkinHud(string name) {
        var image = ScreenCapture.CaptureScreenshotAsTexture();
        try { File.WriteAllBytes(Path.Combine(root, role + "-" + name + ".png"), image.EncodeToPNG()); }
        finally { Destroy(image); }
    }
}
