using System;
using System.Collections.Generic;
using System.Globalization;
using NeonTASPlus.Core.Playback;

namespace NeonTASPlus.Core.Script
{
    /// <summary>
    /// Parses .nwtas text. Format, one statement per line:
    /// <code>
    /// # comment (also allowed after any statement)
    /// level TUT_MOVEMENT
    /// timestep 60
    /// seed 12345
    /// rerecords 416
    /// resolution 1920x1080    screen shape the run is simulated at (default 1920x1080)
    /// fov 80                  the game's field-of-view setting the run is simulated at (default 80)
    /// 0&gt; W,J                 from frame 0, hold W and jump (until the next line starts)
    /// 120&gt; W,D,F 182 -60     from frame 120; also snap look to yaw 182, pitch -60 (sticky)
    /// +10&gt; mv=0.5,1          10 frames after the previous line started; analog move instead of WASD
    /// 140&gt; dir=135           move toward world heading 135 (same degrees as yaw), whatever the camera does
    /// 300&gt; end               the frame the script ends on (without it the last line lasts 1 frame)
    /// ***                     breakpoint: syncing fast-forwards to the last one and pauses
    /// pause [fastforward|speed]  every replay stops here, fast-forward included; 'speed' resumes at normal speed
    /// </code>
    /// <c>***</c> and <c>pause</c> take effect at the frame where the next line starts.
    /// The older count style (<c>120 W,J</c> = 120 frames) still parses, but can't be mixed with <c>frame&gt;</c> lines.
    /// Never throws on bad input: every problem becomes a <see cref="ParseError"/> with its line number.
    /// </summary>
    public static class NwtasParser
    {
        public const string BreakpointToken = "***";
        public const string PauseToken = "pause";
        public const string EndToken = "end";
        public const int MaxFramesPerLine = 1_000_000;

        private enum Style { None, Counted, FrameNumbered }

        private sealed class Fields
        {
            public TasButtons Buttons;
            public float? Ax, Ay, Yaw, Pitch, Heading;
            public float HeadingMag = 1f;
        }

        private sealed class Pending
        {
            public int LineNo;
            public int Start;
            public Fields F = new Fields();
        }

        private struct Marker
        {
            public bool Breakpoint, Speed, FastForward;
        }

