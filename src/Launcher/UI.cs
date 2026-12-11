using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace StageTourEnhanced.Launcher
{
    static class Theme
    {
        public static readonly Color Wall = Color.FromArgb(28, 22, 18), WallInk = Color.FromArgb(44, 35, 28);
        public static readonly Color Screen = Color.FromArgb(6, 7, 12), MenuBg = Color.FromArgb(9, 10, 18), Row = Color.FromArgb(10, 10, 14);
        public static readonly Color RowBorder = Color.FromArgb(34, 36, 48), SelTop = Color.FromArgb(46, 46, 118), SelBottom = Color.FromArgb(16, 16, 44);
        public static readonly Color SelBorder = Color.FromArgb(225, 230, 255), Accent = Color.FromArgb(70, 140, 255), Blue = Color.FromArgb(110, 170, 255);
        public static readonly Color Text = Color.FromArgb(240, 242, 248), Dim = Color.FromArgb(150, 156, 175);
        public static readonly Color Green = Color.FromArgb(40, 200, 80), Red = Color.FromArgb(235, 60, 55), Yellow = Color.FromArgb(245, 210, 40),
                                     FretBlue = Color.FromArgb(40, 120, 255), Orange = Color.FromArgb(255, 140, 30);
        public static readonly Color Good = Color.FromArgb(90, 215, 120), Warn = Color.FromArgb(255, 190, 70), Bad = Color.FromArgb(245, 95, 90);

        static PrivateFontCollection _fonts;
        static FontFamily _bebas, _saira;

        static void LoadFonts()
        {
            if (_fonts != null) return;
            _fonts = new PrivateFontCollection();

            foreach (var f in new InstalledFontCollection().Families)
            {
                if (f.Name == "Bebas Neue") _bebas = f;
                if (f.Name == "Saira") _saira = f;
            }
            if (_bebas != null && _saira != null) return;
            var asm = Assembly.GetExecutingAssembly();
            foreach (var res in new[] { "BebasNeue-Regular.ttf", "Saira-Regular.ttf", "Saira-SemiBold.ttf" })
            {
                try
                {
                    var dir = Path.Combine(Path.GetTempPath(), "StageTourEnhanced", "fonts");
                    Directory.CreateDirectory(dir);
                    var file = Path.Combine(dir, res);
                    if (!File.Exists(file))
                        using (var st = asm.GetManifestResourceStream(res))
                        {
                            if (st == null) continue;
                            using (var fs = File.Create(file)) st.CopyTo(fs);
                        }
                    _fonts.AddFontFile(file);
                }
                catch { }
            }
            foreach (var f in _fonts.Families)
            {
                if (_bebas == null && f.Name.StartsWith("Bebas", StringComparison.OrdinalIgnoreCase)) _bebas = f;
                else if (f.Name.StartsWith("Saira", StringComparison.OrdinalIgnoreCase) && (_saira == null || f.Name == "Saira")) _saira = f;
            }
        }

        public static Font Head(float size, FontStyle style = FontStyle.Regular)
        {
            LoadFonts();
            return _bebas != null ? new Font(_bebas, size * 1.18f, FontStyle.Regular, GraphicsUnit.Point) : new Font("Segoe UI Semibold", size, style, GraphicsUnit.Point);
        }

        public static Font Body(float size, FontStyle style = FontStyle.Regular)
        {
            LoadFonts();
            if (_saira != null && _saira.IsStyleAvailable(style)) return new Font(_saira, size, style, GraphicsUnit.Point);
            return new Font("Segoe UI", size, style, GraphicsUnit.Point);
        }

        public static Font BodyFor(string text, float size)
        {
            foreach (var c in text ?? "") if (c > 0x24F && !char.IsPunctuation(c) && !char.IsWhiteSpace(c)) return new Font("Segoe UI", size, FontStyle.Regular, GraphicsUnit.Point);
            return Body(size);
        }

        public static GraphicsPath Round(RectangleF r, float rad)
        {
            var p = new GraphicsPath(); float d = rad * 2;
            if (rad <= 0) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure(); return p;
        }

        public static void Hq(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias; g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        }

        public static void Header(Graphics g, string icon, string text, float x, float y, float size)
        {
            using (var f = Head(size)) using (var fi = Body(size * 0.62f))
            using (var bar = new SolidBrush(Accent)) using (var tb = new SolidBrush(Text))
            {
                float h = g.MeasureString(text, f).Height;
                g.FillRectangle(bar, x, y + h * 0.18f, 4, h * 0.62f);
                float tx = x + 14;
                if (!string.IsNullOrEmpty(icon)) { g.DrawString(icon, fi, tb, tx, y + h * 0.18f); tx += g.MeasureString(icon, fi).Width + 2; }
                g.DrawString(text.ToUpperInvariant(), f, tb, tx, y);
            }
        }

        public static void DrawCover(Graphics g, Image img, RectangleF dst)
        {
            float s = Math.Max(dst.Width / img.Width, dst.Height / img.Height);
            float w = img.Width * s, h = img.Height * s;
            var state = g.Save(); g.SetClip(dst);
            g.DrawImage(img, dst.X + (dst.Width - w) / 2, dst.Y + (dst.Height - h) / 2, w, h);
            g.Restore(state);
        }
    }

    class Drawn : Control
    {
        public Drawn()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                     ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent; ForeColor = Theme.Text;
        }
    }

    sealed class MenuRow : Drawn
    {
        public bool Selected;
        public string Caption;
        public MenuRow(string caption) { Caption = caption; Height = 64; Cursor = Cursors.Hand; TabStop = false; }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Theme.Hq(g);
            var r = new RectangleF(1, 1, Width - 3, Height - 3);
            if (Selected)
            {
                using (var b = new LinearGradientBrush(r, Theme.SelTop, Theme.SelBottom, LinearGradientMode.Horizontal)) g.FillRectangle(b, r);
                using (var p = new Pen(Theme.SelBorder, 2)) g.DrawRectangle(p, r.X, r.Y, r.Width, r.Height);
            }
            else
            {
                using (var b = new SolidBrush(Theme.Row)) g.FillRectangle(b, r);
                using (var p = new Pen(Theme.RowBorder, 1)) g.DrawRectangle(p, r.X, r.Y, r.Width, r.Height);
            }
            using (var f = Theme.Head(Height * 0.36f)) using (var tb = new SolidBrush(Enabled ? Theme.Text : Theme.Dim))
            {
                var sz = g.MeasureString(Caption.ToUpperInvariant(), f);
                g.DrawString(Caption.ToUpperInvariant(), f, tb, 16, (Height - sz.Height) / 2 + 1);
            }
        }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); var h = Hovered; if (h != null) h(this, e); }
        public event EventHandler Hovered;
    }

    sealed class HintChip : Drawn
    {
        public Color Fret; public string Label; public string Glyph;
        public HintChip(string label, Color fret, string glyph = null) { Label = label; Fret = fret; Glyph = glyph; Height = 44; Cursor = Cursors.Hand; FitWidth(); }
        public void FitWidth()
        {
            using (var g = CreateGraphics()) using (var f = Theme.Body(13f)) Width = (int)(g.MeasureString(Label, f).Width + (Glyph != null ? 78 : 74));
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Theme.Hq(g);
            using (var bg = new SolidBrush(Color.FromArgb(150, 0, 0, 0))) g.FillPath(bg, Theme.Round(new RectangleF(0, 0, Width - 1, Height - 1), 6));
            var cap = new RectangleF(8, 10, 46, Height - 20);
            if (Glyph != null)
            {
                using (var f = Theme.Body(12f, FontStyle.Bold)) using (var tb = new SolidBrush(Theme.Text))
                    g.DrawString(Glyph, f, tb, cap.X + 6, cap.Y);
            }
            else
            {
                using (var dark = new SolidBrush(Color.FromArgb(25, 25, 30))) g.FillRectangle(dark, cap);
                using (var fb = new SolidBrush(Fret)) { g.FillRectangle(fb, cap.X, cap.Y, 7, cap.Height); g.FillRectangle(fb, cap.Right - 7, cap.Y, 7, cap.Height); }
            }
            using (var f = Theme.Body(13f)) using (var tb = new SolidBrush(Enabled ? Theme.Text : Theme.Dim))
            {
                var sz = g.MeasureString(Label, f);
                g.DrawString(Label, f, tb, cap.Right + 10, (Height - sz.Height) / 2);
            }
        }
    }

    sealed class ToggleSwitch : Drawn
    {
        public bool On; public string Caption = "MOD";
        public ToggleSwitch() { Size = new Size(150, 40); Cursor = Cursors.Hand; }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Theme.Hq(g);
            using (var f = Theme.Head(15f)) using (var tb = new SolidBrush(Theme.Text))
            {
                var sz = g.MeasureString(Caption, f);
                g.DrawString(Caption, f, tb, 0, (Height - sz.Height) / 2);
                float x = sz.Width + 8, w = Width - x - 2, h = Height - 10;
                var track = new RectangleF(x, 5, w, h);
                using (var b = new LinearGradientBrush(track, On ? Color.FromArgb(30, 150, 70) : Color.FromArgb(40, 40, 52), On ? Color.FromArgb(20, 100, 50) : Color.FromArgb(24, 24, 32), LinearGradientMode.Vertical))
                    g.FillPath(b, Theme.Round(track, h / 2));
                using (var p = new Pen(On ? Theme.Green : Theme.RowBorder, 1.5f)) g.DrawPath(p, Theme.Round(track, h / 2));
                using (var lf = Theme.Head(11f)) using (var lb = new SolidBrush(Color.FromArgb(230, 255, 255, 255)))
                {
                    var t = On ? "ON" : "OFF"; var ts = g.MeasureString(t, lf);
                    g.DrawString(t, lf, lb, On ? track.X + 10 : track.Right - ts.Width - 10, track.Y + (h - ts.Height) / 2);
                }
                float k = h - 6, kx = On ? track.Right - k - 3 : track.X + 3;
                using (var kb = new SolidBrush(Color.FromArgb(240, 242, 248))) g.FillEllipse(kb, kx, track.Y + 3, k, k);
            }
        }
    }

    sealed class InfoPanel : Drawn
    {
        public string Icon = "♫", Title = "", Body = "";
        public List<KeyValuePair<string, KeyValuePair<string, Color>>> Rows = new List<KeyValuePair<string, KeyValuePair<string, Color>>>();
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Theme.Hq(g);
            var r = new RectangleF(1, 1, Width - 3, Height - 3);
            using (var b = new SolidBrush(Color.FromArgb(235, 4, 4, 8))) g.FillRectangle(b, r);
            using (var p = new Pen(Color.FromArgb(70, 72, 90), 1.5f)) g.DrawRectangle(p, r.X, r.Y, r.Width, r.Height);
            Theme.Header(g, Icon, Title, 16, 14, 20f);
            float y = 58;
            using (var f = Theme.Body(13.5f)) using (var tb = new SolidBrush(Theme.Text))
            {
                if (!string.IsNullOrEmpty(Body))
                {
                    var box = new RectangleF(18, y, Width - 36, Height - y - 10);
                    g.DrawString(Body, f, tb, box);
                    y += g.MeasureString(Body, f, (int)box.Width).Height + 10;
                }
                float keyW = 0;
                foreach (var row in Rows) keyW = Math.Max(keyW, g.MeasureString(row.Key, f).Width);
                float vx = 18 + keyW + 18;
                using (var dim = new SolidBrush(Theme.Dim))
                using (var fmt = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter })
                    foreach (var row in Rows)
                    {
                        if (y > Height - 24) break;
                        g.DrawString(row.Key, f, dim, 18, y);
                        using (var vb = new SolidBrush(row.Value.Value)) g.DrawString(row.Value.Key, f, vb, new RectangleF(vx, y, Width - vx - 14, 26), fmt);
                        y += 27;
                    }
            }
        }
    }

    sealed class PreviewArt : Drawn
    {
        public List<Image> Images = new List<Image>();
        public Image Single;
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Theme.Hq(g);
            var r = new RectangleF(0, 0, Width, Height);
            using (var b = new SolidBrush(Color.Black)) g.FillRectangle(b, r);
            if (Single != null) { Theme.DrawCover(g, Single, r); return; }
            if (Images.Count == 0) { DrawStage(g, r); return; }
            int n = Math.Min(Images.Count, 8), cols = n <= 2 ? n : n <= 4 ? 2 : 4, rows = (n + cols - 1) / cols;
            float w = r.Width / cols, h = r.Height / rows;
            for (int i = 0; i < n; i++) Theme.DrawCover(g, Images[i], new RectangleF((i % cols) * w, (i / cols) * h, w + 1, h + 1));
            using (var shade = new LinearGradientBrush(r, Color.FromArgb(0, 0, 0, 0), Color.FromArgb(170, 0, 0, 0), LinearGradientMode.Vertical)) g.FillRectangle(shade, r);
        }

        static void DrawStage(Graphics g, RectangleF r)
        {
            using (var wall = new LinearGradientBrush(r, Color.FromArgb(30, 20, 40), Color.FromArgb(8, 6, 14), LinearGradientMode.Vertical)) g.FillRectangle(wall, r);
            var cols = new[] { Color.FromArgb(90, 255, 80, 160), Color.FromArgb(90, 80, 160, 255), Color.FromArgb(90, 255, 200, 60), Color.FromArgb(90, 120, 255, 200) };
            for (int i = 0; i < 4; i++)
            {
                float x = r.Width * (0.15f + 0.23f * i);
                using (var p = new GraphicsPath())
                {
                    p.AddPolygon(new[] { new PointF(x, 0), new PointF(x - r.Width * 0.12f, r.Height * 0.78f), new PointF(x + r.Width * 0.12f, r.Height * 0.78f) });
                    using (var b = new PathGradientBrush(p) { CenterColor = cols[i], SurroundColors = new[] { Color.FromArgb(0, cols[i]) } }) g.FillPath(b, p);
                }
            }
            using (var floor = new SolidBrush(Color.FromArgb(40, 34, 44))) g.FillRectangle(floor, 0, r.Height * 0.74f, r.Width, r.Height * 0.05f);
            var rnd = new Random(7);
            using (var crowd = new SolidBrush(Color.FromArgb(10, 10, 16)))
                for (int i = 0; i < 70; i++)
                {
                    float x = (float)rnd.NextDouble() * r.Width, s = 16 + (float)rnd.NextDouble() * 18, y = r.Height * 0.84f + (float)rnd.NextDouble() * r.Height * 0.12f;
                    g.FillEllipse(crowd, x, y, s, s); g.FillRectangle(crowd, x - s * 0.2f, y + s * 0.7f, s * 1.4f, r.Height);
                }
            using (var f = Theme.Head(34f)) using (var tb = new SolidBrush(Color.FromArgb(220, 255, 255, 255)))
            {
                var t = "CUSTOM SONGS"; var sz = g.MeasureString(t, f);
                g.DrawString(t, f, tb, (r.Width - sz.Width) / 2, r.Height * 0.32f);
            }
        }
    }

    sealed class SongList : Drawn
    {
        sealed class Row { public string Header; public SongInfo Song; }
        readonly List<Row> _rows = new List<Row>();
        int _top, _sel = -1;
        const int RowH = 70, HeadH = 76;
        public event EventHandler SelectionChanged;
        public SongInfo Selected { get { return _sel >= 0 && _sel < _rows.Count ? _rows[_sel].Song : null; } }

        public SongList() { SetStyle(ControlStyles.Selectable, true); TabStop = true; }

        public void SetSongs(List<SongInfo> songs)
        {
            var keep = Selected != null ? Selected.Path : null;
            _rows.Clear();
            string letter = null;
            foreach (var s in songs)
            {
                var c = string.IsNullOrEmpty(s.SortKey) ? "#" : char.ToUpperInvariant(s.SortKey[0]).ToString();
                if (!char.IsLetter(c[0])) c = "#";
                if (c != letter) { _rows.Add(new Row { Header = c }); letter = c; }
                _rows.Add(new Row { Song = s });
            }
            _sel = -1;
            for (int i = 0; i < _rows.Count; i++) if (_rows[i].Song != null && (keep == null || _rows[i].Song.Path == keep)) { _sel = i; if (keep != null || _sel >= 0) break; }
            _top = 0; EnsureVisible(); Invalidate(); Raise();
        }

        int H(int i) { return _rows[i].Song == null ? HeadH : RowH; }
        void Raise() { var h = SelectionChanged; if (h != null) h(this, EventArgs.Empty); }

        public void Step(int dir)
        {
            int i = _sel;
            do { i += dir; } while (i >= 0 && i < _rows.Count && _rows[i].Song == null);
            if (i >= 0 && i < _rows.Count) { _sel = i; EnsureVisible(); Invalidate(); Raise(); }
        }

        void EnsureVisible()
        {
            if (_sel < 0) return;
            if (_sel < _top) _top = _sel > 0 && _rows[_sel - 1].Song == null ? _sel - 1 : _sel;
            while (true)
            {
                int y = 0; for (int i = _top; i <= _sel && i < _rows.Count; i++) y += H(i);
                if (y <= Height || _top >= _sel) break;
                _top++;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Theme.Hq(g);
            int y = 0;
            using (var fTitle = Theme.Body(15f)) using (var fArtist = Theme.Body(15f)) using (var fHead = Theme.Body(30f, FontStyle.Bold))
            using (var white = new SolidBrush(Theme.Text)) using (var blue = new SolidBrush(Theme.Blue))
                for (int i = _top; i < _rows.Count && y < Height; i++)
                {
                    var r = new RectangleF(2, y + 3, Width - 16, H(i) - 6);
                    if (_rows[i].Song == null)
                    {
                        using (var b = new LinearGradientBrush(r, Color.FromArgb(26, 34, 96), Color.FromArgb(14, 18, 52), LinearGradientMode.Horizontal)) g.FillRectangle(b, r);
                        g.DrawString(_rows[i].Header, fHead, white, r.X + 22, r.Y + 10);
                    }
                    else
                    {
                        bool sel = i == _sel;
                        using (var b = sel ? (Brush)new LinearGradientBrush(r, Theme.SelTop, Theme.SelBottom, LinearGradientMode.Horizontal) : new SolidBrush(Color.FromArgb(14, 15, 22))) g.FillRectangle(b, r);
                        using (var p = sel ? new Pen(Theme.SelBorder, 2) : new Pen(Theme.RowBorder, 1)) g.DrawRectangle(p, r.X, r.Y, r.Width, r.Height);
                        var s = _rows[i].Song;
                        var artist = string.IsNullOrEmpty(s.Artist) ? "Unknown artist" : s.Artist;
                        using (var ft = Theme.BodyFor(s.Name, 15f)) using (var fa = Theme.BodyFor(artist, 15f))
                        {
                            g.DrawString(s.Name, ft, s.Error != null ? new SolidBrush(Theme.Bad) : white, new RectangleF(r.X + 28, r.Y + 6, r.Width - 40, 28));
                            g.DrawString(artist, fa, blue, new RectangleF(r.X + 28, r.Y + 32, r.Width - 40, 28));
                        }
                    }
                    y += H(i);
                }

            if (_rows.Count > 0)
            {
                int total = 0; foreach (var r0 in _rows) total += r0.Song == null ? HeadH : RowH;
                if (total > Height)
                {
                    int before = 0; for (int i = 0; i < _top; i++) before += H(i);
                    float th = Math.Max(30, Height * (float)Height / total), ty = (Height - th) * before / Math.Max(1f, total - Height);
                    using (var track = new SolidBrush(Color.FromArgb(18, 18, 26))) g.FillPath(track, Theme.Round(new RectangleF(Width - 10, 0, 8, Height), 4));
                    using (var thumb = new SolidBrush(Color.FromArgb(120, 125, 145))) g.FillPath(thumb, Theme.Round(new RectangleF(Width - 10, Math.Min(ty, Height - th), 8, th), 4));
                }
            }
            if (_rows.Count == 0)
                using (var f = Theme.Body(14f)) using (var dim = new SolidBrush(Theme.Dim))
                    g.DrawString("No custom songs yet.\r\n\r\nDrag .sng files, .zip files or Clone Hero song folders here,\r\nor press Add songs below.", f, dim, new RectangleF(20, 30, Width - 40, Height - 40));
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            int y = 0;
            for (int i = _top; i < _rows.Count; i++)
            {
                if (e.Y >= y && e.Y < y + H(i)) { if (_rows[i].Song != null) { _sel = i; Invalidate(); Raise(); } break; }
                y += H(i);
            }
        }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            int steps = Math.Max(1, Math.Abs(e.Delta) / 120) * 2;
            for (int k = 0; k < steps; k++) _top = Math.Max(0, Math.Min(_rows.Count - 1, _top + (e.Delta < 0 ? 1 : -1)));
            Invalidate();
        }
        protected override void OnResize(EventArgs e) { base.OnResize(e); EnsureVisible(); }
    }

    sealed class MainForm : Form
    {
        readonly GameInstall _game = new GameInstall();
        readonly string _payload = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "mod");
        List<SongInfo> _songList = new List<SongInfo>();

        readonly Panel _menuPage = new DoubleBufferedPanel(), _songsPage = new DoubleBufferedPanel();
        readonly List<MenuRow> _menu = new List<MenuRow>();
        int _menuSel;
        readonly PreviewArt _art = new PreviewArt();
        readonly InfoPanel _info = new InfoPanel();
        readonly SongList _songs = new SongList();
        readonly PreviewArt _songArt = new PreviewArt();
        readonly InfoPanel _songInfo = new InfoPanel();
        readonly FlowLayoutPanel _hints = new FlowLayoutPanel { FlowDirection = FlowDirection.LeftToRight, BackColor = Color.Transparent, WrapContents = false };
        string _page = "menu";

        static readonly string[] MenuItems = { "Play", "Songs", "Install / Repair", "Settings", "Uninstall", "Quit" };
        readonly ToggleSwitch _switch = new ToggleSwitch();
        string _latest;

        const string GitHubRepo = "tonka4rly/stage-tour-enhanced";

        public MainForm()
        {
            Text = "Stage Tour Enhanced";
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Wall; ForeColor = Theme.Text; Font = new Font("Segoe UI", 10f);
            AutoScaleMode = AutoScaleMode.None;
            var wa = Screen.PrimaryScreen.WorkingArea;
            ClientSize = new Size(Math.Min(1180, wa.Width - 80), Math.Min(660, wa.Height - 80));
            MinimumSize = new Size(980, 600);
            StartPosition = FormStartPosition.CenterScreen;
            KeyPreview = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            foreach (var m in MenuItems)
            {
                var row = new MenuRow(m);
                int idx = _menu.Count;
                row.Click += delegate { SelectMenu(idx); Activate(idx); };
                row.Hovered += delegate { SelectMenu(idx); };
                _menu.Add(row); _menuPage.Controls.Add(row);
            }
            _menuPage.Controls.Add(_art); _menuPage.Controls.Add(_info); _menuPage.Controls.Add(_switch);
            _switch.Click += delegate { ToggleMode(); };
            _menuPage.Paint += PaintMenuPanel;

            _songsPage.Controls.Add(_songs); _songsPage.Controls.Add(_songArt); _songsPage.Controls.Add(_songInfo);
            _songsPage.Paint += (s, e) => { Theme.Hq(e.Graphics); Theme.Header(e.Graphics, "", "Custom Songs", 26, 18, 30f); };
            _songs.SelectionChanged += delegate { ShowSong(_songs.Selected); };
            _songsPage.AllowDrop = true; _songs.AllowDrop = true;
            foreach (Control c in new Control[] { _songsPage, _songs })
            {
                c.DragEnter += (s, e) => { e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; };
                c.DragDrop += (s, e) => AddSongs((string[])e.Data.GetData(DataFormats.FileDrop));
            }
            _songsPage.Visible = false;

            foreach (var p in new[] { _menuPage, _songsPage }) { p.BackColor = Color.Transparent; Controls.Add(p); }
            Controls.Add(_hints);

            Load += delegate
            {
                _game.Dir = GameInstall.FindSteamGame(); ReloadSongs(); SelectMenu(0);
                ShowPage("menu");
                CheckForUpdate();
            };
            Resize += delegate { DoLayout(); Invalidate(); };
            DoLayout();
        }

        sealed class DoubleBufferedPanel : Panel
        {
            public DoubleBufferedPanel() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true); }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var g = e.Graphics; Theme.Hq(g);
            var cr = ClientRectangle;
            using (var sb = new SolidBrush(Theme.Screen)) g.FillRectangle(sb, cr);

            using (var pen = new Pen(Color.FromArgb(70, 60, 120, 230), 30)) g.DrawEllipse(pen, cr.Width * 0.16f, -cr.Height * 0.3f, cr.Width * 1.1f, cr.Height * 1.7f);
            using (var pen2 = new Pen(Color.FromArgb(45, 230, 200, 90), 7)) g.DrawEllipse(pen2, cr.Width * 0.20f, -cr.Height * 0.25f, cr.Width * 1.05f, cr.Height * 1.62f);
        }

        void PaintMenuPanel(object sender, PaintEventArgs e)
        {
            var g = e.Graphics; Theme.Hq(g);
            var left = new Rectangle(0, 0, MenuWidth(), _menuPage.Height);
            using (var b = new SolidBrush(Color.FromArgb(235, Theme.MenuBg))) g.FillRectangle(b, left);
            Theme.Header(g, "✕", "Main Menu", 34, 28, 26f);

            int sy = _menuPage.Height - 74;
            using (var line = new Pen(Theme.RowBorder, 1)) g.DrawLine(line, 34, sy, left.Width - 34, sy);
            var v = _game.Exists ? _game.ModVersion : null;
            var pv = PayloadVersion();
            string state; Color sc;
            if (!_game.Exists) { state = "Game not found"; sc = Theme.Bad; }
            else if (v == null) { state = "Not installed"; sc = Theme.Warn; }
            else if (IsNewer(pv, v)) { state = "Update ready: v" + pv; sc = Theme.Warn; }
            else if (IsNewer(_latest, v)) { state = "v" + _latest + " out now"; sc = Theme.Warn; }
            else { state = "Up to date"; sc = Theme.Good; }
            using (var f = Theme.Head(15f)) using (var tb = new SolidBrush(Theme.Text)) using (var sb2 = new SolidBrush(sc))
            {
                float x = _switch.Right + 22;
                g.DrawString(v == null ? "v -" : "v" + v, f, tb, x, sy + 24);
                g.DrawString(state.ToUpperInvariant(), f, sb2, x + g.MeasureString(v == null ? "v -" : "v" + v, f).Width + 14, sy + 24);
            }
        }

        int MenuWidth() { return Math.Max(380, (int)(_menuPage.Width * 0.36)); }

        void DoLayout()
        {
            var cr = ClientRectangle;
            var inner = Rectangle.Inflate(cr, -28, -26);
            foreach (var p in new[] { _menuPage, _songsPage }) p.Bounds = inner;

            int mw = MenuWidth();
            int y = 96, gap = 8, bottom = inner.Height - 90;
            int rowH = Math.Max(36, Math.Min(60, (bottom - y - gap * (MenuItems.Length - 1)) / MenuItems.Length));
            foreach (var r in _menu) { r.Bounds = new Rectangle(34, y, mw - 68, rowH); y += rowH + gap; }
            _switch.Bounds = new Rectangle(34, inner.Height - 54, 140, 40);
            int rx = mw + 40, rw = inner.Width - rx;
            _art.Bounds = new Rectangle(rx, 0, rw, (int)(inner.Height * 0.44));
            _info.Bounds = new Rectangle(rx + 10, _art.Bottom + 16, rw - 20, inner.Height - _art.Bottom - 16);

            int lw = (int)(inner.Width * 0.55);
            _songs.Bounds = new Rectangle(24, 76, lw - 24, inner.Height - 76 - 62);
            int sx = lw + 30, sw = inner.Width - sx;
            _songArt.Bounds = new Rectangle(sx, 0, sw, Math.Min(sw, (int)(inner.Height * 0.46)));
            _songInfo.Bounds = new Rectangle(sx, _songArt.Bottom + 16, sw, inner.Height - _songArt.Bottom - 16);

            _hints.Bounds = new Rectangle(inner.X + 24, inner.Bottom - 50, lw, 50);
        }

        void SelectMenu(int i)
        {
            _menuSel = Math.Max(0, Math.Min(_menu.Count - 1, i));
            for (int k = 0; k < _menu.Count; k++) { _menu[k].Selected = k == _menuSel; _menu[k].Invalidate(); }
            DescribeMenu();
        }

        void ShowPage(string page)
        {
            _page = page;
            _menuPage.Visible = page == "menu"; _songsPage.Visible = page == "songs";
            _hints.Controls.Clear();
            _hints.Visible = page == "songs";
            _hints.BringToFront();
            if (page == "songs")
            {
                AddHint("Back", Theme.Red, () => ShowPage("menu"));
                AddHint("Add songs", Theme.Yellow, PickSongs);
                AddHint("Remove", Theme.Orange, RemoveSelected);
                AddHint("Open folder", Theme.FretBlue, () => { if (_game.Exists) { Directory.CreateDirectory(_game.SongsDir); Shell.Open(_game.SongsDir); } });
                _songs.Focus();
            }
            Invalidate(true);
        }

        void AddHint(string label, Color unused, Action act)
        {
            var b = new MenuRow(label) { Height = 42, Margin = new Padding(0, 4, 10, 0) };
            using (var g = CreateGraphics()) using (var f = Theme.Head(42 * 0.36f)) b.Width = (int)g.MeasureString(label.ToUpperInvariant(), f).Width + 34;
            b.Click += delegate { act(); };
            b.MouseEnter += delegate { b.Selected = true; b.Invalidate(); };
            b.MouseLeave += delegate { b.Selected = false; b.Invalidate(); };
            _hints.Controls.Add(b);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (_page == "menu")
            {
                if (keyData == Keys.Up) { SelectMenu(_menuSel - 1); return true; }
                if (keyData == Keys.Down) { SelectMenu(_menuSel + 1); return true; }
                if (keyData == Keys.Enter || keyData == Keys.Space) { Activate(_menuSel); return true; }
            }
            else if (_page == "songs")
            {
                if (keyData == Keys.Up) { _songs.Step(-1); return true; }
                if (keyData == Keys.Down) { _songs.Step(1); return true; }
                if (keyData == Keys.Escape || keyData == Keys.Back) { ShowPage("menu"); return true; }
                if (keyData == Keys.Delete) { RemoveSelected(); return true; }
                if (keyData == (Keys.Control | Keys.O)) { PickSongs(); return true; }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        void Activate(int i)
        {
            switch (MenuItems[i])
            {
                case "Play": Play(); break;
                case "Songs": ShowPage("songs"); break;
                case "Install / Repair": InstallMod(); break;
                case "Settings": EditFolders(); break;
                case "Uninstall": UninstallMod(); break;
                case "Quit": Close(); break;
            }
        }

        void DescribeMenu()
        {
            _info.Rows.Clear(); _art.Single = null;
            bool found = _game.Exists;
            switch (MenuItems[_menuSel])
            {
                case "Play":
                    _info.Icon = "♫"; _info.Title = "Play";
                    _info.Body = found ? "Launch Stage Tour through Steam. Custom songs show up in Quickplay alongside the base game's songs." : "Stage Tour wasn't found. Pick its folder in Settings.";
                    StatusRows();
                    break;
                case "Songs":
                    _info.Icon = "♪"; _info.Title = "Songs";
                    _info.Body = "Your custom songs: Clone Hero .sng files and song folders. Add, remove and browse them, with album art. You can also drag songs onto this window.";
                    _info.Rows.Add(Kv("Songs", _songList.Count.ToString(), Theme.Text));
                    _info.Rows.Add(Kv("Folder", found ? _game.SongsDir : "-", Theme.Dim));
                    break;
                case "Install / Repair":
                    _info.Icon = "⚙"; _info.Title = "Install / Repair";
                    var pv = PayloadVersion();
                    _info.Body = pv == null ? "The 'mod' folder next to the launcher is missing. Re-download the release." :
                        "Install or update the mod loader (BepInEx) and Stage Tour Enhanced v" + pv + " into the game. Your settings and songs are kept. The first launch afterwards takes a minute or two.";
                    StatusRows();
                    break;
                case "Settings":
                    _info.Icon = "☰"; _info.Title = "Settings";
                    _info.Body = "Choose extra song folders (for example your Clone Hero songs folder), change where the game is, or open the log folder for bug reports.";
                    _info.Rows.Add(Kv("Game folder", found ? _game.Dir : "not found", found ? Theme.Dim : Theme.Bad));
                    foreach (var f in ExtraFolders()) _info.Rows.Add(Kv("Song folder", f, Theme.Dim));
                    break;
                case "Uninstall":
                    _info.Icon = "✕"; _info.Title = "Uninstall";
                    _info.Body = "Remove the mod and its loader from Stage Tour completely. Your CustomSongs folder is kept.";
                    break;
                case "Quit":
                    _info.Icon = "⏻"; _info.Title = "Quit"; _info.Body = "Close the launcher. See you on stage.";
                    break;
            }
            _art.Images = _songList.Select(s => s.Art).Where(a => a != null).Take(8).ToList();
            _switch.On = _game.Exists && _game.LoaderInstalled && _game.ModdedEnabled;
            _switch.Enabled = _game.Exists && _game.LoaderInstalled;
            _info.Invalidate(); _art.Invalidate(); _switch.Invalidate(); _menuPage.Invalidate();
        }

        static KeyValuePair<string, KeyValuePair<string, Color>> Kv(string k, string v, Color c) { return new KeyValuePair<string, KeyValuePair<string, Color>>(k, new KeyValuePair<string, Color>(v, c)); }

        void StatusRows()
        {
            if (!_game.Exists) { _info.Rows.Add(Kv("Game", "Not found", Theme.Bad)); return; }
            var own = _game.OwnershipProblem();
            _info.Rows.Add(own == null ? Kv("Game", "Found (Steam)", Theme.Good) : Kv("Game", "Not a Steam copy", Theme.Bad));
            _info.Rows.Add(Kv("Mod loader", _game.LoaderInstalled ? "Installed" : "Not installed", _game.LoaderInstalled ? Theme.Good : Theme.Warn));
            var v = _game.ModVersion; var pv = PayloadVersion();
            _info.Rows.Add(Kv("Stage Tour Enhanced", v == null ? "Not installed" : "v" + v + (pv != null && pv != v ? "  (v" + pv + " ready to install)" : ""), v == null || (pv != null && pv != v) ? Theme.Warn : Theme.Good));
            bool modded = _game.LoaderInstalled && _game.ModdedEnabled;
            _info.Rows.Add(Kv("Mode", modded ? "Modded" : "Vanilla", modded ? Theme.Good : Theme.Text));
            var rec = _game.RecordedBuild();
            if (rec != null && _game.ModInstalled)
                _info.Rows.Add(rec == _game.GameBuild() ? Kv("Game updates", "None since install", Theme.Good) : Kv("Game updates", "Stage Tour has updated", Theme.Warn));
        }

        void ShowSong(SongInfo s)
        {
            _songArt.Single = s != null ? s.Art : null;
            _songArt.Images = new List<Image>();
            _songInfo.Rows.Clear();
            if (s == null) { _songInfo.Icon = "♪"; _songInfo.Title = "Songs"; _songInfo.Body = "Pick a song on the left."; }
            else
            {
                _songInfo.Icon = "♪"; _songInfo.Title = s.Name; _songInfo.Body = "";
                _songInfo.Rows.Add(Kv("Artist", s.Artist, Theme.Blue));
                if (s.Album != "") _songInfo.Rows.Add(Kv("Album", s.Album + (s.Year != "" ? "  (" + s.Year + ")" : ""), Theme.Text));
                if (s.Genre != "") _songInfo.Rows.Add(Kv("Genre", s.Genre, Theme.Text));
                if (s.Length != "") _songInfo.Rows.Add(Kv("Length", s.Length, Theme.Text));
                if (s.Charter != "") _songInfo.Rows.Add(Kv("Charter", s.Charter, Theme.Text));
                _songInfo.Rows.Add(Kv("File", Path.GetFileName(s.Path) + (s.Kind == "folder" ? "  (folder)" : s.Kind == "CON" ? "  (Rock Band package)" : ""), Theme.Dim));
                if (s.Error != null) _songInfo.Rows.Add(Kv("Problem", s.Error, Theme.Bad));
            }
            _songArt.Invalidate(); _songInfo.Invalidate();
        }

        void CheckForUpdate()
        {
            if (string.IsNullOrEmpty(GitHubRepo)) return;
            var t = new System.Threading.Thread(() =>
            {
                try
                {
                    System.Net.ServicePointManager.SecurityProtocol |= (System.Net.SecurityProtocolType)3072;
                    using (var wc = new System.Net.WebClient())
                    {
                        wc.Headers.Add("User-Agent", "StageTourEnhancedLauncher");
                        var json = wc.DownloadString("https://api.github.com/repos/" + GitHubRepo + "/releases/latest");
                        var m = Regex.Match(json, "\"tag_name\"\\s*:\\s*\"[vV]?([0-9.]+)\"");
                        if (m.Success) BeginInvoke((Action)(() => { _latest = m.Groups[1].Value; DescribeMenu(); }));
                    }
                }
                catch { }
            }) { IsBackground = true };
            t.Start();
        }

        // Runs while the menu is painted, so a version that doesn't parse ("?" when the DLL can't be read,
        // a tag like "v1") must never throw.
        static Version ParseVersion(string s)
        {
            if (s == null) return null;
            s = s.Trim().TrimStart('v', 'V');
            if (s.IndexOf('.') < 0) s += ".0";
            Version v;
            return Version.TryParse(s, out v) ? v : null;
        }

        static bool IsNewer(string candidate, string current)
        {
            var a = ParseVersion(candidate); var b = ParseVersion(current);
            return a != null && b != null && a > b;
        }

        string PayloadVersion()
        {
            try
            {
                var dll = Path.Combine(_payload, "BepInEx", "plugins", "StageTourEnhanced", "StageTourEnhanced.dll");
                return File.Exists(dll) ? AssemblyName.GetAssemblyName(dll).Version.ToString(3) : null;
            }
            catch { return null; }
        }

        static bool GameRunning() { return Process.GetProcessesByName("StageTour").Length > 0; }

        bool NeedGame()
        {
            if (!_game.Exists) { MessageBox.Show(this, "Stage Tour wasn't found. Go to Settings to pick its folder.", Text); return false; }
            var problem = _game.OwnershipProblem();
            if (problem == null) return true;
            MessageBox.Show(this, problem + "\r\n\r\nBuy Stage Tour on Steam to use custom songs.", Text);
            return false;
        }

        bool NotRunning()
        {
            if (!GameRunning()) return true;
            MessageBox.Show(this, "Close Stage Tour first.", Text);
            return false;
        }

        void Play()
        {
            if (!NeedGame()) return;
            if (GameRunning()) { MessageBox.Show(this, "Stage Tour is already running.", Text); return; }
            if (_game.ModInstalled && _game.ModdedEnabled && _game.RecordedBuild() != null && _game.RecordedBuild() != _game.GameBuild())
                MessageBox.Show(this, "Stage Tour has updated since the mod was installed. The first launch takes a bit longer.\r\nIf it crashes, switch to vanilla and check for a mod update.", Text);
            Shell.Open("steam://rungameid/" + GameInstall.AppId);
        }

        void ToggleMode()
        {
            if (!NeedGame() || !NotRunning()) return;
            if (!_game.LoaderInstalled) { MessageBox.Show(this, "The mod isn't installed yet. Use Install / Repair first.", Text); return; }
            try { _game.ModdedEnabled = !_game.ModdedEnabled; } catch (Exception e) { WriteError(e); }
            DescribeMenu();
        }

        void InstallMod()
        {
            if (!NeedGame() || !NotRunning()) return;
            if (!Directory.Exists(_payload)) { MessageBox.Show(this, "The 'mod' folder is missing next to the launcher. Re-download the release.", Text); return; }
            try
            {
                Cursor = Cursors.WaitCursor;
                Shell.CopyDir(_payload, _game.Dir, f => f.EndsWith(".cfg", StringComparison.OrdinalIgnoreCase) && File.Exists(Path.Combine(_game.Dir, f.Substring(_payload.Length).TrimStart('\\', '/'))));
                Directory.CreateDirectory(_game.SongsDir);
                if (File.Exists(_game.DoorstopIni)) _game.ModdedEnabled = true;
                _game.RecordBuild();
                MessageBox.Show(this, "Installed. Add songs in Songs, then Play.\r\nThe first modded launch takes a minute or two while the mod loader sets itself up." +
                    (GameInstall.UnderWine ? "\r\n\r\nOn Linux / Steam Deck: in Steam, right-click Stage Tour > Properties and set Launch Options to:\r\nWINEDLLOVERRIDES=\"winhttp=n,b\" %command%\r\n(Proton ignores the mod loader without it.)" : ""), Text);
            }
            catch (Exception e) { WriteError(e); }
            finally { Cursor = Cursors.Default; }
            DescribeMenu();
        }

        void UninstallMod()
        {
            if (!_game.Exists) { MessageBox.Show(this, "Stage Tour wasn't found.", Text); return; }
            if (!NotRunning()) return;
            if (MessageBox.Show(this, "Remove the mod and the mod loader from Stage Tour?\r\nYour CustomSongs folder is kept.", Text, MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            try
            {
                foreach (var f in new[] { "winhttp.dll", "doorstop_config.ini", ".doorstop_version", "changelog.txt" })
                { var p = Path.Combine(_game.Dir, f); if (File.Exists(p)) File.Delete(p); }
                foreach (var d in new[] { "BepInEx", "dotnet" })
                { var p = Path.Combine(_game.Dir, d); if (Directory.Exists(p)) Directory.Delete(p, true); }
                MessageBox.Show(this, "Removed. Stage Tour is back to vanilla.", Text);
            }
            catch (Exception e) { WriteError(e); }
            DescribeMenu();
        }

        void WriteError(Exception e)
        {
            MessageBox.Show(this, "Couldn't write to the game folder:\r\n" + e.Message + "\r\n\r\nClose the game and try again, or run the launcher as administrator.", Text);
        }

        IEnumerable<string> SongRoots()
        {
            var roots = new List<string>();
            if (_game.Exists) roots.Add(_game.SongsDir);
            roots.AddRange(ExtraFolders());
            return roots;
        }

        void ReloadSongs()
        {
            Cursor = Cursors.WaitCursor;
            try { _songList = _game.Exists ? SongInfo.Scan(SongRoots()) : new List<SongInfo>(); }
            catch (Exception e) { _songList = _songList ?? new List<SongInfo>(); MessageBox.Show(this, "Couldn't read all your song folders:\r\n" + e.Message, Text); }
            finally { Cursor = Cursors.Default; }
            _songs.SetSongs(_songList);
            ShowSong(_songs.Selected);
            DescribeMenu();
        }

        void PickSongs()
        {
            using (var dlg = new OpenFileDialog { Multiselect = true, Title = "Add custom songs", Filter = "Clone Hero songs (*.sng;*.zip)|*.sng;*.zip|All files|*.*" })
                if (dlg.ShowDialog(this) == DialogResult.OK) AddSongs(dlg.FileNames);
        }

        void AddSongs(IEnumerable<string> paths)
        {
            if (!NeedGame()) return;
            Directory.CreateDirectory(_game.SongsDir);
            int added = 0; var problems = new List<string>();
            foreach (var p in paths)
            {
                try
                {
                    if (File.Exists(p) && p.EndsWith(".sng", StringComparison.OrdinalIgnoreCase)) { File.Copy(p, Unique(Path.Combine(_game.SongsDir, Path.GetFileName(p))), false); added++; }
                    else if (File.Exists(p) && p.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) { System.IO.Compression.ZipFile.ExtractToDirectory(p, Unique(Path.Combine(_game.SongsDir, Path.GetFileNameWithoutExtension(p)))); added++; }
                    else if (Directory.Exists(p))
                    {
                        if (SongInfo.IsSongFolder(p)) { Shell.CopyDir(p, Unique(Path.Combine(_game.SongsDir, Path.GetFileName(p)))); added++; }
                        else
                        {
                            int before = added;
                            foreach (var f in Directory.EnumerateFiles(p, "*.sng", SearchOption.AllDirectories)) { File.Copy(f, Unique(Path.Combine(_game.SongsDir, Path.GetFileName(f))), false); added++; }
                            foreach (var d in Directory.EnumerateDirectories(p, "*", SearchOption.AllDirectories))
                                if (SongInfo.IsSongFolder(d)) { Shell.CopyDir(d, Unique(Path.Combine(_game.SongsDir, Path.GetFileName(d)))); added++; }
                            if (added == before) problems.Add(Path.GetFileName(p) + ": no songs inside");
                        }
                    }
                    else problems.Add(Path.GetFileName(p) + ": not a .sng, .zip or song folder");
                }
                catch (Exception e) { problems.Add(Path.GetFileName(p) + ": " + e.Message); }
            }
            ReloadSongs();
            var msg = added == 1 ? "Added 1 song." : "Added " + added + " songs.";
            if (problems.Count > 0) msg += "\r\n\r\nSkipped:\r\n" + string.Join("\r\n", problems.Take(15));
            if (GameRunning()) msg += "\r\n\r\nRestart Stage Tour to see new songs.";
            MessageBox.Show(this, msg, Text);
        }

        static string Unique(string p)
        {
            if (!File.Exists(p) && !Directory.Exists(p)) return p;
            var dir = Path.GetDirectoryName(p); var name = Path.GetFileNameWithoutExtension(p); var ext = Path.GetExtension(p);
            for (int i = 2; ; i++) { var c = Path.Combine(dir, name + " (" + i + ")" + ext); if (!File.Exists(c) && !Directory.Exists(c)) return c; }
        }

        void RemoveSelected()
        {
            var s = _songs.Selected;
            if (s == null) return;
            var ask = s.PackSongs > 1
                ? "\"" + s.Name + "\" is in a Rock Band package with " + s.PackSongs + " songs. Move the whole package (" + Path.GetFileName(s.Path) + ") to the Recycle Bin?"
                : "Move \"" + s.Name + "\" to the Recycle Bin?";
            if (MessageBox.Show(this, ask, Text, MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            Shell.Recycle(s.Path);
            ReloadSongs();
        }

        List<string> ExtraFolders()
        {
            var list = new List<string>();
            if (!_game.Exists || !File.Exists(_game.ConfigFile)) return list;
            var m = Regex.Match(File.ReadAllText(_game.ConfigFile), @"(?m)^\s*Folders\s*=\s*(.*)$");
            if (!m.Success) return list;
            var own = Path.GetFullPath(_game.SongsDir).TrimEnd('\\');
            foreach (var f in m.Groups[1].Value.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()))
            {
                try { if (!string.Equals(Path.GetFullPath(f).TrimEnd('\\'), own, StringComparison.OrdinalIgnoreCase)) list.Add(f); } catch { }
            }
            return list;
        }

        void EditFolders()
        {
            // The running game keeps its own copy of the settings and writes it back when a Mod-tab option
            // changes, which would drop folders added here. So folders are only changed while it's closed.
            if (GameRunning())
            {
                MessageBox.Show(this, "Close Stage Tour first, then change your song folders.\r\n\r\n(The game saves its settings over the file while it's open.)", Text);
                return;
            }
            using (var dlg = new SettingsDialog(_game, ExtraFolders()))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) { if (dlg.GameDirChanged) { _game.Dir = dlg.GameDir; ReloadSongs(); } return; }
                if (dlg.GameDirChanged) _game.Dir = dlg.GameDir;
                if (_game.Exists) SaveFolders(dlg.Folders);
                ReloadSongs();
            }
        }

        void SaveFolders(List<string> extra)
        {
            var folders = new List<string> { _game.SongsDir };
            folders.AddRange(extra.Where(Directory.Exists));
            var value = string.Join(";", folders.Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
            try
            {
                if (File.Exists(_game.ConfigFile))
                {
                    var text = File.ReadAllText(_game.ConfigFile);
                    text = Regex.IsMatch(text, @"(?m)^\s*Folders\s*=")
                        ? Regex.Replace(text, @"(?m)^(\s*Folders\s*=\s*).*$", m => m.Groups[1].Value + value)
                        : text + "\r\n[Songs]\r\nFolders = " + value + "\r\n";
                    File.WriteAllText(_game.ConfigFile, text);
                }
                else
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(_game.ConfigFile));
                    File.WriteAllText(_game.ConfigFile, "[Songs]\r\n\r\nFolders = " + value + "\r\n");
                }
            }
            catch (Exception e) { WriteError(e); }
        }
    }

    sealed class SettingsDialog : Form
    {
        public string GameDir; public bool GameDirChanged; public List<string> Folders;
        readonly ListBox _list = new ListBox();
        readonly Label _gameLabel = new Label();

        public SettingsDialog(GameInstall game, List<string> folders)
        {
            GameDir = game.Dir; Folders = new List<string>(folders);
            Text = "Settings"; BackColor = Color.FromArgb(10, 10, 16); ForeColor = Theme.Text; Font = new Font("Segoe UI", 11f);
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(760, 500);
            Paint += (s, e) => { Theme.Hq(e.Graphics); Theme.Header(e.Graphics, "☰", "Settings", 20, 14, 24f); };

            var l1 = new Label { Text = "Game folder", ForeColor = Theme.Dim, Location = new Point(24, 70), AutoSize = true };
            _gameLabel.Location = new Point(24, 94); _gameLabel.Size = new Size(560, 24); _gameLabel.Text = GameDir ?? "not found";
            var change = Btn("Change…", 620, 88); change.Click += delegate
            {
                using (var d = new FolderBrowserDialog { Description = "Select the STAGE TOUR folder (with StageTour.exe)" })
                    if (d.ShowDialog(this) == DialogResult.OK)
                    {
                        if (!File.Exists(Path.Combine(d.SelectedPath, GameInstall.ExeName))) { MessageBox.Show(this, "StageTour.exe isn't in that folder.", Text); return; }
                        GameDir = d.SelectedPath; GameDirChanged = true; _gameLabel.Text = GameDir;
                    }
            };

            var l2 = new Label { Text = "Extra song folders (the game's CustomSongs folder is always used)", ForeColor = Theme.Dim, Location = new Point(24, 140), AutoSize = true };
            _list.Location = new Point(24, 166); _list.Size = new Size(580, 220); _list.BackColor = Color.FromArgb(18, 19, 28); _list.ForeColor = Theme.Text; _list.BorderStyle = BorderStyle.FixedSingle;
            foreach (var f in Folders) _list.Items.Add(f);
            var add = Btn("Add…", 620, 166); add.Click += delegate
            {
                using (var d = new FolderBrowserDialog { Description = "Pick a folder with songs (e.g. your Clone Hero songs folder)" })
                    if (d.ShowDialog(this) == DialogResult.OK && !_list.Items.Contains(d.SelectedPath)) _list.Items.Add(d.SelectedPath);
            };
            var rem = Btn("Remove", 620, 210); rem.Click += delegate { if (_list.SelectedIndex >= 0) _list.Items.RemoveAt(_list.SelectedIndex); };
            var logs = Btn("Open logs", 24, 420); logs.Width = 140; logs.Click += delegate { if (GameDir != null) Shell.Open(Path.Combine(GameDir, "BepInEx")); };
            var ok = Btn("Save", 500, 420); ok.BackColor = Theme.SelTop; ok.Click += delegate { Folders = _list.Items.Cast<string>().ToList(); DialogResult = DialogResult.OK; };
            var cancel = Btn("Cancel", 620, 420); cancel.Click += delegate { DialogResult = DialogResult.Cancel; };
            Controls.AddRange(new Control[] { l1, _gameLabel, change, l2, _list, add, rem, logs, ok, cancel });
            AcceptButton = ok; CancelButton = cancel;
        }

        static Button Btn(string text, int x, int y)
        {
            var b = new Button { Text = text, Location = new Point(x, y), Size = new Size(110, 36), FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(22, 22, 34), ForeColor = Theme.Text, Cursor = Cursors.Hand };
            b.FlatAppearance.BorderColor = Theme.SelBorder; b.FlatAppearance.MouseOverBackColor = Theme.SelTop;
            return b;
        }
    }
}
