using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using Crosswind.Core;
using UnityEngine;

namespace Crosswind.Game
{
    /// <summary>
    /// The save in the player's own iCloud (key-value storage, no server of ours): written beside the local file
    /// at most once a minute and when the game goes to the background, read at launch. A new phone continues the
    /// airport at once; a newer save from another device is offered, never forced (<see cref="CloudRules"/>).
    /// Only on an iPhone signed in to iCloud; elsewhere every call does nothing.
    /// <para>On Android the same save and meta live in the player's Google Play Games saved game
    /// (<see cref="PlayHangar"/>), which is read over the network a moment after launch and answers writes later:
    /// a game begun before it was seen (<see cref="Unseen"/>), or last synced with another Google account, never
    /// replaces it (the player is asked), and a write only counts as this device's newest sync once Play confirms it.</para>
    /// </summary>
    public static class CloudSave
    {
        const string SaveKey = "crosswind.save", MetaKey = "crosswind.meta", SeenPref = "cloud.seen", PushedPref = "cloud.pushed";
        // Android only: a game begun before the Play Games copy was seen; the Play player this device last synced
        // with; an erase owed to that player's copy (when it was asked for, and for whom).
        const string UnseenPref = "cloud.unseen", PilotPref = "cloud.pilot", ErasePref = "cloud.erase", EraseForPref = "cloud.erase.for";
        const float Every = 60f;
        static float _next;

#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] static extern bool CWCloudAvailable();
        [DllImport("__Internal")] static extern void CWCloudSet(string key, string value);
        [DllImport("__Internal")] static extern string CWCloudGet(string key);
        [DllImport("__Internal")] static extern void CWCloudRemove(string key);
        [DllImport("__Internal")] static extern void CWCloudSync();
        public static bool Available { get { try { return CWCloudAvailable(); } catch (Exception) { return false; } } }
#elif UNITY_ANDROID && !UNITY_EDITOR
        static void CWCloudSet(string key, string value) { PlayHangar.Put(key, value); }
        static string CWCloudGet(string key) { return PlayHangar.Peek(key); }
        static void CWCloudRemove(string key) { PlayHangar.Drop(key); }
        static void CWCloudSync() { }
        public static bool Available { get { return PlayHangar.Ready; } }
        static CloudSave() { PlayHangar.Changed += Recheck; PlayHangar.Landed += Confirmed; }
#else
        static bool CWCloudAvailable() { return false; }
        static void CWCloudSet(string key, string value) { }
        static string CWCloudGet(string key) { return null; }
        static void CWCloudRemove(string key) { }
        static void CWCloudSync() { }
        public static bool Available { get { return false; } }
#endif

        /// <summary>This device, as the meta names it.</summary>
        public static string Me { get { return SystemInfo.deviceUniqueIdentifier; } }

        /// <summary>Saved-at of the newest iCloud save this device took, kept over or wrote itself.</summary>
        public static double Seen
        {
            get { double v; return double.TryParse(PlayerPrefs.GetString(SeenPref, "0"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) ? v : 0; }
            set { PlayerPrefs.SetString(SeenPref, value.ToString("R", System.Globalization.CultureInfo.InvariantCulture)); PlayerPrefs.Save(); }
        }

        // ---- iPhone: the copies this device wrote, took or was kept over (their whole meta line)
        const string KnownPref = "cw_cloud_known";
        static List<string> Known { get { return new List<string>(PlayerPrefs.GetString(KnownPref, "").Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries)); } }

        public static void Know(CloudMeta m)
        {
            if (Play || m == null) return;
            var all = Known; all.Remove(m.ToString()); all.Add(m.ToString());
            while (all.Count > 40) all.RemoveAt(0);
            PlayerPrefs.SetString(KnownPref, string.Join("\n", all)); PlayerPrefs.Save();
        }

        /// <summary>What to do with the iCloud copy. The first time after an update nothing is noted yet: the copy last synced here is.</summary>
        public static CloudStep AtLaunch(bool haveLocal, CloudMeta meta)
        {
            if (meta != null && !PlayerPrefs.HasKey(KnownPref) && Seen > 0 && Math.Abs(meta.SavedAt - Seen) <= 1) Know(meta);
            return CloudRules.Decide(haveLocal, meta, Me, Seen, false, Known);
        }

