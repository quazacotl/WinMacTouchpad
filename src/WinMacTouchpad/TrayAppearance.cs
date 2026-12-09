using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace WinMacTouchpad;

internal static class TrayAppearance
{
    internal static readonly Color Surface = Color.FromArgb(29, 34, 43);
    internal static readonly Color Text = Color.FromArgb(238, 242, 248);
    internal static readonly Color Muted = Color.FromArgb(173, 186, 204);
    internal static readonly Color Border = Color.FromArgb(69, 84, 105);
    private static readonly Color Highlight = Color.FromArgb(51, 72, 96);

    internal static void Style(ContextMenuStrip menu)
    {
        menu.BackColor = Surface;
        menu.ForeColor = Text;
        menu.Padding = new Padding(5);
        menu.Renderer = new MenuRenderer();
    }

    internal static Form CreateInstructions(Icon icon, Action openSettings)
    {
        var dialog = new Form
        {
            Text = "Инструкция WinMacTouchpad", Icon = icon, BackColor = Surface, ForeColor = Text,
            StartPosition = FormStartPosition.CenterScreen, ClientSize = new Size(630, 545),
            MinimumSize = new Size(420, 370), MaximizeBox = false, MinimizeBox = false,
            AutoScaleMode = AutoScaleMode.Dpi
        };
        dialog.HandleCreated += (_, _) => ApplyWindowStyle(dialog);
        var body = new InstructionScrollView("""
                1. Отключи штатные свайпы Windows
                Открой «Параметры → Bluetooth и устройства → Сенсорная панель». В разделах жестов с тремя и четырьмя пальцами выбери «Ничего» для свайпов. В дополнительных жестах проверь все четыре направления.

                2. Жесты WinMacTouchpad
                • Четыре пальца влево или вправо перелистывают развёрнутые окна на мониторе под курсором.
                • Четыре пальца вверх открывают Представление задач. Свайп вниз закрывает его или открывает обзор окон активного приложения.
                • В обзоре выбирай окно двумя пальцами или стрелками. Enter и щелчок открывают окно. Esc закрывает обзор.
                • Веди тремя пальцами, чтобы выделить текст или перетащить окно за заголовок.

                3. Ручные наборы
                Включи «Ручные наборы» в меню. Активируй окно и нажми Ctrl+Alt+Shift+1 или Ctrl+Alt+Shift+2. Повтори для остальных окон.
                Свайп четырьмя пальцами вправо выбирает первый набор, влево — второй.
                """);
        var close = MakeButton("Закрыть");
        close.DialogResult = DialogResult.OK;
        var settings = MakeButton("Настройки тачпада Windows");
        settings.Click += (_, _) => openSettings();
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 48, FlowDirection = FlowDirection.RightToLeft };
        buttons.Controls.AddRange([close, settings]);
        dialog.Padding = new Padding(20);
        dialog.Controls.Add(body);
        dialog.Controls.Add(buttons);
        dialog.CancelButton = close;
        dialog.Shown += (_, _) => body.Focus();
        return dialog;
    }

    internal static void ApplyWindowStyle(Form form)
    {
        const int useImmersiveDarkMode = 20;
        const int windowCornerPreference = 33;
        _ = DwmSetWindowAttribute(form.Handle, useImmersiveDarkMode, 1, sizeof(int));
        _ = DwmSetWindowAttribute(form.Handle, windowCornerPreference, 2, sizeof(int));
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint window, int attribute, in int value, int size);

    private static Button MakeButton(string text)
    {
        var button = new Button
        {
            Text = text, AutoSize = true, MinimumSize = new Size(88, 34),
            FlatStyle = FlatStyle.Flat, BackColor = Highlight, ForeColor = Text
        };
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = Color.FromArgb(60, 84, 111);
        button.FlatAppearance.MouseDownBackColor = Border;
        button.SizeChanged += (_, _) => RoundButton(button);
        RoundButton(button);
        return button;
    }

    private static void RoundButton(Button button)
    {
        const int diameter = 12;
        var width = button.Width;
        var height = button.Height;
        using var shape = new GraphicsPath();
        shape.AddArc(0, 0, diameter, diameter, 180, 90);
        shape.AddArc(width - diameter, 0, diameter, diameter, 270, 90);
        shape.AddArc(width - diameter, height - diameter, diameter, diameter, 0, 90);
        shape.AddArc(0, height - diameter, diameter, diameter, 90, 90);
        shape.CloseFigure();
        var previous = button.Region;
        button.Region = new Region(shape);
        previous?.Dispose();
    }

    private sealed class MenuRenderer() : ToolStripProfessionalRenderer(new MenuColors())
    {
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs args)
        {
            using var brush = new SolidBrush(args.Item.Enabled && args.Item.Selected ? Highlight : Surface);
            args.Graphics.FillRectangle(brush, new Rectangle(Point.Empty, args.Item.Size));
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs args)
        {
            var bounds = args.ImageRectangle;
            var centerX = bounds.Left + bounds.Width / 2f;
            var centerY = bounds.Top + bounds.Height / 2f;
            var scale = args.Item.Owner?.DeviceDpi / 96f ?? 1f;
            var state = args.Graphics.Save();
            try
            {
                args.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using var pen = new Pen(Color.FromArgb(130, 195, 230), 1.7f * scale)
                {
                    StartCap = LineCap.Round,
                    EndCap = LineCap.Round,
                    LineJoin = LineJoin.Round
                };
                args.Graphics.DrawLines(pen, new PointF[]
                {
                    new(centerX - 4.5f * scale, centerY),
                    new(centerX - 1.3f * scale, centerY + 3.2f * scale),
                    new(centerX + 4.5f * scale, centerY - 3.2f * scale)
                });
            }
            finally
            {
                args.Graphics.Restore(state);
            }
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs args)
        {
            args.TextColor = args.Item.Enabled ? Text : Muted;
            base.OnRenderItemText(args);
        }
    }

    private sealed class MenuColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => Surface;
        public override Color MenuBorder => Border;
        public override Color MenuItemSelected => Highlight;
        public override Color MenuItemBorder => Border;
        public override Color ImageMarginGradientBegin => Surface;
        public override Color ImageMarginGradientMiddle => Surface;
        public override Color ImageMarginGradientEnd => Surface;
        public override Color SeparatorDark => Border;
        public override Color SeparatorLight => Surface;
        public override Color CheckBackground => Highlight;
        public override Color CheckSelectedBackground => Highlight;
    }
}

