using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace VibeBridge
{
    public class ReleaseInfo
    {
        public string Version { get; set; }
        public string DownloadUrl { get; set; }
        public string FileName { get; set; }
    }

    public static class Updater
    {
        public const string CurrentVersion = "1.2";
        private const string ApiUrl = "https://api.github.com/repos/zawaaka/Relay/releases/latest";

        public static ReleaseInfo CheckLatest()
        {
            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | (SecurityProtocolType)768 | SecurityProtocolType.Tls;
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(ApiUrl);
                req.UserAgent = "Relay-Updater";
                req.Accept = "application/vnd.github.v3+json";
                req.Timeout = 10000;

                string json;
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader reader = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                    json = reader.ReadToEnd();

                Match tagMatch = Regex.Match(json, "\"tag_name\"\\s*:\\s*\"v?([^\"]+)\"");
                if (!tagMatch.Success) return null;
                string remoteVer = tagMatch.Groups[1].Value.Trim();
                if (!IsNewerVersion(remoteVer, CurrentVersion)) return null;

                MatchCollection assets = Regex.Matches(json, "\"name\"\\s*:\\s*\"([^\"]+\\.(?:exe|zip))\"[\\s\\S]*?\"browser_download_url\"\\s*:\\s*\"([^\"]+)\"", RegexOptions.IgnoreCase);
                string url = null;
                string fileName = null;
                foreach (Match m in assets)
                {
                    string name = m.Groups[1].Value;
                    if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    {
                        fileName = name;
                        url = m.Groups[2].Value;
                        break;
                    }
                    if (url == null)
                    {
                        fileName = name;
                        url = m.Groups[2].Value;
                    }
                }
                if (url == null) return null;

                ReleaseInfo info = new ReleaseInfo();
                info.Version = remoteVer;
                info.DownloadUrl = url;
                info.FileName = fileName;
                return info;
            }
            catch
            {
                return null;
            }
        }

        private static bool IsNewerVersion(string remote, string local)
        {
            try
            {
                Version r = new Version(NormalizeVer(remote));
                Version l = new Version(NormalizeVer(local));
                return r > l;
            }
            catch
            {
                return !string.Equals(remote, local, StringComparison.OrdinalIgnoreCase);
            }
        }

        private static string NormalizeVer(string v)
        {
            string clean = Regex.Replace(v, "[^0-9.]", "");
            if (clean.IndexOf('.') < 0) clean += ".0";
            return clean;
        }

        public static void DownloadAndApply(ReleaseInfo release)
        {
            ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | (SecurityProtocolType)768 | SecurityProtocolType.Tls;
            string tempDir = Path.Combine(Path.GetTempPath(), "RelayUpdate_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            string downloaded = Path.Combine(tempDir, release.FileName);

            using (WebClient client = new WebClient())
            {
                client.Headers.Add("User-Agent", "Relay-Updater");
                client.DownloadFile(release.DownloadUrl, downloaded);
            }

            string newExe = downloaded;
            if (downloaded.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                string extractDir = Path.Combine(tempDir, "extracted");
                ZipFile.ExtractToDirectory(downloaded, extractDir);
                string[] exes = Directory.GetFiles(extractDir, "*.exe", SearchOption.AllDirectories);
                if (exes.Length == 0) throw new InvalidOperationException("В архиве обновления не найден .exe");
                newExe = exes[0];
            }

            string currentExe = Application.ExecutablePath;
            string batPath = Path.Combine(tempDir, "apply_update.bat");
            StringBuilder bat = new StringBuilder();
            bat.AppendLine("@echo off");
            bat.AppendLine("timeout /t 2 /nobreak >nul");
            bat.AppendLine("copy /y \"" + newExe + "\" \"" + currentExe + "\" >nul");
            bat.AppendLine("start \"\" \"" + currentExe + "\"");
            bat.AppendLine("rmdir /s /q \"" + tempDir + "\" >nul 2>&1");
            File.WriteAllText(batPath, bat.ToString(), Encoding.Default);

            ProcessStartInfo psi = new ProcessStartInfo(batPath);
            psi.UseShellExecute = true;
            psi.WindowStyle = ProcessWindowStyle.Hidden;
            Process.Start(psi);
        }
    }
}
