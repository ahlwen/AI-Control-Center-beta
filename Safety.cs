using System;
using System.IO;
using System.Linq;
using System.Xml;
using System.Text;
using System.Threading.Tasks;

namespace AIControlCenter
{
    internal static class Safety
    {
        internal static bool LocalPath(string path)
        {
            if (String.IsNullOrEmpty(path) || path.Length < 3 || !Char.IsLetter(path[0]) ||
                path[1] != ':' || (path[2] != '\\' && path[2] != '/') ||
                path.IndexOf(':', 2) >= 0 || path.Any(Char.IsControl)) return false;
            try
            {
                var drive = new DriveInfo(path.Substring(0, 3));
                return drive.DriveType == DriveType.Fixed || drive.DriveType == DriveType.Removable;
            }
            catch (IOException) { return false; }
            catch (ArgumentException) { return false; }
        }

        internal static bool PlainLocal(string path)
        {
            if (!LocalPath(path)) return false;
            try
            {
                var ancestors = new System.Collections.Generic.Stack<string>();
                for (string part = Path.GetFullPath(path); part != null; part = Path.GetDirectoryName(part))
                    ancestors.Push(part);
                foreach (string part in ancestors)
                    if ((File.GetAttributes(part) & FileAttributes.ReparsePoint) != 0) return false;
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            catch (ArgumentException) { return false; }
        }

        internal static string Tool(string name)
        {
            string programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string[] choices;
            switch (name)
            {
                case "git": case "git.exe":
                    choices = new[] { Path.Combine(programs, @"Git\cmd\git.exe"), Path.Combine(local, @"Programs\Git\cmd\git.exe") }; break;
                case "winget.exe":
                    choices = new[] { Path.Combine(local, @"Microsoft\WindowsApps\winget.exe") }; break;
                case "nvidia-smi.exe":
                    choices = new[] { Path.Combine(Environment.SystemDirectory, name), Path.Combine(programs, @"NVIDIA Corporation\NVSMI\nvidia-smi.exe") };
                    foreach (string path in choices)
                        if (LocalPath(path) && File.Exists(path)) return path;
                    string onPath = FindOnPath(name, Environment.GetEnvironmentVariable("PATH"));
                    if (onPath != null) return onPath;
                    throw new FileNotFoundException(name + " is unavailable in the standard NVIDIA location or PATH.");
                default: throw new IOException("Unknown helper executable.");
            }
            foreach (string path in choices)
                if (LocalPath(path) && File.Exists(path)) return path;
            throw new FileNotFoundException(name + " is unavailable at a supported installed location.");
        }

        internal static string FindOnPath(string name, string pathValue)
        {
            if (String.IsNullOrEmpty(name) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                name.IndexOf(Path.DirectorySeparatorChar) >= 0 || name.IndexOf(Path.AltDirectorySeparatorChar) >= 0)
                return null;
            foreach (string entry in (pathValue ?? "").Split(Path.PathSeparator))
            {
                string directory = entry.Trim().Trim('"');
                if (directory.Length == 0) continue;
                try
                {
                    string candidate = Path.GetFullPath(Path.Combine(directory, name));
                    if (LocalPath(candidate) && File.Exists(candidate)) return candidate;
                }
                catch (ArgumentException) { }
                catch (IOException) { }
                catch (NotSupportedException) { }
            }
            return null;
        }

        // Drain both streams concurrently even when the retained diagnostic is full.
        internal static async Task<string> ReadLimited(StreamReader reader, int limit)
        {
            var result = new StringBuilder();
            var chunk = new char[4096];
            int length;
            bool truncated = false;
            while ((length = await reader.ReadAsync(chunk, 0, chunk.Length).ConfigureAwait(false)) > 0)
            {
                int keep = Math.Min(length, limit - result.Length);
                if (keep < length) truncated = true;
                result.Append(chunk, 0, keep);
            }
            if (truncated) throw new InvalidDataException("Helper output exceeded its size limit.");
            return result.ToString();
        }

        internal static XmlReader SettingsReader(string path)
        {
            return XmlReader.Create(path, ReaderOptions());
        }
        internal static XmlReader SettingsReader(Stream stream) { return XmlReader.Create(stream, ReaderOptions()); }
        static XmlReaderSettings ReaderOptions() {
            return new XmlReaderSettings {
                DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 262144
            };
        }
    }
}
