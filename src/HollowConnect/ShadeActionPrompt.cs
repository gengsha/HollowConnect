using UnityEngine;

namespace HollowConnect;

// Small, native-looking guidance shown while the local player is a shade or
// actively observing. It remains until the relevant action/state changes.
public sealed partial class CoopRuntime {
    private float shadePromptAlpha;
    private GUIStyle shadePromptKeyStyle;
    private GUIStyle shadePromptTextStyle;

    private bool ShadePromptActive => Connected && (Down || Observing) &&
        !Resetting && !Returning && !changingScene && !giveUpRequested;

    private void TickShadeActionPrompt() {
        shadePromptAlpha = Mathf.MoveTowards(shadePromptAlpha, ShadePromptActive ? 1f : 0f,
            Time.unscaledDeltaTime * 2.4f);
    }

    private void DrawShadeActionPrompt(GUIStyle baseStyle) {
        if (shadePromptAlpha <= .001f || !ShadePromptActive) return;
        var key = CoopMod.Settings.GiveUpKey.ToString();
        var action = Observing || Spectating ? "返回复活点" :
            RescueAvailable ? "放弃救援" : SpectateAfterExhaustion ? "开始观战" : "返回复活点";
        var detail = Observing || Spectating ? "观看队友" : RescueAvailable ? "等待队友击破暗影" :
            SpectateAfterExhaustion ? "救援已耗尽" : "无法继续救援";
        var width = Mathf.Min(560f, Screen.width - 32f);
        var left = (Screen.width - width) * .5f;
        var top = Screen.height * .78f;
        var old = GUI.color;
        GUI.color = new Color(1f, 1f, 1f, shadePromptAlpha * .96f);
        shadePromptTextStyle ??= new GUIStyle(baseStyle) {
            alignment = TextAnchor.MiddleLeft,
            fontSize = Mathf.Clamp(Screen.height / 48, 14, 24),
            fontStyle = FontStyle.Normal
        };
        shadePromptTextStyle.font = Hkmp.Ui.Localize.Font;
        shadePromptTextStyle.normal.textColor = Color.white;
        var keyWidth = Mathf.Max(46f, shadePromptTextStyle.CalcSize(new GUIContent(key)).x + 20f);
        shadePromptKeyStyle ??= new GUIStyle(GUI.skin.box) {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold
        };
        shadePromptKeyStyle.font = Hkmp.Ui.Localize.Font;
        shadePromptKeyStyle.fontSize = shadePromptTextStyle.fontSize;
        shadePromptKeyStyle.normal.textColor = Color.white;
        GUI.Box(new Rect(left, top, keyWidth, 38f), key, shadePromptKeyStyle);
        Hkmp.Ui.Localize.Label(new Rect(left + keyWidth + 10f, top, width - keyWidth, 38f),
            action + " · " + detail, shadePromptTextStyle);
        GUI.color = old;
    }
}
