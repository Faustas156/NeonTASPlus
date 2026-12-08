using NeonTASPlus.Core.Migration;
using Xunit;

namespace NeonTASPlus.Core.Tests
{
    public class LegacyPrefsTests
    {
        private const string Cfg =
            "[Other]\nkey = 1\n\n" +
            "[NwTas]\n# a comment\npauseKey = \"F1\"\nscriptPath = \"NwTas/swing.nwtas\"\nshowPausedBanner = true\nframeAdvanceHoldDelay = 0.5\n\n" +
            "[Later]\npauseKey = \"F9\"\n";

        [Fact]
        public void ReadSection_ReadsOnlyTheNamedSection()
        {
            var v = LegacyPrefs.ReadSection(Cfg, "NwTas");
            Assert.Equal(4, v.Count);
            Assert.Equal("\"F1\"", v["pauseKey"]);
            Assert.Equal("0.5", v["frameAdvanceHoldDelay"]);
        }

        [Fact]
        public void ReadSection_HandlesCrlf()
        {
            var v = LegacyPrefs.ReadSection(Cfg.Replace("\n", "\r\n"), "NwTas");
            Assert.Equal("true", v["showPausedBanner"]);
        }

        [Fact]
        public void HasSection_IsExactAndMissingIsFalse()
        {
            Assert.True(LegacyPrefs.HasSection(Cfg, "NwTas"));
            Assert.False(LegacyPrefs.HasSection(Cfg, "NeonTASPlus"));
            Assert.False(LegacyPrefs.HasSection("[NwTas2]\n", "NwTas"));
        }

        [Theory]
        [InlineData("\"F1\"", "F1")]
        [InlineData("\"C:\\\\a\\\\b.nwtas\"", "C:\\a\\b.nwtas")]
        [InlineData("true", "true")]
        public void Unquote_ReadsTomlStrings(string raw, string expected) =>
            Assert.Equal(expected, LegacyPrefs.Unquote(raw));

        [Theory]
        [InlineData("NwTas/main.nwtas", "NeonTASPlus/main.nwtas")]
        [InlineData("NwTas\\sub\\a.nwtas", "NeonTASPlus\\sub\\a.nwtas")]
        [InlineData("nwtas/main.nwtas", "NeonTASPlus/main.nwtas")]
        [InlineData("NwTasExtra/a.nwtas", "NwTasExtra/a.nwtas")]
        [InlineData("D:\\runs\\NwTas\\a.nwtas", "D:\\runs\\NwTas\\a.nwtas")]
        [InlineData("main.nwtas", "main.nwtas")]
        public void RewriteScriptPath_OnlyMovesTheLegacyFolderPrefix(string input, string expected) =>
            Assert.Equal(expected, LegacyPrefs.RewriteScriptPath(input));
    }
}
