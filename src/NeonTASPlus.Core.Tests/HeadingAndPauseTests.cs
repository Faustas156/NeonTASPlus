using System;
using NeonTASPlus.Core.Playback;
using NeonTASPlus.Core.Script;
using Xunit;

namespace NeonTASPlus.Core.Tests
{
    public class HeadingAndPauseTests
    {
        private static Timeline Tl(string text) => Timeline.Build(NwtasParser.Parse(text).Script);

        // ---- dir= heading ----

        [Fact]
        public void ParsesDirWithAndWithoutMagnitude()
        {
            ParseResult r = NwtasParser.Parse("2 J dir=90,0.5\n1 dir=-45 F\n");
            Assert.True(r.Ok, string.Join("; ", r.Errors));
            Assert.Equal(90f, r.Script.Lines[0].HeadingDeg);
            Assert.Equal(0.5f, r.Script.Lines[0].HeadingMag);
            Assert.Equal(-45f, r.Script.Lines[1].HeadingDeg);
            Assert.Equal(1f, r.Script.Lines[1].HeadingMag);
        }

        [Theory]
        [InlineData("1 dir=abc")]
        [InlineData("1 dir=90,2")]
        [InlineData("1 dir=90,-1")]
        [InlineData("1 dir=90 dir=10")]
        [InlineData("1 W dir=90")]
        [InlineData("1 mv=0.5,0.5 dir=90")]
        public void RejectsBadOrConflictingDir(string line)
        {
            Assert.False(NwtasParser.Parse(line + "\n").Ok);
        }

        [Fact]
        public void HeadingIsRelativeToTheAim()
        {
            InputFrame f = Tl("1 dir=100\n").Frame0();

            f.ResolveMove(100f, out float x, out float y); // looking where we want to go: straight ahead
            Assert.Equal(0f, x, 4);
            Assert.Equal(1f, y, 4);

            f.ResolveMove(10f, out x, out y); // heading is 90 degrees clockwise of the aim: strafe right
            Assert.Equal(1f, x, 4);
            Assert.Equal(0f, y, 4);

            f.ResolveMove(190f, out x, out y); // aim turned 90 the other way: strafe left
            Assert.Equal(-1f, x, 4);
            Assert.Equal(0f, y, 4);
        }

        [Fact]
        public void HeadingMagnitudeScalesTheMove()
        {
            Tl("1 dir=0,0.5\n").Frame0().ResolveMove(0f, out float x, out float y);
            Assert.Equal(0f, x, 4);
            Assert.Equal(0.5f, y, 4);
        }

        [Fact]
        public void HeadingChangesCountAsDifferentFrames()
        {
            Assert.Equal(0, Timeline.FirstDifference(Tl("1 dir=10\n"), Tl("1 dir=20\n")));
            Assert.Equal(0, Timeline.FirstDifference(Tl("1 dir=10\n"), Tl("1 dir=10,0.5\n")));
            Assert.Equal(-1, Timeline.FirstDifference(Tl("1 dir=10\n"), Tl("1 dir=10\n")));
        }

        [Fact]
        public void HeadingRoundTripsThroughTheWriter()
        {
            InputFrame[] frames =
            {
                new InputFrame(TasButtons.Jump, null, null, false, 0, 0, 12.5f, 1f),
                new InputFrame(TasButtons.Jump, null, null, false, 0, 0, 12.5f, 1f),
                new InputFrame(TasButtons.None, null, null, false, 0, 0, -30f, 0.25f),
            };
            string text = ScriptWriter.WriteFrames(frames, null);
            Assert.Equal("0> J dir=12.5\n2> dir=-30,0.25\n3> end\n", text);

            Timeline back = Tl(text);
            Assert.Equal(frames[0], back[0]);
            Assert.Equal(frames[2], back[2]);
        }

        // ---- keyboard diagonals ----

        [Theory]
        [InlineData(0f, 0f, TasButtons.None)]
        [InlineData(1f, 0f, TasButtons.Right)]
        [InlineData(0f, -1f, TasButtons.Back)]
        [InlineData(0.707107f, 0.707107f, TasButtons.Right | TasButtons.Forward)]
        [InlineData(-0.707107f, 0.707107f, TasButtons.Left | TasButtons.Forward)]
        [InlineData(0.7071f, -0.7071f, TasButtons.Right | TasButtons.Back)]
        public void KeyboardAxesSnapToKeys(float x, float y, TasButtons expected)
        {
            Assert.True(InputFrame.TrySnapKeyboard(x, y, out TasButtons keys));
            Assert.Equal(expected, keys);
        }

