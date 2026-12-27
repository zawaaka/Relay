using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace VibeBridge
{
    public static class Transaction
    {
        private const string ListName = "manifest.txt";
        private static readonly Regex StubRegex = new Regex(@"^[ \t]*(//|#|/\*)[ \t]*(\.\.\.|…)", RegexOptions.Multiline);

        private static string HistoryDir(string root)
        {
            return Path.Combine(root, ".vibebridge", "history");
        }

        // Возвращает список замечаний; пустой список означает, что патч чистый.
        public static List<string> Validate(string root, List<PatchFile> files)
        {
            List<string> issues = new List<string>();
            foreach (PatchFile file in files)
            {
                string target = Manifest.SafePath(root, file.RelPath);
                string ext = Path.GetExtension(file.RelPath).ToLowerInvariant();
                if (File.Exists(target))
                {
                    long oldSize = new FileInfo(target).Length;
                    if (oldSize > 0 && file.Data.Length <= oldSize * 0.6)
                        issues.Add(string.Format("{0}: размер упал на {1}%", file.RelPath,
                            100 - file.Data.Length * 100L / oldSize));
                }
                if (IsBinary(file.Data)) continue;
                string text = Decode(file.Data, DetectEncoding(file.Data));
                if (ext != ".md" && ext != ".txt" && StubRegex.IsMatch(text))
                    issues.Add(file.RelPath + ": найдена заглушка вместо кода");
                bool braces = ext == ".cs" || ext == ".java" || ext == ".c" || ext == ".cpp" || ext == ".h";
                if (braces && !BracesBalanced(text))
                    issues.Add(file.RelPath + ": дисбаланс фигурных скобок");
            }
            return issues;
        }

        public static bool BracesBalanced(string s)
        {
            int depth = 0;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                char next = i + 1 < s.Length ? s[i + 1] : '\0';
                if (c == '/' && next == '/')
                {
                    while (i < s.Length && s[i] != '\n') i++;
                }
                else if (c == '/' && next == '*')
                {
                    int end = s.IndexOf("*/", i + 2, StringComparison.Ordinal);
                    if (end < 0) return false;
                    i = end + 1;
                }
                else if (c == '@' && next == '"')
                {
                    for (i += 2; i < s.Length; i++)
                    {
                        if (s[i] != '"') continue;
                        if (i + 1 < s.Length && s[i + 1] == '"') i++;
                        else break;
                    }
                }
                else if (c == '"' || c == '\'')
                {
                    for (i++; i < s.Length && s[i] != c && s[i] != '\n'; i++)
                        if (s[i] == '\\') i++;
                }
                else if (c == '{') depth++;
                else if (c == '}')
                {
                    depth--;
                    if (depth < 0) return false;
                }
            }
            return depth == 0;
        }

        // Возвращает число изменённых файлов. При ошибке записи откатывает всё.
        public static int Apply(string root, List<PatchFile> files)
        {
            Dictionary<string, byte[]> changes = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            foreach (PatchFile file in files)
            {
                string target = Manifest.SafePath(root, file.RelPath);
                if (!File.Exists(target))
                {
                    changes[file.RelPath] = file.Data;
                    continue;
                }
                byte[] old = File.ReadAllBytes(target);
                byte[] data = KeepFormat(old, file.Data);
                if (Manifest.Hash(old) != Manifest.Hash(data)) changes[file.RelPath] = data;
            }
            if (changes.Count == 0) return 0;

            DateTime time = DateTime.Now;
            string snapshot = Path.Combine(HistoryDir(root), time.ToString("yyyyMMdd_HHmmss"));
            while (Directory.Exists(snapshot))
            {
                time = time.AddSeconds(1);
                snapshot = Path.Combine(HistoryDir(root), time.ToString("yyyyMMdd_HHmmss"));
            }
            Directory.CreateDirectory(snapshot);
            List<string> list = new List<string>();
            foreach (string rel in changes.Keys)
            {
                string target = Manifest.SafePath(root, rel);
                if (File.Exists(target))
                {
                    Write(Path.Combine(snapshot, "files", rel), File.ReadAllBytes(target));
                    list.Add("M|" + rel);
                }
                else list.Add("A|" + rel);
            }
            File.WriteAllLines(Path.Combine(snapshot, ListName), list.ToArray(), Encoding.UTF8);
            try
            {
                foreach (KeyValuePair<string, byte[]> pair in changes)
                    Write(Manifest.SafePath(root, pair.Key), pair.Value);
            }
            catch (Exception)
            {
                Restore(root, snapshot);
                throw;
            }
            return changes.Count;
        }

        public static string RollbackLast(string root)
        {
            string history = HistoryDir(root);
            if (!Directory.Exists(history)) return null;
            string[] snapshots = Directory.GetDirectories(history);
            Array.Sort(snapshots, StringComparer.Ordinal);
            for (int i = snapshots.Length - 1; i >= 0; i--)
            {
                if (!File.Exists(Path.Combine(snapshots[i], ListName))) continue;
                Restore(root, snapshots[i]);
                return Path.GetFileName(snapshots[i]);
            }
            return null;
        }

        private static void Restore(string root, string snapshot)
        {
            foreach (string line in File.ReadAllLines(Path.Combine(snapshot, ListName), Encoding.UTF8))
            {
                if (line.Length < 3) continue;
                string rel = line.Substring(2);
                string target = Manifest.SafePath(root, rel);
                if (line[0] == 'M') Write(target, File.ReadAllBytes(Path.Combine(snapshot, "files", rel)));
                else if (File.Exists(target)) File.Delete(target);
            }
            Directory.Delete(snapshot, true);
        }

        private static void Write(string path, byte[] data)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, data);
        }

        private static bool IsBinary(byte[] data)
        {
            if (data.Length >= 2 && ((data[0] == 0xFF && data[1] == 0xFE) || (data[0] == 0xFE && data[1] == 0xFF)))
                return false;
            return Array.IndexOf(data, (byte)0) >= 0;
        }

        private static Encoding DetectEncoding(byte[] d)
        {
            if (d.Length >= 3 && d[0] == 0xEF && d[1] == 0xBB && d[2] == 0xBF) return new UTF8Encoding(true);
            if (d.Length >= 2 && d[0] == 0xFF && d[1] == 0xFE) return Encoding.Unicode;
            if (d.Length >= 2 && d[0] == 0xFE && d[1] == 0xFF) return Encoding.BigEndianUnicode;
            try
            {
                new UTF8Encoding(false, true).GetString(d);
                return new UTF8Encoding(false);
            }
            catch (DecoderFallbackException)
            {
                return Encoding.GetEncoding(1251);
            }
        }

        private static string Decode(byte[] data, Encoding encoding)
        {
            int skip = encoding.GetPreamble().Length;
            byte[] preamble = encoding.GetPreamble();
            for (int i = 0; i < preamble.Length; i++)
                if (i >= data.Length || data[i] != preamble[i]) skip = 0;
            return encoding.GetString(data, skip, data.Length - skip);
        }

        // Сохраняет кодировку, BOM и переводы строк исходного файла.
        private static byte[] KeepFormat(byte[] old, byte[] incoming)
        {
            if (IsBinary(old) || IsBinary(incoming)) return incoming;
            Encoding encoding = DetectEncoding(old);
            string oldText = Decode(old, encoding);
            string text = Decode(incoming, DetectEncoding(incoming));
            if (oldText.IndexOf('\n') >= 0)
            {
                text = text.Replace("\r\n", "\n");
                if (oldText.Contains("\r\n")) text = text.Replace("\n", "\r\n");
            }
            if (encoding.CodePage == 1251 && encoding.GetString(encoding.GetBytes(text)) != text)
                encoding = new UTF8Encoding(true);
            byte[] preamble = encoding.GetPreamble();
            byte[] body = encoding.GetBytes(text);
            byte[] result = new byte[preamble.Length + body.Length];
            preamble.CopyTo(result, 0);
            body.CopyTo(result, preamble.Length);
            return result;
        }
    }
}
