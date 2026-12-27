using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Text;
using System.Windows.Forms;

namespace VibeBridge
{
    public static class DonateDialog
    {
        public const string DonateUrl = "https://pay.cloudtips.ru/p/d640dfcb";
        public const string GithubUrl = "https://github.com/Zawaaka";

        public static void ShowDialog(IWin32Window owner)
        {
            using (Form dlg = MainForm.MakeDialog("О проекте и поддержка", new Size(400, 460)))
            {
                Panel card = new Panel();
                card.Dock = DockStyle.Fill;
                card.BackColor = ColorTranslator.FromHtml("#151519");
                card.Padding = new Padding(16);
                card.Paint += delegate(object s, PaintEventArgs e)
                {
                    using (Pen p = new Pen(ColorTranslator.FromHtml("#23232a")))
                        e.Graphics.DrawRectangle(p, 0, 0, card.Width - 1, card.Height - 1);
                };

                Label title = new Label();
                title.Text = "Relay v" + Updater.CurrentVersion;
                title.Font = new Font("Segoe UI", 12f, FontStyle.Bold);
                title.ForeColor = ColorTranslator.FromHtml("#e4e4e7");
                title.Location = new Point(16, 14);
                title.AutoSize = true;

                Label sub = new Label();
                sub.Text = "Локальный конвейер для вайбкодинга на Windows";
                sub.ForeColor = ColorTranslator.FromHtml("#8e8e98");
                sub.Location = new Point(16, 40);
                sub.AutoSize = true;

                LinkLabel gh = new LinkLabel();
                gh.Text = GithubUrl;
                gh.LinkColor = ColorTranslator.FromHtml("#f3a6c8");
                gh.ActiveLinkColor = Color.White;
                gh.Location = new Point(16, 62);
                gh.AutoSize = true;
                gh.LinkClicked += delegate { Process.Start(GithubUrl); };

                bool[,] matrix = SimpleQr.Encode(DonateUrl);
                Panel qrBox = new Panel();
                qrBox.Size = new Size(194, 194);
                qrBox.Location = new Point(90, 94);
                qrBox.BackColor = ColorTranslator.FromHtml("#f4f4f6");
                qrBox.Paint += delegate(object s, PaintEventArgs e)
                {
                    int n = matrix.GetLength(0);
                    int cell = 5;
                    int pad = (qrBox.Width - n * cell) / 2;
                    using (Brush dark = new SolidBrush(ColorTranslator.FromHtml("#0e0e11")))
                    using (Brush pink = new SolidBrush(ColorTranslator.FromHtml("#c24b82")))
                    {
                        for (int r = 0; r < n; r++)
                        {
                            for (int c = 0; c < n; c++)
                            {
                                if (!matrix[r, c]) continue;
                                bool finder = (r < 7 && c < 7) || (r < 7 && c >= n - 7) || (r >= n - 7 && c < 7);
                                e.Graphics.FillRectangle(finder ? pink : dark, pad + c * cell, pad + r * cell, cell, cell);
                            }
                        }
                    }
                };

                Label hint = new Label();
                hint.Text = "Поддержать развитие проекта:";
                hint.ForeColor = ColorTranslator.FromHtml("#8e8e98");
                hint.Location = new Point(16, 300);
                hint.Size = new Size(340, 20);
                hint.TextAlign = ContentAlignment.MiddleCenter;

                Button openBtn = new Button();
                openBtn.Text = "Перейти на сайт";
                openBtn.Location = new Point(16, 326);
                openBtn.Size = new Size(166, 34);
                openBtn.FlatStyle = FlatStyle.Flat;
                openBtn.FlatAppearance.BorderColor = ColorTranslator.FromHtml("#f3a6c8");
                openBtn.BackColor = ColorTranslator.FromHtml("#241b22");
                openBtn.ForeColor = ColorTranslator.FromHtml("#f3a6c8");
                openBtn.Cursor = Cursors.Hand;
                openBtn.Click += delegate { Process.Start(DonateUrl); };

                Button copyBtn = new Button();
                copyBtn.Text = "Копировать ссылку";
                copyBtn.Location = new Point(190, 326);
                copyBtn.Size = new Size(166, 34);
                copyBtn.FlatStyle = FlatStyle.Flat;
                copyBtn.FlatAppearance.BorderColor = ColorTranslator.FromHtml("#2a2a33");
                copyBtn.BackColor = ColorTranslator.FromHtml("#1c1c22");
                copyBtn.ForeColor = ColorTranslator.FromHtml("#e4e4e7");
                copyBtn.Cursor = Cursors.Hand;
                copyBtn.Click += delegate
                {
                    Clipboard.SetText(DonateUrl);
                    copyBtn.Text = "Скопировано ✓";
                };

                card.Controls.Add(title);
                card.Controls.Add(sub);
                card.Controls.Add(gh);
                card.Controls.Add(qrBox);
                card.Controls.Add(hint);
                card.Controls.Add(openBtn);
                card.Controls.Add(copyBtn);

                dlg.Controls.Add(card);
                MainForm.AddDialogButtons(dlg, null);
                dlg.ShowDialog(owner);
            }
        }
    }

