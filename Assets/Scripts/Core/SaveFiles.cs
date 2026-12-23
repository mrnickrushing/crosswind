using System;
using System.IO;
using System.Text;

namespace Crosswind.Core
{
    /// <summary>
    /// The save on disk, safe against the app being stopped at any moment. A save is written in full to
    /// <c>save.tmp</c> and flushed, then swapped into place in one step, the save it replaces kept as <c>save.bak</c>
    /// (the last one known good). Reading takes the newest complete copy of the three, so a stop between any two steps
    /// loses at most the save being written.
    /// </summary>
    public static class SaveFiles
    {
        static readonly Encoding Utf8 = new UTF8Encoding(false);

        public static string Tmp(string path) { return path + ".tmp"; }
        public static string Bak(string path) { return path + ".bak"; }

        /// <summary>Writes <paramref name="text"/> as the save at <paramref name="path"/>.</summary>
        public static void Write(string path, string text)
        {
            string tmp = Tmp(path), bak = Bak(path);
            var bytes = Utf8.GetBytes(text);
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                fs.Write(bytes, 0, bytes.Length);
                fs.Flush(true);
            }
            if (!File.Exists(path)) { File.Move(tmp, path); return; }
            try { File.Replace(tmp, path, bak); }
            catch (Exception e) when (e is PlatformNotSupportedException || e is IOException || e is UnauthorizedAccessException)
            {
                // No atomic swap here: keep the old save as the backup first, so there is never a moment with no complete copy.
                File.Copy(path, bak, true);
                File.Delete(path);
                File.Move(tmp, path);
            }
        }

        /// <summary>The newest complete save among the save, the one being written and the backup, or null if there is
        /// none. <paramref name="savedAt"/> parses a copy and says when it was saved, or null if it is incomplete or unreadable.</summary>
        public static string ReadBest(string path, Func<string, double?> savedAt)
        {
            string best = null; double bestAt = double.MinValue;
            foreach (var p in new[] { path, Tmp(path), Bak(path) })
            {
                string text;
                try { if (!File.Exists(p)) continue; text = File.ReadAllText(p, Utf8); }
                catch (Exception) { continue; }
                if (string.IsNullOrWhiteSpace(text)) continue;
                double? at;
                try { at = savedAt(text); } catch (Exception) { at = null; }
                if (at == null) continue;
                if (best == null || at.Value > bestAt) { best = text; bestAt = at.Value; }
            }
            return best;
        }

        /// <summary>Chooses the newest structurally valid save and detects copies written by a newer build.</summary>
        public static string ReadGame(string path, Func<string, GameState> decode, out bool newerVersion)
        {
            bool newer = false;
            var best = ReadBest(path, json =>
            {
                var trimmed = json.Trim();
                if (!trimmed.StartsWith("{") || !trimmed.EndsWith("}")) return null;
                var state = decode(trimmed);
                if (GameState.IsNewerSave(json, state)) newer = true;
                return GameState.SaveProblem(json, state, double.MaxValue) == null ? state.savedAt : (double?)null;
            });
            newerVersion = newer;
            return best;
        }

        /// <summary>Removes the save and both of its other copies.</summary>
        public static void Delete(string path)
        {
            foreach (var p in new[] { path, Tmp(path), Bak(path) }) try { if (File.Exists(p)) File.Delete(p); } catch (Exception) { }
        }
    }
}