internal sealed class TrayToast : Form
{
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 4200 };
    private readonly Bitmap badge;

    internal TrayToast(string message, Icon icon)
    {
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(350, 104);
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = TrayAppearance.Border;
        Padding = new Padding(1);
        AccessibleName = "Уведомление WinMacTouchpad";
        badge = icon.ToBitmap();

        var content = new Panel { Dock = DockStyle.Fill, BackColor = TrayAppearance.Surface };
        var picture = new PictureBox { Image = badge, SizeMode = PictureBoxSizeMode.Zoom,
            Location = new Point(14, 14), Size = new Size(22, 22) };
        var title = new Label { Text = "WinMacTouchpad", ForeColor = TrayAppearance.Text,
            Location = new Point(45, 16), AutoSize = true };
        var body = new Label { Text = message, ForeColor = TrayAppearance.Muted,
            Location = new Point(16, 48), Size = new Size(315, 48) };
        var dismiss = new Label { Text = "×", ForeColor = TrayAppearance.Text, Cursor = Cursors.Hand,
            AccessibleName = "Закрыть", Location = new Point(318, 12), Size = new Size(21, 21),
            TextAlign = ContentAlignment.MiddleCenter };
        dismiss.Click += (_, _) => Close();
        content.Controls.AddRange([picture, title, body, dismiss]);
        Controls.Add(content);

        timer.Tick += (_, _) => Close();
        var area = Screen.PrimaryScreen?.WorkingArea ?? Screen.FromPoint(Cursor.Position).WorkingArea;
        Location = new Point(area.Right - Width - 16, area.Bottom - Height - 16);
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var parameters = base.CreateParams;
            parameters.ExStyle |= 0x08000000; // WS_EX_NOACTIVATE
            return parameters;
        }
    }

    protected override void OnShown(EventArgs args)
    {
        base.OnShown(args);
        TrayAppearance.ApplyWindowStyle(this);
        timer.Start();
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            timer.Dispose();
            badge.Dispose();
        }
    }
}
