using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace VibeBridge
{
    public class ClipboardWatcher : NativeWindow, IDisposable
    {
        private const int WM_CLIPBOARDUPDATE = 0x031D;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool AddClipboardFormatListener(IntPtr hwnd);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RemoveClipboardFormatListener(IntPtr hwnd);

        private bool listening;
        private string lastHash;

        public event Action<string> TextCopied;

        public ClipboardWatcher()
        {
            CreateHandle(new CreateParams());
        }

        public void Start()
        {
            if (listening) return;
            if (AddClipboardFormatListener(Handle)) listening = true;
        }

        public void Stop()
        {
            if (!listening) return;
            RemoveClipboardFormatListener(Handle);
            listening = false;
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_CLIPBOARDUPDATE && listening)
            {
                try
                {
                    if (Clipboard.ContainsText())
                    {
                        string text = Clipboard.GetText();
                        if (!string.IsNullOrEmpty(text) && !text.StartsWith(ContextPacker.Marker))
                        {
                            string h = Manifest.Hash(Encoding.UTF8.GetBytes(text));
                            if (h != lastHash)
                            {
                                lastHash = h;
                                if (TextCopied != null) TextCopied(text);
                            }
                        }
                    }
                }
                catch { }
            }
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            Stop();
            if (Handle != IntPtr.Zero) DestroyHandle();
        }
    }

    public static class ClipboardPatcher
    {
        private static readonly Regex FileHeaderRegex = new Regex(@"^\s*(?://|#|--)\s*FILE:\s*(.+?)\s*$", RegexOptions.IgnoreCase);
        private static readonly Regex SearchBlockRegex = new Regex(
            @"(?:^|\r?\n)\s*(?://|#)?\s*FILE:\s*(.+?)\s*\r?\n<<<<<<< SEARCH\r?\n([\s\S]*?)\r?\n=======\r?\n([\s\S]*?)\r?\n>>>>>>> REPLACE",
            RegexOptions.Multiline);

        public static List<PatchFile> TryParse(string projectRoot, string rawText, out string previewSummary)
        {
            previewSummary = null;
            if (string.IsNullOrWhiteSpace(rawText)) return null;

            string text = StripCodeFences(rawText.Trim());
            Manifest manifest = Manifest.Scan(projectRoot);

            MatchCollection searchMatches = SearchBlockRegex.Matches(text);
            if (searchMatches.Count > 0)
            {
                List<PatchFile> patches = new List<PatchFile>();
                StringBuilder sb = new StringBuilder();
                foreach (Match m in searchMatches)
                {
                    string reqPath = m.Groups[1].Value.Trim().Replace('/', '\\');
                    string search = m.Groups[2].Value;
                    string replace = m.Groups[3].Value;

                    string rel = ResolveTarget(manifest, reqPath, false);
                    if (rel == null) continue;

                    string full = Manifest.SafePath(projectRoot, rel);
                    if (!File.Exists(full)) continue;

                    string original = File.ReadAllText(full, Encoding.UTF8);
                    string normOrig = original.Replace("\r\n", "\n");
                    string normSearch = search.Replace("\r\n", "\n");
                    string normReplace = replace.Replace("\r\n", "\n");

                    int idx = normOrig.IndexOf(normSearch, StringComparison.Ordinal);
                    if (idx < 0) continue;
                    int second = normOrig.IndexOf(normSearch, idx + normSearch.Length, StringComparison.Ordinal);
                    if (second >= 0) continue;

                    string updated = normOrig.Substring(0, idx) + normReplace + normOrig.Substring(idx + normSearch.Length);
                    if (original.Contains("\r\n")) updated = updated.Replace("\n", "\r\n");

                    PatchFile pf = new PatchFile();
                    pf.RelPath = rel;
                    pf.Data = Encoding.UTF8.GetBytes(updated);
                    patches.Add(pf);

                    sb.AppendLine("=== " + rel + " (SEARCH -> REPLACE) ===");
                    sb.AppendLine("- " + FirstLine(search));
                    sb.AppendLine("+ " + FirstLine(replace));
                    sb.AppendLine();
                }
                if (patches.Count > 0)
                {
                    previewSummary = sb.ToString();
                    return patches;
                }
                return null;
            }

            string[] lines = text.Split(new string[] { "\r\n", "\n" }, StringSplitOptions.None);
            if (lines.Length >= 2)
            {
                Match hm = FileHeaderRegex.Match(lines[0]);
                if (hm.Success)
                {
                    string reqPath = hm.Groups[1].Value.Trim().Replace('/', '\\');
                    string rel = ResolveTarget(manifest, reqPath, true);
                    if (rel != null)
                    {
                        List<string> bodyLines = new List<string>(lines);
                        bodyLines.RemoveAt(0);
                        string body = string.Join(Environment.NewLine, bodyLines.ToArray());

                        PatchFile pf = new PatchFile();
                        pf.RelPath = rel;
                        pf.Data = Encoding.UTF8.GetBytes(body);

                        List<PatchFile> list = new List<PatchFile>();
                        list.Add(pf);
                        previewSummary = "Полная замена / создание файла: " + rel + " (" + bodyLines.Count + " строк)";
                        return list;
                    }
                }
            }
            return null;
        }

        private static string ResolveTarget(Manifest manifest, string reqPath, bool allowNew)
        {
            if (manifest.Files.ContainsKey(reqPath)) return reqPath;
            List<string> matches = manifest.FindMatches(reqPath);
            if (matches.Count == 1) return matches[0];
            if (matches.Count == 0 && allowNew && Manifest.IsSourceExtension(reqPath))
            {
                Manifest.SafePath(manifest.Root, reqPath);
                return reqPath;
            }
            return null;
        }

        private static string StripCodeFences(string s)
        {
            if (s.StartsWith("```"))
            {
                int firstNl = s.IndexOf('\n');
                if (firstNl > 0) s = s.Substring(firstNl + 1);
                if (s.EndsWith("```")) s = s.Substring(0, s.Length - 3).TrimEnd();
            }
            return s;
        }

        private static string FirstLine(string s)
        {
            int idx = s.IndexOfAny(new char[] { '\r', '\n' });
            string line = idx >= 0 ? s.Substring(0, idx) : s;
            return line.Length > 70 ? line.Substring(0, 70) + "..." : line;
        }

        public static bool ConfirmPreview(IWin32Window owner, string summary)
        {
            using (Form dlg = MainForm.MakeDialog("Патч из буфера обмена", new Size(520, 320)))
            {
                TextBox box = new TextBox();
                box.Multiline = true;
                box.ReadOnly = true;
                box.ScrollBars = ScrollBars.Vertical;
                box.Dock = DockStyle.Fill;
                box.Font = new Font("Consolas", 9.5f);
                box.Text = summary;
                MainForm.ApplyColors(box);

                Label lbl = new Label();
                lbl.Text = "Обнаружен код в буфере обмена. Применить изменения?";
                lbl.Dock = DockStyle.Top;
                lbl.Height = 26;

                dlg.Controls.Add(box);
                dlg.Controls.Add(lbl);
                MainForm.AddDialogButtons(dlg, "Применить");
                return dlg.ShowDialog(owner) == DialogResult.OK;
            }
        }
    }
}
