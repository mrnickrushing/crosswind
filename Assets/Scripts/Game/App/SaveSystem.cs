using System;
using Crosswind.Core;
using UnityEngine;

namespace Crosswind.Game
{
    /// <summary>The save file: JSON in the app's own folder. <see cref="SaveFiles"/> writes it through a temp file swapped
    /// into place with the last good save kept as a backup, and reads back the newest complete copy.</summary>
    public static class SaveSystem
    {
        static string Path { get { return System.IO.Path.Combine(Application.persistentDataPath, "crosswind_save.json"); } }

        public static double Now { get { return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0; } }

        static bool _newerVersion, _correctedClock;
        public static bool NewerVersion { get { return _newerVersion; } }

        public static GameState Load()
        {
            try
            {
                string json = SaveFiles.ReadGame(Path, JsonUtility.FromJson<GameState>, out _newerVersion);
                if (json == null) return null;
                var state = JsonUtility.FromJson<GameState>(json);
                state.Repair();
                double now = Now;
                _correctedClock = state.savedAt > now;
                if (_correctedClock) state.savedAt = now;
                return state;
            }
            catch (Exception e) { Debug.LogWarning("[Crosswind] save unreadable: " + e.Message); return null; }
        }

        /// <summary>When the last save reached the disk (0: none this session).</summary>
        public static double LastSaved { get; private set; }

        /// <summary>Writes the save; false when it failed. A failed write leaves `savedAt` at the last save that
        /// reached the disk, so time away is never counted from a save that doesn't exist and iCloud is never told
        /// of one.</summary>
        public static bool Save(GameState s)
        {
            if (_newerVersion) return false;
            double before = s.savedAt;
            try
            {
                s.savedAt = Now;
                string json = JsonUtility.ToJson(s);
                SaveFiles.Write(Path, json);
                // The rotated primary may still carry the old future date. Replace that backup only
                // after the corrected primary is durable, so it cannot supersede later progress.
                if (_correctedClock)
                {
                    SaveFiles.Write(Path, json);
                    _correctedClock = false;
                }
                LastSaved = s.savedAt;
                return true;
            }
            catch (Exception e)
            {
                s.savedAt = before;
                Debug.LogWarning("[Crosswind] save failed: " + e.Message);
                return false;
            }
        }

        public static void Delete()
        {
            SaveFiles.Delete(Path);
            Load(); // A copy that could not be deleted still protects the destination.
        }
    }
}
