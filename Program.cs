using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace VibeBridge
{
    public partial class MainForm : Form
    {
        private readonly DownloadsWatcher watcher = new DownloadsWatcher();
        private readonly ClipboardWatcher clipWatcher = new ClipboardWatcher();
        private readonly Queue<string[]> batches = new Queue<string[]>();
        private readonly Label folderLabel = new Label();
        private readonly Label statusBadge = new Label();
        private readonly ListBox log = new ListBox();
        private NotifyIcon trayIcon;
        private AppConfig config;
        private Button chooseButton;
        private Button openButton;
        private Button updateButton;
        private Button settingsButton;
        private Button donateButton;
        private Button rollbackButton;
        private Button buildButton;
        private Button pushButton;
        private Button startCtxButton;
        private Button deltaCtxButton;
        private Button errorCtxButton;
        private ReleaseInfo pendingRelease;
        private string project;
        private bool busy;
        private bool forceExit;

        public MainForm()
        {
            config = AppConfig.Load();
            BuildLayout();
            InitTray();
            watcher.BatchReady += OnBatchReady;
            clipWatcher.TextCopied += OnClipboardText;
            SetBusy(false);
        }

        private void InitTray()
        {
            ContextMenu menu = new ContextMenu();
            menu.MenuItems.Add("Открыть Relay", delegate { RestoreFromTray(); });
            menu.MenuItems.Add("Собрать проект", delegate { if (!busy && project != null) OnBuild(this, EventArgs.Empty); });
            menu.MenuItems.Add("Контекст: Дельта", delegate { if (!busy && project != null) OnContextDelta(this, EventArgs.Empty); });
            menu.MenuItems.Add("-");
            menu.MenuItems.Add("Выход", delegate { forceExit = true; Close(); });

            trayIcon = new NotifyIcon();
            trayIcon.Text = "Relay";
            trayIcon.Icon = Icon ?? System.Drawing.SystemIcons.Application;
            trayIcon.ContextMenu = menu;
            trayIcon.Visible = true;
            trayIcon.DoubleClick += delegate { RestoreFromTray(); };
        }

        private void RestoreFromTray()
        {
            Show();
            WindowState = FormWindowState.Normal;
            Activate();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (!string.IsNullOrEmpty(config.ProjectPath) && Directory.Exists(config.ProjectPath))
                SetProject(config.ProjectPath);
            CheckUpdatesAsync();
        }

        private void CheckUpdatesAsync()
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                ReleaseInfo rel = Updater.CheckLatest();
                if (rel == null || IsDisposed) return;
                BeginInvoke((MethodInvoker)delegate
                {
                    pendingRelease = rel;
                    updateButton.Text = "↻ v" + rel.Version;
                    updateButton.ForeColor = OkColor;
                    updateButton.FlatAppearance.BorderColor = OkColor;
                    updateButton.Visible = true;
                    Log("Доступно обновление Relay v" + rel.Version);
                });
            });
        }

        private void OnUpdate(object sender, EventArgs e)
        {
            if (pendingRelease == null) return;
            string q = string.Format("Установить обновление Relay v{0} с GitHub?\nПрограмма перезапустится автоматически.", pendingRelease.Version);
            if (!Confirm(q)) return;
            ReleaseInfo target = pendingRelease;
            SetBusy(true);
            Log("Скачивание Relay v" + target.Version + "...");
            ThreadPool.QueueUserWorkItem(delegate
            {
                string err = null;
                try { Updater.DownloadAndApply(target); }
                catch (Exception ex) { err = ex.Message; }
                if (IsDisposed) return;
                BeginInvoke((MethodInvoker)delegate
                {
                    if (err != null)
                    {
                        Log("Ошибка обновления: " + err);
                        SetBusy(false);
                    }
                    else
                    {
                        forceExit = true;
                        Application.Exit();
                    }
                });
            });
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!forceExit && config.MinimizeToTray && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                return;
            }
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (trayIcon != null)
            {
                trayIcon.Visible = false;
                trayIcon.Dispose();
            }
            clipWatcher.Dispose();
            watcher.Dispose();
            base.OnFormClosed(e);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (!busy && project != null)
            {
                if (keyData == (Keys.Control | Keys.O)) { OnOpenProject(this, EventArgs.Empty); return true; }
                if (keyData == (Keys.Control | Keys.B)) { OnBuild(this, EventArgs.Empty); return true; }
                if (keyData == (Keys.Control | Keys.Z)) { OnRollback(this, EventArgs.Empty); return true; }
                if (keyData == (Keys.Control | Keys.D1)) { OnContextStart(this, EventArgs.Empty); return true; }
                if (keyData == (Keys.Control | Keys.D2)) { OnContextDelta(this, EventArgs.Empty); return true; }
                if (keyData == (Keys.Control | Keys.D3)) { OnContextError(this, EventArgs.Empty); return true; }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void Log(string text)
        {
            log.Items.Add(DateTime.Now.ToString("HH:mm:ss") + "  " + text);
            if (log.Items.Count > 500) log.Items.RemoveAt(0);
            log.TopIndex = log.Items.Count - 1;
        }

        private void UpdateBadge()
        {
            bool active = project != null && config.AutoIntake;
            statusBadge.Text = active ? "● АКТИВЕН" : "● ПАУЗА";
            statusBadge.ForeColor = active ? OkColor : Muted;
        }

        private void SetBusy(bool value)
        {
            busy = value;
            bool hasProj = project != null;
            chooseButton.Enabled = !value;
            openButton.Enabled = !value && hasProj;
            updateButton.Enabled = !value;
            settingsButton.Enabled = !value;
            buildButton.Enabled = !value && hasProj;
            rollbackButton.Enabled = !value && hasProj;
            pushButton.Enabled = !value && hasProj;
            startCtxButton.Enabled = !value && hasProj;
            deltaCtxButton.Enabled = !value && hasProj;
            errorCtxButton.Enabled = !value && hasProj;
            UpdateBadge();
        }

        private void ApplyWatchers()
        {
            try
            {
                if (project != null && config.AutoIntake) watcher.Start();
                else { watcher.Stop(); batches.Clear(); }

                if (project != null && config.WatchClipboard) clipWatcher.Start();
                else clipWatcher.Stop();
            }
            catch (Exception ex) { Log("Ошибка наблюдателя: " + ex.Message); }
            UpdateBadge();
        }

        private void SetProject(string path)
        {
            string full = Path.GetFullPath(path).TrimEnd('\\') + "\\";
            string downloads = DownloadsWatcher.GetDownloadsPath().TrimEnd('\\') + "\\";
            if (full.StartsWith(downloads, StringComparison.OrdinalIgnoreCase)
                || downloads.StartsWith(full, StringComparison.OrdinalIgnoreCase))
            {
                Log("Папка проекта не должна пересекаться с Downloads");
                return;
            }
            batches.Clear();
            project = path;
            folderLabel.Text = path;
            config.ProjectPath = path;
            config.Save();
            SetBusy(false);
            Log("Проект: " + path);
            ApplyWatchers();
        }

        private void OnChoose(object sender, EventArgs e)
        {
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = "Папка активного проекта";
                if (project != null) dialog.SelectedPath = project;
                if (dialog.ShowDialog(this) == DialogResult.OK)
                    SetProject(dialog.SelectedPath);
            }
        }

        private void OnOpenProject(object sender, EventArgs e)
        {
            if (project != null && Directory.Exists(project))
                Process.Start("explorer.exe", project);
        }

        private void OnSettings(object sender, EventArgs e)
        {
            if (SettingsDialog.Show(this, config, project))
            {
                ApplyWatchers();
                Log("Настройки сохранены");
            }
        }

        private void OnDonate(object sender, EventArgs e)
        {
            DonateDialog.ShowDialog(this);
        }

        private void OnClipboardText(string text)
        {
            if (busy || project == null || !config.WatchClipboard) return;
            try
            {
                string summary;
                List<PatchFile> patches = ClipboardPatcher.TryParse(project, text, out summary);
                if (patches == null || patches.Count == 0) return;
                if (!ClipboardPatcher.ConfirmPreview(this, summary)) return;
                if (Commit("Буфер обмена", patches) && config.AutoBuild && File.Exists(Path.Combine(project, "build.bat")))
                    OnBuild(this, EventArgs.Empty);
            }
            catch (Exception ex) { Log("Ошибка буфера: " + ex.Message); }
        }

        private void RunBackground<T>(Func<T> work, Action<T, string> done)
        {
            SetBusy(true);
            try
            {
                ThreadPool.QueueUserWorkItem(delegate
                {
                    T result = default(T);
                    string failure = null;
                    try { result = work(); }
                    catch (Exception ex) { failure = ex.Message; }
                    if (IsDisposed) return;
                    BeginInvoke((MethodInvoker)delegate
                    {
                        try { done(result, failure); }
                        catch (Exception ex) { Log("Ошибка: " + ex.Message); }
                        SetBusy(false);
                        DrainQueue();
                    });
                });
            }
            catch (Exception ex)
            {
                Log("Ошибка запуска: " + ex.Message);
                SetBusy(false);
            }
        }
    }

    public static class Program
    {
        [STAThread]
        public static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }
}
