using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Crosswind.Core
{
    /// <summary>What sits beside the save in iCloud: when it was saved, how many stars it has and which device wrote it.</summary>
    public sealed class CloudMeta
    {
        public double SavedAt;
        public int Stars;
        public string Device;

        public override string ToString()
        {
            return SavedAt.ToString("R", CultureInfo.InvariantCulture) + "|" + Stars + "|" + Device;
        }

        public static CloudMeta Parse(string s)
        {
            if (string.IsNullOrEmpty(s)) return null;
            var p = s.Split('|');
            if (p.Length < 3) return null;
            double at; int lv;
            if (!double.TryParse(p[0], NumberStyles.Float, CultureInfo.InvariantCulture, out at)) return null;
            int.TryParse(p[1], out lv);
            return new CloudMeta { SavedAt = at, Stars = lv, Device = p[2] };
        }
    }

    public enum CloudStep
    {
        Upload,   // ours is the one to keep: write it to iCloud
        Adopt,    // nothing here yet: continue from the iCloud save at once (a new phone)
        Offer,    // another device saved since we last looked: ask before replacing either
    }

    /// <summary>
    /// When the iCloud copy of the save wins. A device never overwrites a save another device wrote after the last
    /// one this device took, kept or wrote itself ("seen"), so a new game started before iCloud has caught up can't
    /// wipe a long-running airport: the player is asked instead.
    /// <para>On Android the cloud copy (a Google Play Games saved game) is read over the network after launch, so the
    /// game on screen may have been begun before it was ever seen (a new or reinstalled phone), or last synced with
    /// another Google account: that game is <paramref name="unseen"/> and never replaces a copy, whoever wrote it.</para>
    /// </summary>
    public static class CloudRules
    {
        public static bool SameSlot(string player, string revision, string currentPlayer, string currentRevision)
        {
            return !string.IsNullOrEmpty(player) && revision != null && player == currentPlayer && revision == currentRevision;
        }

        public static CloudStep Decide(bool haveLocal, CloudMeta cloud, string me, double seen, bool unseen = false, ICollection<string> known = null)
        {
            if (cloud == null) return CloudStep.Upload;
            if (!haveLocal) return CloudStep.Adopt;
            if (unseen) return CloudStep.Offer;
            // iPhone: only a copy this device wrote, took or was kept over may be replaced. Times can't tell (a clock that ran ahead,
            // a first save made before iCloud had arrived), nor can the device's name after a reinstall.
            if (known != null) return known.Contains(cloud.ToString()) ? CloudStep.Upload : CloudStep.Offer;
            if (cloud.Device != me && cloud.SavedAt > seen + 1) return CloudStep.Offer;
            return CloudStep.Upload;
        }
    }

    /// <summary>
    /// Which save a cloud write that answers later (Google Play Games) really put in the cloud. Saves are filed with
    /// their saved-at; a write departs with everything filed so far and gets a number of its own. Only the latest
    /// write's answer counts: a late answer to one given up on lands nothing. A save counts as synced only once its
    /// write has landed; one turned back because another device wrote first is never counted.
    /// </summary>
    public sealed class CloudFiling
    {
        double _filed, _aloft;      // filed and not yet sent / sent and not yet answered
        int _numbers, _flight;      // the last number given / the write whose answer is awaited (0: none)

        public void File(double savedAt) { if (savedAt > _filed) _filed = savedAt; }

        /// <summary>A write leaves with everything filed (and whatever an unanswered write carried). Its number.</summary>
        public int Depart()
        {
            _aloft = Math.Max(_aloft, _filed);
            _filed = 0;
            _flight = ++_numbers;
            return _flight;
        }

        /// <summary>The answer to write <paramref name="id"/> still counts.</summary>
        public bool Awaited(int id) { return id > 0 && id == _flight; }

        /// <summary>Write <paramref name="id"/> is in the cloud: the newest save it carried (0: none, or not awaited).</summary>
        public double Landed(int id)
        {
            if (!Awaited(id)) return 0;
            double t = _aloft;
            _aloft = 0; _flight = 0;
            return t;
        }

        /// <summary>Another device's copy was there: nothing of ours was written, nor will what was filed be.</summary>
        public void TurnedBack(int id) { if (!Awaited(id)) return; _aloft = 0; _filed = 0; _flight = 0; }

        /// <summary>The write didn't get through: what it carried goes with the next one.</summary>
        public void Missed(int id) { if (!Awaited(id)) return; _filed = Math.Max(_filed, _aloft); _aloft = 0; _flight = 0; }

        public void Clear() { _filed = 0; _aloft = 0; _flight = 0; }

        /// <summary>Splits a native answer, "number\nrest"; 0 when it has no number.</summary>
        public static int Split(string answer, out string rest)
        {
            answer = answer ?? "";
            int cut = answer.IndexOf('\n');
            int id;
            if (cut > 0 && int.TryParse(answer.Substring(0, cut), NumberStyles.Integer, CultureInfo.InvariantCulture, out id)) { rest = answer.Substring(cut + 1); return id; }
            rest = answer;
            return 0;
        }
    }

    /// <summary>
    /// The Google Play Games saved game as text: named values, one "name=value" per line, the way iCloud's key-value
    /// store holds the save and its meta. Names and values may not hold line breaks ('=' is allowed in a value).
    /// </summary>
    public static class CloudSlot
    {
        public const string Header = "crosswind-slot 1";

        public static string Write(IDictionary<string, string> values)
        {
            var b = new StringBuilder(Header).Append('\n');
            var names = new List<string>(values.Keys);
            names.Sort(StringComparer.Ordinal);
            foreach (var n in names)
            {
                string v = values[n] ?? "";
                if (n.Length == 0 || n.IndexOf('=') >= 0 || n.IndexOf('\n') >= 0 || v.IndexOf('\n') >= 0)
                    throw new ArgumentException("cloud slot can't hold " + n);
                b.Append(n).Append('=').Append(v).Append('\n');
            }
            return b.ToString();
        }

        /// <summary>Fills <paramref name="into"/> (emptied first). An empty slot is an empty set; anything that isn't
        /// a slot throws, leaving it empty.</summary>
        public static void Read(string text, IDictionary<string, string> into)
        {
            into.Clear();
            if (string.IsNullOrEmpty(text)) return;
            var lines = text.Split('\n');
            if (lines[0].TrimEnd('\r') != Header) throw new FormatException("not a Crosswind cloud slot");
            for (int i = 1; i < lines.Length; i++)
            {
                if (lines[i].Length == 0) continue;
                int eq = lines[i].IndexOf('=');
                if (eq <= 0) { into.Clear(); throw new FormatException("damaged cloud slot"); }
                into[lines[i].Substring(0, eq)] = lines[i].Substring(eq + 1);
            }
        }
    }
}
