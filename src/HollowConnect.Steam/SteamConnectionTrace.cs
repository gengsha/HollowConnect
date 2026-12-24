using System;
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Hkmp.Logging;

namespace HollowConnect.Steam;

// Both ends know the public lobby and guest IDs. Never use the session
// secret, invitation, password or user-provided text to construct log tags.
internal sealed class SteamConnectionTrace {
    private static int sequence;
    private readonly Stopwatch elapsed = Stopwatch.StartNew();
    internal readonly string Label;

    internal SteamConnectionTrace(ulong lobby, ulong guest, bool host) {
        Label = $"role={(host ? "host" : "guest")} pair={Pair(lobby, guest)} attempt={Interlocked.Increment(ref sequence)}";
    }

    internal static string Pair(ulong lobby, ulong guest) {
        if (lobby == 0 || guest == 0) return "unknown";
        try {
            using var hash = SHA256.Create();
            var input = string.Format(CultureInfo.InvariantCulture, "hc-log:{0}:{1}", lobby, guest);
            return BitConverter.ToString(hash.ComputeHash(Encoding.ASCII.GetBytes(input)), 0, 6).Replace("-", "");
        } catch (CryptographicException) { return "unknown"; }
    }

    // End-debug is arbitrary remote text. Keep a bounded classification only.
    internal static string Category(string text) {
        if (string.IsNullOrEmpty(text)) return "none";
        bool Has(string part) => text.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;
        if (Has("Lobby membership ended")) return "member-lost";
        if (Has("Lobby membership not confirmed")) return "member-unconfirmed";
        if (Has("Room unavailable")) return "unavailable";
        if (Has("Room full")) return "full";
        if (Has("Room ended")) return "room-ended";
        if (Has("timeout") || Has("timed out")) return "timeout";
        if (Has("relay") || Has("SDR")) return "relay";
        if (Has("route")) return "route";
        if (Has("certificate") || Has("authentication")) return "auth";
        if (Has("handshake")) return "handshake";
        return "other";
    }

    internal void Write(string detail) => Log($"{Label} ms={elapsed.ElapsedMilliseconds} {detail}");

    internal static void Log(string detail) {
        try { Logger.Info($"SteamTrace utc={DateTime.UtcNow:O} {detail}"); }
        catch (Exception) { /* Diagnostics must not prevent a native close or leave. */ }
    }
}
