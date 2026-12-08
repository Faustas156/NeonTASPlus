using System.Collections.Generic;
using NeonTASPlus.Core.Playback;
using NeonTASPlus.Core.Script;
using Xunit;

namespace NeonTASPlus.Core.Tests
{
    /// <summary>Recording feeds the game the same quantized buttons the script will replay.</summary>
    public class CaptureFeedTests
    {
        private static InputFrame Held(TasButtons b) => new InputFrame(b, null, null, false, 0, 0);

        [Fact]
        public void CapturedFrameDeliversEdgesAgainstThePreviousRecordedFrame()
        {
            var feed = new InputFeed();
            feed.Prepare(new FrameStep(true, InputSource.Live, 3), Timeline.Empty);
            feed.BeginCapture(3, TasButtons.Jump);
            Assert.True(feed.Capture);
            Assert.False(feed.CaptureReady);

            feed.SetCaptured(Held(TasButtons.Jump | TasButtons.Fire));

            Assert.True(feed.CaptureReady);
            Assert.Equal(TasButtons.Fire, feed.Pressed);          // Jump was already held: not a new press
            Assert.Equal(TasButtons.None, feed.Released);
            Assert.True(feed.Frame.Has(TasButtons.Jump));
        }

        [Fact]
        public void RepeatedRenderOfTheSameFrameIsHeldOnly()
        {
            var feed = new InputFeed();
            feed.Prepare(new FrameStep(true, InputSource.Live, 0), Timeline.Empty);
            feed.BeginCapture(0, TasButtons.None);
            feed.SetCaptured(Held(TasButtons.Fire));
            Assert.Equal(TasButtons.Fire, feed.Pressed);

            // Hit-stop: the same frame index renders again; the press must not fire twice.
            feed.Prepare(new FrameStep(true, InputSource.Live, 0), Timeline.Empty);
            feed.BeginCapture(0, TasButtons.None);
            Assert.False(feed.CaptureReady);
            feed.SetCaptured(Held(TasButtons.Fire));
            Assert.Equal(TasButtons.None, feed.Pressed);
            Assert.True(feed.Frame.Has(TasButtons.Fire));
        }

        [Fact]
        public void PrepareClearsCapture()
        {
            var feed = new InputFeed();
            feed.Prepare(new FrameStep(true, InputSource.Live, 0), Timeline.Empty);
            feed.BeginCapture(0, TasButtons.None);
            feed.Prepare(new FrameStep(true, InputSource.Live, 1), Timeline.Empty);
            Assert.False(feed.Capture);
            Assert.False(feed.CaptureReady);
        }

        /// <summary>
        /// The desync: fire pressed, then released and pressed again inside one frame. The recording says "held on
        /// both frames". What the game saw while recording must equal what the replay shows it.
        /// </summary>
        [Fact]
        public void PressEdgesSeenWhileRecordingEqualThoseSeenOnReplay()
        {
            // What the player's fingers did, as the per-frame "held at any point" samples.
            TasButtons[] sampled =
            {
                TasButtons.None, TasButtons.Fire, TasButtons.Fire /* release + re-press in this frame */,
                TasButtons.None, TasButtons.Fire,
            };

            var recordingFeed = new InputFeed();
            var recorded = new List<InputFrame>();
            var seenWhileRecording = new List<TasButtons>();
            TasButtons previous = TasButtons.None;
            for (int f = 0; f < sampled.Length; f++)
            {
                recordingFeed.Prepare(new FrameStep(true, InputSource.Live, f), Timeline.Empty);
                recordingFeed.BeginCapture(f, previous);
                recordingFeed.SetCaptured(Held(sampled[f]));
                seenWhileRecording.Add(recordingFeed.Pressed);
                recorded.Add(recordingFeed.Frame);
                previous = recordingFeed.Frame.Buttons;
            }

            Timeline replay = Timeline.Build(NwtasParser.Parse(ScriptWriter.WriteFrames(recorded, null)).Script);
            var replayFeed = new InputFeed();
            for (int f = 0; f < replay.Count; f++)
            {
                replayFeed.Prepare(new FrameStep(true, InputSource.Script, f), replay);
                Assert.Equal(seenWhileRecording[f], replayFeed.Pressed);
            }
        }
    }
}
