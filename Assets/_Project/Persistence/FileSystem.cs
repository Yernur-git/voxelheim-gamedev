using System;
using System.IO;
using System.Text;

namespace Voxelheim.Persistence
{
    /// <summary>
    /// The few file operations the save code needs. Injected so tests can use a temp folder or
    /// simulate platforms where <see cref="File.Replace(string,string,string)"/> is unsupported.
    /// </summary>
    public interface IFileSystem
    {
        bool FileExists(string path);
        string ReadAllText(string path);

        /// <summary>Writes UTF-8 (no BOM) and flushes to disk.</summary>
        void WriteAllText(string path, string contents);

        void DeleteFile(string path);
        void MoveFile(string sourcePath, string destinationPath);

        /// <summary>Atomic replace; may throw (e.g. PlatformNotSupportedException on some Android runtimes).</summary>
        void ReplaceFile(string sourcePath, string destinationPath, string backupPath);

        void CreateDirectory(string path);
    }

    public sealed class PhysicalFileSystem : IFileSystem
    {
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

        public bool FileExists(string path) => File.Exists(path);

        public string ReadAllText(string path) => File.ReadAllText(path, Utf8NoBom);

        public void WriteAllText(string path, string contents)
        {
            var bytes = Utf8NoBom.GetBytes(contents ?? string.Empty);
            using (var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
        }

        public void DeleteFile(string path) => File.Delete(path);

        public void MoveFile(string sourcePath, string destinationPath) => File.Move(sourcePath, destinationPath);

        public void ReplaceFile(string sourcePath, string destinationPath, string backupPath) =>
            File.Replace(sourcePath, destinationPath, backupPath);

        public void CreateDirectory(string path)
        {
            if (!string.IsNullOrEmpty(path)) Directory.CreateDirectory(path);
        }
    }

    /// <summary>Temp file + replace, with a delete/move fallback that keeps a ".bak" copy.</summary>
    public static class SafeFileWriter
    {
        public const string TempSuffix = ".tmp";
        public const string BackupSuffix = ".bak";

        /// <summary>
        /// Writes <paramref name="contents"/> to "&lt;path&gt;.tmp" first, then swaps it in. The previous
        /// file is kept as "&lt;path&gt;.bak". Throws on I/O failure; the old file stays readable.
        /// </summary>
        public static void Write(IFileSystem fs, string path, string contents)
        {
            if (fs == null) throw new ArgumentNullException(nameof(fs));
            if (string.IsNullOrEmpty(path)) throw new ArgumentException("Empty path.", nameof(path));

            fs.CreateDirectory(Path.GetDirectoryName(path));
            var temp = path + TempSuffix;
            var backup = path + BackupSuffix;

            if (fs.FileExists(temp)) fs.DeleteFile(temp);
            fs.WriteAllText(temp, contents);

            if (!fs.FileExists(path))
            {
                fs.MoveFile(temp, path);
                return;
            }

            try
            {
                fs.ReplaceFile(temp, path, backup);
                return;
            }
            catch (Exception e) when (e is PlatformNotSupportedException || e is NotSupportedException ||
                                      e is IOException || e is UnauthorizedAccessException)
            {
                // Android-safe fallback below.
            }

            // If Replace failed half-way, the destination may already be gone; never lose the temp file.
            if (fs.FileExists(path))
            {
                if (fs.FileExists(backup)) fs.DeleteFile(backup);
                fs.MoveFile(path, backup);
            }

            fs.MoveFile(temp, path);
        }
    }
}
