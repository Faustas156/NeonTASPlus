using System.Collections.Generic;
using NeonTASPlus.Core.Playback;
using NeonTASPlus.Core.Script;
using Xunit;

namespace NeonTASPlus.Core.Tests
{
    public class TimelineAndWriterTests
    {
        private static Timeline Tl(string text)
        {
            ParseResult r = NwtasParser.Parse(text);
            Assert.True(r.Ok, string.Join("; ", r.Errors));
            return Timeline.Build(r.Script);
        }

        [Fact]
        public void ExpandsCountsAndKeepsLookSticky()
        {
            Timeline tl = Tl("2 W\n1 J 90 -10\n2 D\n");

            Assert.Equal(5, tl.Count);
            Assert.False(tl[0].HasLook);
            Assert.Equal(1f, tl[0].MoveY);
            Assert.True(tl[2].HasLook);
            Assert.Equal(90f, tl[4].Yaw);
            Assert.Equal(-10f, tl[4].Pitch);
            Assert.Equal(1f, tl[4].MoveX);
            Assert.Equal(2, tl.LineOf(2));
            Assert.Equal(3, tl.LineOf(3));
            Assert.Equal(0, tl.LineOf(99));
        }

        [Fact]
        public void PressAndReleaseEdgesMatchGetButtonDownUp()
        {
            Timeline tl = Tl("1 J\n2\n2 J\n");

            Assert.True(tl.Pressed(0, TasButtons.Jump));   // first frame counts as a press
            Assert.True(tl.Released(1, TasButtons.Jump));
            Assert.False(tl.Released(2, TasButtons.Jump));
            Assert.True(tl.Pressed(3, TasButtons.Jump));
            Assert.False(tl.Pressed(4, TasButtons.Jump)); // held, not re-pressed
        }

        [Fact]
        public void OppositeKeysCancelAndAnalogOverridesWasd()
        {
            Timeline tl = Tl("1 A,D\n1 W mv=0.25,0.5\n");
            Assert.Equal(0f, tl[0].MoveX);
            Assert.Equal(0.25f, tl[1].MoveX);
            Assert.Equal(0.5f, tl[1].MoveY);
        }

        [Fact]
        public void FirstDifferenceFindsEditsAppendsAndHeaderChanges()
        {
            Timeline a = Tl("10 W\n5 J\n");
            Assert.Equal(-1, Timeline.FirstDifference(a, Tl("# comment only\n10 W\n5 J\n")));
            Assert.Equal(-1, Timeline.FirstDifference(a, Tl("5 W\n5 W\n5 J\n")));   // same frames, different split
            Assert.Equal(12, Timeline.FirstDifference(a, Tl("10 W\n2 J\n3 D\n")));
            Assert.Equal(15, Timeline.FirstDifference(a, Tl("10 W\n5 J\n3 D\n")));   // appended
            Assert.Equal(8, Timeline.FirstDifference(a, Tl("8 W\n")));               // shortened
            Assert.Equal(0, Timeline.FirstDifference(a, Tl("seed 3\n10 W\n5 J\n")));
            Assert.Equal(-1, Timeline.FirstDifference(a, Tl("rerecords 9\n10 W\n5 J\n"))); // bookkeeping only
            // Re-stating the same aim is a new snap (it would undo a turn the game made in between).
            Assert.Equal(5, Timeline.FirstDifference(Tl("10 W 90 0\n"), Tl("5 W 90 0\n5 W 90 0\n")));
        }

        [Fact]
        public void WriterRoundTripsExactly()
        {
            const string src = "level X\ntimestep 60\nseed 1\nrerecords 3\n\n3 W,J\n2 W 182.123 -60.5\n4 mv=0.3,-0.7\n1 Q,E,R\n";
            ParseResult first = NwtasParser.Parse(src);
            Timeline tl = Timeline.Build(first.Script);

            var frames = new List<InputFrame>();
            for (int i = 0; i < tl.Count; i++) frames.Add(tl[i]);
            string written = ScriptWriter.Write(first.Script.Header, frames);

            Timeline again = Timeline.Build(NwtasParser.Parse(written).Script);
            Assert.Equal(-1, Timeline.FirstDifference(tl, again));
            Assert.Equal(3, NwtasParser.Parse(written).Script.Header.Rerecords);
            // Look is written once, not on every following line.
            Assert.Single(System.Text.RegularExpressions.Regex.Matches(written, "182.123"));
        }

        [Fact]
        public void SetHeaderValueReplacesInPlaceOrInserts()
        {
            Assert.Equal("level A\r\nrerecords 5 # n\r\n3 W\r\n",
                ScriptTextEditor.SetHeaderValue("level A\r\nrerecords 4 # n\r\n3 W\r\n", "rerecords", "5"));
            Assert.Equal("rerecords 1\n3 W\n", ScriptTextEditor.SetHeaderValue("3 W\n", "rerecords", "1"));
        }

        [Fact]
        public void SpliceRecordingCutsAppendsAndReplaysExactly()
        {
            const string src = "seed 2\n10 W 90 0\n5 J\n";
            var rec = new List<InputFrame>
            {
                new InputFrame(TasButtons.Right, null, null, true, 90f, 0f),
                new InputFrame(TasButtons.Right, null, null, true, 91.5f, -2f),
            };

            string text = ScriptTextEditor.SpliceRecording(src, 12, rec, (90f, 0f), "recorded");

            // The count-style source is upgraded to frame numbers; the recording continues at frame 12.
            Assert.Equal("seed 2\n0> W 90 0\n10> J\n# recorded\n12> D\n13> D 91.5 -2\n14> end\n", text);
            Timeline tl = Tl(text);
            Assert.Equal(14, tl.Count);
            Assert.Equal(rec[1], tl[13]);
            Assert.Equal(rec[0], tl[12]);
        }

        [Fact]
        public void TruncateFramesSplitsTheLineTheCutFallsIn()
        {
            const string src = "seed 1\n10 W # a\n***\n5 J\n7 D\n";
            Assert.Equal("seed 1\n10 W # a\n***\n2 J\n", ScriptTextEditor.TruncateFrames(src, 12));
            Assert.Equal("seed 1\n10 W # a\n***\n", ScriptTextEditor.TruncateFrames(src, 10));
            Assert.Equal("seed 1\n", ScriptTextEditor.TruncateFrames(src, 0));
            Assert.Equal(src, ScriptTextEditor.TruncateFrames(src, 100));
        }
    }
}
