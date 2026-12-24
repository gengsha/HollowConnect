using System;
using System.Linq;
using HollowConnect.Localization;

internal static class LocalizationTests {
    internal static void Register(Action<string, Action> test) {
        test("resource fallback and input conflict notices have English and Japanese labels", () => {
            foreach (var key in new[] { "共享护符槽", "共享面具碎片", "共享容器碎片", "共享苍白矿石", "共享简单钥匙", "共享梦境精华", "共享幼虫",
                "共享城市纹章", "共享典雅的钥匙", "共享爱之钥", "共享店主的钥匙", "MapChanger 与 DebugMod 按键冲突，请禁用不兼容的 DebugMod 后重启" }) {
                if (Translation.Get(key, "EN") == key || Translation.Get(key, "JA") == key) throw new Exception("Untranslated: " + key);
            }
        });
        test("localization follows supported codes with English fallback", () => {
            Equal(Translation.Get("局域网联机", "zh-CN"), "局域网联机");
            Equal(Translation.Get("局域网联机", "EN"), "LAN multiplayer");
            Equal(Translation.Get("局域网联机", "ja-JP"), "LANマルチプレイ");
            Equal(Translation.Get("局域网联机", "DE"), "LAN multiplayer");
            Equal(Translation.Get("unknown scene/user text", "JA"), "unknown scene/user text");
        });
        test("localization keeps player names and server errors opaque", () => {
            Equal(Translation.Get("加入 开启关闭 的游戏", "EN"), "Join 开启关闭's game");
            Equal(Translation.Get("加入 開くキャンセル 的游戏", "JA"), "開くキャンセルのゲームに参加");
            Equal(Translation.Get("Steam 房间连接失败：C:\\玩家\\关闭", "EN"), "Steam room connection failed: C:\\玩家\\关闭");
            Equal(Translation.Get("下一页（2/3）", "JA"), "次のページ（2/3）");
        });
        test("localization keeps room values and locked numeric labels readable", () => {
            Equal(Translation.Get("开启（已锁定）", "EN"), "On (locked)");
            Equal(Translation.Get("12 次（已锁定）", "JA"), "12回（ロック中）");
            Equal(Translation.Get("60%（已锁定）", "EN"), "60% (locked)");
            Equal(Translation.Get("35% 不透明", "JA"), "不透明度35%");
        });
        test("localization covers 0.3.3 skin navigation and compatibility notices", () => {
            Equal(Translation.Get("客户端设置", "EN"), "Client Settings");
            Equal(Translation.Get("HKMP 客户端设置", "JA"), "HKMP クライアント設定");
            Equal(Translation.Get("查看队友皮肤", "EN"), "Show teammate skins");
            Equal(Translation.Get("{0}（旧版皮肤）", "JA"), "{0}（旧形式スキン）");
            Equal(Translation.Get("死亡细胞（旧版皮肤）", "JA"), "死亡细胞（旧形式スキン）");
            var notice = "共享血量房间不支持 Benchwarp 回椅，请正常坐椅";
            if (Translation.Get(notice, "EN") == notice || Translation.Get(notice, "JA") == notice)
                throw new Exception("Benchwarp compatibility notice missing");
        });
        test("localization translates 1.5-second flexible target help", () => {
            var help = "默认灵活。Boss 优先锁定同房最近的存活玩家，至少保持 1.5 秒，只在空闲或追逐时切换到近 25% 的玩家。目标倒地或离房时立即重选。房主可在开房前切回原版。";
            foreach (var code in new[] { "EN", "JA" }) {
                var translated = Translation.Help(help, code);
                if (code == "EN" && translated.Any(c => c >= '\u4e00' && c <= '\u9fff') || translated.Contains("4 seconds") || !translated.Contains("1.5"))
                    throw new Exception("Flexible target help is stale or untranslated: " + code + " / " + translated);
            }
        });
        test("localization catalog is complete and preserves runtime key bindings", () => {
            if (Translation.Sources.Count() < 180) throw new Exception("Incomplete catalog");
            foreach (var source in Translation.Sources) foreach (var code in new[] { "EN", "JA", "ZH" }) {
                if (string.IsNullOrEmpty(Translation.Get(source, code))) throw new Exception("Empty translation: " + source);
            }
            var text = "击破暗影后一血复活，救人者获得 33 点灵魂；按 F6 放弃。Boss房内无人能继续战斗时，本场失败，不等待赶路队友。开房前设置。";
            var english = Translation.Help(text, "EN");
            if (!english.Contains("F6") || english.Any(c => c >= '\u4e00' && c <= '\u9fff')) throw new Exception("Menu help did not preserve/localize bindings");
        });
    }
    private static void Equal(string actual, string expected) { if (actual != expected) throw new Exception(actual + " != " + expected); }
}
