using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using GlobalEnums;
using Hkmp.Game;
using Hkmp.Ui;
using HollowConnect.Steam;
using Modding;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace HollowConnect.Smoke;

// Focused rendered check. Only disposable menu values are edited; no save is loaded.
public sealed class ConnectionMenuProbe : MonoBehaviour {
    private string root, role;
    private UiManager ui;
    private UIManager Native => UIManager.instance;
    private void Log(string value) => File.AppendAllText(Path.Combine(root, role + ".log"), DateTime.UtcNow.ToString("O") + " " + value + "\n");
    private void Check(bool ok, string name) {
        if (!ok) { File.WriteAllText(Path.Combine(root, role + ".failed"), name); throw new Exception(name); }
        Log("PASS " + name);
    }
    private static T Field<T>(object target, string name) => (T)target.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(target);
    private static void Set(object target, string name, object value) => target.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).SetValue(target, value);
    private IEnumerator Until(Func<bool> condition, string name) {
        var deadline = Time.realtimeSinceStartup + 30;
        while (!condition() && Time.realtimeSinceStartup < deadline) yield return null;
        Check(condition(), name);
    }
    private void Submit(GameObject target) => ExecuteEvents.Execute(target, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler);
    private MenuButton TitleButton(string name) => Native.mainMenuButtons.GetComponentsInChildren<MenuButton>(true).SingleOrDefault(b => b.name == name);
    private bool At(MenuScreen menu) => Native.currentDynamicMenu == menu && Native.menuState == MainMenuState.DYNAMIC_MENU && InputHandler.Instance.acceptingInput;
    private IEnumerator BackToTitle(MenuScreen menu, string name) {
        var back = menu.GetComponentsInChildren<MenuButton>(true).Single(b => b.name == name);
        Submit(back.gameObject);
        yield return Until(() => Native.menuState == MainMenuState.MAIN_MENU && Native.mainMenuScreen.alpha > .99f && InputHandler.Instance.acceptingInput, "native back returns to title");
    }
    private IEnumerator Start() {
        root = Environment.GetEnvironmentVariable("HOLLOWCONNECT_SMOKE_ROOT"); role = Environment.GetEnvironmentVariable("HOLLOWCONNECT_SMOKE_ROLE");
        Log("Connection menu fixture; no player save loaded or written");
        yield return Until(() => ExternalConnectionGateway.AtTitle && Native != null && Native.menuState == MainMenuState.MAIN_MENU && Native.mainMenuScreen.alpha > .99f && InputHandler.Instance.acceptingInput,
            "native title ready");
        yield return new WaitForSecondsRealtime(1);
        if (Environment.GetEnvironmentVariable("HOLLOWCONNECT_TITLE_POINTER_CHECK") == "1") {
            yield return CheckTitlePointerAfterSteamBack();
            Log("FINAL PASS title pointer after Steam back");
            File.WriteAllText(Path.Combine(root, role + ".done"), "pass");
            Application.Quit();
            yield break;
        }
        var engine = Field<Hkmp.Game.GameManager>(ModHooks.GetMod("HKMP"), "_gameManager");
        ui = Field<UiManager>(engine.ClientManager, "_uiManager");
        if (Environment.GetEnvironmentVariable("HOLLOWCONNECT_LOCALIZATION_CHECK") == "1") {
            global::Language.Language.SwitchLanguage(global::Language.LanguageCode.ZH);
            yield return null;
        }
        var hasSteam = ModHooks.GetMod("HollowConnect Steam") != null;
        var lan = TitleButton("StartMultiplayerButton"); var steamTitle = TitleButton("StartSteamMultiplayerButton");
        Check(lan != null && lan.GetComponentInChildren<Text>(true).text.Trim() == "局域网联机", "LAN title is a native localized menu button");
        Check(hasSteam == (steamTitle != null), "Steam entry follows optional module availability");
        Check(Native.mainMenuButtons.startButton.navigation.selectOnDown == lan && lan.navigation.selectOnUp == Native.mainMenuButtons.startButton,
            "native start and LAN navigation links");
        Check(lan.navigation.selectOnDown == (steamTitle != null ? steamTitle : Native.mainMenuButtons.optionsButton), "LAN navigation reaches next native menu item");
        Capture("title");
        if (steamTitle != null) Check(steamTitle.GetComponentInChildren<Text>(true).text.Trim() == "Steam 联机" && steamTitle.navigation.selectOnDown == Native.mainMenuButtons.optionsButton &&
            Native.mainMenuButtons.optionsButton.navigation.selectOnUp == steamTitle, "Steam has independent title entry and two-way navigation: label=" +
                steamTitle.GetComponentInChildren<Text>(true).text + "; down=" + steamTitle.navigation.selectOnDown?.name + "; options-up=" + Native.mainMenuButtons.optionsButton.navigation.selectOnUp?.name);
        foreach (var entry in new[] {lan, steamTitle}.Where(b => b != null)) {
            var text = entry.GetComponentInChildren<Text>(true);
            var generator = new TextGenerator(); generator.Populate(text.text, text.GetGenerationSettings(text.rectTransform.rect.size));
            Check(text.enabled && text.canvasRenderer.GetInheritedAlpha() > .9f && generator.characterCountVisible >= text.text.Trim().Length,
                "native title entry renders all characters: " + entry.name);
        }
        Submit(lan.gameObject);
        var menu = Field<MenuScreen>(ui, "_connectMenu");
        yield return Until(() => At(menu), "native LAN page opens from title submit");
        Check(!Native.gameTitle.gameObject.activeInHierarchy, "LAN page hides the native main-menu logo");
        Check(menu.GetComponentsInChildren<MenuButton>(true).Length == 6, "LAN inputs and actions use native menu rows");
        var fields = menu.GetComponentsInChildren<InputField>(true);
        if (Environment.GetEnvironmentVariable("HOLLOWCONNECT_LOCALIZATION_CHECK") == "1") yield return CheckLocalization(menu, fields);
        Check(fields.Length == 3 && fields.All(f => f.textComponent.font == Modding.Menu.MenuResources.NotoSerifCJKSCRegular), "all native LAN text inputs support Chinese");
        var name = fields.Single(f => f.transform.parent.name == "Username");
        Submit(name.GetComponentInParent<MenuButton>().gameObject);
        yield return Until(() => name.isFocused, "keyboard submit activates editable player name");
        name.text = "测试玩家1"; name.DeactivateInputField(); yield return null;
        Check(EventSystem.current.currentSelectedGameObject == name.transform.parent.gameObject, "ending text entry restores native row selection");
        var address = fields.Single(f => f.transform.parent.name == "Address");
        var port = fields.Single(f => f.transform.parent.name == "Port");
        // Exercise a complete native edit/end-edit cycle. Returning from a
        // language menu can leave a field selected before it receives focus.
        Submit(address.GetComponentInParent<MenuButton>().gameObject);
        yield return Until(() => address.isFocused, "server address enters native editing");
        address.text = "127.0.0.1"; port.text = "29650";
        address.DeactivateInputField();
        yield return Until(() => !address.isFocused && address.inputType == InputField.InputType.Password,
            "server address is concealed after native end-edit");
        Capture("lan");
        Submit(menu.GetComponentsInChildren<MenuButton>(true).Single(b => b.name == "Host").gameObject);
        yield return Until(() => Native.menuState == MainMenuState.DYNAMIC_MENU && Native.currentDynamicMenu != menu && InputHandler.Instance.acceptingInput,
            "LAN host opens HollowConnect room configuration");
        var configuration = Native.currentDynamicMenu;
        var confirmConfiguration = configuration.GetComponentsInChildren<MenuButton>(true).Single(b => b.name == "BackButton");
        global::Language.Language.SwitchLanguage(global::Language.LanguageCode.EN); yield return null; yield return null;
        Check(confirmConfiguration.GetComponentInChildren<Text>(true).text.Trim() == "Confirm settings and choose save", "host configuration continue action is localized in English");
        global::Language.Language.SwitchLanguage(global::Language.LanguageCode.JA); yield return null; yield return null;
        Check(confirmConfiguration.GetComponentInChildren<Text>(true).text.Trim() == "設定を確認してセーブを選択", "host configuration continue action is localized in Japanese");
        global::Language.Language.SwitchLanguage(global::Language.LanguageCode.ZH); yield return null; yield return null;
        Check(confirmConfiguration.GetComponentInChildren<Text>(true).text.Contains("确认配置并进入选档"), "LAN host configuration has an explicit continue action");
        Capture("lan-host-config"); Submit(confirmConfiguration.gameObject);
        yield return Until(() => Native.menuState == MainMenuState.SAVE_PROFILES && InputHandler.Instance.acceptingInput, "LAN host configuration continues to native save selection");
        var back = Field<EventTrigger>(ui, "_saveMenuBackTrigger"); Submit(back.gameObject);
        yield return Until(() => At(menu) && !ui.HasSaveSelection, "cancelling LAN save selection returns to LAN page");
        yield return BackToTitle(menu, "BackButton");
        Check(TitleButton("StartMultiplayerButton") == lan && Native.mainMenuButtons.GetComponentsInChildren<MenuButton>(true).Count(b => b.name == lan.name) == 1,
            "returning to title does not duplicate native entries");
        // Keep optional Steam types out of this iterator's generated state machine.
        // The same fixture must load when that assembly is physically absent.
        if (hasSteam) yield return CheckSteamMenu();
        if (Environment.GetEnvironmentVariable("HOLLOWCONNECT_LOCALIZATION_CHECK") == "1") yield return CheckHkmpLocalization();
        Log("FINAL PASS native connection menus"); File.WriteAllText(Path.Combine(root, role + ".done"), "pass"); GetComponent<RouteFrameRecorder>()?.Finish(); Application.Quit();
    }
    private IEnumerator CheckTitlePointerAfterSteamBack() {
        var steam = Object.FindObjectOfType<SteamRoomRuntime>();
        Check(steam != null, "Steam runtime loaded");
        Submit(TitleButton("StartSteamMultiplayerButton").gameObject);
        var raycaster = UiManager.UiGameObject.GetComponent<GraphicRaycaster>();
        var canvas = raycaster.GetComponent<Canvas>();
        yield return Until(() => steam.Visible && InputHandler.Instance.acceptingInput, "native Steam browser is open");
        var browser = Field<GameObject>(Field<SteamRoomCanvasUi>(steam, "roomCanvas"), "root");

        // Model the stale Graphic in the player's RaycastAll stack without
        // depending on what generated that stale entry during scene unload.
        var retired = new GameObject("Retired pointer fixture", typeof(RectTransform));
        retired.SetActive(false);
        var stale = retired.AddComponent<Image>();
        GraphicRegistry.RegisterGraphicForCanvas(canvas, stale);
        raycaster.enabled = false; // Don't dispatch a mouse event before reaching the cleanup boundary.
        Object.Destroy(retired);
        yield return null;
        bool IsRegistered(Graphic graphic) {
            var entries = GraphicRegistry.GetRaycastableGraphicsForCanvas(canvas);
            for (var i = 0; i < entries.Count; i++) if (ReferenceEquals(entries[i], graphic)) return true;
            return false;
        }
        var healthy = new GameObject("Live pointer fixture", typeof(RectTransform));
        healthy.transform.SetParent(canvas.transform, false);
        var liveGraphic = healthy.AddComponent<Image>();
        Check(stale == null && IsRegistered(stale) && IsRegistered(liveGraphic),
            "fixture leaves a destroyed Graphic in the live Canvas registry");
        SteamButton(browser, "Back").onClick.Invoke();
        yield return Until(() => Native.menuState == MainMenuState.MAIN_MENU && InputHandler.Instance.acceptingInput && !steam.Visible,
            "Steam Back returns to the interactive native title");

        bool raycastWorked;
        var hits = new List<RaycastResult>();
        // Run the actual EventSystem pointer dispatch scan, not a keyboard submit.
        var pointer = new PointerEventData(EventSystem.current) { position = new Vector2(Screen.width * .5f, Screen.height * .5f) };
        raycaster.enabled = true;
        try { EventSystem.current.RaycastAll(pointer, hits); raycastWorked = true; }
        catch (Exception e) when (e is NullReferenceException || e is MissingReferenceException) {
            Log(e.ToString()); raycastWorked = false;
        } finally { raycaster.enabled = false; }
        Check(raycastWorked && !IsRegistered(stale),
            "return to title removes destroyed pointer entries so RaycastAll completes");
        // A batch player can skip mesh rendering, so assert the live target's registration, not its render depth.
        Check(IsRegistered(liveGraphic), "live graphics remain registered for pointer input");
        healthy.SetActive(false);
        Object.Destroy(healthy);
        raycaster.enabled = true;
    }

    private IEnumerator CheckSteamMenu() {
        var steam = Object.FindObjectOfType<SteamRoomRuntime>();
        Check(steam != null, "optional Steam runtime is available");
        Submit(TitleButton("StartSteamMultiplayerButton").gameObject);
        yield return Until(() => steam.Visible, "independent Steam entry opens the browser");
        var shell = Field<MenuScreen>(steam, "roomMenu");
        yield return Until(() => At(shell), "Steam keeps the native dynamic-menu lifecycle");
        Check(!Native.gameTitle.gameObject.activeInHierarchy, "Steam page hides the native main-menu logo");
        var browser = Field<GameObject>(Field<SteamRoomCanvasUi>(steam, "roomCanvas"), "root");
        Check(browser.activeInHierarchy && browser.GetComponent<Canvas>().renderMode == RenderMode.ScreenSpaceOverlay,
            "Steam browser is a visible canvas overlay");
        ui.OpenSaveSlotSelection(confirmJoin: true);
        yield return Until(() => Native.menuState == MainMenuState.SAVE_PROFILES && !steam.Visible &&
            InputHandler.Instance.acceptingInput, "external guest save selection hides Steam overlay");
        var saveBack = Field<EventTrigger>(ui, "_saveMenuBackTrigger");
        Check(saveBack != null, "external guest save selection keeps native back action");
        Submit(saveBack.gameObject);
        yield return Until(() => At(shell) && steam.Visible,
            "cancelling external guest save selection restores Steam overlay");
        yield return new WaitForEndOfFrame();
        CaptureOverlay("steam");
        Submit(SteamButton(browser, "Back").gameObject);
        yield return Until(() => !steam.Visible && Native.menuState == MainMenuState.MAIN_MENU && Native.mainMenuScreen.alpha > .99f && InputHandler.Instance.acceptingInput,
            "canvas back returns to the native title");
        var heldLease = new object();
        var gateway = ExternalConnectionGateway.Current;
        Check(gateway.Reserve(heldLease), "main-menu return fixture reserves an external host lease");
        var phaseField = typeof(SteamRoomRuntime).GetField("phase", BindingFlags.NonPublic | BindingFlags.Instance);
        Set(steam, "lease", heldLease);
        Set(steam, "phase", Enum.Parse(phaseField.FieldType, "Playing"));
        // The simulated lease must not enable real matchmaking on an offline client.
        var wasReady = Field<bool>(steam, "ready");
        Set(steam, "ready", true);
        try {
            ui.NotifyExternalMainMenuReturn();
            yield return Until(() => gateway.IsIdle && !steam.Visible && Field<object>(steam, "phase").ToString() == "Idle",
                "returning from an external host closes its room without a connection error");
        } finally { Set(steam, "ready", wasReady); }
        Check(Field<string>(steam, "lastError") == "", "expected host return does not report a connection failure");
        Submit(TitleButton("StartSteamMultiplayerButton").gameObject);
        yield return Until(() => At(shell) && steam.Visible, "Steam page can reopen after host returns to title");
        Submit(SteamButton(browser, "Back").gameObject);
        yield return Until(() => !steam.Visible && Native.menuState == MainMenuState.MAIN_MENU && InputHandler.Instance.acceptingInput,
            "reopened Steam page can return to title");
        yield return CheckSteamRegisterFixture();
    }

    // Same UI as the live browser, but no production runtime or Steam callbacks.
    // Room IDs, names and input are disposable fixture values.
    private IEnumerator CheckSteamRegisterFixture() {
        var prior = EventSystem.current?.currentSelectedGameObject;
        SteamRoomCanvasUi fixture = null;
        SteamRoomSummary clicked = null;
        void NoOp() { }
        fixture = new SteamRoomCanvasUi(NoOp, NoOp, NoOp, NoOp, NoOp, room => {
            clicked = room;
            if (room.HasPassword) fixture.ShowJoinPassword(room);
        }, _ => NoOp(), () => fixture.HideJoinPassword(), NoOp, NoOp, NoOp);
        using (fixture) {
            fixture.Build();
            var page = Field<GameObject>(fixture, "root");
            var window = (RectTransform)page.transform.Find("Steam room window");
            var background = window.Find("Window background").GetComponent<Image>();
            var rooms = Enumerable.Range(1, 7).Select(i => new SteamRoomSummary {
                Lobby = (ulong)i, Name = i == 2 ? "泪城同行" : "圣巢散步 · " + i, HostName = i == 2 ? "小雨" : "纸灯 " + i,
                RoomVersion = i == 5 ? SteamRoomRules.GameVersion + "+0.3.4-rc2" : SteamRoomRules.ClientVersion,
                MemberCount = i == 3 ? 4 : 1, MemberLimit = 4, HasPassword = i == 2
            }).ToArray();
            void Render(bool ready, bool friends = false, RoomSearchState search = RoomSearchState.Idle, SteamRoomSummary[] entries = null) =>
                fixture.Render(ready ? "Steam 已就绪" : "等待游戏的 Steam 服务", "纸灯", ready, false, false, false, false, false,
                    friends, entries, search, ready, ready && search != RoomSearchState.Searching);
            Render(false, entries: rooms);
            fixture.Show();
            Check(!SteamButton(page, "Public tab").interactable && !SteamButton(page, "Refresh").interactable &&
                !SteamButton(page, "Open create form").interactable && !page.GetComponentsInChildren<Button>().Any(b => b.name.StartsWith("Room ")),
                "offline browser hides cached room rows and disables Steam actions");
            yield return new WaitForEndOfFrame();
            var canvasSize = ((RectTransform)page.transform).rect.size;
            var shield = page.transform.Find("Page input shield").GetComponent<Image>();
            var pointer = new PointerEventData(EventSystem.current) { position = new Vector2(Screen.width * .5f, Screen.height * .05f) };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer, hits);
            Check(background.color == Color.black && window.rect.width < canvasSize.x && window.rect.height < canvasSize.y &&
                shield.raycastTarget && shield.color.a == 0 && shield.rectTransform.rect.size == canvasSize &&
                hits.Count != 0 && hits[0].gameObject == shield.gameObject &&
                page.GetComponentsInChildren<Graphic>(true).All(graphic => graphic == shield || graphic.transform.IsChildOf(window)),
                "the transparent full-page shield is the top pointer target outside the Steam window");
            CaptureOverlay("steam-fixture-offline");
            Render(true, search: RoomSearchState.Searching);
            Check(SteamText(page, "Empty title") == "正在搜索公开大厅", "searching is distinct from no results");
            Render(true, search: RoomSearchState.Failed);
            Check(SteamText(page, "Empty title") == "大厅搜索失败" && SteamButton(page, "Refresh").interactable,
                "search failure allows retry");
            Render(true, entries: rooms);
            var localVersion = SteamText(page, "Local version");
            var roomVersion = page.GetComponentsInChildren<Text>(true).First(text => text.name == "Room version").text;
            Check(localVersion == "本机版本 " + SteamRoomRules.ClientVersion && roomVersion == SteamRoomRules.ClientVersion,
                "room and local version labels match the active game and mod build");
            var incompatible = SteamButton(page, "Room 5");
            Check(!incompatible.interactable &&
                incompatible.GetComponentsInChildren<Text>(true).Single(text => text.name == "Room action").text == "版本不符",
                "rooms with a different client version explain why they cannot be joined");
            Check(!SteamButton(page, "Room 3").interactable && SteamButton(page, "Room 2").navigation.selectOnDown == SteamButton(page, "Room 4"),
                "focus skips full rooms");
            yield return new WaitForEndOfFrame();
            CaptureOverlay("steam-fixture-public");
            SteamButton(page, "Room 7").Select();
            Check(Field<RectTransform>(fixture, "roomContent").anchoredPosition.y > 0, "focus reveals off-screen rooms");
            Render(true, friends: true, entries: rooms.Take(3).ToArray());
            yield return new WaitForEndOfFrame();
            CaptureOverlay("steam-fixture-friends");

            var viewport = page.GetComponentInChildren<ScrollRect>().viewport;
            var fullListHeight = viewport.rect.height;
            SteamButton(page, "Open create form").onClick.Invoke();
            Check(viewport.rect.height > 0 && viewport.rect.height < fullListHeight, "creating a room leaves the list visible below the form");
            var createPassword = Field<InputField>(fixture, "passwordInput");
            Check(createPassword.isActiveAndEnabled && createPassword is ImeSafeInputField && createPassword.inputType == InputField.InputType.Password,
                "creation form expands with a concealed IME-safe password field");
            yield return new WaitForEndOfFrame();
            CaptureOverlay("steam-fixture-create");
            SteamButton(page, "Collapse create form").onClick.Invoke();

            var locked = SteamButton(page, "Room 2");
            locked.Select();
            locked.onClick.Invoke();
            var input = Field<InputField>(fixture, "joinPasswordInput");
            Check(clicked == rooms[1] && input.isActiveAndEnabled && input != createPassword && input.inputType == InputField.InputType.Password &&
                !locked.IsInteractable() && EventSystem.current.currentSelectedGameObject == input.gameObject,
                "password dialog has separate input, takes focus and makes background controls inert");
            yield return new WaitForEndOfFrame();
            var scrim = (RectTransform)window.Find("Join password overlay");
            Check(scrim.rect.size == window.rect.size, "password scrim dims only the window, not the game");
            CaptureOverlay("steam-fixture-password");
            SteamButton(page, "Cancel password join").onClick.Invoke();
            Check(!input.isActiveAndEnabled && locked.IsInteractable() && EventSystem.current.currentSelectedGameObject == locked.gameObject,
                "cancel returns focus to the selected room");
        }
        if (prior != null && prior.activeInHierarchy) EventSystem.current.SetSelectedGameObject(prior);
    }

    private static Button SteamButton(GameObject page, string name) => page.GetComponentsInChildren<Button>(true).Single(b => b.name == name);
    private static string SteamText(GameObject page, string name) => page.GetComponentsInChildren<Text>(true).Single(t => t.name == name).text;

    private void CaptureOverlay(string name) {
        // Rendering a camera to a texture omits ScreenSpaceOverlay canvases.
        var image = ScreenCapture.CaptureScreenshotAsTexture();
        try { File.WriteAllBytes(Path.Combine(root, role + "-" + name + ".png"), image.EncodeToPNG()); }
        finally { Object.Destroy(image); }
    }
    private IEnumerator CheckLocalization(MenuScreen lan, InputField[] fields) {
        var settingMenu = CoopMod.Instance.GetMenuScreen(null, null);
        var canonical = CoopMod.Instance.GetMenuData(null);
        var name = fields.Single(f => f.transform.parent.name == "Username");
        var originalName = name.text;
        name.text = "开启关闭テスト";
        foreach (var code in new[] { global::Language.LanguageCode.EN, global::Language.LanguageCode.JA, global::Language.LanguageCode.ZH }) {
            global::Language.Language.SwitchLanguage(code);
            yield return null; yield return null;
            var expected = code == global::Language.LanguageCode.EN ? "Join game" : code == global::Language.LanguageCode.JA ? "ゲームに参加" : "加入游戏";
            var join = lan.GetComponentsInChildren<MenuButton>(true).Single(b => b.name == "Connect").GetComponentInChildren<Text>(true);
            Check(join.text.Trim() == expected, "live native language switch refreshes existing LAN menu: " + code + "=" + join.text);
            Check(name.text == "开启关闭テスト", "language switch preserves opaque input: " + code);
            Capture("language-" + code + "-lan");
            Native.UIGoToDynamicMenu(settingMenu);
            yield return Until(() => At(settingMenu), "localized settings menu opens " + code);
            yield return null; yield return null;
            foreach (var row in settingMenu.GetComponentsInChildren<MenuOptionHorizontal>(true)) {
                var entry = canonical.FirstOrDefault(e => e.Name == row.gameObject.name);
                if (entry.Loader == null) continue;
                Check(row.transform.Find("Label").GetComponent<Text>().text.Trim() == Localize.T(entry.Name), "canonical row identity and translated label: " + code + "/" + row.name + "=" + row.transform.Find("Label").GetComponent<Text>().text);
            }
            if (code == global::Language.LanguageCode.EN) {
                var untranslated = settingMenu.GetComponentsInChildren<Text>(true).Where(t => t.name != "Selected option help" && t.text.Any(c => c >= '\u4e00' && c <= '\u9fff')).ToArray();
                Check(untranslated.Length == 0, "English settings contain no untranslated Chinese: " + string.Join(" | ", untranslated.Select(t => t.name + "=" + t.text)));
            }
            if (code == global::Language.LanguageCode.JA) Check(Localize.Font.HasCharacter('あ') && Localize.Font.HasCharacter('救'), "Japanese menu font has kana and kanji");
            Capture("language-" + code + "-settings");
            Native.UIGoToDynamicMenu(lan);
            yield return Until(() => At(lan), "return to existing LAN menu " + code);
        }
        name.text = originalName;
        Object.Destroy(settingMenu.gameObject);
        // Test save warnings and Steam rows on the same hot-switched language,
        // with raw friend names preserved by template captures.
        foreach (var code in new[] { global::Language.LanguageCode.EN, global::Language.LanguageCode.JA, global::Language.LanguageCode.ZH }) {
            global::Language.Language.SwitchLanguage(code); yield return null; yield return null;
            typeof(UiManager).GetMethod("CreateJoinSaveMenu", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(ui, null);
            var confirm = Field<MenuScreen>(ui, "_joinSaveMenu");
            confirm.gameObject.SetActive(true); yield return null; yield return null;
            Check(Field<Text>(ui, "_joinSaveWarningText").text == Localize.T(UiManager.JoinSaveWarning), "save warning follows language " + code);
            confirm.gameObject.SetActive(false);
        }
        Log("PASS all three live languages, canonical identities, opaque input and save warning");
    }
    private IEnumerator CheckHkmpLocalization() {
        var hkmp = Field<Hkmp.Menu.ModMenu>(ModHooks.GetMod("HKMP"), "_modMenu");
        var hkmpMenu = hkmp.CreateMenu(null);
        var client = Field<MenuScreen>(hkmp, "_clientSettingsMenu");
        foreach (var (code, clientLabel, skinLabel, lockedLabel) in new[] {
            (global::Language.LanguageCode.EN, "Client Settings", "Skin Manager", "Locked"),
            (global::Language.LanguageCode.JA, "クライアント設定", "スキン管理", "ロック中"),
            (global::Language.LanguageCode.ZH, "客户端设置", "皮肤管理器", "已锁定")
        }) {
            global::Language.Language.SwitchLanguage(code);
            Native.UIGoToDynamicMenu(hkmpMenu);
            yield return Until(() => At(hkmpMenu), "HKMP menu opens " + code);
            yield return null;
            var clientButton = hkmpMenu.GetComponentsInChildren<MenuButton>(true).Single(b => b.name == "Client Settings");
            Check(clientButton.GetComponentInChildren<Text>(true).text.Trim() == clientLabel, "localized HKMP client entry " + code);
            Submit(clientButton.gameObject);
            yield return Until(() => At(client), "HKMP client settings open " + code);
            yield return null;
            var skinButton = client.GetComponentsInChildren<MenuButton>(true).Single(b => b.name == "SkinManager");
            Check(skinButton.GetComponentInChildren<Text>(true).text.Trim() == skinLabel, "localized Skin Manager entry " + code);
            foreach (var row in client.GetComponentsInChildren<MenuOptionHorizontal>(true).Where(o => o.name == "SkinOption" || o.name == "TeamOption"))
                Check(row.optionText.text.Trim() == lockedLabel, "localized locked " + row.name + " " + code);
        }
    }
    private void Capture(string name) {
        Canvas.ForceUpdateCanvases();
        var target = new RenderTexture(1920, 1080, 24); var pixels = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
        var prior = RenderTexture.active;
        try {
            foreach (var camera in Object.FindObjectsOfType<Camera>().Where(c => c.enabled).OrderBy(c => c.depth)) {
                var original = camera.targetTexture; var rect = camera.rect; var projection = camera.projectionMatrix;
                try { camera.targetTexture = target; camera.rect = new Rect(0, 0, 1, 1); camera.projectionMatrix = projection; camera.Render(); }
                finally { camera.targetTexture = original; camera.rect = rect; camera.projectionMatrix = projection; }
            }
            RenderTexture.active = target; pixels.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); pixels.Apply();
            File.WriteAllBytes(Path.Combine(root, role + "-" + name + ".png"), pixels.EncodeToPNG());
        } finally { RenderTexture.active = prior; Object.Destroy(pixels); Object.Destroy(target); }
    }
}
