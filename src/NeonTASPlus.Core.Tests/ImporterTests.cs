using NeonTASPlus.Core.Playback;
using NeonTASPlus.Core.Script;
using Xunit;

namespace NeonTASPlus.Core.Tests
{
    public class ImporterTests
    {
        [Fact]
        public void SparseTicksExpandWithStickyAxesAndOneShotButtons()
        {
            const string src =
                "00000>0,1,90,0|J     \n" +
                "00003>,,,|  D   \n" +
                "00004>1,,95,|      \n";

            NeonTasImporter.ImportResult r = NeonTasImporter.Import(src);

            Assert.Empty(r.Errors);
            Assert.Equal(5, r.Frames.Count);
            Assert.Equal(TasButtons.Forward | TasButtons.Jump, r.Frames[0].Buttons);
            Assert.Equal(TasButtons.Forward, r.Frames[1].Buttons);        // jump not held
            Assert.Equal(TasButtons.Forward | TasButtons.Discard, r.Frames[3].Buttons);
            Assert.Equal(TasButtons.Forward | TasButtons.Right, r.Frames[4].Buttons);
            Assert.Equal(90f, r.Frames[2].Yaw);
            Assert.Equal(95f, r.Frames[4].Yaw);
            Assert.Null(r.Frames[0].AnalogX);
        }

        [Fact]
        public void AnalogValuesStayAnalogAndPauseStopsImport()
        {
            NeonTasImporter.ImportResult r = NeonTasImporter.Import("0>0.5,0.25,,|\n2>,,,|P\n5>1,1,,|J\n");
            Assert.Equal(2, r.Frames.Count);
            Assert.Equal(2, r.HandBackFrame);
            Assert.Equal(0.5f, r.Frames[1].MoveX);
            Assert.False(r.Frames[0].HasLook);
        }

        [Fact]
        public void ToNwtasProducesAScriptThatReplaysTheSameFrames()
        {
            const string src = "0>0,1,90,0|J\n3>,,,|D\n4>1,,95,|\n6>,,,|P\n";
            var (text, result) = NeonTasImporter.ToNwtas(src, "run.TAS");

            Assert.NotNull(text);
            ParseResult parsed = NwtasParser.Parse(text!); // ! is safe: Assert.NotNull above
            Assert.True(parsed.Ok, string.Join("; ", parsed.Errors));
            Timeline tl = Timeline.Build(parsed.Script);
            Assert.Equal(result.Frames.Count, tl.Count);
            for (int i = 0; i < tl.Count; i++) Assert.Equal(result.Frames[i], tl[i]);
            Assert.Contains("frame 6", text);
            Assert.Equal(60, parsed.Script.Header.Timestep);
        }

        [Fact]
        public void ToNwtasReturnsNullForEmptyInput()
        {
            Assert.Null(NeonTasImporter.ToNwtas("garbage\n", "x.TAS").Text);
        }

        [Fact]
        public void BadLinesAreReported()
        {
            NeonTasImporter.ImportResult r = NeonTasImporter.Import("garbage\n1>x,,,|\n");
            Assert.Equal(2, r.Errors.Count);
            Assert.Equal(1, r.Errors[0].LineNumber);
            Assert.Equal(2, r.Errors[1].LineNumber);
        }
    }
}
