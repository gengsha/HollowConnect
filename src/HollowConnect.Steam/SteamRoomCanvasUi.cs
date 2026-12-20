using System;
using System.Collections.Generic;
using System.Globalization;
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
    internal string RoomVersion;
    internal int MemberCount;
    internal int MemberLimit;
    internal bool HasPassword;
}

internal enum RoomSearchState { Idle, Searching, Failed }

// MenuScreen owns title/pause navigation. Only the centered window draws or
// takes pointer input; the rest of the canvas is transparent to the game.
internal sealed class SteamRoomCanvasUi : IDisposable {
    private static readonly Color Ink = Color.black;
    private static readonly Color TextColor = new Color32(239, 239, 239, 255);
    private static readonly Color Muted = new Color32(173, 173, 173, 255);
    private static readonly Color Disabled = new Color32(123, 123, 123, 255);
    private static readonly Color Surface = new Color32(26, 26, 26, 255);
    private static readonly Color Hover = new Color32(44, 44, 44, 255);
    private static readonly Color Press = new Color32(60, 60, 60, 255);
    private static readonly Color Rule = new Color32(43, 43, 43, 255);
    private static readonly Color Error = new Color32(246, 167, 167, 255);
    private static readonly Vector2 TopLeft = new(0, 1);
    private const float WindowWidth = 1260, WindowHeight = 704, Inset = 24;
    private const float ListWidth = WindowWidth - 2 * Inset;
    private const float BrowserTop = 150, FormReserve = 92, ListBottom = 625, ColumnHeight = 39, RowHeight = 64;
    private const float RoomX = 16, RoomWidth = 270, HostX = 300, HostWidth = 246, CountX = 560, CountWidth = 106,
        AccessX = 684, AccessWidth = 115, VersionX = 820, VersionWidth = 215;

    private readonly Action createRoom, refreshRooms, showFriends, showPublic, joinInvitation, cancelPasswordJoin, inviteFriends, leaveRoom, back;
    private readonly Action<SteamRoomSummary> joinRoom;
    private readonly Action<string> confirmPasswordJoin;
    private readonly List<RoomRow> rows = new();
    private readonly Font font;
    private readonly bool ownsFont;
    private GameObject root, joinPasswordOverlay, createForm, manageRoom, emptyState;
    private CanvasGroup page;
    private RectTransform browser, roomContent;
    private ScrollRect scroll;
    private InputField roomNameInput, passwordInput, joinPasswordInput;
    private Text status, localVersion, roomCount, emptyTitle, emptyHint, joinDetails, joinMembers, joinPasswordError;
    private Button publicTab, friendsTab, refreshButton, openCreateButton, closeCreateButton, createButton,
        invitationButton, inviteButton, leaveButton, backButton, cancelJoinButton, confirmJoinButton;
    private Image scrollThumb;
    private GameObject previousSelection;
    private bool friendsMode, formOpen, busy, canCreate, returnToTitle;

    internal SteamRoomCanvasUi(Action createRoom, Action refreshRooms, Action showFriends, Action showPublic,
        Action joinInvitation, Action<SteamRoomSummary> joinRoom, Action<string> confirmPasswordJoin,
        Action cancelPasswordJoin, Action inviteFriends, Action leaveRoom, Action back) {
        this.createRoom = createRoom; this.refreshRooms = refreshRooms;
        this.showFriends = showFriends; this.showPublic = showPublic;
        this.joinInvitation = joinInvitation; this.joinRoom = joinRoom;
        this.confirmPasswordJoin = confirmPasswordJoin; this.cancelPasswordJoin = cancelPasswordJoin;
        this.inviteFriends = inviteFriends; this.leaveRoom = leaveRoom; this.back = back;
        font = Localize.Font;
        ownsFont = false;
    }

    internal string RoomName => roomNameInput == null ? "" : roomNameInput.text.Trim();
    internal string RoomPassword => passwordInput == null ? "" : passwordInput.text;
    internal bool IsVisible => root != null && root.activeSelf;
    private bool ModalOpen => joinPasswordOverlay != null && joinPasswordOverlay.activeSelf;

