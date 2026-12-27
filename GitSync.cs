using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace VibeBridge
{
    public class GitResult
    {
        public bool Success { get; set; }
        public List<string> Log { get; set; }
    }

    public static class GitSync
    {
        private const int TimeoutMs = 180000;

        public static bool HasRepository(string dir)
        {
            string git = Path.Combine(dir, ".git");
            return Directory.Exists(git) || File.Exists(git);
        }

        public static string MessageFromClipboard()
        {
            if (!Clipboard.ContainsText()) return null;
            string text = Clipboard.GetText();
            if (text.StartsWith(ContextPacker.Marker)) return null;
            Match m = Regex.Match(text, @"^[ \t`*]*COMMIT:[ \t]*(.+?)[ \t`*\r]*$", RegexOptions.Multiline);
            return m.Success ? m.Groups[1].Value : null;
        }

        public static GitResult InitAndCreate(string dir, string repoName, bool isPublic)
        {
            GitResult result = new GitResult();
            result.Log = new List<string>();

            string gitignore = Path.Combine(dir, ".gitignore");
            if (!File.Exists(gitignore))
            {
                File.WriteAllText(gitignore, "*.exe\r\n*.pdb\r\n*.ico\r\n.vibebridge/\r\n", new UTF8Encoding(false));
                result.Log.Add("Создан .gitignore");
            }

            if (RunExe(dir, "git", "-c core.quotepath=false init -b main", result.Log) != 0) return result;
            ExcludeDataDir(dir, result.Log);
            if (RunExe(dir, "git", "-c core.quotepath=false add -A", result.Log) != 0) return result;

            string msgFile = Path.Combine(ContextPacker.DataDir(dir), "commit_msg.txt");
            File.WriteAllText(msgFile, "init: initial commit", new UTF8Encoding(false));
            if (RunExe(dir, "git", "-c core.quotepath=false commit -F .vibebridge/commit_msg.txt", result.Log) != 0) return result;

            string visibility = isPublic ? "--public" : "--private";
            string ghArgs = string.Format("repo create \"{0}\" {1} --source=. --remote=origin --push", repoName, visibility);
            result.Success = RunExe(dir, "gh", ghArgs, result.Log) == 0;
            return result;
        }

        public static GitResult Push(string dir, string message)
        {
            GitResult result = new GitResult();
            result.Log = new List<string>();
            ExcludeDataDir(dir, result.Log);

            if (Run(dir, "rm -r --cached --ignore-unmatch -q .vibebridge", result.Log) != 0) return result;
            if (Run(dir, "add -A", result.Log) != 0) return result;

            int diff = Run(dir, "diff --cached --quiet", result.Log);
            if (diff == 1)
            {
                string file = Path.Combine(ContextPacker.DataDir(dir), "commit_msg.txt");
                File.WriteAllText(file, message, new UTF8Encoding(false));
                if (Run(dir, "commit -F .vibebridge/commit_msg.txt", result.Log) != 0) return result;
            }
            else if (diff == 0) result.Log.Add("Нечего коммитить, выполняю только push");
            else return result;

            bool hasUpstream = Run(dir, "rev-parse --abbrev-ref --symbolic-full-name @{u}", null) == 0;
            result.Success = Run(dir, hasUpstream ? "push" : "push -u origin HEAD", result.Log) == 0;
            return result;
        }

        private static void ExcludeDataDir(string dir, List<string> log)
        {
            List<string> output = new List<string>();
            if (Run(dir, "rev-parse --git-path info/exclude", output) != 0 || output.Count == 0)
                throw new InvalidOperationException("Не удалось найти .git/info/exclude");
            string path = Path.Combine(dir, output[0].Trim());
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string current = File.Exists(path) ? File.ReadAllText(path) : "";
            if (current.Contains(".vibebridge/")) return;
            File.AppendAllText(path, "\n.vibebridge/\n");
            log.Add(".vibebridge добавлен в .git/info/exclude");
        }

        private static int Run(string dir, string args, List<string> log)
        {
            return RunExe(dir, "git", "-c core.quotepath=false " + args, log);
        }

        private static int RunExe(string dir, string exe, string args, List<string> log)
        {
            ProcessStartInfo info = new ProcessStartInfo(exe, args);
            info.WorkingDirectory = dir;
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            info.RedirectStandardInput = true;
            info.RedirectStandardOutput = true;
            info.RedirectStandardError = true;
            info.StandardOutputEncoding = Encoding.UTF8;
            info.StandardErrorEncoding = Encoding.UTF8;
            info.EnvironmentVariables["GIT_TERMINAL_PROMPT"] = "0";

            List<string> lines = new List<string>();
            ManualResetEvent outDone = new ManualResetEvent(false);
            ManualResetEvent errDone = new ManualResetEvent(false);
            int exitCode;
            using (Process process = new Process())
            {
                process.StartInfo = info;
                process.OutputDataReceived += delegate(object s, DataReceivedEventArgs e) { Collect(lines, e.Data, outDone); };
                process.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e) { Collect(lines, e.Data, errDone); };
                process.Start();
                process.StandardInput.Close();
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                if (!process.WaitForExit(TimeoutMs))
                {
                    process.Kill();
                    throw new TimeoutException(exe + " не ответил за 3 минуты: " + args);
                }
                exitCode = process.ExitCode;
                outDone.WaitOne(1000);
                errDone.WaitOne(1000);
            }
            if (log != null)
                lock (lines) log.AddRange(lines);
            return exitCode;
        }

        private static void Collect(List<string> lines, string line, ManualResetEvent done)
        {
            if (line == null) done.Set();
            else lock (lines) lines.Add(line);
        }
    }
}
