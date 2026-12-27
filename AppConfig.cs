using System;
using System.IO;
using System.Text;

namespace VibeBridge
{
    public class AppConfig
    {
        public string ProjectPath { get; set; }
        public bool AutoIntake { get; set; }
        public bool AutoBuild { get; set; }
        public bool MoveToInbox { get; set; }
        public bool WatchClipboard { get; set; }
        public bool MinimizeToTray { get; set; }

        public AppConfig()
        {
            ProjectPath = "";
            AutoIntake = true;
            AutoBuild = false;
            MoveToInbox = true;
            WatchClipboard = false;
            MinimizeToTray = false;
        }

        private static string ConfigFile
        {
            get
            {
                string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                return Path.Combine(appData, "Relay", "config.ini");
            }
        }

        public static AppConfig Load()
        {
            AppConfig cfg = new AppConfig();
            try
            {
                string path = ConfigFile;
                if (!File.Exists(path)) return cfg;
                foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
                {
                    int eq = raw.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = raw.Substring(0, eq).Trim();
                    string v = raw.Substring(eq + 1).Trim();
                    if (k == "ProjectPath") cfg.ProjectPath = v;
                    else if (k == "AutoIntake") cfg.AutoIntake = v == "1";
                    else if (k == "AutoBuild") cfg.AutoBuild = v == "1";
                    else if (k == "MoveToInbox") cfg.MoveToInbox = v == "1";
                    else if (k == "WatchClipboard") cfg.WatchClipboard = v == "1";
                    else if (k == "MinimizeToTray") cfg.MinimizeToTray = v == "1";
                }
            }
            catch { }
            return cfg;
        }

        public void Save()
        {
            try
            {
                string path = ConfigFile;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("ProjectPath=" + (ProjectPath ?? ""));
                sb.AppendLine("AutoIntake=" + (AutoIntake ? "1" : "0"));
                sb.AppendLine("AutoBuild=" + (AutoBuild ? "1" : "0"));
                sb.AppendLine("MoveToInbox=" + (MoveToInbox ? "1" : "0"));
                sb.AppendLine("WatchClipboard=" + (WatchClipboard ? "1" : "0"));
                sb.AppendLine("MinimizeToTray=" + (MinimizeToTray ? "1" : "0"));
                File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            }
            catch { }
        }
    }
}