    internal void Build() {
        if (root != null) return;
        root = new GameObject("HollowConnect Steam Browser", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        root.SetActive(false);
        // CanvasScaler only scales root canvases. A nested override-sorting
        // canvas can clip the room window and input shield on Legacy.
        Object.DontDestroyOnLoad(root);
        Stretch((RectTransform)root.transform);
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.overrideSorting = true;
        canvas.sortingOrder = 120;
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

        var shield = Block("Page input shield", root.transform, 0, 0, 0, 0, Color.clear);
        Stretch(shield.rectTransform);
        shield.raycastTarget = true;

        var window = Box("Steam room window", root.transform, 0, 0, WindowWidth, WindowHeight, centered: true);
        Layer("Window background", window, Ink, true);
        Border(window, WindowWidth, WindowHeight);
        var content = Box("Window controls", window, 0, 0, WindowWidth, WindowHeight);
        page = content.gameObject.AddComponent<CanvasGroup>();

        Label("Title", content, Inset, 12, 480, 49, 32, TextColor, "Steam 联机").fontStyle = FontStyle.Bold;
        backButton = ActionButton("Back", content, 1118, 16, 118, 43, "返回", back);
        Block("Header divider", content, 0, 70, WindowWidth, 1, Rule);

        publicTab = ActionButton("Public tab", content, Inset, 88, 134, 44, "公开大厅", showPublic);
        friendsTab = ActionButton("Friends tab", content, 164, 88, 134, 44, "好友房间", showFriends);
        roomCount = Label("Room count", content, 674, 88, 232, 44, 19, Muted, alignment: TextAnchor.MiddleRight);
        refreshButton = ActionButton("Refresh", content, 924, 88, 104, 44, "刷新", refreshRooms);
        openCreateButton = ActionButton("Open create form", content, 1040, 88, 196, 44, "创建房间", () => SetFormOpen(true));

        BuildCreateForm(content);
        BuildBrowser(content);
        BuildFooter(content);
        BuildPasswordDialog(window);
    }

    private void BuildBrowser(RectTransform window) {
        browser = Box("Room browser", window, Inset, BrowserTop, ListWidth, ListBottom - BrowserTop);
        Label("Host column", browser, HostX, 0, HostWidth, ColumnHeight, 18, Muted, "房主", TextAnchor.MiddleCenter);
        Label("Members column", browser, CountX, 0, CountWidth, ColumnHeight, 18, Muted, "人数", TextAnchor.MiddleCenter);
        Label("Access column", browser, AccessX, 0, AccessWidth, ColumnHeight, 18, Muted, "权限", TextAnchor.MiddleCenter);
        Label("Version column", browser, VersionX, 0, VersionWidth, ColumnHeight, 18, Muted, "版本", TextAnchor.MiddleCenter);
        Block("List divider", browser, 0, ColumnHeight - 1, ListWidth, 1, Rule);

        var view = Box("Room list", browser, 0, ColumnHeight, ListWidth, ListBottom - BrowserTop - ColumnHeight);
        view.gameObject.AddComponent<Image>().color = Color.clear; // Wheel/drag target between rows.
        view.gameObject.AddComponent<RectMask2D>();
        scroll = view.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = view;
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = RowHeight * .85f;
        roomContent = Box("Room entries", view, 0, 0, ListWidth, 0);
        scroll.content = roomContent;

        var blank = Box("Empty state", view, RoomX, 28, ListWidth - 2 * RoomX, 93);
        emptyState = blank.gameObject;
        emptyTitle = Label("Empty title", blank, 0, 0, ListWidth - 2 * RoomX, 36, 25, TextColor);
        emptyHint = Label("Empty hint", blank, 0, 40, ListWidth - 2 * RoomX, 40, 20, Muted, alignment: TextAnchor.UpperLeft);
        scrollThumb = Block("Scroll position", browser, ListWidth - 3, ColumnHeight, 3, 48, Disabled);
        scroll.onValueChanged.AddListener(_ => UpdateScrollThumb());
    }

    private void BuildCreateForm(RectTransform window) {
        createForm = Box("Create form", window, Inset, BrowserTop, ListWidth, FormReserve).gameObject;
        var form = createForm.transform;
        Layer("Form background", form, Surface);
        Label("Room name label", form, 14, 7, 360, 29, 19, Muted, "房间名称");
        roomNameInput = Input("Room name", form, 14, 39, 386, "输入房间名称", false);
        Label("Password label", form, 416, 7, 330, 29, 19, Muted, "密码（可选）");
        passwordInput = Input("Create room password", form, 416, 39, 352, "留空则开放加入", true);
        closeCreateButton = ActionButton("Collapse create form", form, 866, 39, 96, 46, "取消", () => SetFormOpen(false));
        createButton = ActionButton("Create public room", form, 974, 39, 222, 46, "创建公开房间", createRoom, primary: true);
    }

    private void BuildFooter(RectTransform window) {
        Block("Footer divider", window, 0, 638, WindowWidth, 1, Rule);
        status = Label("Status", window, Inset, 641, 220, 61, 20, Muted, multiline: true);
        localVersion = Label("Local version", window, 250, 641, 430, 61, 18, Muted, "本机版本 " + SteamRoomRules.ClientVersion);
        manageRoom = Box("Current room actions", window, 866, 649, 370, 44).gameObject;
        inviteButton = ActionButton("Invite friends", manageRoom.transform, 0, 0, 192, 44, "邀请 Steam 好友", inviteFriends);
        leaveButton = ActionButton("Leave room", manageRoom.transform, 204, 0, 166, 44, "离开房间", leaveRoom);
        invitationButton = ActionButton("Join invitation", window, 1014, 649, 222, 44, "加入邀请的房间", joinInvitation);
    }

    private void BuildPasswordDialog(RectTransform window) {
        // Even the modal scrim is clipped to the window bounds.
        joinPasswordOverlay = Layer("Join password overlay", window, new Color32(0, 0, 0, 188), true).gameObject;
        var dialog = Box("Join password dialog", joinPasswordOverlay.transform, 0, 0, 592, 298, centered: true);
        Layer("Dialog backing", dialog, Ink);
        Border(dialog, 592, 298);
        Label("Join title", dialog, 24, 15, 544, 47, 28, TextColor, "加入密码房间").fontStyle = FontStyle.Bold;
        Block("Dialog divider", dialog, 0, 70, 592, 1, Rule);
        joinDetails = Label("Join room details", dialog, 24, 82, 544, 33, 23, TextColor);
        joinMembers = Label("Join room members", dialog, 462, 82, 106, 33, 19, Muted, alignment: TextAnchor.MiddleRight);
        Label("Join password label", dialog, 24, 119, 544, 28, 19, Muted, "房间密码");
        joinPasswordInput = Input("Join room password", dialog, 24, 149, 544, "", true);
        joinPasswordError = Label("Join password error", dialog, 24, 199, 544, 28, 19, Error);
        cancelJoinButton = ActionButton("Cancel password join", dialog, 282, 235, 102, 44, "取消", cancelPasswordJoin);
        confirmJoinButton = ActionButton("Confirm password join", dialog, 396, 235, 172, 44, "加入房间", () => confirmPasswordJoin(joinPasswordInput.text), primary: true);
        Navigate(joinPasswordInput, down: confirmJoinButton);
        Navigate(cancelJoinButton, up: joinPasswordInput, right: confirmJoinButton);
        Navigate(confirmJoinButton, up: joinPasswordInput, left: cancelJoinButton);
        joinPasswordOverlay.SetActive(false);
    }

    internal void Show() {
        if (root == null) Build();
        root.SetActive(true);
        UpdateNavigation();
        EnsureFocus();
    }

    internal void Hide() {
        if (root == null) return;
        var events = EventSystem.current;
        if (events != null && Owns(events.currentSelectedGameObject, root)) events.SetSelectedGameObject(null);
        root.SetActive(false);
    }

    internal void ClearPassword() { if (passwordInput != null) passwordInput.text = ""; }
    internal void SetRoomName(string value) {
        if (roomNameInput != null && string.IsNullOrEmpty(roomNameInput.text)) roomNameInput.text = value ?? "";
    }

    internal void ShowJoinPassword(SteamRoomSummary room, bool waitingForTitle = false) {
        if (joinPasswordOverlay == null) return;
        if (!ModalOpen) previousSelection = EventSystem.current?.currentSelectedGameObject;
        SetName(joinDetails, SingleLine(room?.Name, "Steam 房间"));
        joinMembers.text = MemberText(room);
        joinPasswordError.color = Muted;
        joinPasswordError.text = waitingForTitle ? "确认密码后，返回主菜单再加入。" : "";
        confirmJoinButton.GetComponent<SteamRegisterControl>().Label.text = waitingForTitle ? "确认密码" : "加入房间";
        joinPasswordInput.text = "";
        page.interactable = false;
        page.blocksRaycasts = false;
        joinPasswordOverlay.SetActive(true);
        EnsureFocus();
    }

    internal void SetJoinPasswordError(string value) {
        if (joinPasswordError == null) return;
        joinPasswordError.color = Error;
        joinPasswordError.text = value ?? "";
    }

    internal void HideJoinPassword() {
        if (!ModalOpen) return;
        var events = EventSystem.current;
        if (events != null && Owns(events.currentSelectedGameObject, joinPasswordOverlay)) events.SetSelectedGameObject(null);
        joinPasswordInput.text = "";
        joinPasswordError.text = "";
        joinPasswordOverlay.SetActive(false);
        page.interactable = true;
        page.blocksRaycasts = true;
        UpdateNavigation();
        if (IsVisible && Owns(previousSelection, root) && Usable(previousSelection.GetComponent<Selectable>()))
            events?.SetSelectedGameObject(previousSelection);
        previousSelection = null;
        EnsureFocus();
    }

    internal void Render(string detail, string playerName, bool ready, bool busy, bool hosting, bool inRoom, bool pending,
        bool waitingForTitle, bool friends, IReadOnlyList<SteamRoomSummary> rooms, RoomSearchState search, bool canCreate, bool canRefresh) {
        if (root == null) return;
        var changedTab = friendsMode != friends;
        friendsMode = friends;
        this.busy = busy;
        this.canCreate = canCreate;
        returnToTitle = waitingForTitle;
        status.text = detail ?? "";
        SetTab(publicTab, !friends, ready && !busy);
        SetTab(friendsTab, friends, ready && !busy);
        SetEnabled(refreshButton, canRefresh);
        manageRoom.SetActive(busy);
        inviteButton.gameObject.SetActive(hosting);
        leaveButton.GetComponent<SteamRegisterControl>().Label.text = inRoom ? "离开房间" : "取消当前操作";
        invitationButton.gameObject.SetActive(pending);
        SetEnabled(invitationButton, canCreate);
        status.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 220);
        localVersion.text = "本机版本 " + SteamRoomRules.ClientVersion;
        if (busy || !ready) formOpen = false;
        RenderActions(ready);

        var listed = ready && search != RoomSearchState.Searching ? rooms : null;
        UpdateRows(listed ?? Array.Empty<SteamRoomSummary>(), ready && !busy);
        if (changedTab) {
            scroll.StopMovement();
            roomContent.anchoredPosition = Vector2.zero;
        }
        UpdateScrollThumb();
        roomCount.text = !ready || search == RoomSearchState.Searching || search == RoomSearchState.Failed ? "" : rows.Count + " 个房间";
        RenderEmpty(ready, inRoom, pending && waitingForTitle, search);
        UpdateNavigation();
        EnsureFocus();
    }

