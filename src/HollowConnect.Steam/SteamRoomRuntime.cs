using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Reflection;
using Hkmp.Game;
using HollowConnect.Steam.Bridge;
using Steamworks;
using UnityEngine;

namespace HollowConnect.Steam;

internal sealed partial class SteamRoomRuntime : MonoBehaviour {
#if !HOLLOW_UNITY6
    private static readonly FieldInfo InitializedField = typeof(SteamManager).GetField("m_bInitialized", BindingFlags.Instance | BindingFlags.NonPublic);
#endif
    private static readonly FieldInfo OnlineSubsystemField = typeof(DesktopPlatform).GetField("onlineSubsystem", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo OnlineInitializedField = typeof(SteamOnlineSubsystem).GetField("didInitialize", BindingFlags.Instance | BindingFlags.NonPublic);
    private const double LobbyMembershipGraceSeconds = 10;
    private enum Phase { Idle, ConfiguringHost, ReturningFromHostConfig, SelectingSave, StartingHost, CreatingLobby, JoiningLobby, ConnectingBridge, ConnectingGame, Playing }
    private sealed class PendingSteamPeer {
        internal SteamNativeLink Link;
        internal double Deadline;
        internal bool WaitLogged;
    }
    private readonly List<IDisposable> callbacks = new(), calls = new(), completedCalls = new();
    private readonly Dictionary<uint, SteamNativeLink> peers = new();
    private readonly Dictionary<uint, PendingSteamPeer> pendingPeers = new();
    private SteamConnectionTrace joinTrace;
    private readonly SteamOperationEpoch epoch = new();
    private ExternalConnectionGateway gateway;
    private object lease;
    private Phase phase;
    private CSteamID local, lobby, originalHost;
    private HSteamListenSocket listener;
    private SteamBridgeHostCore hostBridge;
    private SteamBridgeClientCore clientBridge;
    private SteamBridgeWorker worker;
    private Guid session;
    private bool ready, hosting, quitting, cleaning, returningToMainMenu;
    private ExternalConnectionGateway registeredGateway;
    private string presence, username = "", hkmpUsername = "", status = "等待游戏的 Steam 服务", lastError = "";
    private string roomPassword = "", roomName = "";
    private readonly List<SteamRoomSummary> publicRooms = new();
    private bool publicSearchFailed;
    private readonly HashSet<ulong> browserLobbyIds = new();
    private CallResult<LobbyMatchList_t> lobbyListCall;
    private double nextCheck, deadline, clientInactiveSince;
    private ulong joiningLobby, pendingLobby;
    private bool pendingConfirmation, passwordPromptPending, pendingRoomHasPassword;
    private SteamRoomSummary pendingRoomSummary;
    private double lobbyMembershipGraceUntil;
    private static double Now => Time.realtimeSinceStartup;
    private bool Busy => phase != Phase.Idle || lease != null;
    private static bool NativeInitialized {
        get {
            // Never use SteamManager.Initialized: its getter instantiates a
            // manager and can restart the game. Reuse only the game's manager.
            var platform = Platform.Current as DesktopPlatform;
            var subsystem = platform != null ? OnlineSubsystemField?.GetValue(platform) as SteamOnlineSubsystem : null;
            if (subsystem != null && OnlineInitializedField != null && (bool)OnlineInitializedField.GetValue(subsystem)) return true;
#if HOLLOW_UNITY6
            return false;
#else
            var manager = UnityEngine.Object.FindObjectOfType<SteamManager>();
            return manager != null && InitializedField != null && (bool)InitializedField.GetValue(manager);
#endif
        }
    }

    private void Update() {
        if (Input.GetKeyDown(KeyCode.F10)) ToggleRoomMenu();
        try {
            foreach (var call in completedCalls) call.Dispose();
            completedCalls.Clear();
            gateway = ExternalConnectionGateway.Current;
            if (gateway != null && !ReferenceEquals(gateway, registeredGateway)) {
                gateway.AddMenuEntry(OpenRoomMenu);
                gateway.SetMenuOverlayVisibilityHandler(SetRoomCanvasVisibilityFromNativeMenu);
                gateway.SetMainMenuReturnHandler(EndSessionForMainMenu);
                registeredGateway = gateway;
            }
            if (Now >= nextCheck) {
                nextCheck = Now + 1;
                if (!NativeInitialized) {
                    if (ready) BackendLost("游戏的 Steam 服务已关闭");
                    else status = "等待游戏的 Steam 服务";
                    return;
                }
                if (!SteamUser.BLoggedOn() || SteamUtils.GetAppID().m_AppId != SteamRoomRules.AppId) {
                    if (ready) BackendLost("Steam 已离线或游戏 App ID 不匹配");
                    else status = "Steam 尚未在线登录，或不是 Steam 版空洞骑士";
                    return;
                }
                if (!ready) {
                    local = SteamUser.GetSteamID();
                    username = SteamRoomRules.NormalizePlayerName(SteamFriends.GetPersonaName(), local.m_SteamID);
                    BindCallbacks(); ready = true;
                    status = "Steam 已就绪"; ReadLaunchIntent();
                }
                if (lobby.m_SteamID != 0) ValidateMembership();
            }
            if (!ready) return;
            if (phase == Phase.Idle && worker != null && !worker.IsRunning) { worker = null; hostBridge = null; clientBridge = null; }
            if (worker != null && !worker.IsRunning) { Fail("Steam 数据桥接已停止"); return; }
            if (deadline != 0 && Now >= deadline) { Fail("创建或连接房间超时，请重试"); return; }
            if (phase == Phase.StartingHost && gateway.IsConnected) CreateLobby();
            if (phase == Phase.ConnectingBridge) {
                if (clientBridge.State == SteamBridgeClientState.Ready) {
                    joinTrace?.Write("event=bridge-ready phase=ConnectingGame");
                    gateway.Connect(lease, clientBridge.LocalPort, hkmpUsername, false);
                    phase = Phase.ConnectingGame; deadline = Now + 45;
                    status = "Steam 已连接，正在加入游戏…";
                } else if (clientBridge.State == SteamBridgeClientState.Failed || clientBridge.State == SteamBridgeClientState.Closed) {
                    Fail("Steam 房间连接失败：" + clientBridge.FailureMessage); return;
                }
            }
            if (phase == Phase.ConnectingGame && gateway.IsConnected) {
                joinTrace?.Write("event=game-connected");
                phase = Phase.Playing; deadline = 0; status = "已连接 Steam 房间；请按游戏提示选择并确认存档";
            }
            if ((phase == Phase.StartingHost || phase == Phase.ConnectingGame) && gateway != null) {
                if (gateway.ClientActive) clientInactiveSince = 0;
                else {
                    if (!string.IsNullOrWhiteSpace(gateway.ClientFailure)) {
                        Fail("游戏连接失败：" + gateway.ClientFailure); return;
                    }
                    if (clientInactiveSince == 0) clientInactiveSince = Now;
                    if (Now - clientInactiveSince >= 1.0) { Fail("游戏连接已结束"); return; }
                    return;
                }
            }
            if (returningToMainMenu && !gateway.ClientActive) {
                returningToMainMenu = false;
                Visible = false;
                lastError = "";
                Leave("已返回主菜单"); return;
            }
            if ((phase == Phase.CreatingLobby || phase == Phase.Playing) &&
                !gateway.ClientActive) { Fail("游戏连接已结束"); return; }
            if (!hosting && phase == Phase.Playing && clientBridge != null && clientBridge.State != SteamBridgeClientState.Ready) {
                Fail("Steam 房主连接已结束"); return;
            }
            if (pendingLobby != 0 && !pendingConfirmation && !passwordPromptPending && !Busy && gateway != null && gateway.IsIdle &&
                ExternalConnectionGateway.AtTitle && UIManager.instance != null && InputHandler.Instance.acceptingInput)
                JoinPending();
            AdmitPendingPeers();
            foreach (var key in peers.Where(p => p.Value.State == SteamBridgeLinkState.Closed).Select(p => p.Key).ToArray())
                peers.Remove(key);
        } catch (Exception e) { Fail("Steam 联机错误：" + e.GetType().Name + " " + e.Message); }
        finally { UpdateRoomMenu(); }
    }

    private void BindCallbacks() {
        if (callbacks.Count != 0) return;
        callbacks.Add(Callback<GameLobbyJoinRequested_t>.Create(m => Guard(() => QueueJoin(m.m_steamIDLobby.m_SteamID))));
        callbacks.Add(Callback<GameRichPresenceJoinRequested_t>.Create(m => Guard(() => {
            if (SteamRoomRules.TryCommand(m.m_rgchConnect, out var id)) QueueJoin(id);
        })));
        callbacks.Add(Callback<SteamNetConnectionStatusChangedCallback_t>.Create(m => Guard(() => ConnectionChanged(m))));
        callbacks.Add(Callback<LobbyChatUpdate_t>.Create(m => Guard(() => {
            if (m.m_ulSteamIDLobby != lobby.m_SteamID || lobby.m_SteamID == 0) return;
            var guest = hosting ? m.m_ulSteamIDUserChanged : local.m_SteamID;
            var subject = m.m_ulSteamIDUserChanged == local.m_SteamID ? "self" :
                m.m_ulSteamIDUserChanged == originalHost.m_SteamID ? "owner" : "peer";
            if (hosting || subject != "peer")
                SteamConnectionTrace.Log($"event=membership pair={SteamConnectionTrace.Pair(lobby.m_SteamID, guest)} subject={subject} change={(EChatMemberStateChange)m.m_rgfChatMemberStateChange} phase={phase}");
            ValidateMembership();
        })));
        callbacks.Add(Callback<LobbyDataUpdate_t>.Create(m => Guard(() => {
            if (m.m_ulSteamIDLobby == lobby.m_SteamID) {
                if (phase == Phase.JoiningLobby) ConnectHost();
                else ValidateMembership();
            } else if (browserLobbyIds.Contains(m.m_ulSteamIDLobby)) {
                RebuildPublicRooms();
            }
        })));
    }

    private void ReadLaunchIntent() {
        if (SteamRoomRules.TryArguments(Environment.GetCommandLineArgs(), out var id)) { QueueJoin(id); return; }
        SteamApps.GetLaunchCommandLine(out var command, 1024);
        if (SteamRoomRules.TryCommand(command, out id)) QueueJoin(id);
    }

    private void QueueJoin(ulong id) => QueueJoin(id, null);

    private void QueueJoin(SteamRoomSummary room) {
        if (room == null) return;
        QueueJoin(room.Lobby, room);
    }

    private void QueueJoin(ulong id, SteamRoomSummary summary) {
        var target = new CSteamID(id);
        if (!target.IsValid() || !target.IsLobby() || id == lobby.m_SteamID || id == joiningLobby) return;
        if (summary != null && !string.IsNullOrEmpty(summary.RoomVersion) &&
            !SteamRoomRules.CompatibleClientVersion(summary.RoomVersion)) {
            lastError = "游戏版本不一致：房间 " + summary.RoomVersion + "；本机 " + SteamRoomRules.ClientVersion;
            status = lastError;
            RefreshRoomMenu();
            return;
        }
        EnsureRoomMenu();
        pendingLobby = id;
        pendingRoomSummary = summary ?? new SteamRoomSummary {
            Lobby = id,
            Name = SteamMatchmaking.GetLobbyData(target, SteamRoomRules.KeyRoomName),
            HostName = SteamMatchmaking.GetLobbyData(target, SteamRoomRules.KeyHostName),
            RoomVersion = SteamMatchmaking.GetLobbyData(target, SteamRoomRules.KeyClientVersion),
            MemberCount = SteamMatchmaking.GetNumLobbyMembers(target),
            MemberLimit = Math.Max(1, SteamMatchmaking.GetLobbyMemberLimit(target)),
            HasPassword = SteamMatchmaking.GetLobbyData(target, SteamRoomRules.KeyHasPassword) == "1"
        };
        pendingRoomHasPassword = pendingRoomSummary.HasPassword;
        roomPassword = "";
        pendingConfirmation = Busy || gateway == null || !gateway.IsIdle || !ExternalConnectionGateway.AtTitle;
        Visible = true;
        if (pendingRoomHasPassword) {
            passwordPromptPending = true;
            roomCanvas.ShowJoinPassword(pendingRoomSummary, pendingConfirmation);
            status = pendingConfirmation ? "该房间需要密码；请返回主菜单后加入" : "请输入房间密码";
            return;
        }
        passwordPromptPending = false;
        roomCanvas.HideJoinPassword();
        status = pendingConfirmation ? "房间已选；请结束当前连接并返回主菜单后加入" : "正在准备加入房间…";
    }

    private void ConfirmPasswordJoin(string password) {
        if (!passwordPromptPending || pendingLobby == 0) return;
        var value = SteamBridgeProtocol.TrimPassword(password);
        if (value.Length == 0) {
            roomCanvas?.SetJoinPasswordError("请输入房间密码");
            return;
        }
        roomPassword = value;
        passwordPromptPending = false;
        roomCanvas?.HideJoinPassword();
        pendingConfirmation = Busy || gateway == null || !gateway.IsIdle || !ExternalConnectionGateway.AtTitle;
        status = pendingConfirmation ? "密码已保存；请回到主菜单后加入房间" : "正在加入房间…";
        if (!pendingConfirmation && UIManager.instance != null && InputHandler.Instance.acceptingInput) JoinPending();
    }

    private void CancelPasswordJoin() {
        if (!passwordPromptPending && pendingLobby == 0) return;
        pendingLobby = 0;
        pendingConfirmation = false;
        passwordPromptPending = false;
        pendingRoomHasPassword = false;
        pendingRoomSummary = null;
        roomPassword = "";
        roomCanvas?.HideJoinPassword();
        status = "已取消加入房间";
    }

    private bool Begin() {
        // Let a cancelled native operation finish and clean up before starting
        // another. Steam lobby membership is per user: overlapping joins to
        // the same lobby could otherwise let an old result leave the new one.
        if (!ready || Busy || gateway == null || calls.Count != 0 || worker != null) return false;
        var personaName = SteamFriends.GetPersonaName();
        username = SteamRoomRules.NormalizePlayerName(personaName, local.m_SteamID);
        hkmpUsername = SteamRoomRules.ToHkmpUsername(personaName, local.m_SteamID);
        var candidate = new object();
        if (!gateway.Reserve(candidate)) { lastError = "请先结束当前连接并返回主菜单"; return false; }
        lease = candidate; lastError = ""; return true;
    }

    private void Host() {
        EnsureRoomMenu();
        roomPassword = SteamBridgeProtocol.TrimPassword(roomCanvas?.RoomPassword);
        roomName = SteamRoomRules.TrimRoomName(roomCanvas?.RoomName);
        if (roomName.Length == 0) roomName = username + " 的房间";
        if (!Begin()) return;
        hosting = true; originalHost = local; session = Guid.NewGuid();
        Visible = false;
        var buildMenu = Hkmp.CoopContext.HostRoomConfigurationMenu;
        if (buildMenu != null) {
            hostConfigMenu = buildMenu(roomMenu, ConfirmHostConfiguration);
            if (hostConfigMenu == null) { Fail("无法打开 HollowConnect 房主配置"); return; }
            phase = Phase.ConfiguringHost; status = "请检查房主模组配置";
            gateway.ShowMenu(hostConfigMenu);
            return;
        }
        SelectHostSave();
    }

    private void ConfirmHostConfiguration() {
        if (phase != Phase.ConfiguringHost || lease == null) return;
        hostConfigWasVisible = false;
        phase = Phase.ReturningFromHostConfig;
        gateway.SetMenu(roomMenu);
        StartCoroutine(ReturnToRoomMenuThenSelectSave());
    }

    private IEnumerator ReturnToRoomMenuThenSelectSave() {
        var ui = UIManager.instance;
        ui.UIGoToDynamicMenu(roomMenu);
        yield return new WaitUntil(() => UIManager.instance != null &&
            UIManager.instance.currentDynamicMenu == roomMenu && UIManager.instance.menuState == global::GlobalEnums.MainMenuState.DYNAMIC_MENU &&
            InputHandler.Instance.acceptingInput);
        if (phase == Phase.ReturningFromHostConfig && lease != null) SelectHostSave();
    }

    private void CancelHostConfiguration() {
        if (phase != Phase.ConfiguringHost) return;
        hostConfigWasVisible = false;
        gateway?.SetMenu(roomMenu);
        Leave("已取消创建房间");
    }

    private void SelectHostSave() {
        phase = Phase.SelectingSave; status = "请选择主持游戏使用的存档";
        var attempt = epoch.Begin();
        gateway.SelectHostSave(lease, selected => Guard(() => {
            if (!epoch.IsCurrent(attempt)) return;
            if (!selected) { Leave("已取消创建房间"); return; }
            var port = gateway.StartHost(lease);
            if (port <= 0) { Fail("本机游戏服务器未启动"); return; }
            hostBridge = new SteamBridgeHostCore(new IPEndPoint(IPAddress.Loopback, port), SteamRoomRules.BridgeSecret(session, roomPassword));
            worker = new SteamBridgeWorker("HollowConnect Steam host", hostBridge); worker.Start();
            gateway.Connect(lease, port, hkmpUsername, true);
            phase = Phase.StartingHost; deadline = Now + 45; status = "正在启动主持游戏…";
        }));
    }

    private void Complete(IDisposable call) { calls.Remove(call); completedCalls.Add(call); }
    private void CreateLobby() {
        phase = Phase.CreatingLobby; deadline = Now + 30; status = "正在创建 Steam 好友房间…";
        listener = SteamNetworkingSockets.CreateListenSocketP2P(SteamRoomRules.VirtualPort, 0, null);
        if (listener.m_HSteamListenSocket == 0) { Fail("Steam P2P 监听失败"); return; }
        SteamNetworkingSockets.InitAuthentication();
        var attempt = epoch.Begin();
        CallResult<LobbyCreated_t> result = null;
        result = CallResult<LobbyCreated_t>.Create((created, io) => {
            Complete(result);
            Guard(() => {
                var createdLobby = new CSteamID(created.m_ulSteamIDLobby);
                if (!epoch.IsCurrent(attempt)) {
                    if (!io && created.m_eResult == EResult.k_EResultOK) SteamMatchmaking.LeaveLobby(createdLobby);
                    return;
                }
                if (io || created.m_eResult != EResult.k_EResultOK) { Fail("Steam 创建房间失败：" + created.m_eResult); return; }
                lobby = createdLobby;
                if (!SteamMatchmaking.SetLobbyJoinable(lobby, false) ||
                    !SetData(SteamRoomRules.KeyMarker, SteamRoomRules.Marker) ||
                    !SetData(SteamRoomRules.KeyProtocol, SteamRoomRules.Protocol) ||
                    !SetData(SteamRoomRules.KeyVersion, Hkmp.Version.String) ||
                    !SetData(SteamRoomRules.KeyClientVersion, SteamRoomRules.ClientVersion) ||
                    !SetData(SteamRoomRules.KeyHost, local.m_SteamID.ToString(System.Globalization.CultureInfo.InvariantCulture)) ||
                    !SetData(SteamRoomRules.KeyHostName, username) ||
                    !SetData(SteamRoomRules.KeyRoomName, roomName) ||
                    !SetData(SteamRoomRules.KeyHasPassword, roomPassword.Length == 0 ? "0" : "1") ||
                    !SetData(SteamRoomRules.KeySession, session.ToString("N")) ||
                    !SetData(SteamRoomRules.KeyReady, "1") || !SteamMatchmaking.SetLobbyJoinable(lobby, true)) {
                    Fail("发布 Steam 房间信息失败"); return;
                }
                PublishPresence(); phase = Phase.Playing; deadline = 0; status = "公开房间已创建，可以邀请好友";
            });
        });
        calls.Add(result); result.Set(SteamMatchmaking.CreateLobby(ELobbyType.k_ELobbyTypePublic, SteamRoomRules.MaxMembers));
    }

    private bool SetData(string key, string value) => SteamMatchmaking.SetLobbyData(lobby, key, value);
    private string Data(string key) => SteamMatchmaking.GetLobbyData(lobby, key);

    private void RefreshPublicRooms() {
        if (!ready || lobbyListCall != null) return;
        browserLobbyIds.Clear(); publicRooms.Clear(); publicSearchFailed = false;
        SteamMatchmaking.AddRequestLobbyListStringFilter(SteamRoomRules.KeyMarker, SteamRoomRules.Marker, ELobbyComparison.k_ELobbyComparisonEqual);
        SteamMatchmaking.AddRequestLobbyListStringFilter(SteamRoomRules.KeyProtocol, SteamRoomRules.Protocol, ELobbyComparison.k_ELobbyComparisonEqual);
        SteamMatchmaking.AddRequestLobbyListStringFilter(SteamRoomRules.KeyVersion, Hkmp.Version.String, ELobbyComparison.k_ELobbyComparisonEqual);
        SteamMatchmaking.AddRequestLobbyListStringFilter(SteamRoomRules.KeyReady, "1", ELobbyComparison.k_ELobbyComparisonEqual);
        SteamMatchmaking.AddRequestLobbyListFilterSlotsAvailable(1);
        SteamMatchmaking.AddRequestLobbyListDistanceFilter(ELobbyDistanceFilter.k_ELobbyDistanceFilterWorldwide);
        CallResult<LobbyMatchList_t> result = null;
        result = CallResult<LobbyMatchList_t>.Create((match, io) => {
            if (ReferenceEquals(lobbyListCall, result)) lobbyListCall = null;
            Guard(() => {
                if (io) { publicSearchFailed = true; return; }
                for (var i = 0; i < match.m_nLobbiesMatching; i++) {
                    var id = SteamMatchmaking.GetLobbyByIndex(i).m_SteamID;
                    if (id == 0 || id == lobby.m_SteamID) continue;
                    browserLobbyIds.Add(id); SteamMatchmaking.RequestLobbyData(new CSteamID(id));
                }
                RebuildPublicRooms();
            });
        });
        lobbyListCall = result; result.Set(SteamMatchmaking.RequestLobbyList());
    }

    private void RebuildPublicRooms() {
        var rooms = new List<SteamRoomSummary>();
        foreach (var id in browserLobbyIds) {
            var room = new CSteamID(id);
            if (SteamMatchmaking.GetLobbyData(room, SteamRoomRules.KeyMarker) != SteamRoomRules.Marker ||
                SteamMatchmaking.GetLobbyData(room, SteamRoomRules.KeyProtocol) != SteamRoomRules.Protocol ||
                SteamMatchmaking.GetLobbyData(room, SteamRoomRules.KeyVersion) != Hkmp.Version.String ||
                SteamMatchmaking.GetLobbyData(room, SteamRoomRules.KeyReady) != "1") continue;
            var limit = Math.Max(1, SteamMatchmaking.GetLobbyMemberLimit(room));
            var members = SteamMatchmaking.GetNumLobbyMembers(room);
            if (members >= limit) continue;
            var host = SteamMatchmaking.GetLobbyData(room, SteamRoomRules.KeyHostName);
            var name = SteamMatchmaking.GetLobbyData(room, SteamRoomRules.KeyRoomName);
            if (string.IsNullOrEmpty(host)) host = "Steam 房主";
            if (string.IsNullOrEmpty(name)) name = host + " 的房间";
            rooms.Add(new SteamRoomSummary { Lobby = id, Name = name, HostName = host,
                RoomVersion = SteamMatchmaking.GetLobbyData(room, SteamRoomRules.KeyClientVersion),
                MemberCount = members, MemberLimit = limit,
                HasPassword = SteamMatchmaking.GetLobbyData(room, SteamRoomRules.KeyHasPassword) == "1" });
        }
        publicRooms.Clear(); publicRooms.AddRange(rooms.OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase));
    }

