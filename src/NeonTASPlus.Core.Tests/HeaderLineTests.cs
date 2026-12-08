using NeonTASPlus.Core.Script;
using Xunit;

namespace NeonTASPlus.Core.Tests
{
    public class HeaderLineTests
    {
        [Fact]
        public void FovLineIsParsedAndDefaultsTo80()
        {
            Assert.Null(NwtasParser.Parse("0> W\n").Script.Header.Fov);
            Assert.Equal(60f, NwtasParser.Parse("fov 60\n0> W\n").Script.Header.Fov);
            Assert.Equal(72.5f, NwtasParser.Parse("fov 72.5\n0> W\n").Script.Header.Fov);
        }

        [Theory]
        [InlineData("fov wide")]
        [InlineData("fov 5")]
        [InlineData("fov 400")]
        [InlineData("fov")]
        public void BadFovIsReportedNotThrown(string line)
        {
            ParseResult r = NwtasParser.Parse(line + "\n0> W\n");
            Assert.False(r.Ok);
            Assert.Equal(1, r.Errors[0].LineNumber);
        }

        [Fact]
        public void FovCountsAsASimulationChangeButSpellingOutTheDefaultDoesNot()
        {
            ScriptHeader plain = NwtasParser.Parse("0> W\n").Script.Header;
            ScriptHeader explicit80 = NwtasParser.Parse("fov 80\n0> W\n").Script.Header;
            ScriptHeader sixty = NwtasParser.Parse("fov 60\n0> W\n").Script.Header;
            Assert.True(plain.SimulationEquals(explicit80));
            Assert.False(plain.SimulationEquals(sixty));
        }

        [Fact]
        public void WriterEmitsFovOnlyWhenSet()
        {
            Assert.DoesNotContain("fov", ScriptWriter.WriteHeader(new ScriptHeader()));
            Assert.Contains("fov 60\n", ScriptWriter.WriteHeader(new ScriptHeader { Fov = 60f }));
        }

        [Fact]
        public void StampedHeaderLinesParseBackAndKeepTheRestOfTheFile()
        {
            const string src = "# my run\ntimestep 60\nrerecords 3\n\n0> W\n10> end\n";
            string stamped = ScriptTextEditor.SetHeaderValue(src, "fov", "60");
            stamped = ScriptTextEditor.SetHeaderValue(stamped, "resolution", "1920x1080");
            stamped = ScriptTextEditor.SetHeaderValue(stamped, "level", "TUT_MOVEMENT");

            ParseResult r = NwtasParser.Parse(stamped);
            Assert.True(r.Ok, string.Join("; ", r.Errors));
            Assert.Equal("TUT_MOVEMENT", r.Script.Header.Level);
            Assert.Equal(60f, r.Script.Header.Fov);
            Assert.Equal(1920, r.Script.Header.ResolutionWidth);
            Assert.Equal(3, r.Script.Header.Rerecords);
            // New lines go below the comment block and above the other header lines.
            Assert.Equal("# my run\nlevel TUT_MOVEMENT\nresolution 1920x1080\nfov 60\ntimestep 60\nrerecords 3\n\n0> W\n10> end\n", stamped);
        }

        [Theory]
        [InlineData("# a\n# b\ntimestep 60\n0> W\n", "# a\n# b\nlevel X\ntimestep 60\n0> W\n")]
        [InlineData("timestep 60\n0> W\n", "level X\ntimestep 60\n0> W\n")]
        [InlineData("# a\n\n0> W\n", "# a\nlevel X\n\n0> W\n")]
        [InlineData("# only comments\n", "# only comments\nlevel X\n")]
        [InlineData("", "level X\n")]
        [InlineData("# a\r\ntimestep 60\r\n0> W\r\n", "# a\r\nlevel X\r\ntimestep 60\r\n0> W\r\n")]
        public void NewHeaderLinesLandBelowTheLeadingComments(string src, string expected)
        {
            Assert.Equal(expected, ScriptTextEditor.SetHeaderValue(src, "level", "X"));
        }

        [Fact]
        public void StampingAnExistingLineReplacesItInsteadOfDuplicating()
        {
            string once = ScriptTextEditor.SetHeaderValue("level A\n0> W\n", "level", "B");
            Assert.Equal("level B\n0> W\n", once);
        }
    }
}
