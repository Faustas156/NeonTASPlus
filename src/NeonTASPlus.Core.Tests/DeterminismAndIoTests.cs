using System.Collections.Generic;
using NeonTASPlus.Core.Determinism;
using NeonTASPlus.Core.IO;
using Xunit;

namespace NeonTASPlus.Core.Tests
{
    public class DeterminismAndIoTests
    {
        [Fact]
        public void SeedHashIsStableInRangeAndSensitiveToInputs()
        {
            float a = SeedHash.Unit01(0, 10.5f, 2f, -3.25f);
            Assert.Equal(a, SeedHash.Unit01(0, 10.5f, 2f, -3.25f));
            Assert.InRange(a, 0f, 0.99999994f);
            Assert.NotEqual(a, SeedHash.Unit01(1, 10.5f, 2f, -3.25f));
            Assert.NotEqual(a, SeedHash.Unit01(0, 10.5f, 2f, -3.2500002f));
            Assert.NotEqual(SeedHash.Unit01(0, 1f, 2f, 3f), SeedHash.Unit01(0, 3f, 2f, 1f));
        }

        [Fact]
        public void SeedHashSpreadsAcrossTheRange()
        {
            var buckets = new int[10];
            for (int i = 0; i < 1000; i++) buckets[(int)(SeedHash.Unit01(7, i * 1.5f, 0f, i * -0.5f) * 10)]++;
            foreach (int b in buckets) Assert.InRange(b, 50, 150);
        }

        [Fact]
        public void DebouncerFiresOncePerBurstAfterQuiet()
        {
            var d = new SaveDebouncer(0.15);
            Assert.False(d.TryFire(0));

            d.Notify(1.00);
            d.Notify(1.05);
            Assert.False(d.TryFire(1.10));
            Assert.True(d.TryFire(1.21));
            Assert.False(d.TryFire(2.00));
            Assert.False(d.Pending);
        }

        private sealed class MemoryStore : IFileStore
        {
            public readonly Dictionary<string, string> Files = new Dictionary<string, string>();
            public bool Exists(string path) => Files.ContainsKey(path);
            public string ReadAllText(string path) => Files[path];
            public void WriteAllTextAtomic(string path, string text) => Files[path] = text;
        }

        [Fact]
        public void RerecordWriteBackKeepsUserTextAndIsIdempotent()
        {
            var store = new MemoryStore();
            store.Files["a"] = "# my run\nrerecords 4\n10 W\n";

            string updated = Script.ScriptTextEditor.SetHeaderValue(store.ReadAllText("a"), "rerecords", "5");
            store.WriteAllTextAtomic("a", updated);

            Assert.Equal("# my run\nrerecords 5\n10 W\n", store.Files["a"]);
            Assert.Equal(updated, Script.ScriptTextEditor.SetHeaderValue(updated, "rerecords", "5"));
        }
    }
}
