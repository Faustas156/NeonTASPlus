using System.IO;
using System.Text;
using NeonTASPlus.Core.IO;

namespace NeonTASPlus.Mod
{
    /// <summary>Disk implementation of <see cref="IFileStore"/>; writes go to a temp file first, then replace.</summary>
    internal sealed class FileStore : IFileStore
    {
        private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);

        public bool Exists(string path) => File.Exists(path);

        public string ReadAllText(string path)
        {
            // FileShare.ReadWrite: text editors may hold the file open while saving.
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var reader = new StreamReader(fs, Utf8NoBom, true))
                return reader.ReadToEnd();
        }

        public void WriteAllTextAtomic(string path, string text)
        {
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            string tmp = path + ".tmp";
            File.WriteAllText(tmp, text, Utf8NoBom);
            if (File.Exists(path)) File.Replace(tmp, path, null);
            else File.Move(tmp, path);
        }
    }
}
