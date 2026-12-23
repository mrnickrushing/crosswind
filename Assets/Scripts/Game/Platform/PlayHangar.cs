using System;
using System.Collections.Generic;
using System.Text;
using Crosswind.Core;
using UnityEngine;

namespace Crosswind.Game
{
    /// <summary>
    /// Google Play Games on Android: the Play Games sign-in (v2 signs a returning player in by itself at launch;
    /// Settings has a SIGN IN row for the rest), one saved game in the player's own Google account (the "hangar" slot:
    /// a few named values, the way iCloud's key-value store holds the save on iPhone, see <see cref="CloudSave"/>),
    /// and the requests <see cref="GameCenter"/> sends to Play's leaderboards and achievements.
    /// <para>The slot is read after sign-in, every time the app comes back to the front (after the player has been
    /// looked up again: they may have switched Google accounts) and a minute after a read that failed. Writes go out
    /// one at a time and never over a copy another device wrote since this one last looked: then nothing is written,
    /// the newer copy is taken in and <see cref="Changed"/> fires. A different player drops everything known of the
    /// last one. Elsewhere than on an Android device every call does nothing. Java side:
    /// Plugins/Android/CrosswindPlayGames.java (its answers are messages to this object).</para>
    /// </summary>
    public sealed class PlayHangar : MonoBehaviour
    {
        const string Receiver = "PlayHangar", Slot = "crosswind", Bridge = "com.rushingtech.crosswind.CrosswindPlayGames";
        const float NoAnswer = 30f;     // a request unanswered this long counts as failed
        const float SheetWait = 300f;   // Play's own sign-in sheet gets longer
        const float Retry = 60f;        // a failed read or write is tried again after this

        static PlayHangar _host;
        static readonly Dictionary<string, string> Values = new Dictionary<string, string>();
        static readonly CloudFiling Filing = new CloudFiling();
        static string _seen;                // the slot as last read or written (base64); null = not read for this player
        static bool _unsent, _overrule;
        static bool _unreadable;            // the slot holds something that isn't a Crosswind slot: never written over
        static string _label = "";
        static float _askedAt = -1, _readAt = -1, _writeAt = -1, _lastRead = -1, _lastWrite = -1;
        static Action<bool> _sheet;         // the SIGN IN row's callback while Play's sheet is up
        static int _tickets;
        static string _authTicket = "", _readTicket = "";

        public static bool Supported { get { return Application.platform == RuntimePlatform.Android; } }
        public static bool SignedIn { get; private set; }
        /// <summary>Play Games' id for the signed-in player ("" when signed out).</summary>
        public static string PlayerId { get; private set; } = "";
        public static string PlayerName { get; private set; } = "";
        /// <summary>The player is being looked up (at launch, on the SIGN IN row, after coming back to the front): until
        /// the answer nothing is read, written or posted, so nothing can go to the wrong account.</summary>
        public static bool Checking { get { return _askedAt >= 0; } }
        /// <summary>Signed in, settled and safe to post scores and achievements under <see cref="PlayerId"/>.</summary>
        public static bool Seated { get { return SignedIn && !Checking && PlayerId.Length > 0; } }
        /// <summary>The slot has been read for the signed-in player: only now can it be looked at or written.</summary>
        public static string SlotRevision { get { return _seen; } }
        public static bool Ready { get { return Seated && _seen != null && !_unreadable; } }
        /// <summary>The player's saved game could not be understood (damaged, or from a newer game): it is left alone.</summary>
        public static bool Unreadable { get { return Seated && _unreadable; } }
        /// <summary>A write is on its way or waiting to go.</summary>
        public static bool Writing { get { return _unsent || Busy(ref _writeAt); } }

        /// <summary>Signed in or out, another player, or the slot was read and differs from what was known.</summary>
        public static event Action Changed;
        /// <summary>Play Games confirmed a write: the newest saved-at it carried (<see cref="Send"/>'s tag).</summary>
        public static event Action<double> Landed;
        /// <summary>A score or achievement came back: its ticket and whether Play took it.</summary>
        public static event Action<string, bool> Posted;

        static string NextTicket() { return (++_tickets).ToString(System.Globalization.CultureInfo.InvariantCulture); }

        /// <summary>At launch: starts Play Games and finds out who is signed in.</summary>
        public static void Begin()
        {
            if (!Supported || _host != null) return;
            Host();
            Ask();
        }

        static void Host()
        {
            if (_host != null) return;
            var go = new GameObject(Receiver);
            DontDestroyOnLoad(go);
            _host = go.AddComponent<PlayHangar>();
        }

        static void Ask()
        {
            _askedAt = Time.unscaledTime;
            _authTicket = NextTicket();
            if (!Call("connect", Receiver, _authTicket)) { _authTicket = ""; _askedAt = -1; }
        }

