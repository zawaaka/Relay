using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;

namespace VibeBridge
{
    public class PatchFile
    {
        public string RelPath { get; set; }
        public byte[] Data { get; set; }
    }

    public class DownloadName
    {
        public string FileName { get; set; }
        public int Version { get; set; }
        public int Copy { get; set; }
    }

    public class Manifest
    {
        private const long MaxEntryBytes = 20L * 1024 * 1024;
        private const long MaxTotalBytes = 100L * 1024 * 1024;
        private static readonly Regex NameRegex = new Regex(@"^(.+?)(?:-v(\d+))?(?: \((\d+)\))?(\.[^.]+)$", RegexOptions.IgnoreCase);
        private static readonly string[] SourceExts = new string[] {
            ".cs", ".bat", ".ps1", ".md", ".py", ".json", ".xml", ".txt", ".html", ".css", ".js", ".cpp", ".h", ".c", ".gitignore"
        };

        public string Root { get; private set; }
        public Dictionary<string, string> Files { get; private set; }

        private Manifest(string root)
        {
            Root = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar);
            Files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        public static Manifest Scan(string root)
        {
            Manifest m = new Manifest(root);
            m.ScanDir(m.Root);
            return m;
        }

        private void ScanDir(string dir)
        {
            foreach (string file in Directory.GetFiles(dir))
            {
                string rel = file.Substring(Root.Length + 1);
                if (IsIgnored(rel)) continue;
                try { Files[rel] = Hash(File.ReadAllBytes(file)); }
                catch (IOException) { Files[rel] = ""; }
                catch (UnauthorizedAccessException) { Files[rel] = ""; }
            }
            foreach (string sub in Directory.GetDirectories(dir))
            {
                if (IsIgnored(sub.Substring(Root.Length + 1))) continue;
                if ((File.GetAttributes(sub) & FileAttributes.ReparsePoint) != 0) continue;
                ScanDir(sub);
            }
        }

        public static bool IsIgnored(string rel)
        {
            foreach (string part in rel.Split('\\', '/'))
            {
                string p = part.TrimEnd(' ', '.').ToLowerInvariant();
                if (p == ".git" || p == "git~1" || p == ".vibebridge" || p.StartsWith("vibebr~")) return true;
            }
            string ext = Path.GetExtension(rel).ToLowerInvariant();
            return ext == ".exe" || ext == ".pdb";
        }

        public static bool IsSourceExtension(string path)
        {
            string name = Path.GetFileName(path).ToLowerInvariant();
            if (name == ".gitignore") return true;
            string ext = Path.GetExtension(path).ToLowerInvariant();
            return Array.IndexOf(SourceExts, ext) >= 0;
        }

        public static string Hash(byte[] data)
        {
            using (SHA256 sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "");
        }

