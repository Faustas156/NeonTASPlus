using System;
using System.Collections.Generic;
using System.IO;
using MelonLoader;
using MelonLoader.Utils;
using NeonTASPlus.Core.IO;
using NeonTASPlus.Core.Playback;
using NeonTASPlus.Core.Script;

namespace NeonTASPlus.Mod
{
    /// <summary>
    /// Owns the .nwtas file on disk: where it is, loading/parsing it, and the last parse errors.
    /// A file with errors is never played; the previous good script stays loaded and the HUD shows why.
    /// </summary>
    internal sealed class ScriptSession
    {
        private const string Template =
            "# NeonTASPlus script. Lines: <frame>> [keys] [mv=x,y] [yaw pitch]\n" +
            "# Each line starts on its frame and lasts until the next line starts. '+5>' = 5 frames after the previous line.\n" +
            "# keys: W A S D move, J jump, F fire, Q discard, E swap card, R restart\n" +
            "# yaw/pitch are absolute degrees and stay until changed. *** = breakpoint.\n" +
            "timestep 60\n" +
            "resolution 1920x1080\n" +
            "fov 80\n" +
            "rerecords 0\n" +
            "\n" +
            "0>\n" +
            "60> W\n" +
            "90> end\n";

        private readonly IFileStore _files;
        private readonly MelonPreferences_Entry<string> _pathPref;
        private readonly MelonLogger.Instance _log;

        public ScriptSession(IFileStore files, MelonLogger.Instance log)
        {
            _files = files;
            _log = log;
            MelonPreferences_Category cat = Prefs.General();
            _pathPref = cat.CreateEntry("scriptPath", "NeonTASPlus/main.nwtas", "Script file",
                "Path to the .nwtas file; relative paths start in the game's UserData folder.");
        }

        /// <summary>Called with the path after this class rewrites the file itself, so the file watcher doesn't treat it as an edit.</summary>
        public Action<string>? SelfWritten { get; set; }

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

                string text = _files.ReadAllText(path);
                string? upgraded = ScriptConverter.ToFrameNumbered(text);
                if (upgraded != null)
                {
                    // Older count-style file: keep a copy, then rewrite it once as 'frame>' lines (same inputs, same frames).
                    string backup = path + ".counts.bak";
                    if (!_files.Exists(backup)) _files.WriteAllTextAtomic(backup, text);
                    _files.WriteAllTextAtomic(path, upgraded);
                    SelfWritten?.Invoke(path);
                    _log.Msg($"Converted {FileName} to frame-numbered lines (the old version is saved as {FileName}.counts.bak).");
                    text = upgraded;
                }

                ParseResult result = NwtasParser.Parse(text);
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
