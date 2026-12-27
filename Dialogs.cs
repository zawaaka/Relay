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
        // Возвращает null при отмене. Выбор запоминается в .vibebridge\selected.txt.
        public static List<string> Pick(IWin32Window owner, string project)
        {
            string store = Path.Combine(ContextPacker.DataDir(project), "selected.txt");
            HashSet<string> saved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (File.Exists(store)) saved.UnionWith(File.ReadAllLines(store, Encoding.UTF8));

            using (Form form = MainForm.MakeDialog("Какие файлы вложить целиком", new Size(460, 420)))
            {
                CheckedListBox list = new CheckedListBox();
                list.SetBounds(14, 14, 432, 350);
                list.BorderStyle = BorderStyle.FixedSingle;
                list.CheckOnClick = true;
                list.IntegralHeight = false;
                MainForm.ApplyColors(list);
                foreach (string rel in ContextPacker.ListFiles(Manifest.Scan(project)))
                    list.Items.Add(rel, saved.Contains(rel));
                form.Controls.Add(list);
                MainForm.AddDialogButtons(form, "Упаковать");
                if (form.ShowDialog(owner) != DialogResult.OK) return null;

                List<string> result = new List<string>();
                foreach (object item in list.CheckedItems) result.Add((string)item);
                File.WriteAllLines(store, result.ToArray(), Encoding.UTF8);
                return result;
            }
        }
    }
}