    private void RenderEmpty(bool ready, bool inRoom, bool waiting, RoomSearchState search) {
        emptyState.SetActive(rows.Count == 0);
        if (rows.Count != 0) return;
        var (title, hint) = !ready ? ("Steam 未就绪", "连接 Steam 后，再打开大厅列表。")
            : busy ? (inRoom ? "你已在房间里" : "正在处理连接", "当前进度显示在下方。")
            : waiting ? ("等待返回主菜单", "返回后可加入刚才选中的房间。")
            : search == RoomSearchState.Searching ? ("正在搜索公开大厅", "请等候 Steam 返回房间列表。")
            : search == RoomSearchState.Failed ? (friendsMode ? "暂时无法读取好友房间" : "大厅搜索失败", "选择刷新，重新查询。")
            : friendsMode ? ("没有好友房间", "这里仅显示正在主持的 Steam 好友。也可以接受好友邀请。")
            : ("没有公开大厅", "可以刷新列表，或创建一个房间。");
        emptyTitle.text = title;
        emptyHint.text = hint;
    }

    private void SetFormOpen(bool open) {
        if (open && !canCreate) return;
        formOpen = open;
        if (!open) ClearPassword();
        RenderActions(true);
        UpdateNavigation();
        (open ? (Selectable)roomNameInput : openCreateButton).Select();
    }