        public static string SafePath(string root, string rel)
        {
            if (string.IsNullOrEmpty(rel) || rel.IndexOf(':') >= 0 || Path.IsPathRooted(rel))
                throw new InvalidDataException("Недопустимый путь: " + rel);
            string baseDir = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string full = Path.GetFullPath(Path.Combine(baseDir, rel));
            if (!full.StartsWith(baseDir, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Выход за пределы проекта: " + rel);
            return full;
        }

        public static DownloadName ParseName(string path)
        {
            string name = Path.GetFileName(path);
            Match m = NameRegex.Match(name);
            DownloadName result = new DownloadName();
            result.FileName = name;
            if (!m.Success) return result;
            int number;
            result.FileName = m.Groups[1].Value + m.Groups[4].Value;
            if (int.TryParse(m.Groups[2].Value, out number)) result.Version = number;
            if (int.TryParse(m.Groups[3].Value, out number)) result.Copy = number;
            return result;
        }

        public static List<string> PickLatest(IEnumerable<string> paths)
        {
            Dictionary<string, string> best = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string path in paths)
            {
                string key = ParseName(path).FileName;
                if (!best.ContainsKey(key) || IsNewer(path, best[key])) best[key] = path;
            }
            return new List<string>(best.Values);
        }

        private static bool IsNewer(string a, string b)
        {
            DownloadName x = ParseName(a);
            DownloadName y = ParseName(b);
            if (x.Version != y.Version) return x.Version > y.Version;
            int time = File.GetLastWriteTimeUtc(a).CompareTo(File.GetLastWriteTimeUtc(b));
            if (time != 0) return time > 0;
            return x.Copy > y.Copy;
        }

        public List<string> FindMatches(string downloadPath)
        {
            string exact = Path.GetFileName(downloadPath);
            List<string> hits = FindAllByName(exact);
            if (hits.Count > 0) return hits;
            return FindAllByName(ParseName(downloadPath).FileName);
        }

        private List<string> FindAllByName(string name)
        {
            if (Files.ContainsKey(name)) return new List<string>(new string[] { name });
            List<string> hits = new List<string>();
            foreach (string rel in Files.Keys)
                if (string.Equals(Path.GetFileName(rel), name, StringComparison.OrdinalIgnoreCase)) hits.Add(rel);
            return hits;
        }

        public List<PatchFile> ReadZip(string zipPath, out double share)
        {
            List<PatchFile> result = new List<PatchFile>();
            long total = 0;
            using (FileStream stream = new FileStream(zipPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (ZipArchive zip = new ZipArchive(stream, ZipArchiveMode.Read))
            {
                foreach (ZipArchiveEntry entry in zip.Entries)
                {
                    string rel = entry.FullName.Replace('/', '\\');
                    if (rel.EndsWith("\\")) continue;
                    SafePath(Root, rel);
                    if (IsIgnored(rel)) continue;
                    total += entry.Length;
                    if (entry.Length > MaxEntryBytes || total > MaxTotalBytes)
                        throw new InvalidDataException("Архив слишком большой");
                    using (Stream input = entry.Open())
                    using (MemoryStream memory = new MemoryStream())
                    {
                        input.CopyTo(memory);
                        PatchFile patch = new PatchFile();
                        patch.RelPath = rel;
                        patch.Data = memory.ToArray();
                        result.Add(patch);
                    }
                }
            }
            StripCommonFolder(result);
            int matched = 0;
            foreach (PatchFile p in result)
                if (Files.ContainsKey(p.RelPath)) matched++;
            share = result.Count == 0 ? 0 : (double)matched / result.Count;
            return result;
        }

        private void StripCommonFolder(List<PatchFile> list)
        {
            if (list.Count == 0) return;
            int slash = list[0].RelPath.IndexOf('\\');
            if (slash < 0) return;
            string prefix = list[0].RelPath.Substring(0, slash + 1);
            int asIs = 0;
            int stripped = 0;
            foreach (PatchFile p in list)
            {
                if (!p.RelPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return;
                if (Files.ContainsKey(p.RelPath)) asIs++;
                if (Files.ContainsKey(p.RelPath.Substring(prefix.Length))) stripped++;
            }
            if (stripped <= asIs) return;
            foreach (PatchFile p in list)
            {
                p.RelPath = p.RelPath.Substring(prefix.Length);
                SafePath(Root, p.RelPath);
                if (IsIgnored(p.RelPath)) throw new InvalidDataException("Служебный путь в архиве: " + p.RelPath);
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFile(string name, uint access, uint share,
            IntPtr security, uint creation, uint flags, IntPtr template);

        public static bool IsTrustedSource(string path)
        {
            using (SafeFileHandle handle = CreateFile(path + ":Zone.Identifier", 0x80000000, 7, IntPtr.Zero, 3, 0, IntPtr.Zero))
            {
                if (handle.IsInvalid) return false;
                using (FileStream stream = new FileStream(handle, FileAccess.Read))
                using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                {
                    string line;
                    while ((line = reader.ReadLine()) != null)
                        if (IsTrustedLine(line)) return true;
                }
            }
            return false;
        }

        private static bool IsTrustedLine(string line)
        {
            Match m = Regex.Match(line, @"^(?:HostUrl|ReferrerUrl)=(?:blob:)?(https://\S+)", RegexOptions.IgnoreCase);
            Uri uri;
            if (!m.Success || !Uri.TryCreate(m.Groups[1].Value, UriKind.Absolute, out uri)) return false;
            string host = uri.Host.ToLowerInvariant();
            return host == "claude.ai" || host.EndsWith(".claude.ai") || host.EndsWith(".claudeusercontent.com")
                || host == "gemini.google.com" || host == "aistudio.google.com" || host.EndsWith(".googleusercontent.com");
        }
    }
}
