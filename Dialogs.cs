using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace VibeBridge
{
    public static class CommitDialog
    {
        public static string Ask(IWin32Window owner)
        {
            using (Form form = MainForm.MakeDialog("Сообщение коммита", new Size(440, 110)))
            {
                TextBox input = new TextBox();
                input.SetBounds(14, 16, 412, 26);
                input.BorderStyle = BorderStyle.FixedSingle;
                MainForm.ApplyColors(input);
                form.Controls.Add(input);
                MainForm.AddDialogButtons(form, "Отправить");
                if (form.ShowDialog(owner) != DialogResult.OK) return null;
                string message = input.Text.Trim();
                return message.Length == 0 ? null : message;
            }
        }
    }

    public static class FilePickDialog
    {
        private static readonly string[] CodeExts = new string[] {
            ".cs", ".py", ".js", ".ts", ".cpp", ".c", ".h", ".java", ".go", ".rs", ".bat", ".ps1", ".sh"
        };

        // Возвращает null при отмене. Выбор запоминается в .vibebridge\selected.txt.
        public static List<string> Pick(IWin32Window owner, string project)
        {
            string store = Path.Combine(ContextPacker.DataDir(project), "selected.txt");
            bool hasSaved = File.Exists(store);
            HashSet<string> saved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (hasSaved) saved.UnionWith(File.ReadAllLines(store, Encoding.UTF8));

            using (Form form = MainForm.MakeDialog("Какие файлы вложить целиком", new Size(480, 460)))
            {
                FlowLayoutPanel tools = new FlowLayoutPanel();
                tools.SetBounds(14, 10, 452, 34);
                tools.WrapContents = false;

                CheckedListBox list = new CheckedListBox();
                list.SetBounds(14, 48, 452, 356);
                list.BorderStyle = BorderStyle.FixedSingle;
                list.CheckOnClick = true;
                list.IntegralHeight = false;
                MainForm.ApplyColors(list);

                foreach (string rel in ContextPacker.ListFiles(Manifest.Scan(project)))
                {
                    if (IsGarbage(rel)) continue;
                    bool check = hasSaved ? saved.Contains(rel) : IsCodeOrDoc(rel);
                    list.Items.Add(rel, check);
                }

                Button btnCode = MainForm.MakeButton(tools, "Только код", delegate
                {
                    for (int i = 0; i < list.Items.Count; i++)
                        list.SetItemChecked(i, IsCode((string)list.Items[i]));
                });
                btnCode.ForeColor = MainForm.Accent;
                btnCode.Margin = new Padding(0, 0, 6, 0);

                Button btnAll = MainForm.MakeButton(tools, "Выбрать все", delegate
                {
                    for (int i = 0; i < list.Items.Count; i++) list.SetItemChecked(i, true);
                });
                btnAll.Margin = new Padding(0, 0, 6, 0);

                Button btnNone = MainForm.MakeButton(tools, "Снять все", delegate
                {
                    for (int i = 0; i < list.Items.Count; i++) list.SetItemChecked(i, false);
                });
                btnNone.Margin = new Padding(0, 0, 0, 0);

                form.Controls.Add(tools);
                form.Controls.Add(list);
                MainForm.AddDialogButtons(form, "Упаковать");
                if (form.ShowDialog(owner) != DialogResult.OK) return null;

                List<string> result = new List<string>();
                foreach (object item in list.CheckedItems) result.Add((string)item);
                File.WriteAllLines(store, result.ToArray(), Encoding.UTF8);
                return result;
            }
        }

        private static bool IsGarbage(string rel)
        {
            string ext = Path.GetExtension(rel).ToLowerInvariant();
            return ext == ".ico" || ext == ".png" || ext == ".jpg" || ext == ".jpeg" || ext == ".gif"
                || ext == ".bmp" || ext == ".zip" || ext == ".7z" || ext == ".rar" || ext == ".dll"
                || ext == ".bin" || ext == ".dat" || ext == ".db" || ext == ".sqlite";
        }

        private static bool IsCode(string rel)
        {
            string ext = Path.GetExtension(rel).ToLowerInvariant();
            return Array.IndexOf(CodeExts, ext) >= 0;
        }

        private static bool IsCodeOrDoc(string rel)
        {
            string name = Path.GetFileName(rel);
            if (string.Equals(name, "CLAUDE.md", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "README.md", StringComparison.OrdinalIgnoreCase)) return true;
            return IsCode(rel);
        }
    }
}
