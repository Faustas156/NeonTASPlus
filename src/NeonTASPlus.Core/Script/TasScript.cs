using System.Collections.Generic;
using NeonTASPlus.Core.Playback;

namespace NeonTASPlus.Core.Script
{
    /// <summary>Header values from a .nwtas file. Missing keys keep these defaults.</summary>
    public sealed class ScriptHeader
    {
        public const int DefaultTimestep = 60;

        public string? Level { get; set; }

        /// <summary>Simulated frames per second; each frame advances game time by exactly 1/Timestep.</summary>
        public int Timestep { get; set; } = DefaultTimestep;

        /// <summary>Seed for UnityEngine.Random at level start; null means the mod's fixed default.</summary>
        public int? Seed { get; set; }

        public int Rerecords { get; set; }

        public const int DefaultResolutionWidth = 1920;
        public const int DefaultResolutionHeight = 1080;

        /// <summary>
        /// Screen shape the run was made for (<c>resolution 1920x1080</c>). The game's lock-on and fire-spread math
        /// depends on the aspect ratio, so while the TAS runs the mod simulates this aspect whatever the real window is.
        /// Null (header missing) means 1920x1080.
        /// </summary>
        public int? ResolutionWidth { get; set; }
        public int? ResolutionHeight { get; set; }

        public const float DefaultFov = 80f;

        /// <summary>
        /// Vertical field of view (degrees, the game's FOV setting) the run was made with (<c>fov 60</c>). The game's fire and
        /// target rays depend on it, so the mod simulates this value whatever the player's own setting is. Null means 80.
        /// </summary>
        public float? Fov { get; set; }

        /// <summary>Width / height of the simulated screen.</summary>
        public float AspectRatio =>
            (float)(ResolutionWidth ?? DefaultResolutionWidth) / (ResolutionHeight ?? DefaultResolutionHeight);

        /// <summary>True when any value that changes the simulation (level, timestep, seed, aspect, fov) differs.</summary>
        public bool SimulationEquals(ScriptHeader other) =>
            Level == other.Level && Timestep == other.Timestep && Seed == other.Seed && AspectRatio == other.AspectRatio &&
            (Fov ?? DefaultFov) == (other.Fov ?? DefaultFov);
    }

    /// <summary>
    /// One parsed input line: <c>frame&gt; [keys] [mv=x,y] [yaw pitch]</c> (or the older <c>count [keys] ...</c>).
    /// A line lasts from its start frame until the next line starts.
    /// </summary>
    public sealed class InputLine
    {
        public InputLine(int lineNumber, int count, TasButtons buttons, float? analogX, float? analogY, float? yaw, float? pitch,
            float? headingDeg = null, float headingMag = 1f, int startFrame = 0, bool anchored = false)
        {
            LineNumber = lineNumber;
            Count = count;
            StartFrame = startFrame;
            Anchored = anchored;
            Buttons = buttons;
            AnalogX = analogX;
            AnalogY = analogY;
            Yaw = yaw;
            Pitch = pitch;
            HeadingDeg = headingDeg;
            HeadingMag = headingMag;
        }

        /// <summary>World-space move heading from <c>dir=deg[,mag]</c>, or null.</summary>
        public float? HeadingDeg { get; }
        public float HeadingMag { get; }

        /// <summary>1-based line number in the source text.</summary>
        public int LineNumber { get; }
        public int Count { get; }

        /// <summary>Frame this line starts on (0-based).</summary>
        public int StartFrame { get; }

        /// <summary>True for <c>frame&gt;</c> lines, false for the older count-prefixed lines.</summary>
        public bool Anchored { get; }
        public TasButtons Buttons { get; }
        public float? AnalogX { get; }
        public float? AnalogY { get; }

        /// <summary>Absolute look; null keeps the previous look (sticky).</summary>
        public float? Yaw { get; }
        public float? Pitch { get; }
    }

    public readonly struct ParseError
    {
        public ParseError(int lineNumber, string message)
        {
            LineNumber = lineNumber;
            Message = message;
        }

        public int LineNumber { get; }
        public string Message { get; }

        public override string ToString() => $"line {LineNumber}: {Message}";
    }

    /// <summary>Parsed script: header, input lines in order, and breakpoints (as frame indices).</summary>
    public sealed class TasScript
    {
        public TasScript(ScriptHeader header, IReadOnlyList<InputLine> lines, IReadOnlyList<int> breakpointFrames,
            IReadOnlyList<int>? pauseFrames = null, IReadOnlyCollection<int>? pauseSpeedFrames = null, IReadOnlyList<int>? pauseFastForwardFrames = null,
            int? endLineNumber = null)
        {
            EndLineNumber = endLineNumber;
            Header = header;
            Lines = lines;
            BreakpointFrames = breakpointFrames;
            PauseFrames = pauseFrames ?? System.Array.Empty<int>();
            PauseSpeedFrames = pauseSpeedFrames ?? System.Array.Empty<int>();
            PauseFastForwardFrames = pauseFastForwardFrames ?? System.Array.Empty<int>();
        }

        public ScriptHeader Header { get; }
        public IReadOnlyList<InputLine> Lines { get; }

        /// <summary>1-based line number of the closing <c>N&gt; end</c> line, or null if the file has none.</summary>
        public int? EndLineNumber { get; }

        /// <summary>Frame index a <c>***</c> line sits before (the sync target: fast-forward stops with this many frames done).</summary>
        public IReadOnlyList<int> BreakpointFrames { get; }

        /// <summary>Frame index each <c>pause</c> line sits before: every replay stops there, fast-forward included. Ascending, no duplicates.</summary>
        public IReadOnlyList<int> PauseFrames { get; }

        /// <summary>Subset of <see cref="PauseFrames"/> whose marker said <c>pause speed</c>: continuing from there plays at normal speed instead of fast-forwarding.</summary>
        public IReadOnlyCollection<int> PauseSpeedFrames { get; }

        /// <summary>Frames of markers written <c>pause fastforward</c>: like a <c>***</c>, a sync fast-forwards to the last of these and stops.</summary>
        public IReadOnlyList<int> PauseFastForwardFrames { get; }
    }

    public sealed class ParseResult
    {
        public ParseResult(TasScript script, IReadOnlyList<ParseError> errors)
        {
            Script = script;
            Errors = errors;
        }

        public TasScript Script { get; }
        public IReadOnlyList<ParseError> Errors { get; }
        public bool Ok => Errors.Count == 0;
    }
}
