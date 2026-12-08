using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using MelonLoader;
using MelonLoader.Utils;
using NeonTASPlus.Core.Migration;

namespace NeonTASPlus.Mod
{
    /// <summary>
    /// One-time upgrade from the mod's old name (NwTas): moves UserData\NwTas to UserData\NeonTASPlus and carries the
    /// player's saved preferences over. Two phases because MelonPreferences entries only exist after the pref
    /// classes create them: <see cref="Prepare"/> before they do, <see cref="Apply"/> after.
    /// </summary>
    internal sealed class LegacyMigration
    {
        private readonly MelonLogger.Instance _log;
        private Dictionary<string, string>? _oldValues;

        private LegacyMigration(MelonLogger.Instance log) => _log = log;

        /// <summary>Moves the old script folder and, if this is the first run under the new name, reads the old pref values.</summary>
        public static LegacyMigration Prepare(MelonLogger.Instance log)
        {
            var migration = new LegacyMigration(log);
            migration.MoveFolder();
            migration.ReadOldValues();
            return migration;
        }

        /// <summary>Copies the old values into the (already created) new entries and saves. No-op when there is nothing to migrate.</summary>
        public void Apply()
        {
            if (_oldValues == null) return;

            int copied = 0;
            foreach (MelonPreferences_Category category in new[] { Prefs.General(), Prefs.Keybinds() })
            {
                foreach (MelonPreferences_Entry entry in category.Entries)
                {
                    if (!_oldValues.TryGetValue(entry.Identifier, out string? raw)) continue;
                    try
                    {
                        entry.BoxedValue = Convert(entry, raw);
                        copied++;
                    }
                    catch (Exception e) when (e is FormatException || e is OverflowException)
                    {
                        _log.Warning($"Could not migrate old setting '{entry.Identifier}' ({raw}); keeping the default. {e.Message}");
                    }
                }
            }

            MelonPreferences.Save();
            _log.Msg($"Migrated {copied} setting(s) from the old NwTas preferences.");
        }

        private static object Convert(MelonPreferences_Entry entry, string raw)
        {
            Type type = entry.GetReflectedType();
            if (type == typeof(bool)) return bool.Parse(raw);
            if (type == typeof(float)) return float.Parse(raw, CultureInfo.InvariantCulture);
            if (type != typeof(string)) throw new FormatException("unsupported setting type " + type.Name);

            string text = LegacyPrefs.Unquote(raw);
            return entry.Identifier == "scriptPath" ? LegacyPrefs.RewriteScriptPath(text) : text;
        }

        private void MoveFolder()
        {
            string oldDir = Path.Combine(MelonEnvironment.UserDataDirectory, LegacyPrefs.OldName);
            string newDir = Path.Combine(MelonEnvironment.UserDataDirectory, LegacyPrefs.NewName);
            if (!Directory.Exists(oldDir)) return;
            if (Directory.Exists(newDir))
            {
                _log.Warning($"Both {oldDir} and {newDir} exist; leaving the old folder alone. Move your scripts into the new folder by hand.");
                return;
            }

            try
            {
                Directory.Move(oldDir, newDir);
                _log.Msg($"Moved your scripts folder {oldDir} -> {newDir}");
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                _log.Error($"Could not move {oldDir} to {newDir}; move it by hand.", e);
            }
        }

        private void ReadOldValues()
        {
            string cfg = Path.Combine(MelonEnvironment.UserDataDirectory, "MelonPreferences.cfg");
            try
            {
                if (!File.Exists(cfg)) return;
                string text = File.ReadAllText(cfg);
                // The new section already existing means we migrated (or the player has used the new name) before.
                if (LegacyPrefs.HasSection(text, LegacyPrefs.NewName) || !LegacyPrefs.HasSection(text, LegacyPrefs.OldName)) return;
                _oldValues = LegacyPrefs.ReadSection(text, LegacyPrefs.OldName);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                _log.Error("Could not read MelonPreferences.cfg to migrate old NwTas settings.", e);
            }
        }
    }
}
