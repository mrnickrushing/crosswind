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
        static double? SavedAt(string json)
        {
            var t = json.TrimEnd();
            if (!t.StartsWith("{") || !t.EndsWith("}")) return null;
            var s = JsonUtility.FromJson<GameState>(t);
            if (s == null || s.version <= 0) return null;
            return s.savedAt;
        }

        public static GameState Load()
        {
            try
            {
                string json = SaveFiles.ReadBest(Path, SavedAt);
                if (json == null) return null;
                var s = JsonUtility.FromJson<GameState>(json);
                if (s != null) s.Repair();
                return s;
            }
            catch (Exception e) { Debug.LogWarning("[Crosswind] save unreadable: " + e.Message); return null; }
        }

        public static void Save(GameState s)
        {
            try
            {
                s.savedAt = Now;
                SaveFiles.Write(Path, JsonUtility.ToJson(s));
            }
            catch (Exception e) { Debug.LogWarning("[Crosswind] save failed: " + e.Message); }
        }

        public static void Delete() { SaveFiles.Delete(Path); }
    }
}
