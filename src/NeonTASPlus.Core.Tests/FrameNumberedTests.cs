using System.Collections.Generic;
using System.Linq;
using NeonTASPlus.Core.Playback;
using NeonTASPlus.Core.Script;
using Xunit;

namespace NeonTASPlus.Core.Tests
{
    public class FrameNumberedTests
    {
        private static Timeline Tl(string text) => Timeline.Build(NwtasParser.Parse(text).Script);

        [Fact]
        public void LinesLastUntilTheNextOneStarts()
        {
            ParseResult r = NwtasParser.Parse("0> W 10 0\n3> W,J\n5> end\n");
            Assert.True(r.Ok);
            Assert.Equal(new[] { 3, 2 }, r.Script.Lines.Select(l => l.Count));
            Assert.Equal(new[] { 0, 3 }, r.Script.Lines.Select(l => l.StartFrame));
            Assert.Equal(3, r.Script.EndLineNumber);
            Timeline tl = Timeline.Build(r.Script);
            Assert.Equal(5, tl.Count);
            Assert.Equal(TasButtons.Forward | TasButtons.Jump, tl[4].Buttons);
            Assert.Equal(10f, tl[4].Yaw); // look is sticky
        }

        [Fact]
        public void SpacingAroundTheArrowDoesNotMatter()
        {
            Timeline a = Tl("0> W\n2>W,J\n4 > end\n");
            Assert.Equal(-1, Timeline.FirstDifference(a, Tl("0>W\n2> W,J\n4>end\n")));
            Assert.Equal(4, a.Count);
        }

        [Fact]
        public void PlusPrefixIsRelativeToThePreviousLineStart()
        {
            ParseResult r = NwtasParser.Parse("0> W\n+3> W,J\n+2> A\n+1> end\n");
            Assert.True(r.Ok);
            Assert.Equal(new[] { 0, 3, 5 }, r.Script.Lines.Select(l => l.StartFrame));
            Assert.Equal(6, Timeline.Build(r.Script).Count);
        }

        [Fact]
        public void WithoutAnEndLineTheLastLineLastsOneFrame()
        {
            ParseResult r = NwtasParser.Parse("0> W\n4> J\n");
            Assert.True(r.Ok);
            Assert.Null(r.Script.EndLineNumber);
            Assert.Equal(5, Timeline.Build(r.Script).Count);
        }

        [Fact]
        public void KeylessLineMeansNothingHeld()
        {
            Timeline tl = Tl("0> W\n2>\n3> end\n");
            Assert.Equal(TasButtons.None, tl[2].Buttons);
        }

        [Fact]
        public void MarkersSitWhereTheNextLineStarts()
        {
            // The user's example: pause markers between frame lines.
            ParseResult r = NwtasParser.Parse(
                "0> W\n224> W,J 0 -20\npause fastforward\n225> W\npause fastforward\n227> W,F,E 15 -30\n228> W\n245> W,F 26.59 -39\npause\n246> W\n247> end\n");
            Assert.True(r.Ok, string.Join("; ", r.Errors));
            Assert.Equal(new[] { 225, 227, 246 }, r.Script.PauseFrames);
            Assert.Equal(new[] { 225, 227 }, r.Script.PauseFastForwardFrames);
        }

        [Fact]
        public void BreakpointAndMarkersAfterTheLastLineLandOnTheEndFrame()
        {
            ParseResult r = NwtasParser.Parse("0> W\n***\n5> end\npause\n");
            Assert.True(r.Ok);
            Assert.Equal(new[] { 5 }, r.Script.BreakpointFrames);
            Assert.Equal(new[] { 5 }, r.Script.PauseFrames);
        }

        [Theory]
        [InlineData("3> W\n", "first line must start at frame 0")]
        [InlineData("0> W\n5> W\n5> J\n", "must come after")]
        [InlineData("0> W\n5> W\n3> J\n", "must come after")]
        [InlineData("0> W\n2> end\n3> W\n", "nothing can follow")]
        [InlineData("0> W\n2 J\n", "can't mix")]
        [InlineData("2 J\n0> W\n", "can't mix")]
        [InlineData("0> end\n", "needs at least one input line")]
        [InlineData("0> X\n", "unknown key")]
        [InlineData("resolution wide\n", "resolution must look like")]
        public void BadFrameNumberedFilesAreReportedNotThrown(string text, string expectedFragment)
        {
            ParseResult r = NwtasParser.Parse(text);
            Assert.Contains(r.Errors, e => e.Message.Contains(expectedFragment));
        }

