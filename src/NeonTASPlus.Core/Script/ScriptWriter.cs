using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using NeonTASPlus.Core.Playback;

namespace NeonTASPlus.Core.Script
{
    /// <summary>Turns resolved frames back into compact .nwtas text (merges identical frames into one counted line).</summary>
    public static class ScriptWriter
    {
        private static readonly (TasButtons Button, char Key)[] KeyOrder =
        {
            (TasButtons.Forward, 'W'), (TasButtons.Left, 'A'), (TasButtons.Back, 'S'), (TasButtons.Right, 'D'),
            (TasButtons.Jump, 'J'), (TasButtons.Fire, 'F'), (TasButtons.Discard, 'Q'), (TasButtons.Swap, 'E'),
            (TasButtons.Restart, 'R'),
        };

        public static string WriteHeader(ScriptHeader header)
        {
            var sb = new StringBuilder();
            if (header.Level != null) sb.Append("level ").Append(header.Level).Append('\n');
            sb.Append("timestep ").Append(header.Timestep.ToString(CultureInfo.InvariantCulture)).Append('\n');
            sb.Append("resolution ").Append((header.ResolutionWidth ?? ScriptHeader.DefaultResolutionWidth).ToString(CultureInfo.InvariantCulture))
              .Append('x').Append((header.ResolutionHeight ?? ScriptHeader.DefaultResolutionHeight).ToString(CultureInfo.InvariantCulture)).Append('\n');
            if (header.Fov.HasValue) sb.Append("fov ").Append(Num(header.Fov.Value)).Append('\n');
            if (header.Seed.HasValue) sb.Append("seed ").Append(header.Seed.Value.ToString(CultureInfo.InvariantCulture)).Append('\n');
            sb.Append("rerecords ").Append(header.Rerecords.ToString(CultureInfo.InvariantCulture)).Append('\n');
            return sb.ToString();
        }

        public static string Write(ScriptHeader header, IReadOnlyList<InputFrame> frames) =>
            WriteHeader(header) + "\n" + WriteFrames(frames, null);

        /// <summary>
        /// Input lines only, as <c>frame&gt; keys ...</c>, followed by an <c>end</c> line. <paramref name="lookBefore"/> is the
        /// look already in effect before these frames (so appended recordings don't repeat an unchanged yaw/pitch);
        /// <paramref name="startFrame"/> is the script frame the first of <paramref name="frames"/> sits on.
        /// </summary>
        public static string WriteFrames(IReadOnlyList<InputFrame> frames, (float Yaw, float Pitch)? lookBefore, int startFrame = 0)
        {
            var sb = new StringBuilder();
            (float Yaw, float Pitch)? look = lookBefore;
            int i = 0;
            while (i < frames.Count)
            {
                InputFrame f = frames[i];
                int run = 1;
                while (i + run < frames.Count && frames[i + run] == f) run++;

                sb.Append((startFrame + i).ToString(CultureInfo.InvariantCulture)).Append('>');

                string keys = KeysOf(f.Buttons);
                if (keys.Length > 0) sb.Append(' ').Append(keys);

                if (f.AnalogX.HasValue && f.AnalogY.HasValue)
                    sb.Append(" mv=").Append(Num(f.AnalogX.Value)).Append(',').Append(Num(f.AnalogY.Value));

                if (f.HeadingDeg.HasValue)
                {
                    sb.Append(" dir=").Append(Num(f.HeadingDeg.Value));
                    if (f.HeadingMag != 1f) sb.Append(',').Append(Num(f.HeadingMag));
                }

                if (f.HasLook && (look == null || look.Value.Yaw != f.Yaw || look.Value.Pitch != f.Pitch))
                {
                    sb.Append(' ').Append(Num(f.Yaw)).Append(' ').Append(Num(f.Pitch));
                    look = (f.Yaw, f.Pitch);
                }

                sb.Append('\n');
                i += run;
            }
            if (frames.Count > 0) sb.Append((startFrame + frames.Count).ToString(CultureInfo.InvariantCulture)).Append("> end\n");
            return sb.ToString();
        }

        public static string KeysOf(TasButtons buttons)
        {
            var sb = new StringBuilder();
            foreach (var (button, key) in KeyOrder)
            {
                if ((buttons & button) == 0) continue;
                if (sb.Length > 0) sb.Append(',');
                sb.Append(key);
            }
            return sb.ToString();
        }

        /// <summary>Round-trippable float: "R" keeps the exact value so replays stay bit-identical.</summary>
        public static string Num(float v) => v.ToString("R", CultureInfo.InvariantCulture);
    }

    /// <summary>Small in-place edits to script text that keep the user's formatting and comments.</summary>
    public static class ScriptTextEditor
    {
        /// <summary>Replace the value of a header line (e.g. rerecords), or insert it at the top if missing.</summary>
        public static string SetHeaderValue(string text, string key, string value)
        {
            string newline = text.Contains("\r\n") ? "\r\n" : "\n";
            string[] lines = text.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string code = NwtasParser.StripComment(lines[i]).Trim();
                string[] tokens = code.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                if (tokens.Length == 2 && string.Equals(tokens[0], key, StringComparison.OrdinalIgnoreCase))
                {
                    bool cr = lines[i].EndsWith("\r", StringComparison.Ordinal);
                    int hash = lines[i].IndexOf('#');
                    string comment = hash >= 0 ? " " + lines[i].Substring(hash).TrimEnd('\r') : "";
                    lines[i] = key + " " + value + comment + (cr ? "\r" : "");
                    return string.Join("\n", lines);
                }
            }

