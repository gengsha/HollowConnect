#if HOLLOW_UNITY6
using TMProOld;
#else
using TMPro;
#endif
using UnityEngine;

namespace Hkmp.Ui.Resources;

/// <summary>Overhead name presets using only the game's own font and fallback atlases.</summary>
internal static class OverheadNameFont {
    private static Material _defaultMaterial;
    private static Material _cjkMaterial;

    internal static void SetText(TextMeshPro label, string name) {
        var native = FontManager.InGameNameFont;
        var cjk = ContainsCjk(name);
        if (native != null) {
            label.font = native;
            // TMP's matched fallback materials carry these settings to the game's
            // Chinese/Japanese atlases. Never edit the font's own shared material.
            label.fontSharedMaterial = cjk
                ? _cjkMaterial ??= MakeMaterial(native.material, "HollowConnect CJK Player Name", 0.08f, 0.16f)
                : _defaultMaterial ??= MakeMaterial(native.material, "HollowConnect Player Name", 0.2f);
        }
        label.text = cjk ? name : name.ToUpper();
    }

    private static Material MakeMaterial(Material original, string name, float outline, float? dilate = null) {
        ShaderUtilities.GetShaderPropertyIDs();
        var material = new Material(original) { name = name, hideFlags = HideFlags.HideAndDontSave };
        material.SetColor(ShaderUtilities.ID_OutlineColor, Color.black);
        material.SetFloat(ShaderUtilities.ID_OutlineWidth, outline);
        if (dilate.HasValue) material.SetFloat(ShaderUtilities.ID_FaceDilate, dilate.Value);
        return material;
    }

    private static bool ContainsCjk(string value) {
        for (var i = 0; i < value.Length; i++) {
            int code = value[i];
            if (char.IsSurrogatePair(value, i)) {
                code = char.ConvertToUtf32(value, i);
                i++;
            }
            if (code is 0x3005 or 0x3007 or >= 0x3040 and <= 0x30ff or >= 0x31f0 and <= 0x31ff or
                >= 0x3400 and <= 0x4dbf or >= 0x4e00 and <= 0x9fff or >= 0xf900 and <= 0xfaff or
                >= 0xff66 and <= 0xff9f or >= 0x1aff0 and <= 0x1b16f or >= 0x20000 and <= 0x2ee5f or
                >= 0x2f800 and <= 0x2fa1f or >= 0x30000 and <= 0x323af) return true;
        }
        return false;
    }
}