    private void RenderActions(bool ready) {
        var open = formOpen && ready && !busy;
        openCreateButton.gameObject.SetActive(!open && !busy);
        SetEnabled(openCreateButton, canCreate);
        createForm.SetActive(open);
        roomNameInput.interactable = canCreate;
        passwordInput.interactable = canCreate;
        SetEnabled(createButton, canCreate, Ink);

        var top = BrowserTop + (open ? FormReserve : 0);
        if (Mathf.Approximately(browser.anchoredPosition.y, -top)) return;
        browser.anchoredPosition = new Vector2(Inset, -top);
        browser.sizeDelta = new Vector2(ListWidth, ListBottom - top);
        scroll.viewport.sizeDelta = new Vector2(ListWidth, ListBottom - top - ColumnHeight);
        ClampListOffset();
        UpdateScrollThumb();
    }

    private void UpdateRows(IReadOnlyList<SteamRoomSummary> rooms, bool roomActionsAvailable) {
        var ordered = rows.Count == rooms.Count;
        for (var i = 0; ordered && i < rooms.Count; i++) ordered = rows[i].Room.Lobby == rooms[i].Lobby;
        if (!ordered) {
            var byLobby = rows.ToDictionary(r => r.Room.Lobby);
            rows.Clear();
            for (var i = 0; i < rooms.Count; i++) {
                var room = rooms[i];
                if (!byLobby.TryGetValue(room.Lobby, out var row)) row = BuildRow(room);
                else byLobby.Remove(room.Lobby);
                row.Button.GetComponent<RectTransform>().anchoredPosition = new Vector2(0, -i * RowHeight);
                rows.Add(row);
            }
            foreach (var row in byLobby.Values) {
                row.Button.gameObject.SetActive(false);
                Object.Destroy(row.Button.gameObject);
            }
            roomContent.sizeDelta = new Vector2(ListWidth, rows.Count * RowHeight);
            ClampListOffset();
        }
        for (var i = 0; i < rows.Count; i++) {
            var row = rows[i];
            var room = rooms[i];
            row.Room = room; // The click uses the latest metadata, even when a row is reused.
            SetName(row.Name, SingleLine(room.Name, "Steam 房间"));
            SetName(row.Host, SingleLine(room.HostName, "未知"));
            row.Members.text = MemberText(room);
            row.Access.text = room.HasPassword ? "需密码" : "开放";
            row.Version.text = SingleLine(room.RoomVersion, "未知");
            row.Access.color = room.HasPassword ? TextColor : Muted;
            var full = room.MemberLimit > 0 && room.MemberCount >= room.MemberLimit;
            var versionCompatible = SteamRoomRules.CompatibleClientVersion(room.RoomVersion);
            row.Button.interactable = roomActionsAvailable && !full && versionCompatible;
            row.Action.text = full ? "已满" : !versionCompatible ? "版本不符" :
                !roomActionsAvailable ? "—" : returnToTitle ? "选定  ›" : "加入  ›";
            row.Action.color = row.Button.interactable ? TextColor : Disabled;
        }
    }