    private void JoinPending() {
        if (passwordPromptPending || pendingLobby == 0) return;
        if (pendingRoomHasPassword && roomPassword.Length == 0) {
            passwordPromptPending = true;
            roomCanvas?.ShowJoinPassword(pendingRoomSummary);
            return;
        }
        if (!Begin()) return;
        var id = pendingLobby; pendingLobby = 0; pendingConfirmation = false;
        pendingRoomHasPassword = false; pendingRoomSummary = null;
        hosting = false; joiningLobby = id; phase = Phase.JoiningLobby; deadline = Now + 30;
        joinTrace = new SteamConnectionTrace(id, local.m_SteamID, false);
        joinTrace.Write($"event=join-lobby version={SteamRoomRules.ClientVersion}");
        status = "正在加入 Steam 房间…";
        var attempt = epoch.Begin();
        CallResult<LobbyEnter_t> result = null;
        result = CallResult<LobbyEnter_t>.Create((entered, io) => {
            Complete(result);
            Guard(() => {
                var enteredLobby = new CSteamID(entered.m_ulSteamIDLobby);
                var success = !io && entered.m_EChatRoomEnterResponse == (uint)EChatRoomEnterResponse.k_EChatRoomEnterResponseSuccess;
                if (!epoch.IsCurrent(attempt)) {
                    if (success && enteredLobby != lobby) SteamMatchmaking.LeaveLobby(enteredLobby);
                    return;
                }
                joiningLobby = 0;
                joinTrace.Write($"event=lobby-result ioFailure={io} result={(EChatRoomEnterResponse)entered.m_EChatRoomEnterResponse}");
                if (!success) { Fail("Steam 加入失败：" + (EChatRoomEnterResponse)entered.m_EChatRoomEnterResponse); return; }
                lobby = enteredLobby;
                lobbyMembershipGraceUntil = Now + LobbyMembershipGraceSeconds;
                ConnectHost();
            });
        });
        calls.Add(result); result.Set(SteamMatchmaking.JoinLobby(new CSteamID(id)));
    }