        /// <summary>The SIGN IN row: Play's own sign-in sheet.</summary>
        public static void SignIn(Action<bool> done)
        {
            if (!Supported) { if (done != null) done(false); return; }
            Host();
            var before = _sheet; _sheet = null;
            if (before != null) before(false);
            _sheet = done;
            _askedAt = Time.unscaledTime;
            _authTicket = NextTicket();
            if (!Call("signIn", _authTicket)) { _authTicket = ""; _askedAt = -1; Answer(false); }
        }

        /// <summary>The app is back in front: the player is looked up again (and, signed in, the slot read again).</summary>
        public static void Resume()
        {
            if (_host == null || Checking) return;
            Ask();
        }

        void Update()
        {
            float now = Time.unscaledTime;
            if (_askedAt >= 0 && now - _askedAt > (_sheet != null ? SheetWait : NoAnswer))
            {
                // No answer: what it was for is over; the question is asked again (never under the old answer).
                _authTicket = ""; _askedAt = -1;
                Answer(false);
                Ask();
                return;
            }
            if (!Seated) return;
            if (_seen == null && !Busy(ref _readAt) && !Busy(ref _writeAt) && (_lastRead < 0 || now - _lastRead > Retry)) Read();
            else if (_unsent && _seen != null && now - _lastWrite > Retry) Flush();
        }

        // ---- the slot ----

        public static string Peek(string name)
        {
            string v;
            return Ready && Values.TryGetValue(name, out v) ? v : null;
        }

        public static void Put(string name, string value)
        {
            if (!Ready) return;
            string had;
            if (Values.TryGetValue(name, out had) && had == value) return;
            Values[name] = value;
            _unsent = true;
        }

        public static void Drop(string name)
        {
            if (Ready && Values.Remove(name)) _unsent = true;
        }

        /// <summary>Sends what <see cref="Put"/> and <see cref="Drop"/> changed. <paramref name="label"/> is what Play
        /// Games shows beside the saved game; <paramref name="overrule"/> writes even over another device's copy;
        /// <paramref name="tag"/> (a saved-at) comes back through <see cref="Landed"/> once the write is confirmed.</summary>
        public static void Send(string label, bool overrule, double tag)
        {
            if (!Ready) return;
            _label = label ?? "";
            // An overruling write (an erase) always goes out, even when it changes nothing here, so it is confirmed.
            if (overrule) { _overrule = true; _unsent = true; }
            if (tag > 0) Filing.File(tag);
            Flush();
        }

        static bool Busy(ref float since)
        {
            if (since < 0) return false;
            if (Time.unscaledTime - since < NoAnswer) return true;
            since = -1;
            return false;
        }

        static void Read()
        {
            if (!Seated || Busy(ref _readAt) || Busy(ref _writeAt)) return;
            _readAt = _lastRead = Time.unscaledTime;
            _readTicket = NextTicket();
            if (!Call("read", Slot, _readTicket)) { _readAt = -1; _readTicket = ""; }
        }

        static void Flush()
        {
            if (!_unsent || !Ready || Busy(ref _writeAt) || Busy(ref _readAt)) return;
            _readTicket = "";       // a read given up on: if its answer comes after all, it is older than this write
            string body;
            try { body = Encode(CloudSlot.Write(Values)); }
            catch (Exception e) { Debug.LogWarning("[PlayHangar] slot not written: " + e.Message); _unsent = false; return; }
            int id = Filing.Depart();
            _unsent = false;
            _writeAt = _lastWrite = Time.unscaledTime;
            // _overrule stays until a write lands or is turned back: a failed erase is retried as an erase.
            if (!Call("write", Slot, body, _seen, _overrule, _label, id)) { _unsent = true; _writeAt = -1; Filing.Missed(id); }
        }

        /// <summary>Takes in the slot as it is in the player's account.</summary>
        static void Take(string data)
        {
            data = data ?? "";
            if (_seen == data) return;
            _seen = data;
            _unreadable = false;
            try { CloudSlot.Read(Decode(data), Values); }
            catch (Exception e)
            {
                // Never treated as empty: an empty slot may be written, this one is not (nothing is offered either).
                Values.Clear(); _unreadable = true; _unsent = _overrule = false; Filing.Clear();
                Debug.LogWarning("[PlayHangar] saved game unreadable, left alone: " + e.Message);
            }
            if (Changed != null) Changed();
        }

        // Everything known of the player's slot goes; answers still owed for it are dropped when they come.
        static void Forget()
        {
            _readTicket = "";
            _readAt = _writeAt = _lastRead = -1;
            _seen = null;
            _unreadable = false;
            Values.Clear();
            _unsent = _overrule = false;
            Filing.Clear();
        }

        static void Answer(bool ok)
        {
            var done = _sheet;
            _sheet = null;
            if (done != null) done(ok);
        }

        // "tag\nrest": true (and the awaited tag used up) only for the answer being waited for.
        static bool Awaited(string message, ref string awaited, out string rest)
        {
            message = message ?? "";
            int cut = message.IndexOf('\n');
            string tag = cut < 0 ? message : message.Substring(0, cut);
            rest = cut < 0 ? "" : message.Substring(cut + 1);
            if (awaited.Length == 0 || tag != awaited) return false;
            awaited = "";
            return true;
        }