        [Fact]
        public void ErrorsCarryTheLineNumber()
        {
            ParseResult r = NwtasParser.Parse("0> W\n\n9> W\n4> J\n");
            Assert.Equal(4, r.Errors.Single().LineNumber);
        }

        [Fact]
        public void CountStyleFilesStillParse()
        {
            ParseResult r = NwtasParser.Parse("3 W\npause\n2 J\n");
            Assert.True(r.Ok);
            Assert.All(r.Script.Lines, l => Assert.False(l.Anchored));
            Assert.Equal(new[] { 0, 3 }, r.Script.Lines.Select(l => l.StartFrame));
            Assert.Equal(new[] { 3 }, r.Script.PauseFrames);
        }

        [Fact]
        public void ResolutionHeaderSetsTheSimulatedAspect()
        {
            ScriptHeader plain = NwtasParser.Parse("0> W\n").Script.Header;
            Assert.Equal(16f / 9f, plain.AspectRatio);

            ScriptHeader wide = NwtasParser.Parse("resolution 1920x1200\n0> W\n").Script.Header;
            Assert.Equal(1920, wide.ResolutionWidth);
            Assert.Equal(1200, wide.ResolutionHeight);
            Assert.Equal(1.6f, wide.AspectRatio);
            Assert.False(plain.SimulationEquals(wide));
            Assert.True(plain.SimulationEquals(NwtasParser.Parse("resolution 2560x1440\n0> W\n").Script.Header)); // same shape
        }

        [Fact]
        public void ChangingTheResolutionRestartsTheSyncFromFrameZero()
        {
            Assert.Equal(0, Timeline.FirstDifference(Tl("0> W\n5> end\n"), Tl("resolution 1920x1200\n0> W\n5> end\n")));
        }

        [Fact]
        public void WriterOutputParsesBackAndStampsTheResolution()
        {
            var frames = new List<InputFrame>
            {
                new InputFrame(TasButtons.Forward, null, null, true, 5f, 1f),
                new InputFrame(TasButtons.Forward, null, null, true, 5f, 1f),
                new InputFrame(TasButtons.Forward | TasButtons.Jump, null, null, true, 5f, 1f),
            };
            string text = ScriptWriter.Write(new ScriptHeader(), frames);
            Assert.Contains("resolution 1920x1080", text);
            Assert.Contains("0> W 5 1\n2> W,J\n3> end\n", text);
            Timeline back = Tl(text);
            Assert.Equal(3, back.Count);
            Assert.Equal(frames[0], back[0]);
            Assert.Equal(frames[2], back[2]);
        }

        [Fact]
        public void TruncateKeepsTheLineTheCutFallsInAndDropsTheEndLine()
        {
            const string src = "seed 1\n0> W # a\n10> J\n***\n15> D\n20> end\n";
            Assert.Equal("seed 1\n0> W # a\n10> J\n***\n", ScriptTextEditor.TruncateFrames(src, 15));
            Assert.Equal("seed 1\n0> W # a\n10> J\n", ScriptTextEditor.TruncateFrames(src, 12).Replace("***\n", ""));
            Assert.Equal("seed 1\n", ScriptTextEditor.TruncateFrames(src, 0));
            Assert.Equal("seed 1\n0> W # a\n10> J\n***\n15> D\n", ScriptTextEditor.TruncateFrames(src, 20));
            Assert.Equal(src, ScriptTextEditor.TruncateFrames(src, 100));
        }

