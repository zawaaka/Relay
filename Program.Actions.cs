using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace VibeBridge
{
    public partial class MainForm
    {
        private void OnRollback(object sender, EventArgs e)
        {
            try
            {
                string stamp = Transaction.RollbackLast(project);
                Log(stamp == null ? "Откатывать нечего" : "Откат к состоянию до " + stamp);
            }
            catch (Exception ex) { Log("Ошибка отката: " + ex.Message); }
        }

        private void OnBuild(object sender, EventArgs e)
        {
            string dir = project;
            string own = Path.GetFullPath(Application.StartupPath).TrimEnd('\\');
            if (string.Equals(Path.GetFullPath(dir).TrimEnd('\\'), own, StringComparison.OrdinalIgnoreCase))
            {
                try { Builder.RunDetached(dir); }
                catch (Exception ex) { Log("Ошибка сборки: " + ex.Message); }
                return;
            }
            Log("Сборка запущена");
            RunBackground<BuildResult>(delegate { return Builder.Run(dir); }, FinishBuild);
        }

        private void FinishBuild(BuildResult result, string failure)
        {
            if (failure != null)
            {
                Log("Ошибка сборки: " + failure);
                return;
            }
            ContextPacker.SaveBuildLog(project, result);
            if (result.Success)
            {
                Log("Сборка успешна");
                return;
            }
            Log("Сборка провалена, ошибок: " + result.Errors.Count);
            foreach (string error in result.Errors) Log(error);
            Builder.CopyErrors(result);
            Log("Ошибки скопированы в буфер обмена");
        }

        private void OnContextStart(object sender, EventArgs e)
        {
            SetBusy(true);
            try
            {
                List<string> selected = FilePickDialog.Pick(this, project);
                if (selected != null) Deliver(ContextPacker.PackStart(project, selected));
            }
            catch (Exception ex) { Log("Ошибка упаковки: " + ex.Message); }
            SetBusy(false);
            DrainQueue();
        }

        private void OnContextDelta(object sender, EventArgs e)
        {
            try { Deliver(ContextPacker.PackDelta(project)); }
            catch (Exception ex) { Log("Ошибка упаковки: " + ex.Message); }
        }

        private void OnContextError(object sender, EventArgs e)
        {
            try { Deliver(ContextPacker.PackError(project)); }
            catch (Exception ex) { Log("Ошибка упаковки: " + ex.Message); }
        }

        private void Deliver(ContextPackage package)
        {
            if (package.Text == null)
            {
                Log(package.Note);
                return;
            }
            bool asFile = package.Text.Length > 12000;
            if (asFile)
            {
                string path = Path.Combine(ContextPacker.DataDir(project), "context.txt");
                File.WriteAllText(path, package.Text, new UTF8Encoding(true));
                StringCollection files = new StringCollection();
                files.Add(Path.GetFullPath(path));
                Clipboard.SetFileDropList(files);
            }
            else Clipboard.SetText(package.Text);

            ContextPacker.SaveState(project, package);
            Log(string.Format("Контекст в буфере {0}: {1} симв., ~{2} токенов",
                asFile ? "файлом context.txt" : "текстом", package.Text.Length, package.Text.Length / 4));
            if (package.Note != null) Log(package.Note);
        }

        private void OnPush(object sender, EventArgs e)
        {
            string dir = project;
            if (!GitSync.HasRepository(dir))
            {
                string repoName = Path.GetFileName(dir.TrimEnd('\\', '/'));
                string q = string.Format("В проекте нет .git.\nСоздать публичный репозиторий \"{0}\" на GitHub через gh и залить первый коммит?", repoName);
                if (!Confirm(q)) return;
                SetBusy(true);
                Log("Инициализация git и создание репозитория на GitHub...");
                RunBackground<GitResult>(delegate { return GitSync.InitAndCreate(dir, repoName, true); }, FinishPush);
                return;
            }

            string message = null;
            SetBusy(true);
            try
            {
                message = GitSync.MessageFromClipboard();
                if (message == null) message = CommitDialog.Ask(this);
            }
            catch (Exception ex) { Log("Ошибка git: " + ex.Message); }
            if (message == null)
            {
                SetBusy(false);
                DrainQueue();
                return;
            }
            Log("Коммит: " + message);
            RunBackground<GitResult>(delegate { return GitSync.Push(dir, message); }, FinishPush);
        }

        private void FinishPush(GitResult result, string failure)
        {
            if (failure != null)
            {
                Log("Ошибка git: " + failure);
                return;
            }
            foreach (string line in result.Log) Log(line);
            Log(result.Success ? "Отправлено на GitHub" : "Push не выполнен");
        }
    }
}
