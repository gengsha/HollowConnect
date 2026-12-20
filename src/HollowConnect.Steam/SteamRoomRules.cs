using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Hkmp.Game.Server;
using HollowConnect.Steam.Bridge;

namespace HollowConnect.Steam;

internal static class SteamRoomRules {
    internal const string Marker = "HollowConnect", Protocol = "hc-steam-1";
    internal const string KeyMarker = "hc_game", KeyProtocol = "hc_transport", KeyHost = "hc_host",
        KeySession = "hc_session", KeyReady = "hc_ready", KeyVersion = "hc_version",
        KeyRoomName = "hc_room_name", KeyHostName = "hc_host_name", KeyHasPassword = "hc_has_password",
        KeyClientVersion = "hc_client_version";
#if HOLLOW_UNITY6
    internal const string GameVersion = "1.5.12620";
#else
    internal const string GameVersion = "1.5.78";
#endif
    internal static string ClientVersion => GameVersion + "+" + SteamMod.VersionString;
    internal static bool CompatibleClientVersion(string version) =>
        string.Equals(version, ClientVersion, StringComparison.Ordinal);
    internal const int AppId = 367520, VirtualPort = 27361, MaxMembers = 16, MaxPlayerNameLength = 20;

    internal static string NormalizePlayerName(string personaName, ulong steamId) {
        var normalized = new StringBuilder(MaxPlayerNameLength);
        personaName ??= string.Empty;
        for (var i = 0; i < personaName.Length && normalized.Length < MaxPlayerNameLength; i++) {
            var c = personaName[i];
            if (char.IsControl(c)) { normalized.Append(' '); continue; }
            if (char.IsHighSurrogate(c)) {
                if (i + 1 >= personaName.Length || !char.IsLowSurrogate(personaName[i + 1]) ||
                    normalized.Length + 2 > MaxPlayerNameLength) break;
                normalized.Append(c).Append(personaName[++i]);
                continue;
            }
            if (char.IsLowSurrogate(c)) continue;
            normalized.Append(c);
        }
        var result = normalized.ToString().Trim();
        return result.Length != 0 ? result : FallbackPlayerName(steamId);
    }

    internal static string ToHkmpUsername(string personaName, ulong steamId) {
        var username = new StringBuilder(ServerManager.UsernameMaxLength);
        var bytesLeft = ServerManager.UsernameMaxLength;
        foreach (var c in personaName ?? string.Empty) {
            // Match the server's char-level check, and honor ClientInfo's UTF-8 byte limit.
            if (!char.IsLetterOrDigit(c)) continue;
            var byteCount = c <= 0x7f ? 1 : c <= 0x7ff ? 2 : 3;
            if (byteCount > bytesLeft) break;
            username.Append(c);
            bytesLeft -= byteCount;
            if (bytesLeft == 0) break;
        }
        return username.Length != 0 ? username.ToString() : FallbackPlayerName(steamId);
    }

    private static string FallbackPlayerName(ulong steamId) =>
        "Steam" + (steamId % 1000000).ToString("D6", CultureInfo.InvariantCulture);

    internal static bool TryId(string text, out ulong id) {
        id = 0;
        return text != null && text.Length > 0 && text.Length <= 20 &&
            ulong.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out id) && id != 0;
    }

    internal static string TrimRoomName(string value) {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        var clean = new StringBuilder();
        foreach (var c in value.Trim()) {
            if (char.IsControl(c)) continue;
            clean.Append(c);
            if (clean.Length >= 32) break;
        }
        return clean.ToString();
    }

    internal static string BridgeSecret(Guid session, string password) {
        using (var sha = SHA256.Create()) {
            var input = Encoding.UTF8.GetBytes(session.ToString("N") + "|" + SteamBridgeProtocol.TrimPassword(password));
            return BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "");
        }
    }
    internal static string ConnectString(ulong lobby) => "+connect_lobby " + lobby.ToString(CultureInfo.InvariantCulture);
    internal static bool TryCommand(string command, out ulong lobby) => TryArguments(
        command != null && command.Length <= 1024 ? command.Split(new[] {' ', '\t', '\r', '\n'},
            StringSplitOptions.RemoveEmptyEntries) : null, out lobby);

    internal static bool TryArguments(string[] args, out ulong lobby) {
        lobby = 0; var found = false;
        if (args == null || args.Length > 128) return false;
        for (var i = 0; i < args.Length; i++) {
            if (args[i] != "+connect_lobby") continue;
            if (found || ++i >= args.Length || !TryId(args[i], out lobby)) { lobby = 0; return false; }
            found = true;
        }
        return found;
    }

    internal static bool ValidMetadata(string marker, string protocol, string version, string host,
        string session, string ready, string expectedVersion, ulong actualOwner, out Guid nonce) {
        nonce = Guid.Empty;
        return marker == Marker && protocol == Protocol && version == expectedVersion && ready == "1" &&
            TryId(host, out var id) && id == actualOwner &&
            Guid.TryParseExact(session, "N", out nonce) && nonce != Guid.Empty;
    }
}

// A pending native CallResult is kept alive until it completes, even after a
// cancellation. Old results clean up their own lobby instead of reviving it.
internal sealed class SteamOperationEpoch {
    private int generation;
    internal int Begin() => ++generation;
    internal void Cancel() => ++generation;
    internal bool IsCurrent(int attempt) => attempt == generation;
}