    internal static class SimpleQr
    {
        // QR Version 3-L (29x29), Mask 0, byte mode.
        public static bool[,] Encode(string text)
        {
            const int size = 29;
            bool[,] m = new bool[size, size];
            bool[,] res = new bool[size, size];

            PlaceFinder(m, res, 0, 0);
            PlaceFinder(m, res, 0, size - 7);
            PlaceFinder(m, res, size - 7, 0);
            PlaceAlign(m, res, 20, 20);

            for (int i = 8; i < size - 8; i++)
            {
                m[6, i] = (i % 2 == 0);
                m[i, 6] = (i % 2 == 0);
                res[6, i] = true;
                res[i, 6] = true;
            }
            m[size - 8, 8] = true;
            for (int i = 0; i < 9; i++) { res[8, i] = true; res[i, 8] = true; }
            for (int i = 0; i < 8; i++) { res[8, size - 1 - i] = true; res[size - 1 - i, 8] = true; }

            byte[] raw = Encoding.UTF8.GetBytes(text);
            List<int> bits = new List<int>();
            PushBits(bits, 4, 4);
            PushBits(bits, raw.Length, 8);
            for (int i = 0; i < raw.Length; i++) PushBits(bits, raw[i], 8);
            PushBits(bits, 0, 4);
            while (bits.Count % 8 != 0) bits.Add(0);

            byte[] data = new byte[55];
            int idx = 0;
            for (int i = 0; i < bits.Count && idx < 55; i += 8)
            {
                int b = 0;
                for (int j = 0; j < 8; j++) b = (b << 1) | bits[i + j];
                data[idx++] = (byte)b;
            }
            byte[] pads = new byte[] { 0xEC, 0x11 };
            int pIdx = 0;
            while (idx < 55) data[idx++] = pads[(pIdx++) & 1];

            byte[] ecc = ReedSolomon(data, 15);
            byte[] all = new byte[70];
            Array.Copy(data, 0, all, 0, 55);
            Array.Copy(ecc, 0, all, 55, 15);

            int bitPos = 0;
            int dir = -1;
            for (int col = size - 1; col > 0; col -= 2)
            {
                if (col == 6) col--;
                for (int step = 0; step < size; step++)
                {
                    int r = dir < 0 ? (size - 1 - step) : step;
                    for (int dx = 0; dx < 2; dx++)
                    {
                        int c = col - dx;
                        if (res[r, c]) continue;
                        bool bit = false;
                        if (bitPos < all.Length * 8)
                            bit = ((all[bitPos >> 3] >> (7 - (bitPos & 7))) & 1) == 1;
                        bitPos++;
                        if ((r + c) % 2 == 0) bit = !bit;
                        m[r, c] = bit;
                    }
                }
                dir = -dir;
            }

            // Format info: Level L (01), Mask 0 (000) -> 0x77C4
            int fmt = 0x77C4;
            int[] fRow = new int[] { 8, 8, 8, 8, 8, 8, 8, 8, 7, 5, 4, 3, 2, 1, 0 };
            int[] fCol = new int[] { 0, 1, 2, 3, 4, 5, 7, 8, 8, 8, 8, 8, 8, 8, 8 };
            for (int i = 0; i < 15; i++)
            {
                bool b = ((fmt >> (14 - i)) & 1) == 1;
                m[fRow[i], fCol[i]] = b;
                if (i < 8) m[size - 1 - i, 8] = b;
                else m[8, size - 15 + i] = b;
            }
            return m;
        }

        private static void PlaceFinder(bool[,] m, bool[,] res, int r0, int c0)
        {
            for (int r = -1; r <= 7; r++)
            {
                for (int c = -1; c <= 7; c++)
                {
                    int rr = r0 + r;
                    int cc = c0 + c;
                    if (rr < 0 || cc < 0 || rr >= 29 || cc >= 29) continue;
                    res[rr, cc] = true;
                    bool on = r >= 0 && r <= 6 && c >= 0 && c <= 6 &&
                        (r == 0 || r == 6 || c == 0 || c == 6 || (r >= 2 && r <= 4 && c >= 2 && c <= 4));
                    m[rr, cc] = on;
                }
            }
        }

        private static void PlaceAlign(bool[,] m, bool[,] res, int r0, int c0)
        {
            for (int r = -2; r <= 2; r++)
            {
                for (int c = -2; c <= 2; c++)
                {
                    res[r0 + r, c0 + c] = true;
                    m[r0 + r, c0 + c] = Math.Abs(r) == 2 || Math.Abs(c) == 2 || (r == 0 && c == 0);
                }
            }
        }

        private static void PushBits(List<int> list, int val, int len)
        {
            for (int i = len - 1; i >= 0; i--) list.Add((val >> i) & 1);
        }

        private static byte[] ReedSolomon(byte[] data, int nsym)
        {
            byte[] gen = new byte[nsym + 1];
            gen[0] = 1;
            int root = 1;
            for (int i = 0; i < nsym; i++)
            {
                for (int j = i + 1; j > 0; j--)
                    gen[j] = (byte)(gen[j] ^ GfMul(gen[j - 1], (byte)root));
                root = GfMul((byte)root, 2);
            }
            byte[] rem = new byte[nsym];
            for (int i = 0; i < data.Length; i++)
            {
                byte factor = (byte)(data[i] ^ rem[0]);
                Array.Copy(rem, 1, rem, 0, nsym - 1);
                rem[nsym - 1] = 0;
                for (int j = 0; j < nsym; j++)
                    rem[j] = (byte)(rem[j] ^ GfMul(gen[j + 1], factor));
            }
            return rem;
        }

        private static byte GfMul(byte a, byte b)
        {
            int p = 0;
            for (int i = 0; i < 8; i++)
            {
                if ((b & 1) != 0) p ^= a;
                bool hi = (a & 0x80) != 0;
                a <<= 1;
                if (hi) a ^= 0x1D;
                b >>= 1;
            }
            return (byte)p;
        }
    }
}
