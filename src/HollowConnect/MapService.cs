using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GlobalEnums;
using Hkmp;
using Hkmp.Game.Client;
using HollowConnect.Core;
using Modding;
using UnityEngine;
using Object = UnityEngine.Object;

namespace HollowConnect;

internal sealed class MapService : IDisposable {
    private readonly CoopRuntime runtime;
    private readonly Dictionary<ushort, GameObject> icons = new Dictionary<ushort, GameObject>();
    private GameMap currentMap;
    private bool open;
    private Font mapFont;
    private Func<bool> mapChangerEnabled;
    private Func<string, MapZone> mapChangerZone;
    private Vector3 lastLocation;
    private string lastScene = "";
    private int lastMapHandle = int.MinValue;
    private float lastLocationAt = float.NegativeInfinity;
    private const float LocationCacheSeconds = 1.5f;
    public MapService(CoopRuntime runtime) { this.runtime = runtime; }
    private bool TryCachedLocation(GameMap map, UnityEngine.SceneManagement.Scene scene, out Vector3 location) {
        location = Vector3.zero;
        if (map == null || scene.name != lastScene || map.GetInstanceID() != lastMapHandle ||
            Time.unscaledTime - lastLocationAt > LocationCacheSeconds) return false;
        location = lastLocation; return true;
    }
    private static GameMap GameMap => GameManager.instance != null && GameManager.instance.gameMap != null
        ? GameManager.instance.gameMap.GetComponent<GameMap>() : null;
    internal bool DebugInputConflict { get; private set; }
    private void ObserveInputConflict(string message, string trace, LogType type) {
        if (type != LogType.Exception || message == null || trace == null ||
            !message.Contains("DebugMod.GlobalSettings.binds") || !trace.Contains("MapChanger.Input.DebugModKeyInputSource")) return;
        // Do not install hooks in either external mod or swallow its errors.
        Application.logMessageReceived -= ObserveInputConflict;
        DebugInputConflict = true;
        Hkmp.Logging.Logger.Warn("MapChanger cannot read DebugMod.GlobalSettings.binds; disable the incompatible DebugMod before restarting");
    }
    public void Register() {
        On.GameMap.PositionCompass += OnPositionCompass;
        On.GameMap.WorldMap += OnWorldMap;
        var mapChanger = ModHooks.GetMod("MapChangerMod", onlyEnabled: true)?.GetType().Assembly;
        if (mapChanger != null) {
            if (ModHooks.GetMod("DebugMod", onlyEnabled: true) != null) Application.logMessageReceived += ObserveInputConflict;
            const BindingFlags flags = BindingFlags.Public | BindingFlags.Static;
            var enabled = mapChanger.GetType("MapChanger.MapChangerMod")?.GetMethod("IsEnabled", flags, null, Type.EmptyTypes, null);
            var zone = mapChanger.GetType("MapChanger.Finder")?.GetMethod("GetMapZone", flags, null, new[] { typeof(string) }, null);
            if (enabled?.ReturnType == typeof(bool) && zone?.ReturnType == typeof(MapZone)) {
                mapChangerEnabled = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), enabled);
                mapChangerZone = (Func<string, MapZone>)Delegate.CreateDelegate(typeof(Func<string, MapZone>), zone);
            }
        }
        On.GameMap.CloseQuickMap += OnClose;
        Hkmp.Util.MonoBehaviourUtil.Instance.OnUpdateEvent += Update;
        mapFont = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei", "Arial" }, 36);
    }
    private void OnPositionCompass(On.GameMap.orig_PositionCompass orig, GameMap self, bool shade) {
        orig(self, shade);
        if (shade || ReflectionHelper.GetField<GameMap, bool>(self, "posGate")) return;
        MarkOpen(self);
    }
    private void OnWorldMap(On.GameMap.orig_WorldMap orig, GameMap self) {
        orig(self);
        MarkOpen(self);
    }
    private void MarkOpen(GameMap map) {
        if (currentMap != map) { Clear(); currentMap = map; }
        open = true;
    }
    private void OnClose(On.GameMap.orig_CloseQuickMap orig, GameMap self) { orig(self); open = false; }

    public bool TryLocation(out Vector3 location) {
        location = Vector3.zero;
        var map = GameMap; var gm = GameManager.instance; var hero = HeroController.instance;
        var activeScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if (map == null || gm == null || hero == null || gm.IsInSceneTransition || !hero.isHeroInPosition)
            return TryCachedLocation(map, activeScene, out location);
        var zone = map.inRoom ? map.doorMapZone : gm.GetCurrentMapZone();
        var mapScene = map.inRoom ? map.doorScene : gm.sceneName;
        if (string.IsNullOrEmpty(mapScene)) return TryCachedLocation(map, activeScene, out location);
        // MapChanger overrides GetCurrentMapZone only during PositionCompass.
        // Resolve the same zone here even when the map and compass are closed.
        var room = FindRoom(map, mapScene, zone);
        if (room == null) return TryCachedLocation(map, activeScene, out location);
        var renderer = room.GetComponent<SpriteRenderer>();
        if (renderer == null || renderer.sprite == null) return TryCachedLocation(map, activeScene, out location);
        var center = room.localPosition + room.parent.localPosition;
        var size = renderer.sprite.bounds.size;
        var width = map.inRoom ? map.doorSceneWidth : ReflectionHelper.GetField<GameMap, float>(map, "sceneWidth");
        var height = map.inRoom ? map.doorSceneHeight : ReflectionHelper.GetField<GameMap, float>(map, "sceneHeight");
        var ox = map.inRoom ? map.doorOriginOffsetX : ReflectionHelper.GetField<GameMap, float>(map, "originOffsetX");
        var oy = map.inRoom ? map.doorOriginOffsetY : ReflectionHelper.GetField<GameMap, float>(map, "originOffsetY");
        var x = map.inRoom ? map.doorX : hero.transform.position.x;
        var y = map.inRoom ? map.doorY : hero.transform.position.y;
        if (!Geometry.TryProject(center.x, center.y, size.x, size.y, width, height, ox, oy, x, y, out var mx, out var my))
            return TryCachedLocation(map, activeScene, out location);
        location = new Vector3(mx, my, -1);
        lastLocation = location; lastScene = activeScene.name; lastMapHandle = map.GetInstanceID(); lastLocationAt = Time.unscaledTime;
        return true;
    }

    private Transform FindRoom(GameMap map, string scene, string nativeZone) {
        if (mapChangerEnabled?.Invoke() == true) {
            var mappedZone = mapChangerZone(global::GameManager.GetBaseSceneName(scene));
            if (mappedZone != MapZone.NONE && mappedZone.ToString() != nativeZone) {
                var mappedRoom = RoomInArea(map, mappedZone.ToString(), scene);
                if (mappedRoom != null) return mappedRoom;
            }
        }
        return RoomInArea(map, nativeZone, scene);
    }

    private static Transform RoomInArea(GameMap map, string zone, string scene) {
        var area = MapManager.GetAreaObjectByName(map, zone);
        return area == null ? null : area.transform.Find(scene);
    }

    private static bool ExtraMapVisible(GameMap map, string scene) {
        // The presence packet carries map coordinates in the sender's layout.
        // Show the room name when the receiver lacks that extra map or its layer is closed.
        if (string.IsNullOrEmpty(scene)) return false;
        var baseScene = global::GameManager.GetBaseSceneName(scene);
        var zone = baseScene.StartsWith("White_Palace_", StringComparison.Ordinal) ? "WHITE_PALACE" :
            baseScene is "GG_Atrium" or "GG_Atrium_Roof" ? "GODS_GLORY" : null;
        if (zone == null) return true;
        var room = map == null ? null : RoomInArea(map, zone, baseScene);
        return room != null && room.parent.gameObject.activeInHierarchy;
    }

    internal static Color PeerColor(ushort id) => Color.HSVToRGB((id * .618034f + .1f) % 1, .65f, 1);
    private void Update() {
        if (!runtime.Connected) return;
        var map = GameMap;
        if (currentMap != map) { Clear(); currentMap = map; lastScene = ""; lastMapHandle = int.MinValue; lastLocationAt = float.NegativeInfinity; }
        if (map == null) return;
        foreach (var pair in runtime.Peers) {
            var p = pair.Value; var state = p.State;
            // A teammate can relinquish input to a native bench, shop or
            // cinematic while their last map projection remains valid. Map
            // presentation must not wait for the separate warp-ready gate.
            var valid = state != null && state.HasMap && CoopRuntime.Now - p.Seen < 2;
            if (!icons.TryGetValue(pair.Key, out var icon) || icon == null) {
                if (!valid || map.compassIcon == null) continue;
                icon = Object.Instantiate(map.compassIcon, map.transform);
                icon.name = "HollowConnect teammate " + pair.Key;
                foreach (var fsm in icon.GetComponentsInChildren<PlayMakerFSM>(true)) { fsm.enabled = false; Object.Destroy(fsm); }
                foreach (var r in icon.GetComponentsInChildren<SpriteRenderer>(true)) r.color = PeerColor(pair.Key);
                foreach (var r in icon.GetComponentsInChildren<tk2dSprite>(true)) r.color = PeerColor(pair.Key);
                icons[pair.Key] = icon;
            }
            icon.SetActive(open && valid && ExtraMapVisible(map, state.Scene));
            if (valid) icon.transform.localPosition = new Vector3(state.MapX, state.MapY, map.compassIcon.transform.localPosition.z - .01f);
        }
        removedIcons.Clear();
        foreach (var id in icons.Keys) if (!runtime.Peers.ContainsKey(id)) removedIcons.Add(id);
        foreach (var id in removedIcons) Remove(id);
    }

    public void DrawOverlay(GUIStyle baseStyle) {
        if (!runtime.Playable || !open && !CoopMod.Settings.OffscreenNames) return;
        var camera = GameCameras.instance != null ? GameCameras.instance.mainCamera : Camera.main;
        if (camera == null) return;
        var style = overlayStyle ??= new GUIStyle(baseStyle) { fontSize = 15, wordWrap = false };
        var row = 125f;
        foreach (var pair in runtime.Peers) {
            var p = pair.Value; var s = p.State;
            if (s == null) continue;
            var fresh = CoopRuntime.Now - p.Seen < 2;
            var viewport = Vector3.zero;
            if (!open && fresh && s.Scene == CoopContext.LocalScene) {
                viewport = camera.WorldToViewportPoint(new Vector3(s.X, s.Y, HeroController.instance.transform.position.z));
                if (viewport.z > 0 && viewport.x >= 0 && viewport.x <= 1 && viewport.y >= 0 && viewport.y <= 1) continue;
            }
            var selected = pair.Key == runtime.Selected ? "◆ " : "";
            var label = selected + s.Name + (s.Value == (int)Life.Down ? Hkmp.Ui.Localize.T(" [暗影]") : s.Value == (int)Life.Returning ? Hkmp.Ui.Localize.T(" [回椅中]") : "");
            style.normal.textColor = PeerColor(pair.Key);
            if (open) {
                if (fresh && s.HasMap && icons.TryGetValue(pair.Key, out var icon) && icon != null && icon.activeInHierarchy) {
                    var point = camera.WorldToScreenPoint(icon.transform.position);
                    GUI.Label(new Rect(point.x - 90, Screen.height - point.y - 40, 180, 30), label, style);
                } else {
                    GUI.Label(new Rect(20, row, 350, 30), label + (fresh ? " · " + s.Scene + Hkmp.Ui.Localize.T("（无地图坐标）") : Hkmp.Ui.Localize.T(" · 定位更新中")), style);
                    row += 28;
                }
                continue;
            }
            if (!CoopMod.Settings.OffscreenNames) continue;
            if (!fresh || s.Scene != CoopContext.LocalScene) {
                // Cross-room names used to cover the soul HUD. They remain
                // available on the deliberately opened map and in presence logs.
                continue;
            }
            var dx = (viewport.x - .5f) * Screen.width;
            var dy = (.5f - viewport.y) * Screen.height;
            Geometry.Edge(dx, dy, Math.Max(30, Screen.width / 2f - 110), Math.Max(30, Screen.height / 2f - 55), out var ex, out var ey);
            var arrow = Math.Abs(dx) > Math.Abs(dy) ? (dx > 0 ? "▶" : "◀") : (dy > 0 ? "▼" : "▲");
            GUI.Label(new Rect(Screen.width / 2f + ex - 100, Screen.height / 2f + ey - 15, 200, 30), arrow + " " + label, style);
        }
    }
    private readonly List<ushort> removedIcons = new List<ushort>();
    private GUIStyle overlayStyle;
    public void Remove(ushort id) { if (icons.TryGetValue(id, out var icon) && icon != null) Object.Destroy(icon); icons.Remove(id); }
    public void Clear() { foreach (var id in icons.Keys.ToArray()) Remove(id); open = false; }
    public void Dispose() {
        Application.logMessageReceived -= ObserveInputConflict;
        Clear(); On.GameMap.PositionCompass -= OnPositionCompass; On.GameMap.WorldMap -= OnWorldMap; On.GameMap.CloseQuickMap -= OnClose;
        Hkmp.Util.MonoBehaviourUtil.Instance.OnUpdateEvent -= Update;
        if (mapFont != null) Object.Destroy(mapFont);
    }
}
