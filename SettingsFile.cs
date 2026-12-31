using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

namespace VassalAmbitions
{
    /// <summary>
    /// Reads settings.txt from the module folder into AmbitionSettings and creates it on first run.
    /// Format: "Name = value" per line; '#' starts a comment. Settings added by a newer version
    /// are appended to an existing file with their defaults.
    /// </summary>
    internal static class SettingsFile
    {
        public const string FileName = "settings.txt";

        public static string ModuleRoot()
        {
            string dll = typeof(SettingsFile).Assembly.Location;
            string binDir = Path.GetDirectoryName(dll);
            return Path.GetFullPath(Path.Combine(binDir, "..", ".."));
        }

        public static string FilePath()
        {
            return Path.Combine(ModuleRoot(), FileName);
        }

        private static List<FieldInfo> Fields()
        {
            return typeof(AmbitionSettings)
                .GetFields(BindingFlags.Public | BindingFlags.Static)
                .Where(f => !f.IsLiteral && (f.FieldType == typeof(float) || f.FieldType == typeof(int)))
                .ToList();
        }

        /// <summary>Loads (or creates) the file. Returns null when all is well, otherwise a message to show.</summary>
        public static string LoadOrCreate()
        {
            try
            {
                string path = FilePath();
                List<FieldInfo> fields = Fields();

                if (!File.Exists(path))
                {
                    File.WriteAllText(path, Template(fields));
                    return null;
                }

                var byName = fields.ToDictionary(f => f.Name, f => f, StringComparer.OrdinalIgnoreCase);
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var problems = new List<string>();

                string[] lines = File.ReadAllLines(path);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i];
                    int hash = line.IndexOf('#');
                    if (hash >= 0) line = line.Substring(0, hash);
                    line = line.Trim();
                    if (line.Length == 0) continue;

                    int eq = line.IndexOf('=');
                    if (eq <= 0) { problems.Add("line " + (i + 1) + " has no '='"); continue; }

                    string key = line.Substring(0, eq).Trim();
                    string value = line.Substring(eq + 1).Trim();

                    FieldInfo field;
                    if (!byName.TryGetValue(key, out field)) { problems.Add("unknown setting '" + key + "'"); continue; }
                    seen.Add(field.Name);

                    if (field.FieldType == typeof(int))
                    {
                        int iv;
                        if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv)) field.SetValue(null, iv);
                        else problems.Add(key + " needs a whole number, got '" + value + "'");
                    }
                    else
                    {
                        float fv;
                        if (float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out fv)) field.SetValue(null, fv);
                        else problems.Add(key + " needs a number, got '" + value + "'");
                    }
                }

                List<FieldInfo> missing = fields.Where(f => !seen.Contains(f.Name)).ToList();
                if (missing.Count > 0)
                {
                    var sb = new StringBuilder();
                    sb.AppendLine();
                    sb.AppendLine("# ---- added by a newer version of the mod (defaults) ----");
                    foreach (FieldInfo f in missing) AppendEntry(sb, f);
                    File.AppendAllText(path, sb.ToString());
                }

                if (problems.Count == 0) return null;
                return "settings.txt: " + problems[0] + (problems.Count > 1 ? " (and " + (problems.Count - 1) + " more)" : "");
            }
            catch (Exception e)
            {
                return "Could not read settings.txt: " + e.Message;
            }
        }

        private static string Template(List<FieldInfo> fields)
        {
            var sb = new StringBuilder();
            sb.AppendLine("# Vassal Ambitions settings. Format: Name = value");
            sb.AppendLine("# Edit and use the console command vassal_ambitions.reload to apply changes without restarting.");
            sb.AppendLine("# Delete a line to go back to its default.");
            sb.AppendLine();
            foreach (FieldInfo f in fields) AppendEntry(sb, f);
            return sb.ToString();
        }

        private static void AppendEntry(StringBuilder sb, FieldInfo f)
        {
            SettingAttribute attr = (SettingAttribute)Attribute.GetCustomAttribute(f, typeof(SettingAttribute));
            if (attr != null) sb.AppendLine("# " + attr.Description);

            object value = f.GetValue(null);
            string text = value is float
                ? ((float)value).ToString("R", CultureInfo.InvariantCulture)
                : Convert.ToString(value, CultureInfo.InvariantCulture);
            sb.AppendLine(f.Name + " = " + text);
        }
    }
}
