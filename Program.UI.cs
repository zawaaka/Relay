using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace VibeBridge
{
    public partial class MainForm
    {
        public static readonly Color Back = ColorTranslator.FromHtml("#0e0e11");
        public static readonly Color Card = ColorTranslator.FromHtml("#151519");
        public static readonly Color Line = ColorTranslator.FromHtml("#23232a");
        public static readonly Color Ink = ColorTranslator.FromHtml("#e4e4e7");
        public static readonly Color Muted = ColorTranslator.FromHtml("#8e8e98");
        public static readonly Color DisabledInk = ColorTranslator.FromHtml("#5c5c68");
        public static readonly Color DisabledBack = ColorTranslator.FromHtml("#111115");
        public static readonly Color Accent = ColorTranslator.FromHtml("#f3a6c8");
        public static readonly Color OkColor = ColorTranslator.FromHtml("#6ee7b7");
        public static readonly Color ErrColor = ColorTranslator.FromHtml("#fda4af");
        public static readonly Color WarnColor = ColorTranslator.FromHtml("#fcd34d");

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        private static void ApplyDarkTitleBar(IntPtr handle)
        {
            try
            {
                int dark = 1;
                DwmSetWindowAttribute(handle, 20, ref dark, sizeof(int));
                int captionColor = ColorTranslator.ToWin32(Back);
                DwmSetWindowAttribute(handle, 35, ref captionColor, sizeof(int));
                int textColor = ColorTranslator.ToWin32(Ink);
                DwmSetWindowAttribute(handle, 36, ref textColor, sizeof(int));
            }
            catch { }
        }

        private void BuildLayout()
        {
            Text = "Relay v" + Updater.CurrentVersion;
            BackColor = Back;
            ForeColor = Ink;
            Font = new Font("Segoe UI", 9.5f);
            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(800, 480);
            MinimumSize = new Size(720, 400);
            Padding = new Padding(14);
            HandleCreated += delegate { ApplyDarkTitleBar(Handle); };

            try
            {
                Icon appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (appIcon != null) Icon = appIcon;
            }
            catch { }

            Panel topCard = MakeCard(54);
            topCard.Padding = new Padding(10, 8, 10, 8);

            FlowLayoutPanel topRight = new FlowLayoutPanel();
            topRight.Dock = DockStyle.Right;
            topRight.AutoSize = true;
            topRight.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            topRight.WrapContents = false;
            topRight.Margin = new Padding(0);
            topRight.Padding = new Padding(0);

            updateButton = MakeButton(topRight, "↻ Обновить", OnUpdate);
            updateButton.Margin = new Padding(0, 1, 6, 0);
            updateButton.Visible = false;

            settingsButton = MakeButton(topRight, "⚙ Настройки", OnSettings);
            settingsButton.Margin = new Padding(0, 1, 6, 0);

            donateButton = MakeButton(topRight, "♥ Донат", OnDonate);
            donateButton.ForeColor = Accent;
            donateButton.FlatAppearance.BorderColor = Accent;
            donateButton.Margin = new Padding(0, 1, 0, 0);

            FlowLayoutPanel topLeft = new FlowLayoutPanel();
            topLeft.Dock = DockStyle.Fill;
            topLeft.WrapContents = false;
            topLeft.Margin = new Padding(0);
            topLeft.Padding = new Padding(0);

            chooseButton = MakeButton(topLeft, "Выбрать проект", OnChoose);
            chooseButton.Margin = new Padding(0, 1, 6, 0);

            openButton = MakeButton(topLeft, "📂 Открыть", OnOpenProject);
            openButton.Margin = new Padding(0, 1, 8, 0);

            statusBadge.AutoSize = true;
            statusBadge.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            statusBadge.ForeColor = Muted;
            statusBadge.Margin = new Padding(2, 9, 8, 0);
            statusBadge.Text = "● ПАУЗА";
            topLeft.Controls.Add(statusBadge);

            folderLabel.AutoSize = true;
            folderLabel.ForeColor = Muted;
            folderLabel.Margin = new Padding(2, 8, 0, 0);
            folderLabel.Text = "Папка не выбрана";
            topLeft.Controls.Add(folderLabel);

            topCard.Controls.Add(topLeft);
            topCard.Controls.Add(topRight);

            Panel actionCard = MakeCard(54);
            actionCard.Padding = new Padding(10, 8, 10, 8);

            FlowLayoutPanel actions = new FlowLayoutPanel();
            actions.Dock = DockStyle.Fill;
            actions.WrapContents = false;

            buildButton = MakeButton(actions, "Собрать (Ctrl+B)", OnBuild);
            buildButton.ForeColor = Accent;
            buildButton.FlatAppearance.BorderColor = Accent;
            buildButton.Margin = new Padding(0, 1, 6, 0);

            rollbackButton = MakeButton(actions, "Откат (Ctrl+Z)", OnRollback);
            rollbackButton.Margin = new Padding(0, 1, 6, 0);

            pushButton = MakeButton(actions, "Push на GitHub", OnPush);
            pushButton.Margin = new Padding(0, 1, 14, 0);

            Label ctxTitle = new Label();
            ctxTitle.Text = "Контекст:";
            ctxTitle.AutoSize = true;
            ctxTitle.ForeColor = Muted;
            ctxTitle.Margin = new Padding(0, 8, 6, 0);
            actions.Controls.Add(ctxTitle);

            startCtxButton = MakeButton(actions, "Старт", OnContextStart);
            startCtxButton.Margin = new Padding(0, 1, 4, 0);

            deltaCtxButton = MakeButton(actions, "Дельта", OnContextDelta);
            deltaCtxButton.Margin = new Padding(0, 1, 4, 0);

            errorCtxButton = MakeButton(actions, "Ошибка", OnContextError);
            errorCtxButton.Margin = new Padding(0, 1, 0, 0);

            actionCard.Controls.Add(actions);

            Panel logCard = new Panel();
            logCard.Dock = DockStyle.Fill;
            logCard.BackColor = Card;
            logCard.Padding = new Padding(8);
            logCard.Paint += DrawCardBorder;
            logCard.Resize += delegate { logCard.Invalidate(); };

            log.Dock = DockStyle.Fill;
            log.BorderStyle = BorderStyle.None;
            log.BackColor = Card;
            log.ForeColor = Ink;
            log.Font = new Font("Consolas", 9.5f);
            log.DrawMode = DrawMode.OwnerDrawFixed;
            log.ItemHeight = 22;
            log.DrawItem += OnDrawLogItem;
            log.HorizontalScrollbar = true;
            log.IntegralHeight = false;
            logCard.Controls.Add(log);

            Controls.Add(logCard);
            Controls.Add(Spacer(10));
            Controls.Add(actionCard);
            Controls.Add(Spacer(10));
            Controls.Add(topCard);
        }

        private void OnDrawLogItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= log.Items.Count) return;
            string text = log.Items[e.Index].ToString();
            bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;

            using (SolidBrush bg = new SolidBrush(selected ? Line : Card))
                e.Graphics.FillRectangle(bg, e.Bounds);

            Color msgColor = Ink;
            string lower = text.ToLowerInvariant();
            if (lower.Contains("ошиб") || lower.Contains("провален") || lower.Contains("error") || lower.Contains("не выполнен"))
                msgColor = ErrColor;
            else if (lower.Contains("успешн") || lower.Contains("отправлено на github") || lower.Contains("изменено файлов") || lower.Contains("создан") || lower.Contains("доступно обновление"))
                msgColor = OkColor;
            else if (lower.Contains("проверка") || lower.Contains("пропущен") || lower.Contains("откат"))
                msgColor = WarnColor;

            int y = e.Bounds.Top + 3;
            int x = e.Bounds.Left + 4;
            if (text.Length >= 10 && text[2] == ':' && text[5] == ':')
            {
                string timePart = text.Substring(0, 8);
                string restPart = text.Substring(8);
                TextRenderer.DrawText(e.Graphics, timePart, log.Font, new Point(x, y), Accent);
                int timeWidth = TextRenderer.MeasureText(e.Graphics, timePart, log.Font).Width;
                TextRenderer.DrawText(e.Graphics, restPart, log.Font, new Point(x + timeWidth - 4, y), msgColor);
            }
            else
            {
                TextRenderer.DrawText(e.Graphics, text, log.Font, new Point(x, y), msgColor);
            }
        }

        private static Panel MakeCard(int height)
        {
            Panel p = new Panel();
            p.Dock = DockStyle.Top;
            p.Height = height;
            p.BackColor = Card;
            p.Paint += DrawCardBorder;
            p.Resize += delegate { p.Invalidate(); };
            return p;
        }

        private static void DrawCardBorder(object sender, PaintEventArgs e)
        {
            Control c = (Control)sender;
            using (Pen pen = new Pen(Line))
                e.Graphics.DrawRectangle(pen, 0, 0, c.Width - 1, c.Height - 1);
        }

        private static Control Spacer(int height)
        {
            Panel s = new Panel();
            s.Dock = DockStyle.Top;
            s.Height = height;
            s.BackColor = Back;
            return s;
        }

        public static Button MakeButton(Control parent, string text, EventHandler onClick)
        {
            Button button = new Button();
            button.Text = text;
            button.AutoSize = true;
            button.Padding = new Padding(9, 3, 9, 3);
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderColor = Line;
            button.FlatAppearance.MouseOverBackColor = Line;
            button.BackColor = Back;
            button.ForeColor = Ink;
            button.Cursor = Cursors.Hand;
            button.Paint += delegate(object s, PaintEventArgs e)
            {
                Button b = (Button)s;
                if (b.Enabled) return;
                using (SolidBrush bg = new SolidBrush(DisabledBack))
                    e.Graphics.FillRectangle(bg, 1, 1, b.Width - 2, b.Height - 2);
                TextRenderer.DrawText(e.Graphics, b.Text, b.Font,
                    new Rectangle(0, 0, b.Width, b.Height), DisabledInk,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            };
            if (onClick != null) button.Click += onClick;
            parent.Controls.Add(button);
            return button;
        }

        public static Form MakeDialog(string title, Size size)
        {
            Form dialog = new Form();
            dialog.Text = title;
            dialog.BackColor = Back;
            dialog.ForeColor = Ink;
            dialog.Font = new Font("Segoe UI", 9.5f);
            dialog.FormBorderStyle = FormBorderStyle.FixedDialog;
            dialog.MaximizeBox = false;
            dialog.MinimizeBox = false;
            dialog.StartPosition = FormStartPosition.CenterParent;
            dialog.ClientSize = size;
            dialog.Padding = new Padding(14);
            dialog.HandleCreated += delegate { ApplyDarkTitleBar(dialog.Handle); };
            return dialog;
        }

        public static void ApplyColors(Control control)
        {
            control.BackColor = Card;
            control.ForeColor = Ink;
        }

        public static void AddDialogButtons(Form dialog, string okText)
        {
            FlowLayoutPanel row = new FlowLayoutPanel();
            row.Dock = DockStyle.Bottom;
            row.Height = 38;
            row.FlowDirection = FlowDirection.RightToLeft;
            row.WrapContents = false;

            Button cancel = MakeButton(row, "Отмена", null);
            cancel.DialogResult = DialogResult.Cancel;

            if (!string.IsNullOrEmpty(okText))
            {
                Button ok = MakeButton(row, okText, null);
                ok.ForeColor = Accent;
                ok.FlatAppearance.BorderColor = Accent;
                ok.DialogResult = DialogResult.OK;
                dialog.AcceptButton = ok;
            }

            dialog.Controls.Add(row);
            dialog.CancelButton = cancel;
        }
    }
}