    private bool ReadMetadata(out Guid nonce, out CSteamID owner) {
        owner = SteamMatchmaking.GetLobbyOwner(lobby);
        return SteamRoomRules.ValidMetadata(Data(SteamRoomRules.KeyMarker), Data(SteamRoomRules.KeyProtocol),
            Data(SteamRoomRules.KeyVersion), Data(SteamRoomRules.KeyHost), Data(SteamRoomRules.KeySession),
            Data(SteamRoomRules.KeyReady), Hkmp.Version.String, owner.m_SteamID, out nonce);
    }

    private void ConnectHost() {
        if (hosting || phase != Phase.JoiningLobby || lobby.m_SteamID == 0) return;
        if (string.IsNullOrEmpty(Data(SteamRoomRules.KeyMarker))) { SteamMatchmaking.RequestLobbyData(lobby); return; }
        // The owner is part of the lobby by definition. Its member list may
        // still be one callback behind on the joining client, so do not reject
        // a valid owner solely because GetLobbyMemberByIndex has not refreshed.
        if (!ReadMetadata(out session, out originalHost) || originalHost == local) {
            Fail("房间版本不兼容、尚未就绪或原房主已离开"); return;
        }
        var roomVersion = Data(SteamRoomRules.KeyClientVersion);
        if (!SteamRoomRules.CompatibleClientVersion(roomVersion)) {
            Fail("游戏版本不一致：房间 " + (string.IsNullOrEmpty(roomVersion) ? "未知" : roomVersion) +
                "；本机 " + SteamRoomRules.ClientVersion); return;
        }
        var identity = new SteamNetworkingIdentity(); identity.SetSteamID64(originalHost.m_SteamID);
        SteamNetworkingSockets.InitAuthentication();
        joinTrace.Write("event=connect-p2p");
        var connection = SteamNetworkingSockets.ConnectP2P(ref identity, SteamRoomRules.VirtualPort, 0, null);
        if (connection.m_HSteamNetConnection == 0) { Fail("Steam P2P 连接启动失败"); return; }
        var link = new SteamNativeLink(connection, originalHost.m_SteamID, joinTrace);
        peers.Add(connection.m_HSteamNetConnection, link);
        clientBridge = new SteamBridgeClientCore(link, SteamRoomRules.BridgeSecret(session, roomPassword));
        worker = new SteamBridgeWorker("HollowConnect Steam guest", clientBridge); worker.Start();
        phase = Phase.ConnectingBridge; deadline = Now + 45; status = "正在连接 Steam 房主…";
    }