        [Fact]
        public void SplicingOntoAFrameNumberedFileReplaysExactly()
        {
            const string src = "seed 2\n0> W 90 0\n10> J\n15> end\n";
            var rec = new List<InputFrame>
            {
                new InputFrame(TasButtons.Right, null, null, true, 90f, 0f),
                new InputFrame(TasButtons.Right, null, null, true, 91.5f, -2f),
            };
            string text = ScriptTextEditor.SpliceRecording(src, 12, rec, (90f, 0f), "recorded");
            Assert.Equal("seed 2\n0> W 90 0\n10> J\n# recorded\n12> D\n13> D 91.5 -2\n14> end\n", text);
            Timeline tl = Tl(text);
            Assert.Equal(14, tl.Count);
            Assert.Equal(rec[0], tl[12]);
            Assert.Equal(rec[1], tl[13]);
        }

        [Fact]
        public void RecordingFromFrameZeroLeavesNoRecordedStamps()
        {
            const string stamp = "recorded 2026-12-08 16:24 from frame 0, 209 frames (level ended)";
            string src = "# my notes\nseed 2\n# " + stamp + "\n# " + stamp + "\n0> W 90 0\n10> J\n15> end\n";
            var rec = new List<InputFrame> { new InputFrame(TasButtons.Right, null, null, true, 90f, 0f) };

            string text = ScriptTextEditor.SpliceRecording(src, 0, rec, null, stamp);

            Assert.DoesNotContain("# recorded", text); // old stamps dropped, no new one added
            Assert.Contains("# my notes", text);        // a comment the user wrote stays
            Assert.Equal(1, Tl(text).Count);
        }

        [Fact]
        public void RecordingFromTheMiddleStillStampsAndKeepsUserComments()
        {
            const string src = "# recorded by hand\n0> W 90 0\n10> J\n15> end\n";
            var rec = new List<InputFrame> { new InputFrame(TasButtons.Right, null, null, true, 90f, 0f) };

            string text = ScriptTextEditor.SpliceRecording(src, 12, rec, (90f, 0f), "recorded 2026-12-08 16:24 from frame 12, 1 frames (stopped)");

            Assert.Contains("# recorded 2026-12-08 16:24 from frame 12", text);
            Assert.Contains("# recorded by hand", text);
        }

        [Fact]
        public void ConverterKeepsEverythingButTheLeadingNumber()
        {
            const string old = "# my run\nlevel X\ntimestep 60\n\n18 W 9.2 -1.69\n1 W,Q # note\n***\n  3\npause\n2 J\n";
            string? converted = ScriptConverter.ToFrameNumbered(old);
            Assert.Equal("# my run\nlevel X\ntimestep 60\n\n0> W 9.2 -1.69\n18> W,Q # note\n***\n  19> \npause\n22> J\n24> end\n"
                .Replace("  19> \n", "  19>\n"), converted);
            Assert.Equal(-1, Timeline.FirstDifference(Tl(old), Tl(converted!)));
            Assert.Equal(NwtasParser.Parse(old).Script.PauseFrames, NwtasParser.Parse(converted!).Script.PauseFrames);
            Assert.Equal(NwtasParser.Parse(old).Script.BreakpointFrames, NwtasParser.Parse(converted!).Script.BreakpointFrames);
        }

        [Fact]
        public void ConverterKeepsWindowsLineEndingsAndSkipsFilesItCannotImprove()
        {
            string? converted = ScriptConverter.ToFrameNumbered("2 W\r\n1 J\r\n");
            Assert.Equal("0> W\r\n2> J\r\n3> end\r\n", converted);
            Assert.Null(ScriptConverter.ToFrameNumbered(converted!));      // already frame-numbered
            Assert.Null(ScriptConverter.ToFrameNumbered("timestep 60\n"));  // no input lines
            Assert.Null(ScriptConverter.ToFrameNumbered("2 Z\n"));          // has errors: leave it alone
        }

        [Fact]
        public void ImporterOutputIsFrameNumbered()
        {
            (string? text, _) = NeonTasImporter.ToNwtas("0>0,1,0,0\n3>0,1,0,0|J\n5>0,1,0,0\n", "x.TAS");
            Assert.NotNull(text);
            Assert.Contains("0> W 0 0\n3> W,J\n4> W\n", text);
            Assert.True(NwtasParser.Parse(text!).Ok);
        }
    }
}
