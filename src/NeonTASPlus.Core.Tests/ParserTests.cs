using System.Linq;
using NeonTASPlus.Core.Playback;
using NeonTASPlus.Core.Script;
using Xunit;

namespace NeonTASPlus.Core.Tests
{
    public class ParserTests
    {
        [Fact]
        public void ParsesHeaderInputsLookAnalogAndBreakpoints()
        {
            const string text =
                "# my run\n" +
                "level TUT_MOVEMENT\n" +
                "timestep 120\n" +
                "seed 42\n" +
                "rerecords 7\n" +
                "120 W,J   # hold\n" +
                "3 W,D,F 182.5 -60\n" +
                "***\n" +
                "10 mv=0.5,-1\n" +
                "5\n";

            ParseResult r = NwtasParser.Parse(text);

            Assert.True(r.Ok, string.Join("; ", r.Errors));
            Assert.Equal("TUT_MOVEMENT", r.Script.Header.Level);
            Assert.Equal(120, r.Script.Header.Timestep);
            Assert.Equal(42, r.Script.Header.Seed);
            Assert.Equal(7, r.Script.Header.Rerecords);
            Assert.Equal(4, r.Script.Lines.Count);
            Assert.Equal(new[] { 123 }, r.Script.BreakpointFrames);

            InputLine look = r.Script.Lines[1];
            Assert.Equal(7, look.LineNumber);
            Assert.Equal(TasButtons.Forward | TasButtons.Right | TasButtons.Fire, look.Buttons);
            Assert.Equal(182.5f, look.Yaw);
            Assert.Equal(-60f, look.Pitch);

            InputLine analog = r.Script.Lines[2];
            Assert.Equal(0.5f, analog.AnalogX);
            Assert.Equal(-1f, analog.AnalogY);

            Assert.Equal(TasButtons.None, r.Script.Lines[3].Buttons);
        }

        [Fact]
        public void HandlesCrLfAndLowercaseKeys()
        {
            ParseResult r = NwtasParser.Parse("2 w,j\r\n1 a\r\n");
            Assert.True(r.Ok);
            Assert.Equal(TasButtons.Forward | TasButtons.Jump, r.Script.Lines[0].Buttons);
            Assert.Equal(TasButtons.Left, r.Script.Lines[1].Buttons);
        }

        [Theory]
        [InlineData("0 W", 1)]
        [InlineData("5 W,X", 1)]
        [InlineData("5 W J", 1)]
        [InlineData("5 W 90", 1)]
        [InlineData("5 mv=2,0", 1)]
        [InlineData("timestep 5", 1)]
        [InlineData("bogus 1", 1)]
        [InlineData("seed", 1)]
        public void ReportsErrorsWithLineNumbers(string badLine, int expectedErrors)
        {
            ParseResult r = NwtasParser.Parse("10 W\n" + badLine + "\n10 D\n");

            Assert.Equal(expectedErrors, r.Errors.Count);
            Assert.All(r.Errors, e => Assert.Equal(2, e.LineNumber));
            // Good lines around the bad one still parse.
            Assert.Contains(r.Script.Lines, l => l.LineNumber == 1);
            Assert.Contains(r.Script.Lines, l => l.LineNumber == 3);
        }

        [Fact]
        public void EmptyTextIsAnEmptyValidScript()
        {
            ParseResult r = NwtasParser.Parse("");
            Assert.True(r.Ok);
            Assert.Empty(r.Script.Lines);
            Assert.Equal(ScriptHeader.DefaultTimestep, r.Script.Header.Timestep);
        }

        [Fact]
        public void LineNumbersSurviveBlankAndCommentLines()
        {
            ParseResult r = NwtasParser.Parse("\n# c\n\n4 J\n");
            Assert.Equal(4, r.Script.Lines.Single().LineNumber);
        }
    }
}