        [Theory]
        [InlineData(0.5f, 1f)]
        [InlineData(0.3f, 0f)]
        [InlineData(0.9f, 0.4f)]
        [InlineData(1f, 1f)]       // a keyboard never reports this; a stick can't either, but it would not replay as keys
        [InlineData(1f, 0.7071f)]
        public void AnalogAxesStayAnalog(float x, float y)
        {
            Assert.False(InputFrame.TrySnapKeyboard(x, y, out _));
        }

        [Fact]
        public void KeyDiagonalReplaysAsTheAxesTheKeyboardGave()
        {
            InputFrame f = Tl("1 W,D\n").Frame0();
            Assert.Equal(InputFrame.DiagonalAxis, f.MoveX, 6);
            Assert.Equal(InputFrame.DiagonalAxis, f.MoveY, 6);

            InputFrame straight = Tl("1 W\n").Frame0();
            Assert.Equal(0f, straight.MoveX);
            Assert.Equal(1f, straight.MoveY);

            InputFrame opposed = Tl("1 W,A,D\n").Frame0(); // A and D cancel, W stays full
            Assert.Equal(0f, opposed.MoveX);
            Assert.Equal(1f, opposed.MoveY);
        }

        // ---- pause markers ----

        [Fact]
        public void PauseMarkerAcceptsOptionalResumeWord()
        {
            ParseResult r = NwtasParser.Parse("5 W\npause fastforward\n5 W\npause speed\n5 W\n");
            Assert.Empty(r.Errors);
            Assert.Equal(new[] { 5, 10 }, r.Script.PauseFrames);
            Timeline tl = Timeline.Build(r.Script);
            Assert.False(tl.PauseResumesAtSpeed(5));
            Assert.True(tl.PauseResumesAtSpeed(10));
            Assert.Single(NwtasParser.Parse("pause bogus\n").Errors);
        }

        [Fact]
        public void PlayFromStartFastForwardsToLastFastForwardMarker()
        {
            var c = new TasController();
            c.LoadScript(Timeline.Build(NwtasParser.Parse("5 W\npause fastforward\n5 W\n").Script));
            c.PlayFromStart();
            c.OnLevelStarted();
            Assert.Equal(TasMode.FastForward, c.Mode);
            Assert.Equal(5, c.SyncTarget);
        }

        [Fact]
        public void ParsesPauseMarkersAsFrameIndices()
        {
            ParseResult r = NwtasParser.Parse("pause\n5 W\npause\nPAUSE\n3 W\n***\npause\n");
            Assert.True(r.Ok, string.Join("; ", r.Errors));
            Assert.Equal(new[] { 0, 5, 8 }, r.Script.PauseFrames);   // two markers at frame 5 are one stop
            Assert.Equal(new[] { 8 }, r.Script.BreakpointFrames);
            Assert.True(Timeline.Build(r.Script).IsPauseFrame(5));
            Assert.False(Timeline.Build(r.Script).IsPauseFrame(6));
        }

        private static TasController Started(string script, bool resumeFf = true)
        {
            var c = new TasController { ResumeFastForwardAfterPause = resumeFf };
            c.LoadScript(Tl(script));
            return c;
        }

        private static void Steps(TasController c, int rendered)
        {
            for (int i = 0; i < rendered; i++)
            {
                FrameStep s = c.Begin();
                if (s.Simulate) c.End(default);
            }
        }

        [Fact]
        public void FastForwardStopsAtEachMarkerThenResumesFastForwarding()
        {
            TasController c = Started("5 W\npause\n5 W\npause\n5 W\n***\n5 W\n");
            c.PlayFromStart();                      // fast-forwards to the *** at frame 15
            c.OnLevelStarted();
            Assert.Equal(TasMode.FastForward, c.Mode);

            Steps(c, 100);
            Assert.Equal(TasMode.Paused, c.Mode);
            Assert.Equal(5, c.Frame);
            Assert.True(c.PausedAtMarker);

            c.TogglePause();
            Assert.Equal(TasMode.FastForward, c.Mode);
            Steps(c, 100);
            Assert.Equal(10, c.Frame);
            Assert.True(c.PausedAtMarker);

            c.TogglePause();
            Steps(c, 100);
            Assert.Equal(15, c.Frame);              // the *** target
            Assert.False(c.PausedAtMarker);
            Assert.Equal(TasMode.Paused, c.Mode);
            Assert.Equal(TasMode.Playing, c.ResumeMode);
        }

        [Fact]
        public void SpeedPrefResumesPlayingAndDropsTheSyncTarget()
        {
            TasController c = Started("5 W\npause\n20 W\n***\n5 W\n", resumeFf: false);
            c.PlayFromStart();
            c.OnLevelStarted();
            Steps(c, 100);
            Assert.Equal(5, c.Frame);
            Assert.Equal(TasMode.Playing, c.ResumeMode);

            c.TogglePause();
            Assert.Equal(TasMode.Playing, c.Mode);
            Steps(c, 100);
            Assert.Equal(30, c.Frame);              // ran past the *** (frame 25) to the end of the script
            Assert.True(c.PausedAtScriptEnd);
        }