    private RoomRow BuildRow(SteamRoomSummary room) {
        var target = new RoomRow { Room = room };
        var button = Control("Room " + room.Lobby, roomContent, 0, 0, ListWidth, RowHeight, () => joinRoom(target.Room));
        target.Button = button;
        ConfigureColors(button, Color.clear, Surface, Hover);
        Block("Row divider", button.transform, 0, RowHeight - 1, ListWidth, 1, Rule);
        target.Name = Label("Room name", button.transform, RoomX, 4, RoomWidth, 30, 23, TextColor);
        target.Host = Label("Room host", button.transform, HostX, 4, HostWidth, 30, 18, Muted, alignment: TextAnchor.MiddleCenter);
        target.Members = Label("Room members", button.transform, CountX, 0, CountWidth, RowHeight, 20, TextColor, alignment: TextAnchor.MiddleCenter);
        target.Access = Label("Room access", button.transform, AccessX, 0, AccessWidth, RowHeight, 19, Muted, alignment: TextAnchor.MiddleCenter);
        target.Version = Label("Room version", button.transform, VersionX, 0, VersionWidth, RowHeight, 17, Muted, alignment: TextAnchor.MiddleCenter);
        target.Action = Label("Room action", button.transform, 1050, 0, 140, RowHeight, 20, TextColor, alignment: TextAnchor.MiddleRight);
        button.GetComponent<SteamRegisterControl>().Selected = () => RevealRow((RectTransform)button.transform);
        return target;
    }