        public static ParseResult Parse(string text)
        {
            if (text == null) throw new ArgumentNullException(nameof(text));

            var header = new ScriptHeader();
            var lines = new List<InputLine>();
            var breakpoints = new List<int>();
            var pauses = new List<int>();
            var pauseSpeed = new List<int>();
            var pauseFf = new List<int>();
            var errors = new List<ParseError>();
            long frame = 0;
            Style style = Style.None;
            Pending? pending = null;
            var deferred = new List<Marker>(); // markers seen after a frame-numbered line: they sit where the next line starts
            bool ended = false;
            int? endLine = null;

            void Apply(Marker m, long frameAt)
            {
                int at = (int)Math.Min(frameAt, int.MaxValue);
                if (m.Breakpoint) { breakpoints.Add(at); return; }
                if (m.Speed) pauseSpeed.Add(at);
                if (m.FastForward && (pauseFf.Count == 0 || pauseFf[pauseFf.Count - 1] != at)) pauseFf.Add(at);
                if (pauses.Count == 0 || pauses[pauses.Count - 1] != at) pauses.Add(at); // two markers at one frame = one stop
            }

            void Close(long nextStart)
            {
                if (pending == null) return;
                Fields f = pending.F;
                lines.Add(new InputLine(pending.LineNo, (int)(nextStart - pending.Start), f.Buttons, f.Ax, f.Ay, f.Yaw, f.Pitch,
                    f.Heading, f.HeadingMag, pending.Start, true));
                pending = null;
                frame = nextStart;
                foreach (Marker m in deferred) Apply(m, frame);
                deferred.Clear();
            }

            string[] raw = text.Split('\n');
            for (int i = 0; i < raw.Length; i++)
            {
                int lineNo = i + 1;
                string line = StripComment(raw[i]).Trim();
                if (line.Length == 0) continue;

                string[] tokens = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

                Marker marker = default;
                bool isMarker = false;
                if (line == BreakpointToken)
                {
                    marker.Breakpoint = true;
                    isMarker = true;
                }
                else if (string.Equals(tokens[0], PauseToken, StringComparison.OrdinalIgnoreCase))
                {
                    // optional word: "fastforward" (a sync fast-forwards to here) or "speed" (resume at normal speed here)
                    if (tokens.Length > 2 ||
                        (tokens.Length == 2 && !(marker.FastForward = string.Equals(tokens[1], "fastforward", StringComparison.OrdinalIgnoreCase)) &&
                         !(marker.Speed = string.Equals(tokens[1], "speed", StringComparison.OrdinalIgnoreCase))))
                    {
                        errors.Add(new ParseError(lineNo, "'pause' takes no value or one of: fastforward, speed"));
                        continue;
                    }
                    isMarker = true;
                }

                if (isMarker)
                {
                    if (pending != null) deferred.Add(marker);
                    else Apply(marker, frame);
                    continue;
                }

                if (TrySplitFrameLabel(tokens, out bool relative, out long label, out string[] rest))
                {
                    if (style == Style.Counted) { errors.Add(new ParseError(lineNo, "can't mix 'frame>' lines with count-style lines in one file")); continue; }
                    style = Style.FrameNumbered;
                    if (ended) { errors.Add(new ParseError(lineNo, "nothing can follow the 'end' line")); continue; }

                    long start = relative ? (pending?.Start ?? 0) + label : label;
                    bool isEnd = rest.Length == 1 && string.Equals(rest[0], EndToken, StringComparison.OrdinalIgnoreCase);
                    if (start > int.MaxValue) { errors.Add(new ParseError(lineNo, "frame number is too large")); continue; }
                    if (pending == null && start != 0)
                    {
                        errors.Add(new ParseError(lineNo, "the first line must start at frame 0 (write 0>)"));
                        continue;
                    }
                    if (pending != null && start <= pending.Start)
                    {
                        errors.Add(new ParseError(lineNo, $"frame {start} must come after the previous line (frame {pending.Start})"));
                        continue;
                    }
                    if (pending != null && start - pending.Start > MaxFramesPerLine)
                    {
                        errors.Add(new ParseError(lineNo, $"a line can last at most {MaxFramesPerLine} frames"));
                        continue;
                    }

                    if (isEnd)
                    {
                        if (pending == null) { errors.Add(new ParseError(lineNo, "'end' needs at least one input line before it")); continue; }
                        Close(start);
                        ended = true;
                        endLine = lineNo;
                        continue;
                    }

                    Fields? fields = ParseFields(lineNo, rest, 0, errors);
                    if (fields == null) continue;
                    Close(start);
                    pending = new Pending { LineNo = lineNo, Start = (int)start, F = fields };
                    continue;
                }

                if (char.IsDigit(tokens[0][0]))
                {
                    if (style == Style.FrameNumbered) { errors.Add(new ParseError(lineNo, "can't mix count-style lines with 'frame>' lines in one file")); continue; }
                    style = Style.Counted;
                    if (!int.TryParse(tokens[0], NumberStyles.None, CultureInfo.InvariantCulture, out int count) || count < 1 || count > MaxFramesPerLine)
                    {
                        errors.Add(new ParseError(lineNo, $"frame count '{tokens[0]}' must be a whole number from 1 to {MaxFramesPerLine}"));
                        continue;
                    }
                    Fields? f = ParseFields(lineNo, tokens, 1, errors);
                    if (f == null) continue;
                    lines.Add(new InputLine(lineNo, count, f.Buttons, f.Ax, f.Ay, f.Yaw, f.Pitch, f.Heading, f.HeadingMag, (int)Math.Min(frame, int.MaxValue), false));
                    frame += count;
                }
                else
                {
                    ParseHeaderLine(lineNo, tokens, header, errors);
                }
            }

            // Without an 'end' line the last frame-numbered line lasts one frame.
            if (pending != null) Close(pending.Start + 1L);

            if (frame > int.MaxValue) errors.Add(new ParseError(raw.Length, "script is longer than int.MaxValue frames"));

            return new ParseResult(new TasScript(header, lines, breakpoints, pauses, pauseSpeed, pauseFf, endLine), errors);
        }