    private bool IsMember(ulong id) {
        if (lobby.m_SteamID == 0) return false;
        var count = Math.Min(SteamRoomRules.MaxMembers, SteamMatchmaking.GetNumLobbyMembers(lobby));
        for (var i = 0; i < count; i++) if (SteamMatchmaking.GetLobbyMemberByIndex(lobby, i).m_SteamID == id) return true;
        return false;
    }

    private void ValidateMembership() {
        if (lobby.m_SteamID == 0 || phase == Phase.JoiningLobby) return;
        var localMember = IsMember(local.m_SteamID);
        var hostMember = IsMember(originalHost.m_SteamID);
        if ((!localMember || !hostMember) && Now < lobbyMembershipGraceUntil) return;
        if (!localMember || !hostMember ||
            !ReadMetadata(out var currentSession, out var owner) || owner != originalHost || currentSession != session) {
            joinTrace?.Write($"event=lobby-invalid localMember={localMember} hostMember={hostMember}");
            Fail("原房间已结束，请重新获取房主邀请"); return;
        }
        foreach (var peer in peers.ToArray())
            if (!IsMember(peer.Value.Remote)) {
                peer.Value.Trace.Write($"event=member-missing phase={phase}");
                peer.Value.Close(SteamBridgeProtocol.CloseReasonBase, "Lobby membership ended");
            }
    }