            // Not found: insert it just below the comment block at the top of the file (above the other header lines),
            // so the instructions stay first and the header lines follow them.
            int at = 0;
            while (at < lines.Length && (lines[at].Trim().Length == 0 || lines[at].TrimStart().StartsWith("#", StringComparison.Ordinal))) at++;
            if (at == lines.Length && lines.Length > 0 && lines[lines.Length - 1].Trim().Length == 0) at = lines.Length - 1; // keep the final newline
            while (at > 0 && lines[at - 1].Trim().Length == 0) at--; // hug the comments, not the blank lines after them

            var result = new List<string>(lines);
            result.Insert(at, key + " " + value + (newline == "\r\n" ? "\r" : ""));
            return string.Join("\n", result);
        }

        /// <summary>
        /// Splice a recording into script text: keep the first <paramref name="startFrame"/> frames (header,
        /// comments and breakpoints before the cut stay), then append the recorded frames under a comment line.
        /// <paramref name="lookBefore"/> is the look already in effect at the cut, so an unchanged aim isn't repeated.
        /// </summary>
        public static string SpliceRecording(string text, int startFrame, IReadOnlyList<InputFrame> recorded,
            (float Yaw, float Pitch)? lookBefore, string comment)
        {
            // A count-style file is upgraded first: the recording is appended as frame-numbered lines, which can't be mixed with counts.
            string kept = TruncateFrames(ScriptConverter.ToFrameNumbered(text) ?? text, startFrame);
            // A recording from frame 0 replaces the whole run (a fresh start or a level restart), so the old
            // "# recorded ..." stamps are dropped and no new one is added; otherwise every retry would pile up another line.
            if (startFrame == 0) kept = StripRecordedComments(kept);
            var sb = new System.Text.StringBuilder(kept);
            if (sb.Length > 0 && sb[sb.Length - 1] != '\n') sb.Append('\n');
            if (startFrame > 0) sb.Append("# ").Append(comment.Replace('\n', ' ')).Append('\n');
            sb.Append(ScriptWriter.WriteFrames(recorded, lookBefore, startFrame));
            return sb.ToString();
        }

        // Matches only the stamp the recorder itself writes, never a comment the user typed.
        private static readonly System.Text.RegularExpressions.Regex RecordedStamp = new System.Text.RegularExpressions.Regex(
            @"^\s*#\s*recorded \d{4}-\d{2}-\d{2} \d{2}:\d{2} from frame \d+, \d+ frames \([^)]*\)\s*$");

        private static string StripRecordedComments(string text)
        {
            string[] lines = text.Split('\n');
            var kept = new List<string>(lines.Length);
            foreach (string line in lines)
                if (!RecordedStamp.IsMatch(line)) kept.Add(line);
            return string.Join("\n", kept);
        }

        /// <summary>
        /// Keep only the first <paramref name="keepFrames"/> frames of input (header, comments and breakpoints
        /// before the cut stay), shortening the line the cut falls in. Used before appending a recording.
        /// </summary>
        public static string TruncateFrames(string text, int keepFrames)
        {
            if (keepFrames < 0) throw new ArgumentOutOfRangeException(nameof(keepFrames));
            ParseResult parsed = NwtasParser.Parse(text);
            string[] lines = text.Split('\n');
            int frame = 0;
            int cutLine = lines.Length; // 0-based index of first line to drop

            if (parsed.Script.Lines.Count > 0 && parsed.Script.Lines[0].Anchored)
            {
                // Frame-numbered text: a line that starts before the cut just ends where the appended recording begins,
                // so only lines starting at or after it (and the 'end' line) are dropped.
                foreach (InputLine l in parsed.Script.Lines)
                {
                    if (l.StartFrame >= keepFrames) { cutLine = l.LineNumber - 1; break; }
                }
                if (cutLine == lines.Length && parsed.Script.EndLineNumber is int endNo)
                {
                    InputLine lastLine = parsed.Script.Lines[parsed.Script.Lines.Count - 1];
                    if (lastLine.StartFrame + lastLine.Count >= keepFrames) cutLine = endNo - 1;
                }
                return JoinKept(lines, cutLine);
            }

            foreach (InputLine l in parsed.Script.Lines)
            {
                int idx = l.LineNumber - 1;
                if (frame >= keepFrames) { cutLine = idx; break; }
                if (frame + l.Count > keepFrames)
                {
                    int keep = keepFrames - frame;
                    string line = lines[idx];
                    string trimmed = line.TrimStart();
                    int lead = line.Length - trimmed.Length;
                    int countLen = 0;
                    while (countLen < trimmed.Length && char.IsDigit(trimmed[countLen])) countLen++;
                    lines[idx] = line.Substring(0, lead) + keep.ToString(CultureInfo.InvariantCulture) + trimmed.Substring(countLen);
                    cutLine = idx + 1;
                    frame = keepFrames;
                    break;
                }
                frame += l.Count;
            }

            return JoinKept(lines, cutLine);
        }

        private static string JoinKept(string[] lines, int cutLine)
        {
            var kept = new string[Math.Min(cutLine, lines.Length)];
            Array.Copy(lines, kept, kept.Length);
            string result = string.Join("\n", kept);
            return result.Length == 0 || result.EndsWith("\n", StringComparison.Ordinal) ? result : result + "\n";
        }
    }
}
