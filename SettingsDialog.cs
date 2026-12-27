using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace VibeBridge
{
    public static class SettingsDialog
    {
        public static bool Show(IWin32Window owner, AppConfig cfg, string projectDir)
        {
            using (Form dlg = MainForm.MakeDialog("Настройки Relay", new Size(460, 390)))
            {
                Panel card = new Panel();
                card.Dock = DockStyle.Fill;
                card.BackColor = ColorTranslator.FromHtml("#151519");
                card.Padding = new Padding(14, 12, 14, 12);
                card.Paint += delegate(object s, PaintEventArgs e)
                {
                    using (Pen p = new Pen(ColorTranslator.FromHtml("#23232a")))
                        e.Graphics.DrawRectangle(p, 0, 0, card.Width - 1, card.Height - 1);
                };

                CheckBox cbIntake = MakeCheck("Автоприём файлов и ZIP из Downloads", cfg.AutoIntake, 14);
                CheckBox cbBuild = MakeCheck("Автосборка (build.bat) после применения патча", cfg.AutoBuild, 44);
                CheckBox cbInbox = MakeCheck("Перемещать обработанные файлы в .vibebridge\\inbox", cfg.MoveToInbox, 74);
                CheckBox cbClip = MakeCheck("Перехватывать код и SEARCH/REPLACE из буфера", cfg.WatchClipboard, 104);
                CheckBox cbTray = MakeCheck("Сворачивать в системный трей при закрытии окна", cfg.MinimizeToTray, 134);

                Label hotkeysTitle = new Label();
                hotkeysTitle.Text = "Горячие клавиши:";
                hotkeysTitle.ForeColor = ColorTranslator.FromHtml("#f3a6c8");
                hotkeysTitle.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
                hotkeysTitle.Location = new Point(14, 174);
                hotkeysTitle.AutoSize = true;

                Label hotkeys = new Label();
                hotkeys.Text = "Ctrl+B — Собрать проект      Ctrl+Z — Откатить\nCtrl+1 / 2 / 3 — Контекст (Старт / Дельта / Ошибка)";
                hotkeys.ForeColor = ColorTranslator.FromHtml("#8e8e98");
                hotkeys.Font = new Font("Segoe UI", 8.5f);
                hotkeys.Location = new Point(14, 196);
                hotkeys.Size = new Size(400, 36);

                Button btnOpenProj = MakeQuickBtn("Папка проекта", 14, 244, projectDir != null);
                btnOpenProj.Click += delegate
                {
                    if (projectDir != null && Directory.Exists(projectDir))
                        Process.Start("explorer.exe", projectDir);
                };

                Button btnOpenHist = MakeQuickBtn("История откатов", 150, 244, projectDir != null);
                btnOpenHist.Click += delegate
                {
                    if (projectDir == null) return;
                    string hist = Path.Combine(projectDir, ".vibebridge", "history");
                    Directory.CreateDirectory(hist);
                    Process.Start("explorer.exe", hist);
                };

                card.Controls.Add(cbIntake);
                card.Controls.Add(cbBuild);
                card.Controls.Add(cbInbox);
                card.Controls.Add(cbClip);
                card.Controls.Add(cbTray);
                card.Controls.Add(hotkeysTitle);
                card.Controls.Add(hotkeys);
                card.Controls.Add(btnOpenProj);
                card.Controls.Add(btnOpenHist);

                dlg.Controls.Add(card);
                MainForm.AddDialogButtons(dlg, "Сохранить");

                if (dlg.ShowDialog(owner) != DialogResult.OK) return false;
                cfg.AutoIntake = cbIntake.Checked;
                cfg.AutoBuild = cbBuild.Checked;
                cfg.MoveToInbox = cbInbox.Checked;
                cfg.WatchClipboard = cbClip.Checked;
                cfg.MinimizeToTray = cbTray.Checked;
                cfg.Save();
                return true;
            }
        }

        private static CheckBox MakeCheck(string text, bool checkedVal, int y)
        {
            CheckBox cb = new CheckBox();
            cb.Text = text;
            cb.Checked = checkedVal;
            cb.Location = new Point(14, y);
            cb.Size = new Size(405, 24);
            cb.ForeColor = ColorTranslator.FromHtml("#e4e4e7");
            cb.FlatStyle = FlatStyle.Flat;
            return cb;
        }

        private static Button MakeQuickBtn(string text, int x, int y, bool enabled)
        {
            Button btn = new Button();
            btn.Text = text;
            btn.Location = new Point(x, y);
            btn.Size = new Size(126, 28);
            btn.Enabled = enabled;
            btn.FlatStyle = FlatStyle.Flat;
            btn.FlatAppearance.BorderColor = ColorTranslator.FromHtml("#2a2a33");
            btn.BackColor = ColorTranslator.FromHtml("#1c1c22");
            btn.ForeColor = ColorTranslator.FromHtml("#e4e4e7");
            btn.Cursor = Cursors.Hand;
            return btn;
        }
    }
}