    private void AdmitPendingPeers() {
        if (pendingPeers.Count == 0) return;
        foreach (var pair in pendingPeers.ToArray()) {
            var handle = pair.Key;
            var pending = pair.Value;
            if (pending.Link.State == SteamBridgeLinkState.Closed) {
                pendingPeers.Remove(handle);
                continue;
            }

            var member = IsMember(pending.Link.Remote);
            if (!member && Now < pending.Deadline) {
                if (!pending.WaitLogged) pending.Link.Trace.Write("event=waiting-for-membership");
                pending.WaitLogged = true;
                continue;
            }
            pendingPeers.Remove(handle);

            if (!hosting || phase != Phase.Playing || hostBridge == null || !member ||
                peers.Values.Any(p => p.Remote == pending.Link.Remote && p.State != SteamBridgeLinkState.Closed)) {
                pending.Link.Close(1000, member ? "Room unavailable" : "Lobby membership not confirmed");
                continue;
            }
            var result = SteamNetworkingSockets.AcceptConnection(pending.Link.Handle);
            pending.Link.Trace.Write($"event=admit member=true result={result}");
            if (result != EResult.k_EResultOK) {
                pending.Link.Close(1000, "Accept failed");
                continue;
            }
            if (!hostBridge.TryAdd(pending.Link)) {
                pending.Link.Close(1000, "Room full");
                continue;
            }
            peers[handle] = pending.Link;
        }
    }

