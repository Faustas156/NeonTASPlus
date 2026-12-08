using NeonTASPlus.Core.Playback;
using NeonTASPlus.Core.Script;
using Xunit;

namespace NeonTASPlus.Core.Tests
{
    public class ControllerTests
    {
        private static Timeline Tl(string text) => Timeline.Build(NwtasParser.Parse(text).Script);

        /// <summary>Simulate rendered frames the way the mod does.</summary>
        private static int Run(TasController c, int renderedFrames)
        {
            int simulated = 0;
            for (int i = 0; i < renderedFrames; i++)
            {
                FrameStep s = c.Begin();
                if (!s.Simulate) continue;
                c.End(new InputFrame(TasButtons.Jump, null, null, false, 0, 0));
                simulated++;
            }
            return simulated;
        }

        [Fact]
        public void PlayFromStartPlaysThenPausesAtEndAndHandsBackLive()
        {
            var c = new TasController();
            c.LoadScript(Tl("5 W\n"));
            c.PlayFromStart();
            Assert.True(c.NeedsRestart);

            c.OnLevelStarted();
            Assert.Equal(TasMode.Playing, c.Mode);
            Assert.Equal(InputSource.Script, c.Begin().Source);
            Run(c, 10);

            Assert.Equal(TasMode.Paused, c.Mode);
            Assert.Equal(5, c.Frame);
            Assert.False(c.Begin().Simulate);

            c.TogglePause();
            Assert.Equal(TasMode.Live, c.Mode);
            Assert.Equal(InputSource.Live, c.Begin().Source);
        }

        [Fact]
        public void EndPauseFlagIsSetAtScriptEndAndClearedByUnpause()
        {
            var c = new TasController();
            c.LoadScript(Tl("5 W\n"));
            c.PlayFromStart();
            c.OnLevelStarted();
            Run(c, 3);
            c.TogglePause();
            Assert.False(c.PausedAtScriptEnd); // a manual pause mid-script is not "the end"
            c.TogglePause();
            Run(c, 5);

            Assert.True(c.PausedAtScriptEnd);
            c.TogglePause();
            Assert.False(c.PausedAtScriptEnd);
            c.TogglePause();                   // pausing again later while live: no end banner
            Assert.False(c.PausedAtScriptEnd);
        }

        [Fact]
        public void KeepRunningAtEndGoesStraightToLive()
        {
            var c = new TasController { PauseAtScriptEnd = false };
            c.LoadScript(Tl("5 W\n"));
            c.PlayFromStart();
            c.OnLevelStarted();

            Assert.Equal(10, Run(c, 10));      // never stops simulating
            Assert.Equal(TasMode.Live, c.Mode);
            Assert.False(c.PausedAtScriptEnd);
        }

        [Fact]
        public void PauseHoldsTimeAndFrameAdvanceStepsExactlyOne()
        {
            var c = new TasController();
            c.LoadScript(Tl("100 W\n"));
            c.PlayFromStart();
            c.OnLevelStarted();
            Run(c, 3);

            c.TogglePause();
            Assert.Equal(0, Run(c, 20));
            Assert.Equal(3, c.Frame);

            c.FrameAdvance();
            Assert.Equal(1, Run(c, 20));
            Assert.Equal(4, c.Frame);
            Assert.Equal(TasMode.Paused, c.Mode);

            c.TogglePause();
            Assert.Equal(TasMode.Playing, c.Mode);
        }

        [Fact]
        public void EditingTheFileCountsRerecordAndFastForwardsToFirstChange()
        {
            var c = new TasController();
            c.LoadScript(Tl("rerecords 10\n30 W\n30 J\n"));
            Assert.Equal(10, c.Rerecords);

            Assert.True(c.LoadScript(Tl("rerecords 10\n30 W\n5 J\n25 D\n")));
            Assert.Equal(11, c.Rerecords);
            Assert.True(c.NeedsRestart);
            Assert.Equal(35, c.SyncTarget);

            c.OnLevelStarted();
            Assert.Equal(TasMode.FastForward, c.Mode);
            Run(c, 100);
            Assert.Equal(TasMode.Paused, c.Mode);
            Assert.Equal(35, c.Frame);
            Assert.Equal(TasMode.Playing, c.ResumeMode);
        }

        [Fact]
        public void BreakpointWinsOverFirstChangeAndNoChangeDoesNothing()
        {
            var c = new TasController();
            c.LoadScript(Tl("30 W\n***\n30 J\n"));
            Assert.False(c.LoadScript(Tl("30 W # comment\n***\n30 J\n")));
            Assert.Equal(0, c.Rerecords);

            Assert.True(c.LoadScript(Tl("30 W\n***\n30 D\n")));
            Assert.Equal(30, c.SyncTarget);
        }