        /// <summary>Recognises a leading <c>N&gt;</c> or <c>+N&gt;</c> (the '&gt;' may touch the next word); <paramref name="rest"/> is what follows it.</summary>
        private static bool TrySplitFrameLabel(string[] tokens, out bool relative, out long label, out string[] rest)
        {
            relative = false;
            label = 0;
            rest = Array.Empty<string>();
            string first = tokens[0];
            if (first.IndexOf('>') < 0 && tokens.Length > 1 && tokens[1][0] == '>' && first.Length > 0 && (char.IsDigit(first[0]) || first[0] == '+'))
            {
                // "12 > W" : the arrow came a space late; join it to the number.
                tokens = (string[])tokens.Clone();
                first = tokens[0] + tokens[1];
                tokens[1] = "";
            }
            int gt = first.IndexOf('>');
            if (gt < 1) return false;
            string digits = first.Substring(0, gt);
            if (digits[0] == '+') { relative = true; digits = digits.Substring(1); }
            if (digits.Length == 0 || !long.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out label)) return false;

            var words = new List<string>();
            if (gt + 1 < first.Length) words.Add(first.Substring(gt + 1));
            for (int t = 1; t < tokens.Length; t++) if (tokens[t].Length > 0) words.Add(tokens[t]);
            rest = words.ToArray();
            return true;
        }

        public static string StripComment(string line)
        {
            int hash = line.IndexOf('#');
            return hash >= 0 ? line.Substring(0, hash) : line;
        }

