namespace NeonTASPlus.Core.IO
{
    /// <summary>File access behind an interface so the core can be tested without touching disk.</summary>
    public interface IFileStore
    {
        bool Exists(string path);

        /// <summary>Read the whole file as UTF-8 text. Throws IOException if it can't (e.g. editor holds a lock).</summary>
        string ReadAllText(string path);

        /// <summary>Write via temp file + rename so a crash never leaves a half-written script.</summary>
        void WriteAllTextAtomic(string path, string text);
    }
}