        [Fact]
        public void SyncToFrameZeroPausesImmediately()
        {
            var c = new TasController();
            c.LoadScript(Tl("5 W\n"));
            c.LoadScript(Tl("5 D\n"));
            c.OnLevelStarted();
            Assert.Equal(TasMode.Paused, c.Mode);
            Assert.Equal(0, c.Frame);
            Assert.Equal(InputSource.Script, c.Begin().Source);
        }

        [Fact]
        public void RecordingFromPauseMidScriptCapturesLiveFrames()
        {
            var c = new TasController();
            c.LoadScript(Tl("10 W\n"));
            c.PlayFromStart();
            c.OnLevelStarted();
            Run(c, 4);
            c.TogglePause();

            Assert.True(c.StartRecording());
            Assert.True(c.IsRecording);
            c.FrameAdvance();
            Run(c, 1);
            Assert.Equal(InputSource.Live, c.Begin().Source);
            c.TogglePause();
            Assert.Equal(TasMode.Recording, c.Mode);
            Run(c, 2);

            Recording? rec = c.StopRecording();
            Assert.NotNull(rec);
            Assert.Equal(4, rec!.StartFrame); // ! is safe: Assert.NotNull above already failed the test if null
            Assert.Equal(3, rec.Frames.Count);
            Assert.Equal(TasMode.Live, c.Mode);
        }

        [Fact]
        public void NormalPlayCountsFramesAndLevelStartResetsThem()
        {
            var c = new TasController();
            Assert.Equal(7, Run(c, 7));
            Assert.Equal(7, c.Frame);
            Assert.Equal(TasMode.Idle, c.Mode);

            c.OnLevelStarted();
            Assert.Equal(0, c.Frame);
            Assert.Equal(TasMode.Idle, c.Mode);

            c.TogglePause();
            Assert.Equal(0, Run(c, 5));
            c.FrameAdvance();
            Assert.Equal(1, Run(c, 5));
            c.OnLevelStarted();
            Assert.Equal(0, c.Frame);
            Assert.Equal(TasMode.Paused, c.Mode);
            Assert.Equal(TasMode.Idle, c.ResumeMode);
        }

        [Fact]
        public void RecordFromStartRestartsThenRecordsFromFrameZero()
        {
            var c = new TasController();
            c.RecordFromStart();
            Assert.True(c.NeedsRestart);
            c.OnLevelStarted();
            Assert.Equal(TasMode.Recording, c.Mode);
            Assert.Equal(InputSource.Live, c.Begin().Source);
            Run(c, 4);

            Recording? rec = c.StopRecording();
            Assert.NotNull(rec);
            Assert.Equal(0, rec!.StartFrame); // ! is safe: Assert.NotNull above already failed the test if null
            Assert.Equal(4, rec.Frames.Count);

            c.AdoptRecordedScript(Tl("4 J\n"));
            Assert.True(c.HasScript);
            Assert.Equal(TasMode.Live, c.Mode);
            Assert.Equal(0, c.Rerecords);
        }

        [Fact]
        public void SavingTheFileWhileRecordingDoesNotSync()
        {
            var c = new TasController();
            c.LoadScript(Tl("5 W\n"));
            c.PlayFromStart();
            c.OnLevelStarted();
            Run(c, 10); // ends -> paused, resume live
            c.TogglePause();
            Assert.True(c.StartRecording());

            Assert.False(c.LoadScript(Tl("5 D\n")));
            Assert.Equal(TasMode.Recording, c.Mode);
        }

        [Fact]
        public void RecordingDuringReplayTakesOverWithLiveControl()
        {
            var c = new TasController();
            c.LoadScript(Tl("10 W\n"));
            c.PlayFromStart();
            c.OnLevelStarted();
            Run(c, 4);
            Assert.Equal(TasMode.Playing, c.Mode);

            Assert.True(c.StartRecording());         // F6 mid-replay: no F1 first
            Assert.Equal(TasMode.Recording, c.Mode);
            Assert.Equal(InputSource.Live, c.Begin().Source);
            Run(c, 2);

            Recording? rec = c.StopRecording();
            Assert.NotNull(rec);
            Assert.Equal(4, rec!.StartFrame); // ! is safe: Assert.NotNull above already failed the test if null
        }

        [Fact]
        public void SpeedPresetsClampAndDrivePacing()
        {
            var c = new TasController();
            c.Faster();
            Assert.Equal(1f, c.Speed);
            for (int i = 0; i < 10; i++) c.Slower();
            Assert.Equal(0.1f, c.Speed);

            Assert.Equal(6, SpeedMath.TargetFrameRate(TasMode.Playing, 60, 0.1f));
            Assert.Equal(-1, SpeedMath.TargetFrameRate(TasMode.FastForward, 60, 0.1f));
            Assert.Equal(60, SpeedMath.TargetFrameRate(TasMode.Paused, 60, 0.1f));
        }
    }
}
