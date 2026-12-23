using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace FrostEyePlayer
{
    public class FrostDarkColorTable : ProfessionalColorTable
    {
        private readonly Color _bg;
        private readonly Color _hover;
        private readonly Color _border;

        public FrostDarkColorTable(string theme)
        {
            if (FrostPalette.IsObsidian(theme))
            {
                _bg = Color.FromArgb(15, 15, 19);
                _hover = Color.FromArgb(34, 34, 42);
                _border = Color.FromArgb(46, 46, 56);
            }
            else if (FrostPalette.IsCrimson(theme))
            {
                _bg = Color.FromArgb(18, 13, 16);
                _hover = Color.FromArgb(48, 26, 32);
                _border = Color.FromArgb(62, 34, 42);
            }
            else
            {
                _bg = Color.FromArgb(15, 18, 26);
                _hover = Color.FromArgb(28, 36, 50);
                _border = Color.FromArgb(40, 48, 66);
            }
        }

        public override Color ToolStripDropDownBackground { get { return _bg; } }
        public override Color MenuBorder { get { return _border; } }
        public override Color MenuItemBorder { get { return Color.Transparent; } }
        public override Color MenuItemSelected { get { return _hover; } }
        public override Color MenuItemSelectedGradientBegin { get { return _hover; } }
        public override Color MenuItemSelectedGradientEnd { get { return _hover; } }
        public override Color ImageMarginGradientBegin { get { return _bg; } }
        public override Color ImageMarginGradientMiddle { get { return _bg; } }
        public override Color ImageMarginGradientEnd { get { return _bg; } }
        public override Color SeparatorDark { get { return _border; } }
        public override Color SeparatorLight { get { return Color.Transparent; } }
    }

    public class FrostDarkMenuRenderer : ToolStripProfessionalRenderer
    {
        private readonly FrostDarkColorTable _table;

        public FrostDarkMenuRenderer(string theme) : base(new FrostDarkColorTable(theme))
        {
            _table = (FrostDarkColorTable)ColorTable;
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            Rectangle rect = new Rectangle(4, 2, e.Item.Width - 8, e.Item.Height - 4);
            if (e.Item.Selected && e.Item.Enabled)
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (GraphicsPath gp = FrostPaintHelper.CreateRoundedPath(rect, 6))
                using (SolidBrush b = new SolidBrush(_table.MenuItemSelected))
                {
                    e.Graphics.FillPath(b, gp);
                }
            }
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? FrostPalette.TextPrimary : Color.FromArgb(100, 110, 128);
            base.OnRenderItemText(e);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.Height / 2;
            using (Pen p = new Pen(_table.SeparatorDark, 1f))
            {
                e.Graphics.DrawLine(p, 10, y, e.Item.Width - 10, y);
            }
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = FrostPalette.TextSecondary;
            base.OnRenderArrow(e);
        }
    }

    public class FrostPromptDialog : Form
    {
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        private readonly TextBox _input;
        private readonly string _title;
        private readonly string _subtitle;
        private readonly string _linkText;
        private readonly string _linkUrl;
        private readonly string _theme;
        private readonly Color _accent;

        private Rectangle _okRect;
        private Rectangle _cancelRect;
        private Rectangle _linkRect;
        private Rectangle _closeRect;
        private int _hover = 0; // 1=ok, 2=cancel, 3=link, 4=close

        public string InputText
        {
            get { return _input.Text == null ? string.Empty : _input.Text.Trim(); }
        }

        public FrostPromptDialog(string title, string subtitle, string initialValue, string theme, string linkText, string linkUrl)
        {
            _title = title ?? string.Empty;
            _subtitle = subtitle ?? string.Empty;
            _theme = theme ?? "obsidian";
            _accent = FrostPalette.Accent(_theme);
            _linkText = linkText ?? string.Empty;
            _linkUrl = linkUrl ?? string.Empty;

            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            TopMost = true;
            int h = string.IsNullOrEmpty(_linkText) ? 186 : 212;
            ClientSize = new Size(410, h);
            BackColor = FrostPalette.GlassCardBg(_theme, 255);
            ForeColor = FrostPalette.TextPrimary;
            Font = new Font("Segoe UI", 9f, FontStyle.Regular);

            _input = new TextBox();
            _input.BorderStyle = BorderStyle.None;
            _input.Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);
            _input.BackColor = FrostPalette.SearchBg(_theme);
            _input.ForeColor = FrostPalette.TextPrimary;
            _input.Text = initialValue ?? string.Empty;
            _input.Bounds = new Rectangle(30, 86, 350, 20);
            _input.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    DialogResult = DialogResult.OK;
                    Close();
                }
                else if (e.KeyCode == Keys.Escape)
                {
                    e.SuppressKeyPress = true;
                    DialogResult = DialogResult.Cancel;
                    Close();
                }
            };
            Controls.Add(_input);

            int btnY = h - 50;
            _okRect = new Rectangle(ClientSize.Width - 116, btnY, 96, 32);
            _cancelRect = new Rectangle(ClientSize.Width - 218, btnY, 92, 32);
            _closeRect = new Rectangle(ClientSize.Width - 38, 12, 26, 26);
            if (!string.IsNullOrEmpty(_linkText))
            {
                _linkRect = new Rectangle(22, 124, 290, 22);
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int pref = 2;
                DwmSetWindowAttribute(Handle, 33, ref pref, sizeof(int));
            }
            catch { }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _input.Focus();
            _input.SelectAll();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            g.Clear(FrostPalette.GlassCardBg(_theme, 255));
            using (Pen border = new Pen(Color.FromArgb(42, 255, 255, 255), 1f))
            {
                g.DrawRectangle(border, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
            }

            using (Font fTitle = new Font("Segoe UI Semibold", 10.5f))
            using (Font fSub = new Font("Segoe UI", 8.5f))
            using (Font fBtn = new Font("Segoe UI Semibold", 8.5f))
            {
                TextRenderer.DrawText(g, _title, fTitle, new Rectangle(20, 14, 340, 24),
                    FrostPalette.TextPrimary, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, _subtitle, fSub, new Rectangle(20, 42, 370, 32),
                    FrostPalette.TextSecondary, TextFormatFlags.Left | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);

                VectorIcons.Draw(g, VectorIconType.Close, new RectangleF(_closeRect.X + 7, _closeRect.Y + 7, 12, 12),
                    _hover == 4 ? FrostPalette.TextPrimary : FrostPalette.TextSecondary, 1.5f);

                // Input pill
                Rectangle pill = new Rectangle(20, 78, 370, 34);
                using (GraphicsPath gp = FrostPaintHelper.CreateRoundedPath(pill, 10))
                using (SolidBrush sb = new SolidBrush(FrostPalette.SearchBg(_theme)))
                using (Pen sp = new Pen(Color.FromArgb(68, _accent), 1f))
                {
                    g.FillPath(sb, gp);
                    g.DrawPath(sp, gp);
                }

                if (!string.IsNullOrEmpty(_linkText))
                {
                    TextRenderer.DrawText(g, _linkText, fSub, _linkRect,
                        _hover == 3 ? FrostPalette.TextPrimary : _accent,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                }

                // Cancel button
                using (GraphicsPath cp = FrostPaintHelper.CreateRoundedPath(_cancelRect, 8))
                using (SolidBrush cb = new SolidBrush(Color.FromArgb(_hover == 2 ? 32 : 16, 255, 255, 255)))
                using (Pen cpen = new Pen(Color.FromArgb(30, 255, 255, 255), 1f))
                {
                    g.FillPath(cb, cp);
                    g.DrawPath(cpen, cp);
                }
                TextRenderer.DrawText(g, "Отмена", fBtn, _cancelRect, FrostPalette.TextSecondary,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

                // Save button
                using (GraphicsPath op = FrostPaintHelper.CreateRoundedPath(_okRect, 8))
                using (SolidBrush ob = new SolidBrush(Color.FromArgb(_hover == 1 ? 65 : 44, _accent)))
                using (Pen open = new Pen(Color.FromArgb(145, _accent), 1f))
                {
                    g.FillPath(ob, op);
                    g.DrawPath(open, op);
                }
                TextRenderer.DrawText(g, "Сохранить", fBtn, _okRect, FrostPalette.TextPrimary,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int nh = 0;
            if (_okRect.Contains(e.Location)) nh = 1;
            else if (_cancelRect.Contains(e.Location)) nh = 2;
            else if (!string.IsNullOrEmpty(_linkText) && _linkRect.Contains(e.Location)) nh = 3;
            else if (_closeRect.Contains(e.Location)) nh = 4;
            if (nh != _hover)
            {
                _hover = nh;
                Cursor = nh > 0 ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (_hover == 1)
            {
                DialogResult = DialogResult.OK;
                Close();
            }
            else if (_hover == 2 || _hover == 4)
            {
                DialogResult = DialogResult.Cancel;
                Close();
            }
            else if (_hover == 3 && !string.IsNullOrEmpty(_linkUrl))
            {
                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo();
                    psi.FileName = _linkUrl;
                    psi.UseShellExecute = true;
                    Process.Start(psi);
                }
                catch { }
            }
        }
    }
}
