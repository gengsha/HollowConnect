using System;
using System.Collections;
using System.Collections.Generic;
using GlobalEnums;
using Hkmp.Ui;
using System.Linq;
using Hkmp.Game;
using Modding.Menu;
using Steamworks;
using UnityEngine;
using UnityEngine.UI;

namespace HollowConnect.Steam;

internal sealed partial class SteamRoomRuntime {
    private MenuScreen roomMenu, hostConfigMenu;
    private Text roomStatus;
    private SteamRoomCanvasUi roomCanvas;
    private readonly List<SteamRoomSummary> friendRooms = new();
    private bool roomOpenRequested, roomUiBusy, showFriends, hostConfigWasVisible, roomCanvasPendingShow;
    private double nextUiRefresh, nextFriendsRefresh;
    private bool friendSearchFailed;

    internal bool Visible {
        get => roomCanvas != null && roomCanvas.IsVisible;
        set {
            roomOpenRequested = value;
            if (!value) { roomCanvasPendingShow = false; roomCanvas?.Hide(); }
            else if (roomMenu != null && UIManager.instance != null && UIManager.instance.currentDynamicMenu == roomMenu) {
                roomCanvasPendingShow = true;
                TryShowRoomCanvas();
            }
        }
    }

    private void EnsureRoomMenu() {
        if (roomMenu != null) { gateway?.SetMenu(roomMenu); return; }
        var builder = MenuUtils.CreateMenuBuilder("");
        // The MenuScreen is only a title/pause lifecycle shell. The visible
        // page is the custom Canvas created below.
        roomStatus = NativeConnectionMenu.Text(builder, "Steam shell", "", 0, 1, 1);
        roomMenu = builder.Build();
        roomStatus.gameObject.SetActive(false);
        roomCanvas = new SteamRoomCanvasUi(
            () => Guard(Host),
            () => Guard(() => { if (showFriends) ReadFriendRooms(); else RefreshPublicRooms(); RefreshRoomMenu(); }),
            () => Guard(() => { showFriends = true; ReadFriendRooms(); RefreshRoomMenu(); }),
            () => Guard(() => { showFriends = false; RefreshPublicRooms(); RefreshRoomMenu(); }),
            () => Guard(JoinPending),
            room => Guard(() => QueueJoin(room)),
            password => Guard(() => ConfirmPasswordJoin(password)),
            () => Guard(CancelPasswordJoin),
            () => Guard(() => { if (lobby.m_SteamID != 0) SteamFriends.ActivateGameOverlayInviteDialog(lobby); }),
            () => Guard(() => Leave("已离开房间")),
            CloseRoomMenu);
        roomCanvas.Build();
        gateway?.SetMenu(roomMenu);
        RefreshRoomMenu();
    }

    private void ToggleRoomMenu() { if (Visible) CloseRoomMenu(); else OpenRoomMenu(); }
    internal void SetMenuVisible(bool visible) { if (visible) OpenRoomMenu(); else CloseRoomMenu(); }

    private void OpenRoomMenu() {
        var ui = UIManager.instance; var gm = GameManager.instance;
        if (ui == null || gm == null || gateway == null || roomUiBusy || gm.IsInSceneTransition ||
            !InputHandler.Instance.acceptingInput || ui.IsAnimatingMenus ||
            (ExternalConnectionGateway.AtTitle && ui.menuState == MainMenuState.SAVE_PROFILES) || phase == Phase.SelectingSave) return;
        if (roomCanvasPendingShow) return;
        EnsureRoomMenu(); roomOpenRequested = false; roomCanvasPendingShow = true;
        if (ExternalConnectionGateway.AtTitle) gateway.ShowMenu(roomMenu);
        else if (gm.gameState == GameState.PLAYING) gateway.ShowInGameMenu(roomMenu);
        else if (gm.gameState == GameState.PAUSED) ui.UIGoToDynamicMenu(roomMenu);
        if (ready && !Busy && !showFriends) RefreshPublicRooms();
        RefreshRoomMenu();
        TryShowRoomCanvas();
    }

    private void CloseRoomMenu() {
        roomOpenRequested = false; roomCanvasPendingShow = false;
        roomCanvas?.Hide();
        if (roomMenu == null || roomUiBusy || UIManager.instance == null || UIManager.instance.currentDynamicMenu != roomMenu) return;
        StartCoroutine(CloseNativeRoomMenu());
    }

    private IEnumerator CloseNativeRoomMenu() {
        roomUiBusy = true;
        try {
            var ui = UIManager.instance;
            InputHandler.Instance.StopUIInput();
            yield return ui.HideCurrentMenu();
            if (ExternalConnectionGateway.AtTitle) ui.UIGoToMainMenu();
            else ui.UIGoToPauseMenu();
        } finally { roomUiBusy = false; }
    }

    private void TryShowRoomCanvas() {
        if (!roomCanvasPendingShow || roomCanvas == null || roomMenu == null) return;
        var ui = UIManager.instance;
        if (ui == null || ui.currentDynamicMenu != roomMenu || ui.menuState != MainMenuState.DYNAMIC_MENU ||
            InputHandler.Instance == null || !InputHandler.Instance.acceptingInput) return;
        roomCanvasPendingShow = false;
        roomCanvas.Show();
    }

