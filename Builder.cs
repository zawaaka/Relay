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
    public class BuildResult
    {
        public bool Success { get; set; }
        public string Output { get; set; }
        public List<string> Errors { get; set; }
    }

    public static class Builder
    {
        private const int TimeoutMs = 180000;
        private static readonly Regex ErrorRegex = new Regex(
            @"^(.*)\((\d+),(\d+)\):\s*error\s+(CS\d+):\s*(.*)$", RegexOptions.Multiline);

        public static BuildResult Run(string projectDir)
        {
            string script = Path.Combine(projectDir, "build.bat");
            if (!File.Exists(script)) throw new FileNotFoundException("В проекте нет build.bat");

            ProcessStartInfo info = new ProcessStartInfo("cmd.exe", "/c \"\"" + script + "\"\"");
            info.WorkingDirectory = projectDir;
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            info.RedirectStandardInput = true;
            info.RedirectStandardOutput = true;
            info.RedirectStandardError = true;
            info.StandardOutputEncoding = Encoding.GetEncoding(866);
            info.StandardErrorEncoding = Encoding.GetEncoding(866);

            StringBuilder output = new StringBuilder();
            // События не Dispose-им: запущенная из build.bat программа держит потоки открытыми.
            ManualResetEvent outDone = new ManualResetEvent(false);
            ManualResetEvent errDone = new ManualResetEvent(false);
            bool timedOut = false;
            int exitCode = -1;
            using (Process process = new Process())
            {
                process.StartInfo = info;
                process.OutputDataReceived += delegate(object s, DataReceivedEventArgs e) { Collect(output, e.Data, outDone); };
                process.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e) { Collect(output, e.Data, errDone); };
                process.Start();
                process.StandardInput.Close();
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                if (process.WaitForExit(TimeoutMs))
                {
                    exitCode = process.ExitCode;
                    outDone.WaitOne(1000);
                    errDone.WaitOne(1000);
                }
                else
                {
                    timedOut = true;
                    KillTree(process.Id);
                }
            }

            BuildResult result = new BuildResult();
            lock (output) result.Output = output.ToString();
            if (timedOut) result.Output += "\r\nСборка прервана по таймауту.";
            result.Errors = new List<string>();
            foreach (Match m in ErrorRegex.Matches(result.Output.Replace("\r", "")))
                result.Errors.Add(string.Format("{0}({1},{2}): error {3}: {4}", m.Groups[1].Value,
                    m.Groups[2].Value, m.Groups[3].Value, m.Groups[4].Value, m.Groups[5].Value));
            result.Success = exitCode == 0 && result.Errors.Count == 0;
            return result;
        }

        private static void Collect(StringBuilder output, string line, ManualResetEvent done)
        {
            if (line == null) done.Set();
            else lock (output) output.AppendLine(line);
        }

        private static void KillTree(int id)
        {
            ProcessStartInfo info = new ProcessStartInfo("taskkill.exe", "/t /f /pid " + id);
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            using (Process killer = Process.Start(info)) killer.WaitForExit(5000);
        }

        // Самосборка: build.bat убьёт текущий процесс, поэтому запускаем его в отдельном окне.
        public static void RunDetached(string projectDir)
        {
            ProcessStartInfo info = new ProcessStartInfo(Path.Combine(projectDir, "build.bat"));
            info.WorkingDirectory = projectDir;
            info.UseShellExecute = true;
            Process.Start(info);
        }

        // Вызывать только из UI-потока (буфер обмена требует STA).
        public static void CopyErrors(BuildResult result)
        {
            string body = result.Errors.Count > 0
                ? string.Join("\r\n", result.Errors.ToArray())
                : result.Output.Substring(Math.Max(0, result.Output.Length - 3000));
            Clipboard.SetText("Сборка упала. Исправь ошибки:\r\n\r\n" + body);
        }
    }
}