        /// <summary>Real time of this device's last upload (0 = never), for Settings.</summary>
        public static double LastPushed
        {
            get { double v; return double.TryParse(PlayerPrefs.GetString(PushedPref, "0"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) ? v : 0; }
        }

        /// <summary>Raised when a newer save from another device turns up mid-game (the HUD asks what to do).</summary>
        public static event Action<CloudMeta> NewerElsewhere;

        public static CloudMeta Meta()
        {
            if (!Available || ErasePending) return null;      // a copy being erased is never taken or offered
            return CloudMeta.Parse(CWCloudGet(MetaKey));
        }

        /// <summary>The save in iCloud, or null (none, unreadable, or no iCloud). Call at launch.</summary>
        public static GameState Fetch()
        {
            if (!Available || ErasePending) return null;
            try
            {
                CWCloudSync();
                var packed = CWCloudGet(SaveKey);
                if (string.IsNullOrEmpty(packed)) return null;
                string json = Unpack(packed);
                var s = JsonUtility.FromJson<GameState>(json);
                // The same test a local copy must pass: a save written by a newer version of the game on another
                // device (or a damaged one) is left alone in iCloud, never adopted, offered or written over.
                string problem = GameState.SaveProblem(json, s, SaveSystem.Now);
                if (problem != null) { Debug.LogWarning("iCloud save passed over: " + problem); return null; }
                return s;
            }
            catch (Exception e) { Debug.LogWarning("iCloud save unreadable: " + e.Message); return null; }
        }

        /// <summary>Writes the save to iCloud (at most once a minute unless <paramref name="now"/>), unless another
        /// device has saved since: then <see cref="NewerElsewhere"/> fires and nothing is written.</summary>
        public static void Push(GameState s, int stars, bool now = false)
        {
            if (!now && Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + Every;
            if (!Available || s == null) return;
            if (TryErase()) return;     // an erase still owed goes first; the next push lands on an empty slot
            try
            {
                CWCloudSync();
                var packed = CWCloudGet(SaveKey);
                if (!string.IsNullOrEmpty(packed))
                {
                    string json = Unpack(packed);
                    if (GameState.IsNewerSave(json, JsonUtility.FromJson<GameState>(json))) return;
                }
                var meta = Meta();
                if (Step(meta) == CloudStep.Offer) { Offer(meta); return; }
                CWCloudSet(SaveKey, Pack(JsonUtility.ToJson(s)));
                CWCloudSet(MetaKey, new CloudMeta { SavedAt = s.savedAt, Stars = stars, Device = Me }.ToString());
                // Play Games confirms a write later (Confirmed), or turns it back: only then does it count.
                if (Play) { Commit(stars + (stars == 1 ? " star" : " stars"), false, s.savedAt); return; }
                Seen = s.savedAt; Know(Meta());
                PlayerPrefs.SetString(PushedPref, s.savedAt.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
                PlayerPrefs.Save();
            }
            catch (Exception e) { Debug.LogWarning("iCloud save failed: " + e.Message); }
        }

        /// <summary>Removes the save from iCloud (Erase everything). On Android the Play Games copy of the player
        /// signed in now is emptied (remembered until Play confirms it); signed out, nothing in the cloud is touched
        /// and a copy found there later is offered, never overwritten by the new airport.</summary>
        public static void Erase()
        {
            if (Play)
            {
                PlayerPrefs.DeleteKey(PilotPref);
                if (PlayHangar.SignedIn && PlayHangar.PlayerId.Length > 0)
                {
                    PlayerPrefs.SetString(ErasePref, Math.Max(1, SaveSystem.Now).ToString("R", System.Globalization.CultureInfo.InvariantCulture));
                    PlayerPrefs.SetString(EraseForPref, PlayHangar.PlayerId);
                    PlayerPrefs.DeleteKey(UnseenPref);
                }
                else Unseen = true;
                PlayerPrefs.DeleteKey(SeenPref);
                PlayerPrefs.DeleteKey(PushedPref);
                PlayerPrefs.Save();
                TryErase();
                return;
            }
            if (Available) { CWCloudRemove(SaveKey); CWCloudRemove(MetaKey); }
            PlayerPrefs.DeleteKey(SeenPref);
            PlayerPrefs.DeleteKey(PushedPref);
            PlayerPrefs.DeleteKey(KnownPref);
        }

        /// <summary>The player chose between the two airports offered (or one was adopted): the cloud copy saved at
        /// <paramref name="savedAt"/> is now known to this device.</summary>
        public static void Settle(double savedAt)
        {
            Seen = savedAt;
            if (!Play) return;
            Unseen = false;
            PlayerPrefs.SetString(PilotPref, PlayHangar.PlayerId);
            PlayerPrefs.Save();
        }

        // ---- Android (Google Play Games) ----

        static bool Play { get { return Application.platform == RuntimePlatform.Android; } }
        public static bool OfferCurrent(string player, string revision)
        {
            return !Play || (Available && CloudRules.SameSlot(player, revision, PlayHangar.PlayerId, PlayHangar.SlotRevision));
        }

        /// <summary>Android: the game on screen was begun before the Play Games copy had been read. Until the player
        /// has taken that copy, kept this game over it, or it turned out to be empty, this game never replaces it.</summary>
        public static bool Unseen
        {
            get { return PlayerPrefs.GetInt(UnseenPref, 0) != 0; }
            set { if (value) PlayerPrefs.SetInt(UnseenPref, 1); else PlayerPrefs.DeleteKey(UnseenPref); PlayerPrefs.Save(); }
        }

        /// <summary>At launch on Android with no save on the device: a new game is being begun unseen.</summary>
        public static void BeganWithoutSave() { if (Play) Unseen = true; }

        static CloudStep Step(CloudMeta meta)
        {
            if (!Play) return AtLaunch(true, meta);
            if (meta == null) { if (Unseen) Unseen = false; return CloudStep.Upload; }   // nothing there to protect
            string pilot = PlayerPrefs.GetString(PilotPref, "");
            bool otherAccount = pilot.Length > 0 && pilot != PlayHangar.PlayerId;
            return CloudRules.Decide(true, meta, Me, Seen, Unseen || otherAccount);
        }

        static void Offer(CloudMeta meta)
        {
            NewerElsewhere?.Invoke(meta);
        }

        /// <summary>Android: the Play Games copy was read (after sign-in, on coming back, or when a write was turned
        /// back because another device saved first): if the player must choose, <see cref="NewerElsewhere"/> fires.</summary>
        public static void Recheck()
        {
            if (!Available) return;
            if (TryErase()) return;
            var meta = Meta();
            if (Step(meta) == CloudStep.Offer) Offer(meta);
        }

        static void Commit(string label, bool overrule, double tag) { if (Play) PlayHangar.Send(label, overrule, tag); }

        /// <summary>A write of this device's is in the Play Games copy: only now is it this device's newest sync.</summary>
        static void Confirmed(double savedAt)
        {
            double eraseAt = EraseAt;
            if (ErasePending && savedAt >= eraseAt) { PlayerPrefs.DeleteKey(ErasePref); PlayerPrefs.DeleteKey(EraseForPref); }
            PlayerPrefs.SetString(PilotPref, PlayHangar.PlayerId);
            if (savedAt != eraseAt && savedAt != _erasing)
            {
                if (savedAt > Seen) Seen = savedAt;
                PlayerPrefs.SetString(PushedPref, savedAt.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
            }
            PlayerPrefs.Save();
        }

        /// <summary>Android: an erase is owed to a Play Games copy and not yet confirmed.</summary>
        public static bool ErasePending { get { return Play && PlayerPrefs.HasKey(ErasePref); } }
        static double EraseAt
        {
            get { double v; return double.TryParse(PlayerPrefs.GetString(ErasePref, ""), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) ? v : 0; }
        }

        /// <summary>Sends an erase that is owed, when the copy it is owed to can be reached. True while it is owed.</summary>
        static bool TryErase()
        {
            if (!ErasePending) return false;
            if (!PlayHangar.Seated) return true;
            if (PlayHangar.PlayerId != PlayerPrefs.GetString(EraseForPref, ""))
            {
                // Another player signed in: their copy is not the one the player asked to erase. That copy is
                // offered rather than overwritten (the airport on this device was begun after the erase).
                PlayerPrefs.DeleteKey(ErasePref); PlayerPrefs.DeleteKey(EraseForPref);
                Unseen = true;
                return false;
            }
            if (!Available) return true;        // still reading the slot
            if (_erasing == EraseAt && PlayHangar.Writing) return true;     // sent; PlayHangar retries it until it lands
            _erasing = EraseAt;
            CWCloudRemove(SaveKey); CWCloudRemove(MetaKey);
            Commit("", true, EraseAt);
            return true;
        }
        static double _erasing;     // the erase last sent (its EraseAt)

        static string Pack(string json)
        {
            using (var ms = new MemoryStream())
            {
                using (var gz = new GZipStream(ms, CompressionMode.Compress))
                {
                    var b = Encoding.UTF8.GetBytes(json);
                    gz.Write(b, 0, b.Length);
                }
                return Convert.ToBase64String(ms.ToArray());
            }
        }

        static string Unpack(string packed)
        {
            using (var ms = new MemoryStream(Convert.FromBase64String(packed)))
            using (var gz = new GZipStream(ms, CompressionMode.Decompress))
            using (var r = new StreamReader(gz, Encoding.UTF8))
                return r.ReadToEnd();
        }
    }
}
