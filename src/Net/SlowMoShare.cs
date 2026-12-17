// Shared slow motion (2 Dec 2026): when any player's game slows down (Dead Eye, the weapon wheel...), every
// player's game slows to the same pace, so nobody's world runs ahead of the others'. The game side is
// src/Mod/SlowMo.cs; this is the part that needs no game: the notice text, partners' paces, and spotting
// slow motion in our own frame times. Sent as NoticeKind.SlowMo "<scale>" (invariant, 0.10..1; 1 = over).
using System;
using System.Collections.Generic;
using System.Globalization;

namespace RDR2Coop.Net
{
    public sealed class SlowMoShare
    {
        public const int ExpireMs = 1500;   // a partner's slow motion lapses without a refresh: nobody stays stuck slow
        public const int ResendMs = 300;
        public const float Min = 0.1f;

        public void Clear() => _partners.Clear();

        // The pause menu stops our game's ticks, so the tick never sees it open (0 "we paused" lines in 876 players'
        // logs, 10 Dec; #114). A pause key pressed in the last tick, then no tick for StallMs: the menu is open.
        // Environment.TickCount values (they wrap: differences only). pressAt 0 = no press.
        public const int StallMs = 600, PressSlackMs = 250;
        public static bool PauseStalled(int pressAt, int lastTickAt, int nowTick) =>
            pressAt != 0 && lastTickAt - pressAt >= 0 && lastTickAt - pressAt <= PressSlackMs && nowTick - lastTickAt >= StallMs;
        readonly Dictionary<byte, KeyValuePair<float, long>> _partners = new Dictionary<byte, KeyValuePair<float, long>>();

        public static string Format(float scale) => Math.Max(Min, Math.Min(1f, scale)).ToString("0.00", CultureInfo.InvariantCulture);

        public static bool TryParse(string text, out float scale)
        {
            scale = 1f;
            var first = (text ?? "").Split(' ')[0];   // fields a newer version adds are left for it
            if (!float.TryParse(first, NumberStyles.Float, CultureInfo.InvariantCulture, out var s) || float.IsNaN(s) || float.IsInfinity(s) || s <= 0f) return false;
            scale = Math.Max(Min, Math.Min(1f, s));
            return true;
        }

        public void OnNotice(byte from, string text, long now)
        {
            if (!TryParse(text, out var s)) return;
            if (s >= 1f) _partners.Remove(from); else _partners[from] = new KeyValuePair<float, long>(s, now);
        }

        // The slowest fresh partner's pace (and who), 1 / 0 when nobody is slow.
        public float Target(long now, out byte who)
        {
            float t = 1f; who = 0;
            foreach (var p in _partners)
                if (now - p.Value.Value <= ExpireMs && p.Value.Key < t) { t = p.Value.Key; who = p.Key; }
            return t;
        }
    }

    // A seat in the relay roster is not proof of a running game. Only game-side ticks send this notice.
    // The existing relay forwards SlowMo notices unchanged, including on servers without this preview.
    internal sealed class RealtimeRoom
    {
        internal const string GameClientNotice = "tempo-game-client-v1";
        internal const int AnnounceMs = 1000;
        readonly HashSet<byte> _seen = new HashSet<byte>();

        internal void Observe(byte id, byte localId, IList<RosterEntry> roster)
        {
            if (id == 0 || id == localId) return;
            foreach (var member in roster)
                if (member.Id == id) { _seen.Add(id); return; }
        }

        internal void KeepRoster(IList<RosterEntry> roster)
        {
            var gone = new List<byte>();
            foreach (var participant in _seen)
            {
                bool present = false;
                foreach (var member in roster)
                    if (member.Id == participant) { present = true; break; }
                if (!present) gone.Add(participant);
            }
            foreach (var id in gone) _seen.Remove(id);
        }

        internal bool HasGamePeer(bool connected, byte localId, IList<RosterEntry> roster)
        {
            if (!connected) return false;
            foreach (var member in roster)
                if (member.Id != 0 && member.Id != localId && _seen.Contains(member.Id))
                    return true;
            return false;
        }

        internal void Clear() => _seen.Clear();
    }

    // Our own slow motion, from the game's frame time against the real one. A frame that took long (a hitch: the
    // game caps its own step), and a frozen game (map, pause: x0), say nothing; only several slow frames in a row count.
    public sealed class SlowDetector
    {
        public const float SlowBelow = 0.8f, FrozenBelow = 0.05f, MaxRealStep = 0.05f;
        public const int Frames = 4;
        int _run;
        float _avg = 1f;

        public float Frame(float real, float game)
        {
            if (real > 0.0005f && real <= MaxRealStep)
            {
                float r = game / real;
                if (r < FrozenBelow) { }
                else if (r < SlowBelow) { _avg = _run == 0 ? r : _avg * 0.8f + r * 0.2f; _run++; }
                else _run = 0;
            }
            return _run >= Frames ? Math.Max(SlowMoShare.Min, _avg) : 1f;
        }

        public void Reset() => _run = 0;
    }

    // Measure the ability's own pace after its activation transition. Hitches and frozen frames are inconclusive.
    internal sealed class AbilityPaceProbe
    {
        internal enum Result { Sampling, Normal, Slow }
        readonly SlowDetector _slow = new SlowDetector();
        int _normal;

        internal Result Sample(float real, float game)
        {
            float ratio = game / real;
            if (!(real > .0005f && real <= SlowDetector.MaxRealStep && ratio >= SlowDetector.FrozenBelow && ratio <= 2f))
            {
                _slow.Reset();
                _normal = 0;
                return Result.Sampling;
            }
            if (_slow.Frame(real, game) < SlowDetector.SlowBelow) return Result.Slow;
            _normal = ratio >= .9f ? _normal + 1 : 0;
            return _normal >= 12 ? Result.Normal : Result.Sampling;
        }

        internal void Reset()
        {
            _slow.Reset();
            _normal = 0;
        }
    }
}
