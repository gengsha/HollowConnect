using System;
using System.Collections.Generic;
using System.Linq;
using Hkmp.Ui;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace HollowConnect.Steam;

internal sealed class SteamRoomSummary {
    internal ulong Lobby;
    internal string Name;
    internal string HostName;
    internal int MemberCount;
    internal int MemberLimit;
    internal bool HasPassword;
}

// The Steam page uses ordinary UGUI controls. The game's MenuScreen remains a
// lifecycle shell for title/pause navigation, while this canvas owns the page.
internal sealed class SteamRoomCanvasUi : IDisposable {
    private static readonly Color Background = new(.018f, .027f, .055f, .98f);
    private static readonly Color Panel = new(.055f, .090f, .17f, .98f);
    private static readonly Color Line = new(.20f, .42f, .72f, .55f);
    private static readonly Color Blue = new(.18f, .58f, .92f, 1f);
    private static readonly Color BlueBright = new(.34f, .75f, 1f, 1f);
    private static readonly Color Ivory = new(.94f, .96f, 1f, 1f);
    private static readonly Color Muted = new(.68f, .78f, .90f, 1f);
    private static readonly Color Disabled = new(.36f, .45f, .58f, 1f);

    private readonly Action createRoom;
    private readonly Action refreshRooms;
    private readonly Action showFriends;
    private readonly Action showPublic;
    private readonly Action joinInvitation;
    private readonly Action<SteamRoomSummary> joinRoom;
    private readonly Action<string> confirmPasswordJoin;
    private readonly Action cancelPasswordJoin;
    private readonly Action inviteFriends;
    private readonly Action leaveRoom;
    private readonly Action back;
    private readonly List<GameObject> cards = new();
    private readonly Font font;
    private GameObject root;
    private CanvasGroup group;
    private InputField roomNameInput;
    private InputField passwordInput, joinPasswordInput;
    private Text subtitle, status, roomCount, empty, joinRoomDetails, joinPasswordError;
    private Button publicTab, friendsTab, refreshButton, createButton, invitationButton, inviteButton, leaveButton, backButton;
    private GameObject joinPasswordOverlay;
    private RectTransform roomContent;
    private bool friendsMode;
    private string roomSignature;

    internal SteamRoomCanvasUi(Action createRoom, Action refreshRooms, Action showFriends, Action showPublic,
        Action joinInvitation, Action<SteamRoomSummary> joinRoom, Action<string> confirmPasswordJoin,
        Action cancelPasswordJoin, Action inviteFriends, Action leaveRoom, Action back) {
        this.createRoom = createRoom; this.refreshRooms = refreshRooms;
        this.showFriends = showFriends; this.showPublic = showPublic;
        this.joinInvitation = joinInvitation; this.joinRoom = joinRoom;
        this.confirmPasswordJoin = confirmPasswordJoin; this.cancelPasswordJoin = cancelPasswordJoin;
        this.inviteFriends = inviteFriends; this.leaveRoom = leaveRoom; this.back = back;
        font = Localize.Font ?? Resources.FindObjectsOfTypeAll<Font>().FirstOrDefault(f => f.name.Contains("Noto")) ?? Resources.GetBuiltinResource<Font>("Arial.ttf");
    }

    internal string RoomName => roomNameInput == null ? "" : roomNameInput.text.Trim();
    internal string RoomPassword => passwordInput == null ? "" : passwordInput.text;
    internal bool IsVisible => root != null && root.activeSelf;

    internal void Build() {
        if (root != null) return;
        var parent = Hkmp.Ui.UiManager.UiGameObject;
        root = new GameObject("HollowConnect Steam Browser", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler),
            typeof(GraphicRaycaster), typeof(CanvasGroup));
        root.transform.SetParent(parent.transform, false);
        var rootRect = (RectTransform)root.transform;
        rootRect.anchorMin = Vector2.zero; rootRect.anchorMax = Vector2.one; rootRect.offsetMin = Vector2.zero; rootRect.offsetMax = Vector2.zero;
        var canvas = root.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.overrideSorting = true; canvas.sortingOrder = 120;
        var scaler = root.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = 1;
        group = root.GetComponent<CanvasGroup>(); group.alpha = 1; group.interactable = true; group.blocksRaycasts = true;

        Fill("Backdrop", root.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, Background);
        var panel = Rect("Main panel", root.transform, new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(1500, 860));
        Fill("Panel fill", panel, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, Panel);
        var outline = panel.gameObject.AddComponent<Outline>(); outline.effectColor = new Color(.15f, .35f, .68f, .8f); outline.effectDistance = new Vector2(2, -2);

