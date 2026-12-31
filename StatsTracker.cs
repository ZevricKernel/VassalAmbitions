using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using TaleWorlds.CampaignSystem;

namespace VassalAmbitions
{
    /// <summary>
    /// Counts what the mod makes happen, per in-game year (84 days). Used both for the yearly caps
    /// and for balancing: run a long campaign, then use vassal_ambitions.stats.
    /// </summary>
    internal sealed class StatsTracker
    {
        private const string Header = "ST1";
        private const double DaysPerYear = 84.0;

        private readonly Dictionary<int, Dictionary<string, int>> _years = new Dictionary<int, Dictionary<string, int>>();

        public static int CurrentYear()
        {
            return (int)(CampaignTime.Now.ToDays / DaysPerYear);
        }

        public void Record(string name)
        {
            int year = CurrentYear();
            Dictionary<string, int> counts;
            if (!_years.TryGetValue(year, out counts))
            {
                counts = new Dictionary<string, int>();
                _years[year] = counts;
            }
            int n;
            counts.TryGetValue(name, out n);
            counts[name] = n + 1;
        }

        public int CountThisYear(string name)
        {
            Dictionary<string, int> counts;
            int n;
            if (_years.TryGetValue(CurrentYear(), out counts) && counts.TryGetValue(name, out n)) return n;
            return 0;
        }

        public string Serialize()
        {
            var sb = new StringBuilder(Header);
            foreach (KeyValuePair<int, Dictionary<string, int>> y in _years)
                foreach (KeyValuePair<string, int> c in y.Value)
                    sb.Append('\n').Append(y.Key.ToString(CultureInfo.InvariantCulture)).Append('|').Append(c.Key).Append('|')
                      .Append(c.Value.ToString(CultureInfo.InvariantCulture));
            return sb.ToString();
        }

        public void Deserialize(string blob)
        {
            _years.Clear();
            if (string.IsNullOrEmpty(blob)) return;
            string[] lines = blob.Split('\n');
            if (lines[0] != Header) return;

            for (int i = 1; i < lines.Length; i++)
            {
                string[] p = lines[i].Split('|');
                int year, count;
                if (p.Length != 3 || !int.TryParse(p[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out year)
                    || !int.TryParse(p[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out count)) continue;

                Dictionary<string, int> counts;
                if (!_years.TryGetValue(year, out counts))
                {
                    counts = new Dictionary<string, int>();
                    _years[year] = counts;
                }
                counts[p[1]] = count;
            }
        }

        public string BuildText()
        {
            if (_years.Count == 0) return "Nothing has happened yet.";

            var sb = new StringBuilder();
            sb.AppendLine("Events per in-game year (year " + CurrentYear() + " is the current one):");
            foreach (int year in _years.Keys.OrderBy(y => y))
            {
                string line = string.Join(", ", _years[year].OrderBy(kv => kv.Key).Select(kv => kv.Key + " " + kv.Value));
                sb.AppendLine("  year " + year + ": " + line);
            }

            var totals = new Dictionary<string, int>();
            foreach (Dictionary<string, int> counts in _years.Values)
                foreach (KeyValuePair<string, int> kv in counts)
                {
                    int n;
                    totals.TryGetValue(kv.Key, out n);
                    totals[kv.Key] = n + kv.Value;
                }

            sb.AppendLine("Average per year over " + _years.Count + " recorded year(s):");
            foreach (KeyValuePair<string, int> kv in totals.OrderBy(t => t.Key))
                sb.AppendLine("  " + kv.Key + ": " + ((float)kv.Value / _years.Count).ToString("F1"));
            return sb.ToString();
        }
    }
}
