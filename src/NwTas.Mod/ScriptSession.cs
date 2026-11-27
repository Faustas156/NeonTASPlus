using System;
using System.Collections.Generic;
using System.IO;
using MelonLoader;
using MelonLoader.Utils;
using NwTas.Core.IO;
using NwTas.Core.Playback;
using NwTas.Core.Script;

namespace NwTas.Mod
{
    /// <summary>
    /// Owns the .nwtas file on disk: where it is, loading/parsing it, and the last parse errors.
    /// A file with errors is never played; the previous good script stays loaded and the HUD shows why.
    /// </summary>
    internal sealed class ScriptSession
    {
        private const string Template =
            "# NwTas script. Lines: <frames> [keys] [mv=x,y] [yaw pitch]\n" +
            "# keys: W A S D move, J jump, F fire, Q discard, E swap card, R restart\n" +
            "# yaw/pitch are absolute degrees and stay until changed. *** = breakpoint.\n" +
            "timestep 60\n" +
            "rerecords 0\n" +
            "\n" +
            "60\n" +
            "30 W\n";

        private readonly IFileStore _files;
        private readonly MelonPreferences_Entry<string> _pathPref;
        private readonly MelonLogger.Instance _log;

        public ScriptSession(IFileStore files, MelonLogger.Instance log)
        {
            _files = files;
            _log = log;
            MelonPreferences_Category cat = MelonPreferences.CreateCategory("NwTas", "NwTas");
            _pathPref = cat.CreateEntry("scriptPath", "NwTas/main.nwtas", "Script file",
                "Path to the .nwtas file; relative paths start in the game's UserData folder.");
        }

        public IReadOnlyList<ParseError> Errors { get; private set; } = Array.Empty<ParseError>();
        public string? LoadMessage { get; private set; }

        public string FullPath
        {
            get
            {
                string p = _pathPref.Value;
                return Path.IsPathRooted(p) ? p : Path.Combine(MelonEnvironment.UserDataDirectory, p);
            }
        }

        public string FileName => Path.GetFileName(FullPath);

        /// <summary>Read and parse the script. Returns the timeline, or null if missing/unreadable/invalid.</summary>
        public Timeline? Load()
        {
            string path = FullPath;
            try
            {
                if (!_files.Exists(path))
                {
                    _files.WriteAllTextAtomic(path, Template);
                    _log.Msg("Created a starter script at " + path);
                }

                ParseResult result = NwtasParser.Parse(_files.ReadAllText(path));
                Errors = result.Errors;
                if (!result.Ok)
                {
                    LoadMessage = $"{result.Errors.Count} error(s) - not loaded";
                    foreach (ParseError e in result.Errors) _log.Warning($"{FileName} {e}");
                    return null;
                }

                LoadMessage = null;
                return Timeline.Build(result.Script);
            }
            catch (IOException e)
            {
                LoadMessage = "could not read file (see log)";
                _log.Error("Could not read script " + path, e);
                return null;
            }
            catch (UnauthorizedAccessException e)
            {
                LoadMessage = "no permission to read file (see log)";
                _log.Error("Could not read script " + path, e);
                return null;
            }
        }
    }
}