    private void SetRoomCanvasVisibilityFromNativeMenu(bool visible) {
        roomOpenRequested = false;
        if (!visible) {
            roomCanvasPendingShow = false;
            roomCanvas?.Hide();
            return;
        }
        var ui = UIManager.instance;
        if (roomCanvas == null || roomMenu == null || ui == null || ui.currentDynamicMenu != roomMenu ||
            ui.menuState != MainMenuState.DYNAMIC_MENU) return;
        roomCanvasPendingShow = true;
        TryShowRoomCanvas();
    }

    private void UpdateRoomMenu() {
        if (phase == Phase.ConfiguringHost && UIManager.instance != null) {
            if (UIManager.instance.currentDynamicMenu == hostConfigMenu) hostConfigWasVisible = true;
            else if (hostConfigWasVisible) CancelHostConfiguration();
        }
        if (roomOpenRequested && ExternalConnectionGateway.AtTitle) OpenRoomMenu();
        TryShowRoomCanvas();
        if (roomCanvas == null || !roomCanvas.IsVisible || Now < nextUiRefresh) return;
        nextUiRefresh = Now + .25;
        RefreshRoomMenu();
    }

    private void RefreshRoomMenu() {
        if (roomCanvas == null) return;
        var waitingForTitle = gateway == null || !gateway.IsIdle || !ExternalConnectionGateway.AtTitle;
        var available = ready && !Busy && !waitingForTitle && calls.Count == 0 && worker == null;
        var pending = pendingLobby != 0 && !Busy && !passwordPromptPending;
        if (!Busy && showFriends && ready && Now >= nextFriendsRefresh) ReadFriendRooms();
        if (ready && !Busy) {
            username = SteamRoomRules.NormalizePlayerName(SteamFriends.GetPersonaName(), local.m_SteamID);
            roomCanvas.SetRoomName(username + " 的房间");
        }
        var detail = lastError.Length != 0 ? lastError : status;
        if (pendingLobby != 0 && Busy) detail += "\n有待加入的房间；结束当前连接后可加入。";
        else if (pending && waitingForTitle) detail = "房间已选定。请先结束当前连接并返回主菜单。";
        if (calls.Count != 0 && !Busy) detail += "\n正在等待上一条 Steam 请求结束。";
        var search = showFriends ? (friendSearchFailed ? RoomSearchState.Failed : RoomSearchState.Idle)
            : lobbyListCall != null ? RoomSearchState.Searching : publicSearchFailed ? RoomSearchState.Failed : RoomSearchState.Idle;
        var inRoom = phase == Phase.Playing;
        roomCanvas.Render(detail, username, ready, Busy, hosting && inRoom, inRoom, pending, waitingForTitle,
            showFriends, showFriends ? friendRooms : publicRooms, search, available,
            ready && !Busy && (showFriends || lobbyListCall == null));
    }

    private void ReadFriendRooms() {
        nextFriendsRefresh = Now + 2;
        try {
            var rooms = new List<SteamRoomSummary>(); var seen = new HashSet<ulong>();
            var count = Math.Min(256, SteamFriends.GetFriendCount(EFriendFlags.k_EFriendFlagImmediate));
            for (var i = 0; i < count; i++) {
                var friend = SteamFriends.GetFriendByIndex(i, EFriendFlags.k_EFriendFlagImmediate);
                if (!SteamFriends.GetFriendGamePlayed(friend, out var info) || info.m_gameID.AppID().m_AppId != SteamRoomRules.AppId) continue;
                SteamFriends.RequestFriendRichPresence(friend);
                var target = info.m_steamIDLobby.m_SteamID;
                if (target == 0 && !SteamRoomRules.TryCommand(SteamFriends.GetFriendRichPresence(friend, "connect"), out target)) continue;
                var room = new CSteamID(target);
                if (!room.IsValid() || !room.IsLobby() || !seen.Add(target)) continue;
                SteamMatchmaking.RequestLobbyData(room);
                var name = SteamMatchmaking.GetLobbyData(room, SteamRoomRules.KeyRoomName);
                if (string.IsNullOrEmpty(name)) name = SteamFriends.GetFriendPersonaName(friend).Replace('\n', ' ').Replace('\r', ' ') + " 的房间";
                var host = SteamMatchmaking.GetLobbyData(room, SteamRoomRules.KeyHostName);
                if (string.IsNullOrEmpty(host)) host = SteamFriends.GetFriendPersonaName(friend).Replace('\n', ' ').Replace('\r', ' ');
                rooms.Add(new SteamRoomSummary {
                    Lobby = target, Name = name, HostName = host,
                    RoomVersion = SteamMatchmaking.GetLobbyData(room, SteamRoomRules.KeyClientVersion),
                    MemberCount = SteamMatchmaking.GetNumLobbyMembers(room),
                    MemberLimit = SteamMatchmaking.GetLobbyMemberLimit(room),
                    HasPassword = SteamMatchmaking.GetLobbyData(room, SteamRoomRules.KeyHasPassword) == "1"
                });
            }
            friendRooms.Clear(); friendRooms.AddRange(rooms);
            friendSearchFailed = false;
        } catch (Exception e) {
            if (!friendSearchFailed) Hkmp.Logging.Logger.Warn("读取好友列表失败：" + e.Message);
            friendRooms.Clear(); friendSearchFailed = true;
        }
    }
}
