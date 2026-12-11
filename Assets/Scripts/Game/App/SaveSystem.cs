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

        /// <summary>When a copy of the save was written, or null if it isn't a whole save (cut off mid-write, or damaged).</summary>
        static double? SavedAt(string json) { return SavedAt(json, Now); }

        /// <summary>The same, judged as if it were <paramref name="now"/> (the far future: any date it was saved on will do).</summary>
        static double? SavedAt(string json, double now)
        {
            var t = json.TrimEnd();
            if (!t.StartsWith("{") || !t.EndsWith("}")) return null;
            var s = JsonUtility.FromJson<GameState>(t);
            var problem = GameState.SaveProblem(t, s, now);
            if (problem != null) { Debug.LogWarning("[Crosswind] passing over a save copy: " + problem); return null; }
            return s.savedAt;
        }

        public static GameState Load()
        {
            try
            {
                string json = SaveFiles.ReadBest(Path, SavedAt);
                bool ahead = false;
                if (json == null)
                {
                    // No copy passed. If that is only because every copy is dated ahead of today (the device's date was
                    // wrong, or was moved on and back), the airport is still the player's: take the newest whole one
                    // rather than start a new game over it. Its date is brought back to now below.
                    json = SaveFiles.ReadBest(Path, t => SavedAt(t, double.MaxValue / 4));
                    if (json == null) return null;
                    ahead = true;
                    Debug.LogWarning("[Crosswind] the save is dated ahead of this device's clock: kept, and dated now");
                }
                var s = JsonUtility.FromJson<GameState>(json);
                if (s != null) s.Repair();
                if (s != null && (ahead || s.savedAt > Now)) s.savedAt = Now;
                return s;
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
            double before = s.savedAt;
            try
            {
                s.savedAt = Now;
                SaveFiles.Write(Path, JsonUtility.ToJson(s));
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

        public static void Delete() { SaveFiles.Delete(Path); }
    }
}
