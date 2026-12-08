using NeonTASPlus.Core.Playback;
using Xunit;

namespace NeonTASPlus.Core.Tests
{
    public class HoldRepeatTests
    {
        [Fact]
        public void TapFiresOnceAndShortHoldDoesNotRepeat()
        {
            var r = new HoldRepeat(0.5);
            Assert.True(r.Update(true, 0.0, 0.1));
            Assert.False(r.Update(true, 0.2, 0.1));
            Assert.False(r.Update(true, 0.49, 0.1));
            Assert.False(r.Repeating);
            Assert.False(r.Update(false, 0.6, 0.1));
        }

        [Fact]
        public void LongHoldRepeatsAtIntervalUntilReleased()
        {
            var r = new HoldRepeat(0.5);
            Assert.True(r.Update(true, 0.0, 0.1));
            Assert.True(r.Update(true, 0.5, 0.1));   // delay reached
            Assert.True(r.Repeating);
            Assert.False(r.Update(true, 0.55, 0.1));
            Assert.True(r.Update(true, 0.6, 0.1));
            Assert.False(r.Update(false, 0.7, 0.1)); // released: stops
            Assert.False(r.Repeating);
            Assert.True(r.Update(true, 0.8, 0.1));   // a new press fires again
        }

        [Fact]
        public void ZeroIntervalFiresEveryCallAndHitchesDoNotBurst()
        {
            var r = new HoldRepeat(0.5);
            r.Update(true, 0.0, 0.0);
            Assert.True(r.Update(true, 0.5, 0.0));
            Assert.True(r.Update(true, 0.51, 0.0));

            var s = new HoldRepeat(0.5);
            s.Update(true, 0.0, 0.1);
            Assert.True(s.Update(true, 2.0, 0.1));   // long hitch: one fire...
            Assert.True(s.Update(true, 2.01, 0.1));  // ...then caught up to "now", not 15 queued
            Assert.False(s.Update(true, 2.05, 0.1));
        }
    }
}