        // ---- answers from CrosswindPlayGames.java (UnitySendMessage, main thread) ----

        void OnPilot(string message)
        {
            string who;
            if (!Awaited(message, ref _authTicket, out who)) return;
            _askedAt = -1;
            var parts = who.Split('\n');
            string id = parts[0], before = PlayerId;
            if (id.Length == 0) { NotSignedIn("no player id"); return; }
            bool other = before != id;
            if (other) Forget();        // a different player: nothing of the last one's slot carries over
            bool was = SignedIn;
            PlayerId = id;
            PlayerName = parts.Length > 1 ? parts[1] : "";
            SignedIn = true;
            Answer(true);
            if ((!was || other) && Changed != null) Changed();
            Read();
        }

        void OnNoPilot(string message)
        {
            string why;
            if (!Awaited(message, ref _authTicket, out why)) return;
            _askedAt = -1;
            NotSignedIn(why);
        }

        static void NotSignedIn(string why)
        {
            if (!string.IsNullOrEmpty(why)) Debug.Log("[PlayHangar] not signed in: " + why);
            bool was = SignedIn;
            Forget();
            SignedIn = false;
            PlayerId = "";
            PlayerName = "";
            Answer(false);
            if (was && Changed != null) Changed();
        }

        void OnSlotRead(string message)
        {
            string data;
            if (!Awaited(message, ref _readTicket, out data)) return;
            _readAt = -1;
            // A change of ours waiting to go: the write itself checks the slot is still what we last saw.
            if (_unsent && _seen != null) { Flush(); return; }
            Take(data);
        }

        void OnSlotUnread(string message)
        {
            string why;
            if (!Awaited(message, ref _readTicket, out why)) return;
            _readAt = -1;
            Debug.LogWarning("[PlayHangar] saved game not read: " + why);
        }

        // Write answers carry the write's number; one for a write given up on (superseded) is ignored.
        void OnSlotWritten(string message)
        {
            string data; int id = CloudFiling.Split(message, out data);
            if (!Filing.Awaited(id)) return;
            _writeAt = -1;
            _seen = data;
            _overrule = false;
            double tag = Filing.Landed(id);
            if (tag > 0 && Landed != null) Landed(tag);
            if (Changed != null) Changed();
            if (_unsent) Flush();
        }

        void OnSlotMoved(string message)
        {
            string data; int id = CloudFiling.Split(message, out data);
            if (!Filing.Awaited(id)) return;
            _writeAt = -1;
            _unsent = false; _overrule = false;   // ours was not written: another device's copy is newer
            Filing.TurnedBack(id);
            _seen = null;                         // whatever we held is replaced by what is there
            Take(data);                           // and CloudSave asks the player which airport to keep
        }

        void OnSlotUnwritten(string message)
        {
            string why; int id = CloudFiling.Split(message, out why);
            if (!Filing.Awaited(id)) return;
            _writeAt = -1;
            _unsent = true;                       // tried again (Update), or with the next save
            Filing.Missed(id);
            Debug.LogWarning("[PlayHangar] saved game not written: " + why);
        }

        void OnPosted(string message)
        {
            message = message ?? "";
            int cut = message.IndexOf('\n');
            string ticket = cut < 0 ? message : message.Substring(0, cut);
            bool ok = cut >= 0 && message.Substring(cut + 1) == "1";
            if (Posted != null) Posted(ticket, ok);
        }

        // ---- leaderboards and achievements (GameCenter.cs) ----

        /// <summary>Posts a score (Play leaderboard id); false if nothing went out.</summary>
        public static bool PostScore(string board, long value, string ticket) { return Seated && Call("postScore", board, value, ticket); }

        /// <summary>Unlocks an achievement (Play id); false if nothing went out.</summary>
        public static bool Unlock(string achievement, string ticket) { return Seated && Call("unlock", achievement, ticket); }

        public static void ShowBoards() { if (Seated) Call("showBoards"); }
        public static void ShowAchievements() { if (Seated) Call("showAchievements"); }

        static string Encode(string text) { return string.IsNullOrEmpty(text) ? "" : Convert.ToBase64String(Encoding.UTF8.GetBytes(text)); }
        static string Decode(string data) { return string.IsNullOrEmpty(data) ? "" : Encoding.UTF8.GetString(Convert.FromBase64String(data)); }

#if UNITY_ANDROID && !UNITY_EDITOR
        static bool Call(string method, params object[] args)
        {
            try { using (var c = new AndroidJavaClass(Bridge)) c.CallStatic(method, args); return true; }
            catch (Exception e) { Debug.LogWarning("[PlayHangar] " + method + ": " + e.Message); return false; }
        }
#else
        static bool Call(string method, params object[] args) { return false; }
#endif
    }
}