    private void ConnectionChanged(SteamNetConnectionStatusChangedCallback_t change) {
        var connection = change.m_hConn; var info = change.m_info;
        pendingPeers.TryGetValue(connection.m_HSteamNetConnection, out var waiting);
        peers.TryGetValue(connection.m_HSteamNetConnection, out var active);
        var link = waiting?.Link ?? active;
        if (link != null) {
            link.Trace.Write($"event=status phase={phase} from={change.m_eOldState} to={info.m_eState}");
            if (info.m_eState is ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_ClosedByPeer or
                ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_ProblemDetectedLocally)
                link.ObserveEnd(info, "callback");
        }
        if (waiting != null) {
            AdmitPendingPeers();
            if (pendingPeers.ContainsKey(connection.m_HSteamNetConnection)) return;
        }
        if (info.m_eState == ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_Connecting &&
            listener.m_HSteamListenSocket != 0 && info.m_hListenSocket == listener) {
            var id = info.m_identityRemote.GetSteamID64();
            var trace = new SteamConnectionTrace(lobby.m_SteamID, id, true);
            trace.Write($"event=incoming phase={phase} active={peers.Count} pending={pendingPeers.Count}");
            var reject = !hosting || phase != Phase.Playing || hostBridge == null ? "not-ready" :
                id == 0 || id == local.m_SteamID ? "invalid-peer" :
                peers.Values.Any(p => p.Remote == id && p.State != SteamBridgeLinkState.Closed) ? "already-active" :
                pendingPeers.Values.Any(p => p.Link.Remote == id && p.Link.State != SteamBridgeLinkState.Closed) ? "already-pending" :
                peers.Count + pendingPeers.Count >= SteamRoomRules.MaxMembers - 1 ? "full" : null;
            if (reject != null) {
                trace.Write("event=reject reason=" + reject);
                SteamNetworkingSockets.CloseConnection(connection, 1000, "Room unavailable", false); return;
            }
            pendingPeers[connection.m_HSteamNetConnection] = new PendingSteamPeer {
                Link = new SteamNativeLink(connection, id, trace),
                Deadline = Now + LobbyMembershipGraceSeconds
            };
            AdmitPendingPeers();
        }
        if (!peers.TryGetValue(connection.m_HSteamNetConnection, out var known)) return;
        if (info.m_eState == ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_Connected &&
            info.m_identityRemote.GetSteamID64() != known.Remote)
            known.Close(1000, "Room identity changed");
        else if (info.m_eState == ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_Connected &&
            TryGetConnectionPing(connection, out var ping))
            known.Trace.Write("event=connected Steam connection established: pingMs=" + ping +
                "; relayPOP=" + info.m_idPOPRelay.m_SteamNetworkingPOPID +
                "; remotePOP=" + info.m_idPOPRemote.m_SteamNetworkingPOPID);
        if (info.m_eState == ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_ClosedByPeer ||
            info.m_eState == ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_ProblemDetectedLocally) {
            known.Close(1000, "Steam peer disconnected");
            if (!hosting) Fail("Steam 房主连接已断开");
        }
    }

