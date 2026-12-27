using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Forms;

namespace VibeBridge
{
    public partial class MainForm
    {
        private void OnBatchReady(string[] paths)
        {
            if (!IsHandleCreated || IsDisposed) return;
            BeginInvoke((MethodInvoker)delegate
            {
                if (!config.AutoIntake) return;
                batches.Enqueue(paths);
                DrainQueue();
            });
        }

        private void DrainQueue()
        {
            if (busy) return;
            SetBusy(true);
            bool appliedAny = false;
            while (batches.Count > 0 && config.AutoIntake)
            {
                try
                {
                    if (ProcessBatch(batches.Dequeue())) appliedAny = true;
                }
                catch (Exception ex) { Log("Ошибка: " + ex.Message); }
            }
            SetBusy(false);
            if (appliedAny && config.AutoBuild && File.Exists(Path.Combine(project, "build.bat")))
                OnBuild(this, EventArgs.Empty);
        }

        private bool ProcessBatch(string[] paths)
        {
            Manifest manifest = Manifest.Scan(project);
            List<PatchFile> loose = new List<PatchFile>();
            List<string> looseSources = new List<string>();
            bool looseTrusted = true;
            bool changed = false;

            foreach (string path in Manifest.PickLatest(paths))
            {
                string name = Path.GetFileName(path);
                try
                {
                    if (string.Equals(Path.GetExtension(path), ".zip", StringComparison.OrdinalIgnoreCase))
                    {
                        double share;
                        List<PatchFile> files = manifest.ReadZip(path, out share);
                        if (share <= 0)
                        {
                            Log(name + ": нет совпадений с проектом, пропущен");
                            continue;
                        }
                        bool trusted = Manifest.IsTrustedSource(path);
                        string question = string.Format("{0}\nСовпадение с проектом: {1:0}%\nИсточник: {2}\n\nПрименить?",
                            name, share * 100, trusted ? "Claude / Gemini" : "не подтверждён");
                        if ((share < 0.6 || !trusted) && !Confirm(question)) continue;
                        if (Commit(name, files))
                        {
                            changed = true;
                            MoveToInbox(path);
                        }
                        manifest = Manifest.Scan(project);
                    }
                    else
                    {
                        bool trusted = Manifest.IsTrustedSource(path);
                        List<string> matches = manifest.FindMatches(path);
                        string target = null;
                        if (matches.Count == 1) target = matches[0];
                        else if (matches.Count > 1)
                        {
                            Log(name + ": найдено несколько одноимённых файлов в подпапках, пропущен");
                            continue;
                        }
                        else if (Manifest.IsSourceExtension(path))
                        {
                            string cleanName = Manifest.ParseName(path).FileName;
                            if (Confirm(string.Format("Добавить новый файл {0} в корень проекта?", cleanName)))
                            {
                                target = cleanName;
                                trusted = true;
                            }
                        }
                        if (target == null) continue;
                        PatchFile patch = new PatchFile();
                        patch.RelPath = target;
                        patch.Data = File.ReadAllBytes(path);
                        loose.Add(patch);
                        looseSources.Add(path);
                        looseTrusted = looseTrusted && trusted;
                    }
                }
                catch (Exception ex) { Log(name + ": " + ex.Message); }
            }
            if (loose.Count == 0) return changed;
            List<string> names = new List<string>();
            foreach (PatchFile p in loose) names.Add(p.RelPath);
            string list = string.Join(", ", names.ToArray());
            if (!looseTrusted && !Confirm("Источник не подтверждён. Заменить файлы?\n\n" + list)) return changed;
            if (Commit(list, loose))
            {
                changed = true;
                foreach (string src in looseSources) MoveToInbox(src);
            }
            return changed;
        }

        private void MoveToInbox(string source)
        {
            if (!config.MoveToInbox) return;
            try { Inbox.Move(project, source); }
            catch (Exception ex) { Log("Не удалось переместить в inbox: " + ex.Message); }
        }

        private bool Commit(string title, List<PatchFile> files)
        {
            List<string> issues = Transaction.Validate(project, files);
            if (issues.Count > 0)
            {
                foreach (string issue in issues) Log("Проверка: " + issue);
                if (!Confirm("Похоже на обрезанный код:\n\n" + string.Join("\n", issues.ToArray()) + "\n\nВсё равно применить?"))
                {
                    Log(title + ": отклонено");
                    return false;
                }
            }
            int count = Transaction.Apply(project, files);
            Log(string.Format("{0}: изменено файлов {1}", title, count));
            return count > 0;
        }

        private bool Confirm(string text)
        {
            return MessageBox.Show(this, text, "Relay", MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }
    }
}