        Text("Title", panel, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -58), new Vector2(1200, 62), 40, TextAnchor.MiddleCenter, Ivory).text = "STEAM 联机";
        subtitle = Text("Subtitle", panel, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -113), new Vector2(1200, 34), 18, TextAnchor.MiddleCenter, Muted);
        subtitle.text = "浏览公开大厅，或从好友邀请加入";
        Fill("Header line", panel, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -140), new Vector2(0, 2), Line);

        var left = Rect("Room browser", panel, new Vector2(0, 1), new Vector2(0, 1), new Vector2(48, -170), new Vector2(920, 608));
        var right = Rect("Room actions", panel, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-48, -170), new Vector2(440, 608));
        Text("Rooms heading", left, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, -4), new Vector2(600, 34), 24, TextAnchor.MiddleLeft, Ivory).text = "公开大厅";
        roomCount = Text("Room count", left, new Vector2(1, 1), new Vector2(1, 1), new Vector2(0, -4), new Vector2(280, 34), 16, TextAnchor.MiddleRight, Muted);

        publicTab = Button("Public tab", left, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, -54), new Vector2(180, 46), "公开大厅", showPublic);
        friendsTab = Button("Friends tab", left, new Vector2(0, 1), new Vector2(0, 1), new Vector2(192, -54), new Vector2(180, 46), "好友房间", showFriends);
        refreshButton = Button("Refresh rooms", left, new Vector2(1, 1), new Vector2(1, 1), new Vector2(0, -54), new Vector2(154, 46), "刷新", refreshRooms);

        var scroll = new GameObject("Room scroll", typeof(RectTransform), typeof(Image), typeof(ScrollRect));
        scroll.transform.SetParent(left, false);
        var scrollRect = (RectTransform)scroll.transform; scrollRect.anchorMin = Vector2.zero; scrollRect.anchorMax = Vector2.one; scrollRect.offsetMin = Vector2.zero; scrollRect.offsetMax = new Vector2(0, -116);
        scroll.GetComponent<Image>().color = new Color(.01f, .02f, .05f, .35f);
        var viewport = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D)); viewport.transform.SetParent(scroll.transform, false);
        var viewportRect = (RectTransform)viewport.transform; viewportRect.anchorMin = Vector2.zero; viewportRect.anchorMax = Vector2.one; viewportRect.offsetMin = Vector2.zero; viewportRect.offsetMax = Vector2.zero;
        roomContent = Rect("Content", viewport.transform, new Vector2(0, 1), new Vector2(0, 1), Vector2.zero, new Vector2(880, 100));
        var layout = roomContent.gameObject.AddComponent<VerticalLayoutGroup>(); layout.spacing = 10; layout.padding = new RectOffset(16, 16, 16, 16); layout.childForceExpandWidth = true; layout.childForceExpandHeight = false;
        var fitter = roomContent.gameObject.AddComponent<ContentSizeFitter>(); fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize; fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        var scrollComponent = scroll.GetComponent<ScrollRect>(); scrollComponent.viewport = viewportRect; scrollComponent.content = roomContent; scrollComponent.horizontal = false; scrollComponent.vertical = true; scrollComponent.movementType = ScrollRect.MovementType.Clamped;
        empty = Text("Empty", viewport.transform, new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(740, 180), 22, TextAnchor.MiddleCenter, Muted); empty.text = "正在读取大厅…";

        Fill("Action divider", right, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, -2), new Vector2(440, 1), Line);
        Text("Create heading", right, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, -28), new Vector2(440, 36), 22, TextAnchor.MiddleLeft, Ivory).text = "创建房间";
        Text("Room name label", right, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, -82), new Vector2(440, 28), 16, TextAnchor.MiddleLeft, Muted).text = "房间名称";
        roomNameInput = Input("Room name", right, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, -116), new Vector2(440, 52), "例如：ZERO.L 的房间", false);
        Text("Password label", right, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, -184), new Vector2(440, 28), 16, TextAnchor.MiddleLeft, Muted).text = "房间密码（可选）";
        passwordInput = Input("Room password", right, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, -218), new Vector2(440, 52), "留空表示无需密码", true);
        createButton = Button("Create room", right, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, -290), new Vector2(440, 58), "创建公开房间", createRoom);
        invitationButton = Button("Join invitation", right, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, -362), new Vector2(440, 52), "加入邀请的房间", joinInvitation);
        inviteButton = Button("Invite friends", right, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, -428), new Vector2(440, 52), "邀请 Steam 好友", inviteFriends);
        leaveButton = Button("Leave room", right, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, -494), new Vector2(440, 52), "离开房间", leaveRoom);
        Text("Hint", right, new Vector2(0, 0), new Vector2(0, 0), new Vector2(0, 30), new Vector2(440, 68), 15, TextAnchor.UpperLeft, Muted).text = "密码只用于连接握手，不会公开写入 Steam 大厅。";

        status = Text("Status", panel, new Vector2(0, 0), new Vector2(0, 0), new Vector2(48, 67), new Vector2(1200, 64), 17, TextAnchor.MiddleLeft, Muted);
        backButton = Button("Back", panel, new Vector2(1, 0), new Vector2(1, 0), new Vector2(-48, 70), new Vector2(180, 52), "返回", back);

        joinPasswordOverlay = new GameObject("Join password overlay", typeof(RectTransform), typeof(Image));
        joinPasswordOverlay.transform.SetParent(root.transform, false);
        var overlayRect = (RectTransform)joinPasswordOverlay.transform;
        overlayRect.anchorMin = Vector2.zero; overlayRect.anchorMax = Vector2.one;
        overlayRect.offsetMin = Vector2.zero; overlayRect.offsetMax = Vector2.zero;
        joinPasswordOverlay.GetComponent<Image>().color = new Color(.005f, .012f, .03f, .82f);
        var dialog = Rect("Join password dialog", joinPasswordOverlay.transform,
            new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(760, 430));
        Fill("Dialog fill", dialog, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, Panel);
        var dialogOutline = dialog.gameObject.AddComponent<Outline>();
        dialogOutline.effectColor = new Color(.20f, .50f, .82f, .9f); dialogOutline.effectDistance = new Vector2(2, -2);
        Text("Join password title", dialog, new Vector2(.5f, 1), new Vector2(.5f, 1),
            new Vector2(0, -48), new Vector2(660, 58), 30, TextAnchor.MiddleCenter, Ivory).text = "加入密码房间";
        joinRoomDetails = Text("Join room details", dialog, new Vector2(.5f, 1), new Vector2(.5f, 1),
            new Vector2(0, -112), new Vector2(660, 48), 18, TextAnchor.MiddleCenter, Muted);
        Text("Join password label", dialog, new Vector2(0, 1), new Vector2(0, 1),
            new Vector2(58, -184), new Vector2(644, 30), 17, TextAnchor.MiddleLeft, Muted).text = "房间密码";
        joinPasswordInput = Input("Join room password", dialog, new Vector2(.5f, 1), new Vector2(.5f, 1),
            new Vector2(0, -228), new Vector2(644, 58), "输入房间密码", true);
        joinPasswordError = Text("Join password error", dialog, new Vector2(.5f, 1), new Vector2(.5f, 1),
            new Vector2(0, -277), new Vector2(644, 30), 16, TextAnchor.MiddleCenter, new Color(1f, .48f, .42f, 1f));
        Button("Cancel password join", dialog, new Vector2(.5f, 0), new Vector2(1, .5f),
            new Vector2(-12, 48), new Vector2(190, 54), "取消", () => cancelPasswordJoin?.Invoke());
        Button("Confirm password join", dialog, new Vector2(.5f, 0), new Vector2(0, .5f),
            new Vector2(12, 48), new Vector2(190, 54), "加入房间", () => confirmPasswordJoin?.Invoke(joinPasswordInput.text));
        joinPasswordOverlay.SetActive(false);
        root.SetActive(false);
    }

    internal void Show() {
        if (root == null) Build();
        root.SetActive(true); group.alpha = 1; group.interactable = true; group.blocksRaycasts = true;
        SelectDefault();
    }
    internal void Hide() { if (root != null) root.SetActive(false); }
    internal void ClearPassword() { if (passwordInput != null) passwordInput.text = ""; }
    internal void ShowJoinPassword(SteamRoomSummary room) {
        if (joinPasswordOverlay == null) return;
        var name = string.IsNullOrEmpty(room?.Name) ? "Steam 房间" : room.Name;
        var host = string.IsNullOrEmpty(room?.HostName) ? "房主未知" : room.HostName;
        joinRoomDetails.text = name + "\n" + host + "   " + Math.Max(1, room?.MemberCount ?? 1) + "/" + Math.Max(1, room?.MemberLimit ?? 1);
        joinPasswordError.text = "";
        joinPasswordInput.text = "";
        joinPasswordOverlay.SetActive(true);
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(joinPasswordInput.gameObject);
    }
    internal void SetJoinPasswordError(string value) {
        if (joinPasswordError != null) joinPasswordError.text = value ?? "";
    }
    internal void HideJoinPassword() {
        if (joinPasswordOverlay == null) return;
        if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject == joinPasswordInput.gameObject)
            EventSystem.current.SetSelectedGameObject(null);
        joinPasswordInput.text = "";
        joinPasswordError.text = "";
        joinPasswordOverlay.SetActive(false);
    }
    internal void SetRoomName(string value) { if (roomNameInput != null && string.IsNullOrEmpty(roomNameInput.text)) roomNameInput.text = value ?? ""; }

    internal void Render(string detail, string playerName, bool ready, bool busy, bool hosting, bool pending,
        bool friends, IReadOnlyList<SteamRoomSummary> rooms, bool canCreate, bool canRefresh) {
        if (root == null) return;
        friendsMode = friends;
        subtitle.text = playerName.Length == 0 ? "浏览公开大厅，或从好友邀请加入" : "Steam 玩家：" + playerName;
        status.text = detail ?? "";
        roomCount.text = rooms == null ? "" : rooms.Count + " 个房间";
        publicTab.interactable = !busy && ready; friendsTab.interactable = !busy && ready; refreshButton.interactable = canRefresh;
        createButton.interactable = canCreate; invitationButton.gameObject.SetActive(pending); invitationButton.interactable = canCreate;
        inviteButton.gameObject.SetActive(hosting); inviteButton.interactable = hosting;
        leaveButton.gameObject.SetActive(busy); leaveButton.interactable = busy;
        ColorizeTab(publicTab, !friendsMode); ColorizeTab(friendsTab, friendsMode);
        var signature = (friendsMode ? "F" : "P") + "|" + string.Join(";", (rooms ?? Array.Empty<SteamRoomSummary>()).Select(r => r.Lobby + ":" + r.MemberCount + ":" + r.Name));
        if (signature != roomSignature) { roomSignature = signature; RebuildCards(rooms); }
        foreach (var card in cards) {
            var button = card == null ? null : card.GetComponent<Button>();
            if (button != null) button.interactable = !busy && ready;
        }
        if (rooms == null || rooms.Count == 0) empty.text = friendsMode ? "没有发现好友正在主持房间" : "没有发现公开房间\n点击“刷新”重新搜索";
    }

    private void RebuildCards(IReadOnlyList<SteamRoomSummary> rooms) {
        foreach (var card in cards) if (card != null) Object.Destroy(card); cards.Clear();
        var count = rooms == null ? 0 : rooms.Count;
        empty.gameObject.SetActive(count == 0);
        if (rooms == null) return;
        foreach (var room in rooms) {
            var card = Button("Room " + room.Lobby, roomContent, new Vector2(0, 1), new Vector2(0, 1), Vector2.zero, new Vector2(880, 78), room.Name, () => joinRoom(room));
            var layout = card.gameObject.AddComponent<LayoutElement>(); layout.preferredHeight = 78; layout.flexibleWidth = 1;
            var label = card.GetComponentInChildren<Text>(); label.alignment = TextAnchor.MiddleLeft; label.fontSize = 22;
            label.text = room.Name + "\n" + room.HostName + "   " + room.MemberCount + "/" + room.MemberLimit + (room.HasPassword ? "   [密码]" : "   [开放]");
            label.rectTransform.offsetMin = new Vector2(24, 8); label.rectTransform.offsetMax = new Vector2(-24, -8);
            cards.Add(card.gameObject);
        }
    }

    private void ColorizeTab(Button button, bool selected) {
        if (button == null) return;
        var image = button.GetComponent<Image>(); image.color = selected ? Blue : new Color(.07f, .14f, .25f, .9f);
        var label = button.GetComponentInChildren<Text>(); if (label != null) label.color = selected ? Color.white : Muted;
    }
    private void SelectDefault() {
        var target = refreshButton != null && refreshButton.interactable ? refreshButton.gameObject : backButton?.gameObject;
        if (target != null && EventSystem.current != null) EventSystem.current.SetSelectedGameObject(target);
    }

    private Button Button(string name, Transform parent, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size, string label, Action action) {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button)); go.transform.SetParent(parent, false);
        var rect = (RectTransform)go.transform; rect.anchorMin = rect.anchorMax = anchor; rect.pivot = pivot; rect.anchoredPosition = position; rect.sizeDelta = size;
        var image = go.GetComponent<Image>(); image.color = new Color(.09f, .18f, .32f, .95f);
        var button = go.GetComponent<Button>(); button.onClick.AddListener(() => action?.Invoke());
        var colors = button.colors; colors.normalColor = image.color; colors.highlightedColor = Blue; colors.pressedColor = BlueBright; colors.disabledColor = Disabled; button.colors = colors;
        var text = Text("Label", go.transform, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, 18, TextAnchor.MiddleCenter, Ivory); text.text = label; text.resizeTextForBestFit = true; text.resizeTextMinSize = 13; text.resizeTextMaxSize = 22;
        text.rectTransform.anchorMin = Vector2.zero; text.rectTransform.anchorMax = Vector2.one; text.rectTransform.offsetMin = Vector2.zero; text.rectTransform.offsetMax = Vector2.zero;
        return button;
    }
    private InputField Input(string name, Transform parent, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size, string placeholder, bool concealed) {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(ImeSafeInputField)); go.transform.SetParent(parent, false);
        var rect = (RectTransform)go.transform; rect.anchorMin = rect.anchorMax = anchor; rect.pivot = pivot; rect.anchoredPosition = position; rect.sizeDelta = size;
        var image = go.GetComponent<Image>(); image.color = new Color(.02f, .05f, .11f, .95f);
        var text = Text("Text", go.transform, Vector2.zero, Vector2.zero, new Vector2(18, 0), new Vector2(-36, 0), 18, TextAnchor.MiddleLeft, Ivory);
        var hint = Text("Placeholder", go.transform, Vector2.zero, Vector2.zero, new Vector2(18, 0), new Vector2(-36, 0), 18, TextAnchor.MiddleLeft, new Color(Muted.r, Muted.g, Muted.b, .75f)); hint.text = placeholder;
        text.rectTransform.anchorMin = hint.rectTransform.anchorMin = Vector2.zero; text.rectTransform.anchorMax = hint.rectTransform.anchorMax = Vector2.one;
        text.rectTransform.offsetMin = hint.rectTransform.offsetMin = new Vector2(18, 0); text.rectTransform.offsetMax = hint.rectTransform.offsetMax = new Vector2(-18, 0);
        var input = go.GetComponent<ImeSafeInputField>(); input.textComponent = text; input.placeholder = hint; input.targetGraphic = image; input.characterLimit = concealed ? 64 : 32; input.lineType = InputField.LineType.SingleLine; input.inputType = concealed ? InputField.InputType.Password : InputField.InputType.Standard;
        return input;
    }
    private static RectTransform Rect(string name, Transform parent, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size) {
        var go = new GameObject(name, typeof(RectTransform)); go.transform.SetParent(parent, false); var rect = (RectTransform)go.transform;
        rect.anchorMin = rect.anchorMax = anchor; rect.pivot = pivot; rect.anchoredPosition = position; rect.sizeDelta = size; return rect;
    }
    private Text Text(string name, Transform parent, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size, int sizePx, TextAnchor alignment, Color color) {
        var go = new GameObject(name, typeof(RectTransform), typeof(Text)); go.transform.SetParent(parent, false); var rect = (RectTransform)go.transform;
        rect.anchorMin = rect.anchorMax = anchor; rect.pivot = pivot; rect.anchoredPosition = position; rect.sizeDelta = size;
        var text = go.GetComponent<Text>(); text.font = font; text.fontSize = sizePx; text.alignment = alignment; text.color = color; text.supportRichText = false; text.raycastTarget = false; text.horizontalOverflow = HorizontalWrapMode.Wrap; text.verticalOverflow = VerticalWrapMode.Truncate;
        return text;
    }
    private static Image Fill(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 position, Vector2 size, Color color) {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image)); go.transform.SetParent(parent, false); var rect = (RectTransform)go.transform;
        rect.anchorMin = anchorMin; rect.anchorMax = anchorMax; rect.pivot = new Vector2(.5f, .5f); rect.anchoredPosition = position; rect.sizeDelta = size; var image = go.GetComponent<Image>(); image.color = color; return image;
    }
    public void Dispose() { if (root != null) Object.Destroy(root); }
}