    private static bool TryGetConnectionPing(HSteamNetConnection connection, out int ping) {
#if HOLLOW_UNITY6
        var quick = new SteamNetConnectionRealTimeStatus_t();
        var lane = new SteamNetConnectionRealTimeLaneStatus_t();
        var ok = SteamNetworkingSockets.GetConnectionRealTimeStatus(connection, ref quick, 0, ref lane) == EResult.k_EResultOK;
#else
        var ok = SteamNetworkingSockets.GetQuickConnectionStatus(connection, out var quick);
#endif
        ping = quick.m_nPing;
        return ok;
    }
    private void PublishPresence() {
        presence = SteamRoomRules.ConnectString(lobby.m_SteamID);
        if (!SteamFriends.SetRichPresence("connect", presence)) status = "房间已创建；好友状态发布失败，请使用邀请按钮";
    }
    private void ClearPresence() {
        if (presence != null && SteamFriends.GetFriendRichPresence(local, "connect") == presence)
            SteamFriends.SetRichPresence("connect", "");
        presence = null;
    }

    private void Leave(string message) {
        if (cleaning) return;
        cleaning = true;
        try {
            joinTrace?.Write($"event=cleanup phase={phase}");
            joinTrace = null;
            epoch.Cancel(); deadline = 0; joiningLobby = 0;
            // Stop public entry points first, then retire only the game session
            // that this module owns. Never clear another mod's rich presence.
            if (ready) {
                if (hosting && lobby.m_SteamID != 0) {
                    Cleanup(() => SteamMatchmaking.SetLobbyJoinable(lobby, false));
                    Cleanup(() => SetData(SteamRoomRules.KeyReady, "0"));
                }
                Cleanup(ClearPresence);
                if (listener.m_HSteamListenSocket != 0) Cleanup(() => SteamNetworkingSockets.CloseListenSocket(listener));
            }
            listener = default;
            if (lease != null) Cleanup(() => gateway?.Release(lease));
            lease = null;
            foreach (var pending in pendingPeers.Values) Cleanup(() => pending.Link.Close(1000, "Room ended"));
            pendingPeers.Clear();
            if (worker != null) {
                if (worker.Stop()) worker = null;
                else lastError = "Steam 桥接线程仍在结束，请稍候";
            }
            if (worker == null) { hostBridge = null; clientBridge = null; }
            if (ready) {
                foreach (var link in peers.Values) Cleanup(() => link.Close(1000, "Room ended"));
                if (lobby.m_SteamID != 0) Cleanup(() => SteamMatchmaking.LeaveLobby(lobby));
            }
            peers.Clear(); lobby = default; originalHost = default; session = Guid.Empty;
            lobbyMembershipGraceUntil = 0;
            pendingLobby = 0; pendingConfirmation = false; passwordPromptPending = false;
            pendingRoomHasPassword = false; pendingRoomSummary = null;
            roomPassword = ""; roomName = ""; hkmpUsername = ""; returningToMainMenu = false;
            clientInactiveSince = 0;
            roomCanvas?.HideJoinPassword(); roomCanvas?.ClearPassword();
            hosting = false; phase = Phase.Idle; status = message;
        } finally { cleaning = false; }
    }

