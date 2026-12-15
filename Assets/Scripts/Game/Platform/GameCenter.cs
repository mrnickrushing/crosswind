using System;
using System.Collections.Generic;
using Crosswind.Core;
using UnityEngine;
using UnityEngine.SocialPlatforms;
#if UNITY_IOS
using UnityEngine.SocialPlatforms.GameCenter;
#endif

namespace Crosswind.Game
{
    /// <summary>
    /// Apple's Game Center: three leaderboards and the game's achievements, mirrored. The player signs in with their
    /// own Game Center account (iOS asks once); nothing goes through our servers. Ids must match the ones created in
    /// App Store Connect by Tools/appstore/gamecenter.py: leaderboards <c>crosswind.board.*</c>, achievements
    /// <c>crosswind.ach.&lt;achievement id&gt;</c>. Does nothing in the Editor.
    /// <para>On Android the same boards and achievements are in Google Play Games (made to match: ids in
    /// <see cref="PlayGamesIds"/>) and go out through <see cref="PlayHangar"/> once the player is signed in there.
    /// One request per board or achievement is out at a time (no answer in 30 s counts as refused), and what Play
    /// confirmed is remembered per Play player, so another Google account on the same phone gets its own.</para>
    /// </summary>
    public static class GameCenter
    {
        public const string Flights = "crosswind.board.flights", Wings = "crosswind.board.wings", TopDays = "crosswind.board.topdays";
        public const string AchievementPrefix = "crosswind.ach.";
        const string SentKey = "gc.sent";

        static bool Device { get { return Application.platform == RuntimePlatform.IPhonePlayer; } }
        static bool Play { get { return PlayHangar.Supported; } }
        public static bool SignedIn { get { return Device ? Social.localUser.authenticated : Play && PlayHangar.Seated; } }
        /// <summary>Why the boards can't be opened, or null.</summary>
        public static string Blocked
        {
            get
            {
                if (Play) return SignedIn ? null : PlayHangar.Checking ? "Connecting to Google Play Games" : "Sign in to Google Play Games first";
                return !Device ? "On iPhone and iPad" : SignedIn ? null : "Sign in to Game Center in Settings";
            }
        }

        static readonly Dictionary<string, long> _scores = new Dictionary<string, long>();
        static HashSet<string> _sent;
        static float _next;

        /// <summary>Call once at launch: iOS signs the player in quietly, or shows its own sheet the first time.</summary>
        public static void Start()
        {
            if (!Device) return;
#if UNITY_IOS
            GameCenterPlatform.ShowDefaultAchievementCompletionBanner(true);
#endif
            Social.localUser.Authenticate(ok => { _next = 0; });
        }

        /// <summary>Sends what changed since last time (call often; it looks at most every 20 seconds).</summary>
        public static void Sync(Sim s)
        {
            if (Play) { PlaySync(s); return; }
            if (s == null || !SignedIn || Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 20;
            Score(Flights, s.State.flightsHandled);
            Score(Wings, s.State.wings);
            Score(TopDays, s.State.daysAtA);
            if (_sent == null) _sent = new HashSet<string>(PlayerPrefs.GetString(SentKey, "").Split(new[] { ',' }, System.StringSplitOptions.RemoveEmptyEntries));
            foreach (var a in Sim.Achievements)
            {
                if (_sent.Contains(a.Id) || !s.AchievementDone(a)) continue;
                var id = a.Id;
                _sent.Add(id);          // not asked again this session; kept for good once Game Center has it
                Social.ReportProgress(AchievementPrefix + id, 100.0, ok =>
                {
                    if (!ok) { _sent.Remove(id); return; }
                    PlayerPrefs.SetString(SentKey, string.Join(",", _sent));
                });
            }
        }

        static void Score(string board, long value)
        {
            long had;
            if (value <= 0 || (_scores.TryGetValue(board, out had) && had >= value)) return;
            _scores[board] = value;
            Social.ReportScore(value, board, ok => { if (!ok) _scores.Remove(board); });
        }

        public static void ShowBoards() { if (!SignedIn) return; if (Play) PlayHangar.ShowBoards(); else Social.ShowLeaderboardUI(); }
        public static void ShowAchievements() { if (!SignedIn) return; if (Play) PlayHangar.ShowAchievements(); else Social.ShowAchievementsUI(); }

        /// <summary>Erase everything: this device forgets what it sent (Game Center keeps the player's own record).</summary>
        public static void Forget()
        {
            PlayerPrefs.DeleteKey(SentKey); _sent = null; _scores.Clear();
            if (Play && PlayHangar.PlayerId.Length > 0) PlayerPrefs.DeleteKey(PlaySentKey(PlayHangar.PlayerId));
            _playFor = null; _playSent = null; Ground();
        }

        // ---- Google Play Games (Android) ----

        /// <summary>A request out to Play Games: what it is for (one at a time each), when it left, and its answer's handler.</summary>
        sealed class Flight { public string What; public float At; public Action<bool> Done; }
        static readonly Dictionary<string, Flight> _aloft = new Dictionary<string, Flight>();
        static int _flightNo;
        static bool _listening;
        static string _playFor;             // the Play player _playSent and _scores belong to
        static HashSet<string> _playSent;   // achievements confirmed or on their way for _playFor

        static string PlaySentKey(string player) { return SentKey + ".play." + Hash(player); }

        static string Hash(string s)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
            {
                var b = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(s ?? ""));
                var t = new System.Text.StringBuilder();
                for (int i = 0; i < 10; i++) t.Append(b[i].ToString("x2"));
                return t.ToString();
            }
        }

