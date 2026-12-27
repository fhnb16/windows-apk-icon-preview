using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ApkIcons
{
    /// <summary>Светлая и тёмная тема по настройке Windows «Режим приложения по умолчанию».</summary>
    sealed class Theme
    {
        static readonly Theme Light = new Theme
        {
            Back = Color.FromArgb(249, 249, 249), Fore = Color.FromArgb(26, 26, 26), Muted = Color.FromArgb(96, 96, 96),
            Control = Color.White, Hover = Color.FromArgb(234, 234, 234), Border = Color.FromArgb(200, 200, 200),
            Accent = Color.FromArgb(46, 125, 91), OnAccent = Color.White
        };

        static readonly Theme Dark = new Theme
        {
            IsDark = true,
            Back = Color.FromArgb(32, 32, 32), Fore = Color.FromArgb(240, 240, 240), Muted = Color.FromArgb(165, 165, 165),
            Control = Color.FromArgb(48, 48, 48), Hover = Color.FromArgb(64, 64, 64), Border = Color.FromArgb(85, 85, 85),
            Accent = Color.FromArgb(110, 200, 160), OnAccent = Color.FromArgb(20, 32, 26)
        };

        // В режиме высокой контрастности цвета выбирает сам пользователь.
        static Theme Contrast => new Theme
        {
            Back = SystemColors.Window, Fore = SystemColors.WindowText, Muted = SystemColors.WindowText,
            Control = SystemColors.Window, Hover = SystemColors.Window, Border = SystemColors.WindowText,
            Accent = SystemColors.HotTrack, OnAccent = SystemColors.Window
        };

        public bool IsDark;
        public Color Back, Fore, Muted, Control, Hover, Border, Accent, OnAccent;

        public static Theme Current
        {
            get
            {
                if (SystemInformation.HighContrast) return Contrast;
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                    return key?.GetValue("AppsUseLightTheme") is int light && light == 0 ? Dark : Light;
            }
        }

        /// <summary>Красит окно и перекрашивает его, если пользователь переключил тему.</summary>
        public static void Attach(Form form)
        {
            void Apply() => Current.ApplyTo(form);
            UserPreferenceChangedEventHandler changed = (s, e) =>
            {
                if (form.IsHandleCreated && !form.IsDisposed) form.BeginInvoke((Action)Apply);
            };
            form.HandleCreated += (s, e) => Apply();
            SystemEvents.UserPreferenceChanged += changed;
            form.Disposed += (s, e) => SystemEvents.UserPreferenceChanged -= changed;
        }

        void ApplyTo(Form form)
        {
            form.BackColor = Back;
            form.ForeColor = Fore;
            Paint(form.Controls);
            try
            {
                int dark = IsDark ? 1 : 0;
                // 20 — Windows 10 2004 и новее, 19 — более ранние сборки
                if (DwmSetWindowAttribute(form.Handle, 20, ref dark, 4) != 0) DwmSetWindowAttribute(form.Handle, 19, ref dark, 4);
            }
            catch (Exception) { }       // без DWM останется обычный заголовок
            form.Invalidate(true);
        }

        void Paint(System.Windows.Forms.Control.ControlCollection controls)
        {
            foreach (Control c in controls)
            {
                c.ForeColor = Equals(c.Tag, "muted") ? Muted : Fore;
                if (c is Button b)
                {
                    b.FlatStyle = FlatStyle.Flat;
                    b.UseVisualStyleBackColor = false;
                    b.BackColor = Control;
                    b.FlatAppearance.BorderColor = Border;
                    b.FlatAppearance.MouseOverBackColor = b.FlatAppearance.MouseDownBackColor = Hover;
                }
                else
                {
                    c.BackColor = c is TextBox text && !text.ReadOnly ? Control : Back;
                }
                if (c is LinkLabel link)
                {
                    link.LinkColor = link.VisitedLinkColor = link.ActiveLinkColor = Accent;
                }
                Paint(c.Controls);
            }
        }

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
    }

    /// <summary>Флажок, который рисуется в цветах темы (стандартный в тёмной теме остаётся белым).</summary>
    sealed class ThemedCheckBox : CheckBox
    {
        public ThemedCheckBox(string text)
        {
            Text = text;
            AutoSize = true;
            AutoCheck = false;      // состояние меняет сама настройка, если её удалось применить
            Margin = new Padding(3, 4, 3, 4);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        int Box => Font.Height;

        public override Size GetPreferredSize(Size proposed)
        {
            var text = TextRenderer.MeasureText(Text, Font);
            return new Size(Box + 8 + text.Width + 4, Math.Max(Box, text.Height) + 4);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var theme = Theme.Current;
            var g = e.Graphics;
            g.Clear(theme.Back);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            bool rtl = RightToLeft == RightToLeft.Yes;
            var box = new Rectangle(rtl ? Width - Box - 1 : 1, (Height - Box) / 2, Box - 1, Box - 1);
            var fill = !Checked ? theme.Control : Enabled ? theme.Accent : theme.Border;
            using (var brush = new SolidBrush(fill)) g.FillRectangle(brush, box);
            using (var pen = new Pen(Checked ? fill : theme.Border)) g.DrawRectangle(pen, box);
            if (Checked) DrawTick(g, box, theme.OnAccent);

            var text = new Rectangle(rtl ? 0 : Box + 8, 0, Width - Box - 8, Height);
            TextRenderer.DrawText(g, Text, Font, text, Enabled ? theme.Fore : theme.Muted, 
                TextFormatFlags.VerticalCenter | (rtl ? TextFormatFlags.Right | TextFormatFlags.RightToLeft : TextFormatFlags.Left));
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, text, theme.Fore, theme.Back);
        }

        public static void DrawTick(Graphics g, Rectangle box, Color color)
        {
            float w = box.Width;
            using (var pen = new Pen(color, Math.Max(1.5f, w / 8)))
                g.DrawLines(pen, new[]
                {
                    new PointF(box.X + w * .22f, box.Y + w * .52f),
                    new PointF(box.X + w * .42f, box.Y + w * .72f),
                    new PointF(box.X + w * .78f, box.Y + w * .30f)
                });
        }
    }

    /// <summary>Меню трея в цветах темы.</summary>
    sealed class ThemedMenuRenderer : ToolStripProfessionalRenderer
    {
        readonly Theme _theme;

        public ThemedMenuRenderer(Theme theme) : base(new Colors(theme))
        {
            _theme = theme;
            RoundedEdges = false;
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? _theme.Fore : _theme.Muted;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = _theme.Fore;
            base.OnRenderArrow(e);
        }

        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { }     // поле для галочек того же цвета, что и меню

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            var state = e.Graphics.Save();
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            ThemedCheckBox.DrawTick(e.Graphics, e.ImageRectangle, e.Item.Enabled ? _theme.Accent : _theme.Muted);
            e.Graphics.Restore(state);
        }

        sealed class Colors : ProfessionalColorTable
        {
            readonly Theme _t;
            public Colors(Theme t) { _t = t; UseSystemColors = false; }

            public override Color ToolStripDropDownBackground => _t.Back;
            public override Color ImageMarginGradientBegin => _t.Back;
            public override Color ImageMarginGradientMiddle => _t.Back;
            public override Color ImageMarginGradientEnd => _t.Back;
            public override Color MenuBorder => _t.Border;
            public override Color MenuItemBorder => _t.Hover;
            public override Color MenuItemSelected => _t.Hover;
            public override Color MenuItemSelectedGradientBegin => _t.Hover;
            public override Color MenuItemSelectedGradientEnd => _t.Hover;
            public override Color SeparatorDark => _t.Border;
            public override Color SeparatorLight => _t.Back;
        }
    }
}
