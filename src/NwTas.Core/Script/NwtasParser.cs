using System;
using System.Collections.Generic;
using System.Globalization;
using NwTas.Core.Playback;

namespace NwTas.Core.Script
{
    /// <summary>
    /// Parses .nwtas text. Format, one statement per line:
    /// <code>
    /// # comment (also allowed after any statement)
    /// level TUT_MOVEMENT
    /// timestep 60
    /// seed 12345
    /// rerecords 416
    /// 120 W,J              hold W and jump for 120 frames
    /// 3 W,D,F 182 -60      also snap look to yaw 182, pitch -60 (sticky)
    /// 10 mv=0.5,1          analog move instead of WASD
    /// 10 dir=135           move toward world heading 135 (same degrees as yaw), whatever the camera does
    /// ***                  breakpoint: syncing fast-forwards to the last one and pauses
    /// pause                every replay stops here, fast-forward included
    /// </code>
    /// Never throws on bad input: every problem becomes a <see cref="ParseError"/> with its line number.
    /// </summary>
    public static class NwtasParser
    {
        public const string BreakpointToken = "***";
        public const string PauseToken = "pause";
        public const int MaxFramesPerLine = 1_000_000;

        public static ParseResult Parse(string text)
        {
            if (text == null) throw new ArgumentNullException(nameof(text));

            var header = new ScriptHeader();
            var lines = new List<InputLine>();
            var breakpoints = new List<int>();
            var pauses = new List<int>();
            var errors = new List<ParseError>();
            long frame = 0;

            string[] raw = text.Split('\n');
            for (int i = 0; i < raw.Length; i++)
            {
                int lineNo = i + 1;
                string line = StripComment(raw[i]).Trim();
                if (line.Length == 0) continue;

                if (line == BreakpointToken)
                {
                    breakpoints.Add((int)Math.Min(frame, int.MaxValue));
                    continue;
                }

                if (string.Equals(line, PauseToken, StringComparison.OrdinalIgnoreCase))
                {
                    int at = (int)Math.Min(frame, int.MaxValue);
                    if (pauses.Count == 0 || pauses[pauses.Count - 1] != at) pauses.Add(at); // two markers at one frame = one stop
                    continue;
                }

                string[] tokens = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                if (char.IsDigit(tokens[0][0]))
                {
                    InputLine? parsed = ParseInputLine(lineNo, tokens, errors);
                    if (parsed != null)
                    {
                        lines.Add(parsed);
                        frame += parsed.Count;
                    }
                }
                else
                {
                    ParseHeaderLine(lineNo, tokens, header, errors);
                }
            }

            if (frame > int.MaxValue) errors.Add(new ParseError(raw.Length, "script is longer than int.MaxValue frames"));

            return new ParseResult(new TasScript(header, lines, breakpoints, pauses), errors);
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
                case "rerecords":
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int rr) && rr >= 0)
                        header.Rerecords = rr;
                    else
                        errors.Add(new ParseError(lineNo, "rerecords must be a whole number >= 0"));
                    break;
                default:
                    errors.Add(new ParseError(lineNo, $"unknown header '{tokens[0]}' (expected level, timestep, seed, rerecords, a frame count, *** or pause)"));
                    break;
            }
        }

        private static InputLine? ParseInputLine(int lineNo, string[] tokens, List<ParseError> errors)
        {
            if (!int.TryParse(tokens[0], NumberStyles.None, CultureInfo.InvariantCulture, out int count) || count < 1 || count > MaxFramesPerLine)
            {
                errors.Add(new ParseError(lineNo, $"frame count '{tokens[0]}' must be a whole number from 1 to {MaxFramesPerLine}"));
                return null;
            }

            TasButtons buttons = TasButtons.None;
            float? ax = null, ay = null, yaw = null, pitch = null, heading = null;
            float headingMag = 1f;
            bool sawKeys = false;
            int errorsBefore = errors.Count;

            for (int t = 1; t < tokens.Length; t++)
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
            return new InputLine(lineNo, count, buttons, ax, ay, yaw, pitch, heading, headingMag);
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
