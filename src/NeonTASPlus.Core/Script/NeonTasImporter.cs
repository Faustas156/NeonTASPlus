using System;
using System.Collections.Generic;
using System.Globalization;
using NeonTASPlus.Core.Playback;

namespace NeonTASPlus.Core.Script
{
    /// <summary>
    /// Converts PandorasFox/Neon-TAS ".TAS" files (<c>frame&gt;x,y,yaw,pitch|JFDSRP</c>) to frames.
    /// Neon-TAS semantics: lines are sparse absolute frame indices; move axes and look stick until changed;
    /// buttons are pressed only on frames that have a line. Its letters map as
    /// J=jump, F=fire, D=discard, S=swap, R=restart, P=pause-and-hand-back (becomes a breakpoint / end).
    /// </summary>
    public static class NeonTasImporter
    {
        public sealed class ImportResult
        {
            public ImportResult(List<InputFrame> frames, List<ParseError> errors, int? handBackFrame)
            {
                Frames = frames;
                Errors = errors;
                HandBackFrame = handBackFrame;
            }

            public List<InputFrame> Frames { get; }
            public List<ParseError> Errors { get; }

            /// <summary>Frame of the first P action; the import stops there.</summary>
            public int? HandBackFrame { get; }
        }

        private sealed class Tick
        {
            public float? X, Y, Yaw, Pitch;
            public TasButtons Buttons;
            public bool Pause;
        }

        public static ImportResult Import(string text)
        {
            var ticks = new SortedDictionary<int, Tick>();
            var errors = new List<ParseError>();
            string[] lines = text.Split('\n');

            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].TrimEnd('\r');
                if (line.Trim().Length == 0) continue;
                string[] parts = line.Split('>');
                if (parts.Length != 2 || !int.TryParse(parts[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int idx) || idx < 0)
                {
                    errors.Add(new ParseError(i + 1, "expected 'frame>x,y,yaw,pitch|JFDSRP'"));
                    continue;
                }

                var tick = new Tick();
                string[] io = parts[1].Split('|');
                string[] nums = io[0].Split(',');
                bool bad = false;
                for (int n = 0; n < nums.Length && n < 4; n++)
                {
                    if (nums[n].Trim().Length == 0) continue;
                    if (!float.TryParse(nums[n].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float v)) { bad = true; break; }
                    switch (n)
                    {
                        case 0: tick.X = v; break;
                        case 1: tick.Y = v; break;
                        case 2: tick.Yaw = v; break;
                        case 3: tick.Pitch = v; break;
                    }
                }
                if (bad) { errors.Add(new ParseError(i + 1, "bad number in movement/look values")); continue; }

                string actions = io.Length > 1 ? io[1] : "";
                if (actions.IndexOf('J') >= 0) tick.Buttons |= TasButtons.Jump;
                if (actions.IndexOf('F') >= 0) tick.Buttons |= TasButtons.Fire;
                if (actions.IndexOf('D') >= 0) tick.Buttons |= TasButtons.Discard;
                if (actions.IndexOf('S') >= 0) tick.Buttons |= TasButtons.Swap;
                if (actions.IndexOf('R') >= 0) tick.Buttons |= TasButtons.Restart;
                tick.Pause = actions.IndexOf('P') >= 0;
                ticks[idx] = tick; // Neon-TAS: later line for the same frame wins.
            }

            var frames = new List<InputFrame>();
            int? handBack = null;
            if (ticks.Count == 0) return new ImportResult(frames, errors, null);

            int last = 0;
            foreach (int k in ticks.Keys) last = k;

            float x = 0f, y = 0f, yaw = 0f, pitch = 0f;
            bool hasLook = false;
            for (int f = 0; f <= last; f++)
            {
                TasButtons buttons = TasButtons.None;
                if (ticks.TryGetValue(f, out Tick? t))
                {
                    if (t.Pause) { handBack = f; break; }
                    if (t.X.HasValue) x = t.X.Value;
                    if (t.Y.HasValue) y = t.Y.Value;
                    if (t.Yaw.HasValue) { yaw = t.Yaw.Value; hasLook = true; }
                    if (t.Pitch.HasValue) { pitch = t.Pitch.Value; hasLook = true; }
                    buttons = t.Buttons;
                }

                float cx = Clamp(x), cy = Clamp(y);
                if (IsDigital(cx) && IsDigital(cy))
                {
                    // Plain keyboard values: store as WASD so the converted file reads naturally.
                    if (cx > 0) buttons |= TasButtons.Right; else if (cx < 0) buttons |= TasButtons.Left;
                    if (cy > 0) buttons |= TasButtons.Forward; else if (cy < 0) buttons |= TasButtons.Back;
                    frames.Add(new InputFrame(buttons, null, null, hasLook, yaw, pitch));
                }
                else
                {
                    frames.Add(new InputFrame(buttons, cx, cy, hasLook, yaw, pitch));
                }
            }

            return new ImportResult(frames, errors, handBack);
        }

        /// <summary>
        /// Full conversion to .nwtas text. Neon-TAS ran one tick per physics step at ~60 Hz, so the header uses
        /// timestep 60. Returns null text if nothing could be imported.
        /// </summary>
        public static (string? Text, ImportResult Result) ToNwtas(string tasText, string sourceName)
        {
            ImportResult r = Import(tasText);
            if (r.Frames.Count == 0) return (null, r);

            var sb = new System.Text.StringBuilder();
            sb.Append("# imported from ").Append(sourceName).Append(" (Neon-TAS format)\n");
            sb.Append("# Neon-TAS replayed per physics tick; check timing near hard tricks.\n");
            if (r.HandBackFrame is int hb)
                sb.Append("# the original handed control back (P) at frame ").Append(hb).Append("; import stops there.\n");
            if (r.Errors.Count > 0)
                sb.Append("# ").Append(r.Errors.Count).Append(" unreadable line(s) were skipped, first: ").Append(r.Errors[0]).Append('\n');
            sb.Append(ScriptWriter.Write(new ScriptHeader(), r.Frames));
            return (sb.ToString(), r);
        }

        private static float Clamp(float v) => Math.Max(-1f, Math.Min(1f, v));

        private static bool IsDigital(float v) => v == 0f || v == 1f || v == -1f;
    }
}