        [Fact]
        public void PlayingAtSpeedAlsoStopsAtMarkers()
        {
            TasController c = Started("4 W\npause\n4 W\n");
            c.PlayFromStart();
            c.OnLevelStarted();
            Assert.Equal(TasMode.Playing, c.Mode);
            Steps(c, 100);
            Assert.Equal(4, c.Frame);
            Assert.True(c.PausedAtMarker);
            Assert.Equal(TasMode.Playing, c.ResumeMode);
        }

        [Fact]
        public void MarkerAtFrameZeroStopsBeforeAnyFrame()
        {
            TasController c = Started("pause\n3 W\n");
            c.PlayFromStart();
            c.OnLevelStarted();
            Assert.Equal(TasMode.Paused, c.Mode);
            Assert.Equal(0, c.Frame);
            Assert.True(c.PausedAtMarker);
            Assert.False(c.Begin().Simulate);

            c.TogglePause();
            Steps(c, 100);
            Assert.Equal(3, c.Frame);
        }

        [Fact]
        public void FrameAdvanceOffAMarkerDoesNotStopOnItAgain()
        {
            TasController c = Started("2 W\npause\n4 W\n");
            c.PlayFromStart();
            c.OnLevelStarted();
            Steps(c, 10);
            Assert.True(c.PausedAtMarker);

            c.FrameAdvance();
            FrameStep s = c.Begin();
            Assert.True(s.Simulate);
            Assert.Equal(InputSource.Script, s.Source);
            c.End(default);
            Assert.Equal(3, c.Frame);
            Assert.False(c.PausedAtMarker);
            Assert.Equal(TasMode.Paused, c.Mode);

            c.TogglePause();
            Steps(c, 10);
            Assert.Equal(6, c.Frame);
        }

        [Fact]
        public void MarkerAtTheLastFrameIsTheScriptEndNotAMarkerStop()
        {
            TasController c = Started("3 W\npause\n");
            c.PlayFromStart();
            c.OnLevelStarted();
            Steps(c, 10);
            Assert.True(c.PausedAtScriptEnd);
            Assert.False(c.PausedAtMarker);
        }

        [Fact]
        public void MarkersBeyondTheSyncTargetStopLaterReplay()
        {
            TasController c = Started("5 W\n***\n5 W\npause\n5 W\n");
            c.PlayFromStart();
            c.OnLevelStarted();
            Steps(c, 100);
            Assert.Equal(5, c.Frame);               // sync target
            Assert.False(c.PausedAtMarker);

            c.TogglePause();                        // continues Playing, then stops on the marker
            Steps(c, 100);
            Assert.Equal(10, c.Frame);
            Assert.True(c.PausedAtMarker);
        }

        [Fact]
        public void ManualPauseDuringFastForwardStillResumesAsPlaying()
        {
            TasController c = Started("50 W\n***\n");
            c.PlayFromStart();
            c.OnLevelStarted();
            Steps(c, 3);
            c.TogglePause();
            Assert.Equal(TasMode.Playing, c.ResumeMode);
        }

        [Fact]
        public void PauseMarkerEditsAloneDoNotCountAsARerecord()
        {
            var c = new TasController();
            c.LoadScript(Tl("5 W\n"));
            Assert.False(c.LoadScript(Tl("5 W\npause\n")));
            Assert.Equal(0, c.Rerecords);
        }

        [Fact]
        public void AimIsOnlyFreeWhilePausedAndRecording()
        {
            TasController c = Started("10 W\n");
            c.PlayFromStart();
            c.OnLevelStarted();
            Steps(c, 3);
            c.TogglePause();
            Assert.False(c.AimWhilePaused);          // a plain pause keeps the aim frozen

            Assert.True(c.StartRecording());         // F6 while paused
            Assert.True(c.AimWhilePaused);

            c.FrameAdvance();
            Assert.True(c.Begin().Simulate);         // F2 records one frame...
            c.End(default);
            Assert.True(c.AimWhilePaused);           // ...and the mouse is free again afterwards

            c.StopRecording();
            Assert.False(c.AimWhilePaused);
        }

        [Fact]
        public void MarkersBeforeTheCutSurviveTruncation()
        {
            string cut = ScriptTextEditor.TruncateFrames("3 W\npause\n4 W\npause\n3 W\n", 5);
            ParseResult r = NwtasParser.Parse(cut);
            Assert.Equal(new[] { 3 }, r.Script.PauseFrames);
        }
    }

    internal static class TimelineTestExtensions
    {
        public static InputFrame Frame0(this Timeline t) => t[0];
    }
}