    private void RevealRow(RectTransform row) {
        var offset = roomContent.anchoredPosition.y;
        var top = -row.anchoredPosition.y;
        var viewHeight = scroll.viewport.rect.height;
        var y = Mathf.Clamp(offset, top + RowHeight - viewHeight, top);
        if (Mathf.Approximately(offset, y)) return;
        scroll.StopMovement();
        roomContent.anchoredPosition = new Vector2(0, y);
    }

    private void UpdateScrollThumb() {
        var height = scroll.viewport.rect.height;
        var extent = roomContent.rect.height;
        scrollThumb.enabled = extent > height;
        if (!scrollThumb.enabled) return;
        var thumbHeight = Mathf.Max(36, height * height / extent);
        var y = Mathf.Clamp01(roomContent.anchoredPosition.y / (extent - height));
        scrollThumb.rectTransform.sizeDelta = new Vector2(3, thumbHeight);
        scrollThumb.rectTransform.anchoredPosition = new Vector2(ListWidth - 3, -ColumnHeight - (height - thumbHeight) * y);
    }

    private void ClampListOffset() {
        scroll.StopMovement();
        var y = Mathf.Clamp(roomContent.anchoredPosition.y, 0, Mathf.Max(0, roomContent.rect.height - scroll.viewport.rect.height));
        roomContent.anchoredPosition = new Vector2(0, y);
    }

    private void UpdateNavigation() {
        var toolbar = new Selectable[] { publicTab, friendsTab, refreshButton, openCreateButton }.Where(Usable).ToArray();
        var form = new Selectable[] { roomNameInput, passwordInput, closeCreateButton, createButton }.Where(Usable).ToArray();
        var list = rows.Select(r => (Selectable)r.Button).Where(Usable).ToArray();
        var footer = new Selectable[] { inviteButton, leaveButton, invitationButton }.Where(Usable).ToArray();
        var firstRowOrFooter = list.FirstOrDefault() ?? footer.FirstOrDefault() ?? backButton;

        Navigate(backButton, down: toolbar.LastOrDefault() ?? form.LastOrDefault() ?? firstRowOrFooter);
        for (var i = 0; i < toolbar.Length; i++) Navigate(toolbar[i], up: backButton,
            down: form.FirstOrDefault() ?? firstRowOrFooter,
            left: i > 0 ? toolbar[i - 1] : null, right: i + 1 < toolbar.Length ? toolbar[i + 1] : null);
        for (var i = 0; i < form.Length; i++) Navigate(form[i], up: toolbar.LastOrDefault() ?? backButton,
            down: firstRowOrFooter, left: i > 0 ? form[i - 1] : null, right: i + 1 < form.Length ? form[i + 1] : null);
        for (var i = 0; i < list.Length; i++) Navigate(list[i], up: i > 0 ? list[i - 1] : form.LastOrDefault() ?? toolbar.LastOrDefault() ?? backButton,
            down: i + 1 < list.Length ? list[i + 1] : footer.FirstOrDefault());
        for (var i = 0; i < footer.Length; i++) Navigate(footer[i], up: list.LastOrDefault() ?? form.LastOrDefault() ?? toolbar.LastOrDefault() ?? backButton,
            left: i > 0 ? footer[i - 1] : null, right: i + 1 < footer.Length ? footer[i + 1] : null);
    }

