using System.Collections.Generic;
using NwTas.Core.Playback;

namespace NwTas.Core.Script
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

        /// <summary>True when any value that changes the simulation (level, timestep, seed) differs.</summary>
        public bool SimulationEquals(ScriptHeader other) =>
            Level == other.Level && Timestep == other.Timestep && Seed == other.Seed;
    }

    /// <summary>One parsed input line: <c>count [keys] [mv=x,y] [yaw pitch]</c>.</summary>
    public sealed class InputLine
    {
        public InputLine(int lineNumber, int count, TasButtons buttons, float? analogX, float? analogY, float? yaw, float? pitch,
            float? headingDeg = null, float headingMag = 1f)
        {
            LineNumber = lineNumber;
            Count = count;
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
            IReadOnlyList<int>? pauseFrames = null)
        {
            Header = header;
            Lines = lines;
            BreakpointFrames = breakpointFrames;
            PauseFrames = pauseFrames ?? System.Array.Empty<int>();
        }

        public ScriptHeader Header { get; }
        public IReadOnlyList<InputLine> Lines { get; }

        /// <summary>Frame index a <c>***</c> line sits before (the sync target: fast-forward stops with this many frames done).</summary>
        public IReadOnlyList<int> BreakpointFrames { get; }

        /// <summary>Frame index each <c>pause</c> line sits before: every replay stops there, fast-forward included. Ascending, no duplicates.</summary>
        public IReadOnlyList<int> PauseFrames { get; }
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
