using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Hkmp;
using Hkmp.Game.Client;
using Hkmp.Game.Settings;
using NameFontManager = Hkmp.Ui.Resources.FontManager;
#if HOLLOW_UNITY6
using TMProOld;
#else
using TMPro;
#endif
using UnityEngine;

namespace HollowConnect.Smoke;

// Isolated, offline render of the production world-space player label, not a UI mockup.
public sealed class NameFontProbe : MonoBehaviour {
    private string root, role;
    private void Mark(string value) => File.AppendAllText(Path.Combine(root, role + ".log"), value + "\n");
    private void Check(bool value, string label) {
        if (!value) { File.WriteAllText(Path.Combine(root, role + ".failed"), label); throw new Exception(label); }
        Mark("PASS " + label);
    }

    private IEnumerator Start() {
        root = Environment.GetEnvironmentVariable("HOLLOWCONNECT_SMOKE_ROOT");
        role = Environment.GetEnvironmentVariable("HOLLOWCONNECT_SMOKE_ROLE") ?? "host";
        var deadline = Time.realtimeSinceStartup + 60;
        while (NameFontManager.InGameNameFont == null && Time.realtimeSinceStartup < deadline) yield return null;
        var native = NameFontManager.InGameNameFont;
        Check(native != null, "native TMP name font loaded");
        var nativeFonts = (native.fallbackFontAssets ?? new List<TMP_FontAsset>())
            .Concat(TMP_Settings.fallbackFontAssets ?? new List<TMP_FontAsset>()).Prepend(native).Where(f => f != null).Distinct().ToArray();
        var nativeMaterials = nativeFonts.Select(f => (material: f.material, atlas: f.material.mainTexture,
            width: f.material.GetFloat(ShaderUtilities.ID_OutlineWidth), dilate: f.material.GetFloat(ShaderUtilities.ID_FaceDilate))).ToArray();
        Mark("Game fonts: " + string.Join(", ", nativeFonts.Select(f => f.name)));
        Mark("TMP matchMaterialPreset=" + TMP_Settings.matchMaterialPreset);
        Check(!typeof(PlayerManager).Assembly.GetManifestResourceNames().Any(resource => resource.StartsWith("HollowConnect.Fonts.", StringComparison.Ordinal)),
            "no font files embedded in HKMP");
        var settings = new ServerSettings { DisplayNames = true };
        var manager = new PlayerManager(settings, new Dictionary<ushort, ClientPlayerData>());
        var priorColors = CoopContext.PlayerNameColor;
        var peerColor = new Color(.6f, .9f, 1f);
        CoopContext.PlayerNameColor = _ => peerColor;

        const int layer = 30;
        TextMeshPro AddLabel(string text, float x, float y, bool legacy = false, ushort? peer = null) {
            var container = new GameObject("Name font sample");
            container.transform.position = new Vector3(x, y - 1.25f, 0);
            manager.AddNameToPlayer(container, legacy ? "Sample" : text, peerId: peer);
            var label = container.GetComponentInChildren<TextMeshPro>();
            label.gameObject.layer = layer;
            if (legacy) label.text = text.ToUpper();
            label.ForceMeshUpdate();
            return label;
        }

        var samples = new[] { "樱羽艾玛", "さくらの騎士", "Sora桜", "𠮷の響龍", "Knight" };
        var labels = new TextMeshPro[samples.Length];
        for (var i = 0; i < samples.Length; i++) {
            var y = 2.2f - i * 1.1f;
            ushort? peer = i == 2 ? (ushort)7 : null;
            var original = AddLabel(samples[i], -4f, y, legacy: true, peer: peer);
            var label = labels[i] = AddLabel(samples[i], 4f, y, peer: peer);
            Check(label.fontSize == original.fontSize && label.transform.localScale == original.transform.localScale &&
                label.color == (peer.HasValue ? peerColor : Color.white), "size, scale, and player color for " + samples[i]);
            Check(label.font == native, "primary game font for " + samples[i]);
            if (i < samples.Length - 1) {
                Check(label.text == samples[i], "original case for " + samples[i]);
                var visible = label.textInfo.characterInfo.Take(label.textInfo.characterCount).Where(c => c.isVisible).ToArray();
                var originalVisible = original.textInfo.characterInfo.Take(original.textInfo.characterCount).Where(c => c.isVisible).ToArray();
                Check(visible.Length > 0 && visible.Select(c => c.fontAsset).SequenceEqual(originalVisible.Select(c => c.fontAsset)) &&
                    visible.All(c => c.fontAsset != null && c.material != null && c.material.mainTexture == c.fontAsset.atlas),
                    "same game fonts and atlases as before for " + samples[i]);
                Check(visible.All(c => c.material.GetFloat(ShaderUtilities.ID_FaceDilate) > original.fontSharedMaterial.GetFloat(ShaderUtilities.ID_FaceDilate) &&
                    c.material.GetFloat(ShaderUtilities.ID_OutlineWidth) < original.fontSharedMaterial.GetFloat(ShaderUtilities.ID_OutlineWidth)),
                    "visible glyphs use the heavier fill and thinner outline for " + samples[i]);
                if (i < 2) Check(visible.Select(c => c.character).SequenceEqual(samples[i]) && visible.Any(c => c.fontAsset != native),
                    "covered CJK characters still resolve via the game fallback for " + samples[i]);
            } else {
                Check(label.text == "KNIGHT" && label.fontSharedMaterial == original.fontSharedMaterial &&
                    Mathf.Approximately(label.fontSharedMaterial.GetFloat(ShaderUtilities.ID_OutlineWidth), 0.2f),
                    "Latin text, font, and outline unchanged");
            }
        }
        Check(nativeMaterials.All(m => m.material.mainTexture == m.atlas &&
            m.material.GetFloat(ShaderUtilities.ID_OutlineWidth) == m.width && m.material.GetFloat(ShaderUtilities.ID_FaceDilate) == m.dilate),
            "native font atlases and materials unchanged");
        var recycled = AddLabel("Sora桜", 0, -20);
        manager.AddNameToPlayer(recycled.transform.parent.gameObject, "Knight");
        recycled.ForceMeshUpdate();
        Check(recycled.font == native && recycled.text == "KNIGHT" && recycled.fontSharedMaterial == labels[4].fontSharedMaterial,
            "reused player label switches back to the native font and outline");
        manager.AddNameToPlayer(recycled.transform.parent.gameObject, "さくらの騎士");
        recycled.ForceMeshUpdate();
        Check(recycled.font == labels[1].font && recycled.fontSharedMaterial == labels[1].fontSharedMaterial,
            "reused player label switches back to the shared CJK material");
        CoopContext.PlayerNameColor = priorColors;

        var camera = new GameObject("Name font preview camera").AddComponent<Camera>();
        camera.enabled = false;
        camera.cullingMask = 1 << layer;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.orthographic = true;
        camera.orthographicSize = 4.6f;
        camera.transform.position = new Vector3(0, 0, -10);
        var target = new RenderTexture(1440, 640, 24);
        camera.targetTexture = target;
        void Capture(string file, Color color) {
            camera.backgroundColor = color;
            camera.Render();
            var previous = RenderTexture.active;
            RenderTexture.active = target;
            var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            RenderTexture.active = previous;
            File.WriteAllBytes(Path.Combine(root, file), image.EncodeToPNG());
            Destroy(image);
        }
        Capture("names-blue.png", new Color32(24, 94, 172, 255));
        // Re-render while the same labels are moving across fractional screen pixels.
        for (var i = 0; i < 10; i++) {
            camera.transform.position += Vector3.right * .017f;
            camera.Render();
            yield return null;
        }
        Capture("names-dark.png", new Color32(19, 24, 36, 255));
        target.Release();
        Mark("PASS saved side-by-side captures (old style left, native-font CJK preset right)");
        File.WriteAllText(Path.Combine(root, role + ".done"), "ok");
        Application.Quit();
    }
}