    private void EnsureFocus() {
        if (!IsVisible || EventSystem.current == null) return;
        var current = EventSystem.current.currentSelectedGameObject;
        if (ModalOpen) {
            if (!Owns(current, joinPasswordOverlay)) joinPasswordInput.Select();
            return;
        }
        if (Owns(current, root) && Usable(current.GetComponent<Selectable>())) return;
        Selectable first = rows.Select(r => r.Button).FirstOrDefault(Usable);
        first ??= Usable(refreshButton) ? refreshButton : Usable(publicTab) ? publicTab : backButton;
        first.Select();
    }

    private void Cancel() {
        if (ModalOpen) cancelPasswordJoin();
        else if (formOpen && Usable(closeCreateButton)) SetFormOpen(false);
        else back();
    }

    private static bool Owns(GameObject child, GameObject ancestor) => child != null && child.transform.IsChildOf(ancestor.transform);
    private static bool Usable(Selectable item) => item != null && item.gameObject.activeInHierarchy && item.IsInteractable();
    private static void Navigate(Selectable item, Selectable up = null, Selectable down = null, Selectable left = null, Selectable right = null) =>
        item.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnUp = up, selectOnDown = down, selectOnLeft = left, selectOnRight = right };

    private static void SetEnabled(Button button, bool enabled, Color? enabledColor = null) {
        button.interactable = enabled;
        button.GetComponent<SteamRegisterControl>().Label.color = enabled ? enabledColor ?? TextColor : Disabled;
    }

    private static void SetTab(Button tab, bool selected, bool available) {
        var colors = tab.colors;
        colors.normalColor = colors.disabledColor = selected ? Surface : Color.clear;
        tab.colors = colors;
        SetEnabled(tab, available, selected ? TextColor : Muted);
    }

    private static string SingleLine(string value, string fallback) => string.IsNullOrWhiteSpace(value) ? fallback
        : value.Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ').Trim();
    private static void SetName(Text text, string value) {
        if (text.text == value) return;
        var settings = text.GetGenerationSettings(Vector2.zero);
        var maxWidth = text.rectTransform.rect.width * text.pixelsPerUnit;
        var generator = text.cachedTextGeneratorForLayout;
        if (value.Length == 0 || generator.GetPreferredWidth(value, settings) <= maxWidth) {
            text.text = value;
            return;
        }
        // Keep combined characters intact when truncating a long Steam nickname.
        var breaks = StringInfo.ParseCombiningCharacters(value);
        var first = 0;
        var last = breaks.Length - 1;
        while (first < last) {
            var middle = (first + last + 1) / 2;
            if (generator.GetPreferredWidth(value.Substring(0, breaks[middle]) + "…", settings) <= maxWidth) first = middle;
            else last = middle - 1;
        }
        text.text = value.Substring(0, breaks[first]) + "…";
    }

    private static string MemberText(SteamRoomSummary room) => room == null || room.MemberLimit <= 0 ? "—"
        : Math.Max(0, room.MemberCount) + " / " + room.MemberLimit;

    private Button ActionButton(string name, Transform parent, float x, float y, float w, float h, string label, Action action, bool primary = false) {
        var button = Control(name, parent, x, y, w, h, action);
        if (primary) ConfigureColors(button, TextColor, Color.white, Muted, Rule);
        else ConfigureColors(button, Surface, Hover, Press, Surface);
        button.GetComponent<SteamRegisterControl>().Label = Label("Label", button.transform, 10, 0, w - 20, h, 20,
            primary ? Ink : TextColor, label, TextAnchor.MiddleCenter);
        return button;
    }

    private Button Control(string name, Transform parent, float x, float y, float w, float h, Action action) {
        var image = Block(name, parent, x, y, w, h, Color.clear);
        image.raycastTarget = true;
        var button = image.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.onClick.AddListener(() => action());
        button.gameObject.AddComponent<SteamRegisterControl>().Cancel = Cancel;
        Navigate(button);
        return button;
    }

    private InputField Input(string name, Transform parent, float x, float y, float w, string placeholder, bool concealed) {
        const float height = 46;
        var image = Block(name, parent, x, y, w, height, Color.clear);
        image.raycastTarget = true;
        Block("Input rule", image.transform, 0, height - 1, w, 1, Rule);
        var text = Label("Text", image.transform, 13, 0, w - 26, height, 21, TextColor);
        var hint = Label("Placeholder", image.transform, 13, 0, w - 26, height, 20, Muted, placeholder);
        var input = image.gameObject.AddComponent<ImeSafeInputField>();
        input.textComponent = text;
        input.placeholder = hint;
        input.targetGraphic = image;
        input.characterLimit = concealed ? 64 : 32;
        input.lineType = InputField.LineType.SingleLine;
        input.inputType = concealed ? InputField.InputType.Password : InputField.InputType.Standard;
        ConfigureColors(input, Ink, Hover, Press, Surface);
        input.gameObject.AddComponent<SteamRegisterControl>().Cancel = Cancel;
        Navigate(input);
        return input;
    }

    private static void ConfigureColors(Selectable item, Color normal, Color focus, Color press, Color disabled = default) {
        item.targetGraphic.color = Color.white;
        item.transition = Selectable.Transition.ColorTint;
        item.colors = new ColorBlock { normalColor = normal, highlightedColor = focus, selectedColor = focus, pressedColor = press,
            disabledColor = disabled, colorMultiplier = 1, fadeDuration = .08f };
    }

    private Text Label(string name, Transform parent, float x, float y, float w, float h, int size, Color color,
        string label = "", TextAnchor alignment = TextAnchor.MiddleLeft, bool multiline = false) {
        var text = Box(name, parent, x, y, w, h).gameObject.AddComponent<Text>();
        text.font = font;
        text.fontSize = size;
        text.alignment = alignment;
        text.color = color;
        text.supportRichText = false;
        text.raycastTarget = false;
        var wraps = multiline || alignment == TextAnchor.UpperLeft;
        text.horizontalOverflow = wraps ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow;
        text.verticalOverflow = wraps ? VerticalWrapMode.Truncate : VerticalWrapMode.Overflow;
        text.text = label;
        return text;
    }

    private static RectTransform Box(string name, Transform parent, float x, float y, float w, float h, bool centered = false) {
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = centered ? new Vector2(.5f, .5f) : TopLeft;
        rect.anchoredPosition = new Vector2(x, -y);
        rect.sizeDelta = new Vector2(w, h);
        return rect;
    }

    private static Image Block(string name, Transform parent, float x, float y, float w, float h, Color color) {
        var image = Box(name, parent, x, y, w, h).gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private static void Border(Transform parent, float width, float height) {
        Block("Top border", parent, 0, 0, width, 1, Rule);
        Block("Bottom border", parent, 0, height - 1, width, 1, Rule);
        Block("Left border", parent, 0, 1, 1, height - 2, Rule);
        Block("Right border", parent, width - 1, 1, 1, height - 2, Rule);
    }

    private static Image Layer(string name, Transform parent, Color color, bool raycast = false) {
        var image = Block(name, parent, 0, 0, 0, 0, color);
        Stretch(image.rectTransform);
        image.raycastTarget = raycast;
        return image;
    }

    private static void Stretch(RectTransform rect) {
        rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }

    public void Dispose() {
        Hide();
        if (root != null) Object.Destroy(root);
        if (ownsFont) Object.Destroy(font);
    }

    private sealed class RoomRow {
        internal SteamRoomSummary Room;
        internal Button Button;
        internal Text Name, Host, Members, Access, Version, Action;
    }
}

internal sealed class SteamRegisterControl : MonoBehaviour, ISelectHandler, ICancelHandler {
    internal Action Selected, Cancel;
    internal Text Label;
    public void OnSelect(BaseEventData data) => Selected?.Invoke();
    public void OnCancel(BaseEventData data) { Cancel?.Invoke(); data.Use(); }
}
