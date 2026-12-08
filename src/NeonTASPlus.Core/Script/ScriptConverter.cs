using System.Globalization;

namespace NeonTASPlus.Core.Script
{
    /// <summary>One-time upgrade of older count-style scripts (<c>120 W,J</c>) to frame-numbered ones (<c>195&gt; W,J</c>).</summary>
    public static class ScriptConverter
    {
        /// <summary>
        /// Returns the converted text, or null when there is nothing to convert (already frame-numbered, no input lines)
        /// or the file has parse errors (it is left alone so the errors can be fixed first). Comments, header lines,
        /// <c>***</c> and <c>pause</c> lines, blank lines and the line endings are kept as they were.
        /// </summary>
        public static string? ToFrameNumbered(string text)
        {
            ParseResult parsed = NwtasParser.Parse(text);
            if (!parsed.Ok || parsed.Script.Lines.Count == 0 || parsed.Script.Lines[0].Anchored) return null;

            string newline = text.Contains("\r\n") ? "\r\n" : "\n";
            string[] lines = text.Split('\n');
            int total = 0;
            foreach (InputLine l in parsed.Script.Lines)
            {
                string line = lines[l.LineNumber - 1];
                string trimmed = line.TrimStart();
                int lead = line.Length - trimmed.Length;
                int countLen = 0;
                while (countLen < trimmed.Length && char.IsDigit(trimmed[countLen])) countLen++;
                lines[l.LineNumber - 1] = line.Substring(0, lead) + l.StartFrame.ToString(CultureInfo.InvariantCulture) + ">" + trimmed.Substring(countLen);
                total = l.StartFrame + l.Count;
            }

            string result = string.Join("\n", lines);
            if (result.Length > 0 && !result.EndsWith("\n", System.StringComparison.Ordinal)) result += newline;
            return result + total.ToString(CultureInfo.InvariantCulture) + "> end" + newline;
        }
    }
}
