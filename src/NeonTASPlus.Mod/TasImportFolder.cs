using System;
using System.IO;
using MelonLoader;
using NeonTASPlus.Core.IO;
using NeonTASPlus.Core.Script;

namespace NeonTASPlus.Mod
{
    /// <summary>
    /// Converts old Neon-TAS ".TAS" files dropped into UserData\NeonTASPlus\import\ into .nwtas scripts in the folder
    /// above (next to main.nwtas). Runs once at startup; never overwrites an existing .nwtas.
    /// </summary>
    internal static class TasImportFolder
    {
        public static void Run(string scriptsDir, IFileStore files, MelonLogger.Instance log)
        {
            string importDir = Path.Combine(scriptsDir, "import");
            try
            {
                Directory.CreateDirectory(importDir);
                foreach (string src in Directory.GetFiles(importDir))
                {
                    if (!string.Equals(Path.GetExtension(src), ".tas", StringComparison.OrdinalIgnoreCase)) continue;

                    string dest = Path.Combine(scriptsDir, Path.GetFileNameWithoutExtension(src) + ".nwtas");
                    if (files.Exists(dest)) continue;

                    var (text, result) = NeonTasImporter.ToNwtas(files.ReadAllText(src), Path.GetFileName(src));
                    if (text == null)
                    {
                        log.Warning($"Import: {Path.GetFileName(src)} had no readable Neon-TAS lines; skipped.");
                        continue;
                    }

                    files.WriteAllTextAtomic(dest, text);
                    log.Msg($"Imported {Path.GetFileName(src)} -> {Path.GetFileName(dest)} ({result.Frames.Count} frames" +
                            (result.Errors.Count > 0 ? $", {result.Errors.Count} bad lines skipped)" : ")"));
                }
            }
            catch (IOException e)
            {
                log.Error("Neon-TAS import failed in " + importDir, e);
            }
            catch (UnauthorizedAccessException e)
            {
                log.Error("Neon-TAS import failed in " + importDir, e);
            }
        }
    }
}