        private static void ParseHeaderLine(int lineNo, string[] tokens, ScriptHeader header, List<ParseError> errors)
        {
            string key = tokens[0].ToLowerInvariant();
            if (tokens.Length != 2)
            {
                errors.Add(new ParseError(lineNo, $"'{tokens[0]}' expects exactly one value"));
                return;
            }

            string value = tokens[1];
            switch (key)
            {
                case "level":
                    header.Level = value;
                    break;
                case "timestep":
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int tps) && tps >= 10 && tps <= 1000)
                        header.Timestep = tps;
                    else
                        errors.Add(new ParseError(lineNo, "timestep must be a whole number from 10 to 1000"));
                    break;
                case "seed":
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int seed))
                        header.Seed = seed;
                    else
                        errors.Add(new ParseError(lineNo, "seed must be a whole number"));
                    break;
                case "resolution":
                    if (TryResolution(value, out int rw, out int rh)) { header.ResolutionWidth = rw; header.ResolutionHeight = rh; }
                    else errors.Add(new ParseError(lineNo, "resolution must look like 1920x1080 (each side from 320 to 16384)"));
                    break;
                case "fov":
                    if (TryFloat(value, out float fov) && fov >= 20f && fov <= 150f) header.Fov = fov;
                    else errors.Add(new ParseError(lineNo, "fov must be a number from 20 to 150 (the game's FOV setting, default 80)"));
                    break;
                case "rerecords":
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int rr) && rr >= 0)
                        header.Rerecords = rr;
                    else
                        errors.Add(new ParseError(lineNo, "rerecords must be a whole number >= 0"));
                    break;
                default:
                    errors.Add(new ParseError(lineNo, $"unknown header '{tokens[0]}' (expected level, timestep, seed, rerecords, resolution, fov, a frame number like 12>, *** or pause)"));
                    break;
            }
        }

        private static Fields? ParseFields(int lineNo, string[] tokens, int firstToken, List<ParseError> errors)
        {
            TasButtons buttons = TasButtons.None;
            float? ax = null, ay = null, yaw = null, pitch = null, heading = null;
            float headingMag = 1f;
            bool sawKeys = false;
            int errorsBefore = errors.Count;

            for (int t = firstToken; t < tokens.Length; t++)
            {
                string tok = tokens[t];
                if (tok.StartsWith("mv=", StringComparison.OrdinalIgnoreCase))
                {
                    if (ax != null) { errors.Add(new ParseError(lineNo, "mv= given twice")); continue; }
                    string[] xy = tok.Substring(3).Split(',');
                    if (xy.Length == 2 && TryFloat(xy[0], out float x) && TryFloat(xy[1], out float y) &&
                        x >= -1f && x <= 1f && y >= -1f && y <= 1f)
                    {
                        ax = x;
                        ay = y;
                    }
                    else
                    {
                        errors.Add(new ParseError(lineNo, $"'{tok}' must be mv=x,y with x and y from -1 to 1"));
                    }
                }
                else if (tok.StartsWith("dir=", StringComparison.OrdinalIgnoreCase))
                {
                    if (heading != null) { errors.Add(new ParseError(lineNo, "dir= given twice")); continue; }
                    string[] hm = tok.Substring(4).Split(',');
                    float mag = 1f;
                    if ((hm.Length == 1 || (hm.Length == 2 && TryFloat(hm[1], out mag) && mag >= 0f && mag <= 1f)) &&
                        TryFloat(hm[0], out float deg))
                    {
                        heading = deg;
                        headingMag = mag;
                    }
                    else
                    {
                        errors.Add(new ParseError(lineNo, $"'{tok}' must be dir=degrees or dir=degrees,magnitude with magnitude from 0 to 1"));
                    }
                }
                else if (IsNumberStart(tok))
                {
                    if (yaw != null) { errors.Add(new ParseError(lineNo, "look given twice")); break; }
                    if (t + 1 >= tokens.Length || !TryFloat(tok, out float yv) || !TryFloat(tokens[t + 1], out float pv))
                    {
                        errors.Add(new ParseError(lineNo, "look needs two numbers: yaw pitch"));
                        break;
                    }
                    yaw = yv;
                    pitch = pv;
                    t++;
                }
                else
                {
                    if (sawKeys) { errors.Add(new ParseError(lineNo, $"unexpected '{tok}' (separate keys with commas, no spaces)")); continue; }
                    sawKeys = true;
                    foreach (string key in tok.Split(','))
                    {
                        TasButtons b = KeyToButton(key);
                        if (b == TasButtons.None) errors.Add(new ParseError(lineNo, $"unknown key '{key}' (use W A S D J F Q E R)"));
                        buttons |= b;
                    }
                }
            }

            if (heading != null && (ax != null || (buttons & InputFrame.MoveMask) != 0))
                errors.Add(new ParseError(lineNo, "dir= can't be combined with mv= or W/A/S/D"));

            if (errors.Count != errorsBefore) return null;
            return new Fields { Buttons = buttons, Ax = ax, Ay = ay, Yaw = yaw, Pitch = pitch, Heading = heading, HeadingMag = headingMag };
        }

        private static bool TryResolution(string value, out int width, out int height)
        {
            width = height = 0;
            string[] wh = value.ToLowerInvariant().Split('x');
            return wh.Length == 2 &&
                   int.TryParse(wh[0], NumberStyles.None, CultureInfo.InvariantCulture, out width) &&
                   int.TryParse(wh[1], NumberStyles.None, CultureInfo.InvariantCulture, out height) &&
                   width >= 320 && width <= 16384 && height >= 320 && height <= 16384;
        }

        private static bool IsNumberStart(string tok) =>
            char.IsDigit(tok[0]) || ((tok[0] == '-' || tok[0] == '+' || tok[0] == '.') && tok.Length > 1);

        private static bool TryFloat(string s, out float value) =>
            float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && !float.IsNaN(value) && !float.IsInfinity(value);

        public static TasButtons KeyToButton(string key)
        {
            switch (key.Trim().ToUpperInvariant())
            {
                case "W": return TasButtons.Forward;
                case "A": return TasButtons.Left;
                case "S": return TasButtons.Back;
                case "D": return TasButtons.Right;
                case "J": return TasButtons.Jump;
                case "F": return TasButtons.Fire;
                case "Q": return TasButtons.Discard;
                case "E": return TasButtons.Swap;
                case "R": return TasButtons.Restart;
                default: return TasButtons.None;
            }
        }
    }
}
