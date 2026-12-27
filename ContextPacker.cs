using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace VibeBridge
{
    public class ContextPackage
    {
        public string Text { get; set; }
        public string Note { get; set; }
        public Dictionary<string, string> State { get; set; }
    }

    public static class ContextPacker
    {
        private const int MaxFileBytes = 200 * 1024;
        private const int Around = 15;
        public const string Marker = "# VibeBridge: контекст";

        private static readonly Regex CsSignature = new Regex(
            @"^[ \t]*((public|protected|internal)\s+[^\r\n{=;]+|((static|sealed|abstract|partial)\s+)*(class|struct|interface|enum)\s+\w+[^\r\n{]*)",
            RegexOptions.Multiline);
        private static readonly Regex ScriptSignature = new Regex(
            @"^[ \t]*(export\s+)?(default\s+)?(async\s+)?(def|class|function)\s+\w+[^\r\n{]*", RegexOptions.Multiline);
        private static readonly Regex ErrorLine = new Regex(@"^(.*)\((\d+),(\d+)\):\s*error\s+CS\d+", RegexOptions.Multiline);

        public static string DataDir(string project)
        {
            string dir = Path.Combine(project, ".vibebridge");
            Directory.CreateDirectory(dir);
            return dir;
        }

        // Файлы проекта без служебных папок, артефактов сборки и ключей.
        public static List<string> ListFiles(Manifest manifest)
        {
            List<string> result = new List<string>();
            foreach (string rel in manifest.Files.Keys)
                if (!IsExcluded(rel)) result.Add(rel);
            result.Sort(StringComparer.OrdinalIgnoreCase);
            return result;
        }

        private static bool IsExcluded(string rel)
        {
            string[] parts = rel.ToLowerInvariant().Split('\\', '/');
            for (int i = 0; i < parts.Length - 1; i++)
                if (parts[i] == "bin" || parts[i] == "obj" || parts[i] == "node_modules" || parts[i] == ".vs") return true;
            string name = parts[parts.Length - 1];
            string ext = Path.GetExtension(name);
            return name.StartsWith(".env") || ext == ".pfx" || ext == ".pem" || ext == ".key" || ext == ".snk";
        }

        public static ContextPackage PackStart(string project, List<string> selected)
        {
            Manifest manifest = Manifest.Scan(project);
            List<string> files = ListFiles(manifest);
            StringBuilder text = Header("Старт", project);

            HashSet<string> full = new HashSet<string>(selected, StringComparer.OrdinalIgnoreCase);
            if (manifest.Files.ContainsKey("CLAUDE.md")) AppendFile(text, project, "CLAUDE.md");

            text.AppendLine("## Дерево файлов");
            foreach (string rel in files) text.AppendLine(rel);

            text.AppendLine().AppendLine("## Классы и сигнатуры");
            foreach (string rel in files) AppendSignatures(text, project, rel);

            foreach (string rel in files)
                if (full.Contains(rel) && !string.Equals(rel, "CLAUDE.md", StringComparison.OrdinalIgnoreCase))
                    AppendFile(text, project, rel);

            ContextPackage package = new ContextPackage();
            package.Text = text.ToString();
            package.State = Snapshot(manifest, files);
            return package;
        }

        public static ContextPackage PackDelta(string project)
        {
            ContextPackage package = new ContextPackage();
            Dictionary<string, string> old = LoadState(project);
            if (old == null)
            {
                package.Note = "Нет базы для дельты: сначала упакуйте «Старт»";
                return package;
            }
            Manifest manifest = Manifest.Scan(project);
            Dictionary<string, string> current = Snapshot(manifest, ListFiles(manifest));
            StringBuilder text = Header("Дельта", project);
            int changes = 0;
            foreach (KeyValuePair<string, string> pair in current)
            {
                string hash;
                if (old.TryGetValue(pair.Key, out hash) && (hash == pair.Value || pair.Value.Length == 0)) continue;
                AppendFile(text, project, pair.Key);
                changes++;
            }
            foreach (string rel in old.Keys)
            {
                if (current.ContainsKey(rel)) continue;
                text.AppendLine("Удалён: " + rel);
                changes++;
            }
            if (changes == 0) package.Note = "С прошлой упаковки изменений нет";
            else
            {
                package.Text = text.ToString();
                package.State = current;
            }
            return package;
        }

        public static void SaveBuildLog(string project, BuildResult result)
        {
            string path = Path.Combine(DataDir(project), "last_error.txt");
            if (result.Success)
            {
                File.Delete(path);
                return;
            }
            string tail = result.Output.Substring(Math.Max(0, result.Output.Length - 4000));
            File.WriteAllText(path, string.Join("\r\n", result.Errors.ToArray()) + "\r\n--- вывод ---\r\n" + tail, Encoding.UTF8);
        }

        public static ContextPackage PackError(string project)
        {
            ContextPackage package = new ContextPackage();
            string path = Path.Combine(DataDir(project), "last_error.txt");
            if (!File.Exists(path))
            {
                package.Note = "Нет лога неудачной сборки";
                return package;
            }
            string report = File.ReadAllText(path, Encoding.UTF8);
            StringBuilder text = Header("Ошибка", project);
            text.AppendLine("## Лог сборки").AppendLine(report);

            Dictionary<string, SortedDictionary<int, bool>> wanted =
                new Dictionary<string, SortedDictionary<int, bool>>(StringComparer.OrdinalIgnoreCase);
            foreach (Match m in ErrorLine.Matches(report.Replace("\r", "")))
            {
                string file = m.Groups[1].Value.Trim();
                int line;
                if (!int.TryParse(m.Groups[2].Value, out line)) continue;
                if (!wanted.ContainsKey(file)) wanted[file] = new SortedDictionary<int, bool>();
                for (int i = Math.Max(1, line - Around); i <= line + Around; i++)
                    wanted[file][i] = i == line || (wanted[file].ContainsKey(i) && wanted[file][i]);
            }
            foreach (KeyValuePair<string, SortedDictionary<int, bool>> pair in wanted)
                AppendSnippet(text, project, pair.Key, pair.Value);
            package.Text = text.ToString();
            return package;
        }

        private static void AppendSnippet(StringBuilder text, string project, string file, SortedDictionary<int, bool> lines)
        {
            string root = Path.GetFullPath(project).TrimEnd('\\') + "\\";
            string full = Path.GetFullPath(Path.Combine(root, file));
            if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !File.Exists(full)) return;
            string[] source = ReadText(full).Replace("\r", "").Split('\n');
            text.AppendLine().AppendLine("=== " + full.Substring(root.Length) + " ===");
            int previous = 0;
            foreach (KeyValuePair<int, bool> line in lines)
            {
                if (line.Key > source.Length) break;
                if (previous > 0 && line.Key > previous + 1) text.AppendLine("-----");
                text.AppendLine(string.Format("{0}{1,5}| {2}", line.Value ? ">" : " ", line.Key, source[line.Key - 1]));
                previous = line.Key;
            }
        }

        private static StringBuilder Header(string mode, string project)
        {
            StringBuilder text = new StringBuilder();
            text.AppendLine(string.Format("{0} ({1}), проект {2}", Marker, mode,
                Path.GetFileName(project.TrimEnd('\\'))));
            return text.AppendLine();
        }

        private static void AppendFile(StringBuilder text, string project, string rel)
        {
            string path = Path.Combine(project, rel);
            text.AppendLine().AppendLine("=== " + rel + " ===");
            if (new FileInfo(path).Length > MaxFileBytes) text.AppendLine("[пропущен: больше 200 КБ]");
            else
            {
                string content = ReadText(path);
                text.AppendLine(content.IndexOf('\0') >= 0 ? "[бинарный файл]" : content);
            }
        }

        private static void AppendSignatures(StringBuilder text, string project, string rel)
        {
            string ext = Path.GetExtension(rel).ToLowerInvariant();
            Regex regex = null;
            if (ext == ".cs") regex = CsSignature;
            else if (ext == ".py" || ext == ".js") regex = ScriptSignature;
            string path = Path.Combine(project, rel);
            if (regex == null || new FileInfo(path).Length > MaxFileBytes) return;
            MatchCollection matches = regex.Matches(ReadText(path));
            if (matches.Count == 0) return;
            text.AppendLine(rel + ":");
            foreach (Match m in matches) text.AppendLine("  " + m.Value.Trim());
        }

        // BOM, затем строгий UTF-8, иначе Windows-1251.
        private static string ReadText(string path)
        {
            try
            {
                using (StreamReader reader = new StreamReader(path, new UTF8Encoding(false, true), true))
                    return reader.ReadToEnd();
            }
            catch (DecoderFallbackException)
            {
                return File.ReadAllText(path, Encoding.GetEncoding(1251));
            }
        }

        private static Dictionary<string, string> Snapshot(Manifest manifest, List<string> files)
        {
            Dictionary<string, string> state = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string rel in files) state[rel] = manifest.Files[rel];
            return state;
        }

        private static Dictionary<string, string> LoadState(string project)
        {
            string path = Path.Combine(DataDir(project), "last_sent.txt");
            if (!File.Exists(path)) return null;
            Dictionary<string, string> state = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
            {
                int split = line.LastIndexOf('|');
                if (split > 0) state[line.Substring(0, split)] = line.Substring(split + 1);
            }
            return state;
        }

        public static void SaveState(string project, ContextPackage package)
        {
            if (package.State == null) return;
            List<string> lines = new List<string>();
            foreach (KeyValuePair<string, string> pair in package.State) lines.Add(pair.Key + "|" + pair.Value);
            File.WriteAllLines(Path.Combine(DataDir(project), "last_sent.txt"), lines.ToArray(), Encoding.UTF8);
        }
    }
}
