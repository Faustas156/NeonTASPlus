using NeonTASPlus.Core.Playback;
using NeonTASPlus.Core.Script;
using Xunit;

namespace NeonTASPlus.Core.Tests
{
    public class InputFeedTests
    {
        private static readonly Timeline Tl = Timeline.Build(NwtasParser.Parse("1 J\n2 W\n1 W,F 90 0\n").Script);

        [Fact]
        public void EdgesOnlyOnFirstSimulationOfAFrame()
        {
            var feed = new InputFeed();

            feed.Prepare(new FrameStep(true, InputSource.Script, 0), Tl);
            Assert.True(feed.Inject);
            Assert.Equal(TasButtons.Jump, feed.Pressed);

            // Same frame again (game time didn't move, e.g. hit-stop): held, no second press.
            feed.Prepare(new FrameStep(true, InputSource.Script, 0), Tl);
            Assert.Equal(TasButtons.None, feed.Pressed);
            Assert.True(feed.Frame.Has(TasButtons.Jump));

            feed.Prepare(new FrameStep(true, InputSource.Script, 1), Tl);
            Assert.Equal(TasButtons.Forward, feed.Pressed);
            Assert.Equal(TasButtons.Jump, feed.Released);
        }

        [Fact]
        public void FrozenFramesHoldThePreviousFrameAndDoNotConsumeEdges()
        {
            var feed = new InputFeed();
            feed.Prepare(new FrameStep(true, InputSource.Script, 2), Tl);

            feed.Prepare(new FrameStep(false, InputSource.Script, 3), Tl);
            Assert.True(feed.Frozen);
            Assert.Equal(TasButtons.Forward, feed.Frame.Buttons); // frame 2 held
            Assert.Equal(TasButtons.None, feed.Pressed);

            // Unpause: frame 3 still gets its fire press.
            feed.Prepare(new FrameStep(true, InputSource.Script, 3), Tl);
            Assert.Equal(TasButtons.Fire, feed.Pressed);
            Assert.True(feed.Frame.HasLook);
        }

        [Fact]
        public void LookSnapsOnlyOnTheFirstFrameOfALookLine()
        {
            Timeline tl = Timeline.Build(NwtasParser.Parse("2 W 90 0\n2 W\n1 W 90 0\n").Script);
            var feed = new InputFeed();
            var applied = new bool[tl.Count];
            for (int f = 0; f < tl.Count; f++)
            {
                feed.Prepare(new FrameStep(true, InputSource.Script, f), tl);
                applied[f] = feed.ApplyLook;
                feed.Prepare(new FrameStep(true, InputSource.Script, f), tl); // hit-stop repeat: no re-snap
                Assert.False(feed.ApplyLook);
            }
            Assert.Equal(new[] { true, false, false, false, true }, applied);
            Assert.True(tl[3].HasLook); // sticky value still known for the HUD
        }

        [Fact]
        public void ResetEdgesReDeliversFrameZeroAfterRestart()
        {
            var feed = new InputFeed();
            feed.Prepare(new FrameStep(true, InputSource.Script, 0), Tl);
            feed.ResetEdges();
            feed.Prepare(new FrameStep(true, InputSource.Script, 0), Tl);
            Assert.Equal(TasButtons.Jump, feed.Pressed);
        }

        [Fact]
        public void LiveAndNeutralSources()
        {
            var feed = new InputFeed();
            feed.Prepare(new FrameStep(true, InputSource.Live, 0), Tl);
            Assert.False(feed.Inject);

            feed.Prepare(new FrameStep(true, InputSource.Neutral, 0), Tl);
            Assert.True(feed.Inject);
            Assert.Equal(TasButtons.None, feed.Frame.Buttons);

            feed.Prepare(new FrameStep(true, InputSource.Script, 99), Tl); // past the end
            Assert.True(feed.Inject);
            Assert.Equal(TasButtons.None, feed.Frame.Buttons);
        }
    }
}
