using System;
using System.Collections.Generic;

namespace NeonTASPlus.Core.Migration
{
    /// <summary>
    /// Helpers for upgrading from the mod's old name (NwTas): reads the old section out of MelonPreferences.cfg text
    /// and maps old script paths to the new UserData folder. Plain text in, plain text out, so it is unit-testable.
    /// </summary>
    public static class LegacyPrefs
    {
        public const string OldName = "NwTas";
        public const string NewName = "NeonTASPlus";

        /// <summary>True if the cfg text has a "[section]" header line.</summary>
        public static bool HasSection(string cfgText, string section)
        {
            foreach (string raw in cfgText.Split('\n'))
                if (IsHeader(raw.Trim(), section)) return true;
            return false;
        }

        /// <summary>Raw (still quoted) "key = value" pairs of one section; comments and blank lines are skipped.</summary>
        public static Dictionary<string, string> ReadSection(string cfgText, string section)
        {
            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            bool inside = false;
            foreach (string raw in cfgText.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                if (line[0] == '[')
                {
                    inside = IsHeader(line, section);
                    continue;
                }
                if (!inside) continue;

                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                values[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
            }
            return values;
        }

        /// <summary>Turns a raw TOML basic string ("a\\b") into its text; non-quoted input is returned as is.</summary>
        public static string Unquote(string raw)
        {
            if (raw.Length < 2 || raw[0] != '"' || raw[raw.Length - 1] != '"') return raw;
            var sb = new System.Text.StringBuilder();
            for (int i = 1; i < raw.Length - 1; i++)
            {
                char c = raw[i];
                if (c == '\\' && i + 1 < raw.Length - 1)
                {
                    char n = raw[++i];
                    sb.Append(n == 'n' ? '\n' : n == 't' ? '\t' : n);
                }
                else sb.Append(c);
            }
            return sb.ToString();
        }

        /// <summary>Maps "NwTas/x.nwtas" (either slash) to "NeonTASPlus/x.nwtas"; any other path is returned unchanged.</summary>
        public static string RewriteScriptPath(string path)
        {
            if (path.Length > OldName.Length + 1
                && path.StartsWith(OldName, StringComparison.OrdinalIgnoreCase)
                && (path[OldName.Length] == '/' || path[OldName.Length] == '\\'))
                return NewName + path.Substring(OldName.Length);
            return path;
        }

        private static bool IsHeader(string line, string section) => line == "[" + section + "]";
    }
}