    private void BackendLost(string message) {
        // Being offline does not shut down SteamAPI. Its listen sockets still
        // occupy their virtual ports and must be closed before reconnecting.
        // Only abandon native handles after the game itself lost its API owner.
        if (NativeInitialized) {
            try { Leave(message); } finally { ready = false; }
            return;
        }
        ready = false;
        foreach (var link in peers.Values) link.Abandon();
        presence = null;
        Leave(message);
    }
    private static void Cleanup(Action action) {
        try { action(); } catch (Exception e) { Hkmp.Logging.Logger.Warn("Steam cleanup could not complete: " + e.Message); }
    }
    private void EndSessionForMainMenu() {
        if (lease != null) returningToMainMenu = true;
    }

    private void Fail(string message) {
        joinTrace?.Write($"event=failure phase={phase} bridge={clientBridge?.State}");
        lastError = message; Visible = true;
        Hkmp.Logging.Logger.Warn(message);
        try { Leave(message); } catch (Exception e) { Hkmp.Logging.Logger.Warn("Steam cleanup: " + e.Message); }
    }
    private void Guard(Action action) { if (quitting) return; try { action(); } catch (Exception e) { Fail(e.GetType().Name + ": " + e.Message); } }
    private void OnApplicationQuit() => Shutdown();
    private void OnDestroy() => Shutdown();
    private void Shutdown() {
        if (quitting) return; quitting = true;
        try { Leave("已关闭"); } catch (Exception e) { Hkmp.Logging.Logger.Warn("Steam shutdown: " + e.Message); }
        foreach (var callback in callbacks) callback.Dispose(); callbacks.Clear();
        if (lobbyListCall != null) lobbyListCall.Dispose(); lobbyListCall = null;
        foreach (var call in calls.Concat(completedCalls)) call.Dispose(); calls.Clear(); completedCalls.Clear();
    }
}