        static void Listen()
        {
            if (_listening) return;
            _listening = true;
            PlayHangar.Posted += (ticket, ok) =>
            {
                Flight f;
                if (!_aloft.TryGetValue(ticket, out f)) return;     // given up on, or for a player who has gone
                _aloft.Remove(ticket);
                f.Done(ok);
            };
            PlayHangar.Changed += () => _next = 0;
        }

        // Every request still out is counted as refused (each handler only undoes its own bookkeeping).
        static void Ground()
        {
            var all = new List<Flight>(_aloft.Values);
            _aloft.Clear();
            foreach (var f in all) f.Done(false);
        }

        static bool Dispatch(string what, Action<bool> done, Func<string, bool> send)
        {
            foreach (var f in _aloft.Values) if (f.What == what) return false;
            string ticket = "gc" + (++_flightNo).ToString(System.Globalization.CultureInfo.InvariantCulture);
            _aloft[ticket] = new Flight { What = what, At = Time.unscaledTime, Done = done };
            if (send(ticket)) return true;
            _aloft.Remove(ticket);
            return false;
        }

        static void PlaySync(Sim s)
        {
            Listen();
            List<string> late = null;
            foreach (var kv in _aloft) if (Time.unscaledTime - kv.Value.At > 30f) (late ?? (late = new List<string>())).Add(kv.Key);
            if (late != null) foreach (var t in late) { var f = _aloft[t]; _aloft.Remove(t); f.Done(false); }

            if (s == null || !SignedIn || Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 20;
            string player = PlayHangar.PlayerId;
            if (player != _playFor) { Ground(); _playFor = player; _playSent = null; _scores.Clear(); }
            PlayScore(Flights, s.State.flightsHandled);
            PlayScore(Wings, s.State.wings);
            PlayScore(TopDays, s.State.daysAtA);

            string key = PlaySentKey(player);
            if (_playSent == null) _playSent = new HashSet<string>(PlayerPrefs.GetString(key, "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries));
            var sent = _playSent;
            foreach (var a in Sim.Achievements)
            {
                string playId;
                if (sent.Contains(a.Id) || !s.AchievementDone(a) || !PlayGamesIds.Achievements.TryGetValue(a.Id, out playId)) continue;
                string id = a.Id;
                sent.Add(id);       // on its way; forgotten again if Play refuses it
                if (!Dispatch("ach:" + id, ok =>
                {
                    if (!ok) { sent.Remove(id); return; }
                    // Only what Play confirmed is written down, under the player it was sent for.
                    var kept = new HashSet<string>(PlayerPrefs.GetString(key, "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries));
                    if (kept.Add(id)) { PlayerPrefs.SetString(key, string.Join(",", kept)); PlayerPrefs.Save(); }
                }, t => PlayHangar.Unlock(playId, t))) sent.Remove(id);
            }
        }

        static void PlayScore(string board, long value)
        {
            long had;
            string playId;
            if (value <= 0 || (_scores.TryGetValue(board, out had) && had >= value) || !PlayGamesIds.Boards.TryGetValue(board, out playId)) return;
            _scores[board] = value;
            var scores = _scores;
            string player = _playFor;
            if (!Dispatch("board:" + board, ok =>
            {
                long now;
                if (!ok && player == _playFor && scores.TryGetValue(board, out now) && now == value) scores.Remove(board);
            }, t => PlayHangar.PostScore(playId, value, t))) _scores.Remove(board);
        }
    }
}
