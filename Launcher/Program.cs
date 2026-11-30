using System;
using System.Collections.Generic;
using System.Collections;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Net;
using System.Web.Script.Serialization;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using System.Reflection;

[assembly: AssemblyTitle("SummerLink")]
[assembly: AssemblyDescription("SummerLink multiplayer launcher for My Summer Car")]
[assembly: AssemblyCompany("SummerLink Project")]
[assembly: AssemblyProduct("SummerLink")]
[assembly: AssemblyVersion("0.2.34.0")]
[assembly: AssemblyFileVersion("0.2.34.0")]

namespace MscCoop.Launcher
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try
            {
                LauncherForm form = new LauncherForm();
                if (args.Length > 1 && args[0] == "--snapshot") { form.Snapshot(args[1]); return; }
                Application.Run(form);
            }
            catch (Exception ex)
            {
                try { File.WriteAllText(Path.Combine(Path.GetTempPath(), "SummerLink-launcher-crash.txt"), ex.ToString()); } catch { }
                MessageBox.Show(ex.ToString(), "SummerLink Launcher Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    internal static class Native
    {
        [DllImport("user32.dll")]
        public static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);
    }

    internal static class Assets
    {
        public static Bitmap Hero;
        public static Bitmap Logo;

        static Assets()
        {
            try
            {
                string dir = FindDir();
                if (dir != null)
                {
                    Hero = Load(Path.Combine(dir, "library_hero.jpg"));
                    Logo = Load(Path.Combine(dir, "logo.png"));
                }
            }
            catch { }
        }

        private static string FindDir()
        {
            List<string> roots = new List<string>();
            try
            {
                object v = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null);
                if (v != null) roots.Add(v.ToString().Replace('/', '\\'));
            }
            catch { }
            roots.Add(@"C:\Program Files (x86)\Steam");
            roots.Add(@"C:\Program Files\Steam");
            for (int i = 0; i < roots.Count; i++)
            {
                string p = Path.Combine(roots[i], Path.Combine("appcache", Path.Combine("librarycache", "516750")));
                if (Directory.Exists(p)) return p;
            }
            return null;
        }

        private static Bitmap Load(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (Image img = Image.FromStream(fs))
                {
                    return new Bitmap(img);
                }
            }
            catch { return null; }
        }
    }
    internal static class Theme
    {
        public static readonly Color Card = Color.FromArgb(24, 27, 33);
        public static readonly Color CardBorder = Color.FromArgb(6, 8, 11);
        public static readonly Color Blue = Color.FromArgb(150, 90, 24); public static readonly Color Gold = Color.FromArgb(242, 194, 58); public static readonly Color Play = Color.FromArgb(70, 150, 48); public static readonly Color PlayHot = Color.FromArgb(98, 184, 62);
        public static readonly Color BlueHot = Color.FromArgb(198, 122, 34);
        public static readonly Color Orange = Color.FromArgb(214, 132, 20);
        public static readonly Color OrangeHot = Color.FromArgb(243, 160, 44);
        public static readonly Color Danger = Color.FromArgb(206, 68, 38);
        public static readonly Color DangerHot = Color.FromArgb(240, 94, 58);
        public static readonly Color Text = Color.FromArgb(240, 243, 247);
        public static readonly Color Muted = Color.FromArgb(150, 160, 172);
        public static readonly Color Good = Color.FromArgb(74, 222, 110);
        public static readonly Color Bad = Color.FromArgb(235, 87, 87);

        private static readonly Dictionary<string, Font> FontCache = new Dictionary<string, Font>();

        private static string _family; private static string FamilyName() { if (_family == null) { _family = "Segoe UI"; try { using (System.Drawing.Text.InstalledFontCollection c = new System.Drawing.Text.InstalledFontCollection()) { for (int i = 0; i < c.Families.Length; i++) { if (c.Families[i].Name == "Bahnschrift") { _family = "Bahnschrift"; break; } } } } catch { } } return _family; } public static Font F(float pixels, FontStyle style)
        {
            string key = pixels.ToString() + "|" + ((int)style).ToString();
            Font font;
            if (!FontCache.TryGetValue(key, out font))
            {
                font = new Font(FamilyName(), pixels, style, GraphicsUnit.Pixel);
                FontCache[key] = font;
            }
            return font;
        }

        public static Color Lerp(Color a, Color b, float t)
        {
            if (t < 0f) t = 0f;
            if (t > 1f) t = 1f;
            return Color.FromArgb(
                (int)(a.A + (b.A - a.A) * t),
                (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t),
                (int)(a.B + (b.B - a.B) * t));
        }

        public static GraphicsPath Round(Rectangle r, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int d = radius * 2;
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void Label(Graphics g, string text, Font font, Rectangle r, Color color, TextFormatFlags flags)
        {
            TextRenderer.DrawText(g, text, font, r, color, flags | TextFormatFlags.NoPadding);
        }

        public static void DrawAvatar(Graphics g, Rectangle r, Color cap)
        {
            GraphicsState state = g.Save();
            g.SetClip(r);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            using (LinearGradientBrush bg = new LinearGradientBrush(r, Color.FromArgb(70, 100, 138), Color.FromArgb(26, 33, 48), 90f))
            {
                g.FillRectangle(bg, r);
            }

            float w = r.Width;
            float h = r.Height;
            Color shirt = Lerp(cap, Color.Black, 0.35f);
            using (SolidBrush b = new SolidBrush(shirt))
            {
                g.FillEllipse(b, r.X + w * 0.10f, r.Y + h * 0.68f, w * 0.80f, h * 0.70f);
            }

            RectangleF head = new RectangleF(r.X + w * 0.31f, r.Y + h * 0.25f, w * 0.38f, h * 0.42f);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(222, 172, 136)))
            {
                g.FillEllipse(b, head);
            }
            using (SolidBrush b = new SolidBrush(Color.FromArgb(60, 40, 30)))
            {
                g.FillPie(b, head.X + head.Width * 0.08f, head.Y + head.Height * 0.52f, head.Width * 0.84f, head.Height * 0.62f, 0, 180);
            }
            using (SolidBrush b = new SolidBrush(Color.FromArgb(222, 172, 136)))
            {
                g.FillEllipse(b, head.X + head.Width * 0.14f, head.Y + head.Height * 0.46f, head.Width * 0.72f, head.Height * 0.40f);
            }
            using (SolidBrush b = new SolidBrush(Color.FromArgb(30, 24, 22)))
            {
                float eye = Math.Max(2f, w * 0.028f);
                g.FillEllipse(b, head.X + head.Width * 0.30f, head.Y + head.Height * 0.52f, eye, eye);
                g.FillEllipse(b, head.X + head.Width * 0.62f, head.Y + head.Height * 0.52f, eye, eye);
            }
            using (SolidBrush b = new SolidBrush(cap))
            {
                g.FillPie(b, head.X - head.Width * 0.06f, head.Y - head.Height * 0.10f, head.Width * 1.12f, head.Height * 0.95f, 180, 180);
                g.FillRectangle(b, head.X - head.Width * 0.04f, head.Y + head.Height * 0.30f, head.Width * 1.08f, Math.Max(3f, head.Height * 0.09f));
            }
            g.Restore(state);
        }

                public static void DrawCover(Graphics g, Bitmap img, Rectangle dest, float centerFrac)
        {
            float scale = Math.Max(dest.Width / (float)img.Width, dest.Height / (float)img.Height);
            float sw = dest.Width / scale;
            float sh = dest.Height / scale;
            float sx = img.Width * centerFrac - sw / 2f;
            if (sx < 0) sx = 0;
            if (sx + sw > img.Width) sx = img.Width - sw;
            float sy = (img.Height - sh) / 2f;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(img, dest, sx, sy, sw, sh, GraphicsUnit.Pixel);
        }

        public static void DrawPhotoBanner(Graphics g, Rectangle r)
        {
            GraphicsState state = g.Save();
            g.SetClip(r);
            DrawCover(g, Assets.Hero, r, 0.60f);
            Rectangle fade = new Rectangle(r.X, r.Bottom - 40, r.Width, 40);
            using (LinearGradientBrush f = new LinearGradientBrush(fade, Color.FromArgb(0, Card), Card, 90f))
            {
                g.FillRectangle(f, fade);
            }
            g.Restore(state);
        }

        public static void DrawBanner(Graphics g, Rectangle r)
        {
            if (Assets.Hero != null) { DrawPhotoBanner(g, r); return; }
            GraphicsState state = g.Save();
            g.SetClip(r);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            using (LinearGradientBrush sky = new LinearGradientBrush(r, Color.FromArgb(28, 52, 96), Color.FromArgb(246, 160, 88), 90f))
            {
                g.FillRectangle(sky, r);
            }
            using (SolidBrush sun = new SolidBrush(Color.FromArgb(255, 222, 156)))
            {
                g.FillEllipse(sun, r.X + (int)(r.Width * 0.68f), r.Y + (int)(r.Height * 0.30f), 70, 70);
            }

            Point[] far = new Point[] {
                new Point(r.X, r.Bottom - 60), new Point(r.X + (int)(r.Width * 0.18f), r.Bottom - 96),
                new Point(r.X + (int)(r.Width * 0.38f), r.Bottom - 66), new Point(r.X + (int)(r.Width * 0.60f), r.Bottom - 104),
                new Point(r.X + (int)(r.Width * 0.82f), r.Bottom - 70), new Point(r.Right, r.Bottom - 90),
                new Point(r.Right, r.Bottom), new Point(r.X, r.Bottom) };
            using (SolidBrush b = new SolidBrush(Color.FromArgb(70, 56, 98)))
            {
                g.FillPolygon(b, far);
            }
            Point[] near = new Point[] {
                new Point(r.X, r.Bottom - 38), new Point(r.X + (int)(r.Width * 0.25f), r.Bottom - 62),
                new Point(r.X + (int)(r.Width * 0.55f), r.Bottom - 40), new Point(r.X + (int)(r.Width * 0.85f), r.Bottom - 66),
                new Point(r.Right, r.Bottom - 46), new Point(r.Right, r.Bottom), new Point(r.X, r.Bottom) };
            using (SolidBrush b = new SolidBrush(Color.FromArgb(34, 32, 58)))
            {
                g.FillPolygon(b, near);
            }

            Rectangle road = new Rectangle(r.X, r.Bottom - 34, r.Width, 34);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(24, 25, 31)))
            {
                g.FillRectangle(b, road);
            }
            using (Pen dash = new Pen(Color.FromArgb(150, 220, 220, 220), 3))
            {
                dash.DashPattern = new float[] { 5f, 4f };
                g.DrawLine(dash, r.X, road.Y + 17, r.Right, road.Y + 17);
            }

            int cx = r.X + (int)(r.Width * 0.30f);
            int cy = r.Bottom - 46;
            using (GraphicsPath body = new GraphicsPath())
            {
                body.AddPolygon(new Point[] {
                    new Point(cx, cy + 20), new Point(cx + 6, cy + 4), new Point(cx + 44, cy), new Point(cx + 62, cy - 18),
                    new Point(cx + 112, cy - 18), new Point(cx + 134, cy + 2), new Point(cx + 158, cy + 8), new Point(cx + 162, cy + 20),
                    new Point(cx + 156, cy + 30), new Point(cx + 6, cy + 30) });
                using (SolidBrush b = new SolidBrush(Color.FromArgb(160, 78, 36)))
                {
                    g.FillPath(b, body);
                }
            }
            using (GraphicsPath win = new GraphicsPath())
            {
                win.AddPolygon(new Point[] {
                    new Point(cx + 68, cy - 13), new Point(cx + 108, cy - 13), new Point(cx + 124, cy + 2), new Point(cx + 56, cy + 2) });
                using (SolidBrush b = new SolidBrush(Color.FromArgb(28, 34, 46)))
                {
                    g.FillPath(b, win);
                }
            }
            using (SolidBrush b = new SolidBrush(Color.FromArgb(10, 10, 12)))
            {
                g.FillEllipse(b, cx + 18, cy + 18, 28, 28);
                g.FillEllipse(b, cx + 112, cy + 18, 28, 28);
            }
            using (SolidBrush b = new SolidBrush(Color.FromArgb(150, 156, 166)))
            {
                g.FillEllipse(b, cx + 26, cy + 26, 12, 12);
                g.FillEllipse(b, cx + 120, cy + 26, 12, 12);
            }
            using (SolidBrush b = new SolidBrush(Color.FromArgb(150, 255, 240, 190)))
            {
                g.FillEllipse(b, cx + 150, cy + 6, 12, 8);
            }

            Rectangle fade = new Rectangle(r.X, r.Bottom - 26, r.Width, 26);
            using (LinearGradientBrush f = new LinearGradientBrush(fade, Color.FromArgb(0, Card), Card, 90f))
            {
                g.FillRectangle(f, fade);
            }
            g.Restore(state);
        }
    }

    internal sealed class CardPanel : Panel
    {
        public delegate void PaintHandler(Graphics g, Rectangle bounds);

        public PaintHandler Content;
        public string FooterText = "";
        public int FooterHeight = 0;

        public CardPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Card;
        }

        protected override void OnResize(EventArgs eventargs)
        {
            base.OnResize(eventargs);
            if (Width > 0 && Height > 0)
            {
                using (GraphicsPath p = Theme.Round(new Rectangle(0, 0, Width, Height), 9))
                {
                    Region = new Region(p);
                }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Theme.Card);

            Rectangle top = new Rectangle(0, 0, Width, 140);
            using (LinearGradientBrush sheen = new LinearGradientBrush(top, Color.FromArgb(0, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
            {
                g.FillRectangle(sheen, top);
            }

            if (Content != null) Content(g, new Rectangle(0, 0, Width, Height - FooterHeight));

            if (FooterHeight > 0)
            {
                Rectangle foot = new Rectangle(0, Height - FooterHeight, Width, FooterHeight);
                using (LinearGradientBrush fb = new LinearGradientBrush(foot, Theme.BlueHot, Theme.Blue, 90f))
                {
                    g.FillRectangle(fb, foot);
                }
                Theme.Label(g, FooterText, Theme.F(20, FontStyle.Bold), foot, Color.White,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }

            using (GraphicsPath path = Theme.Round(new Rectangle(0, 0, Width - 1, Height - 1), 9))
            using (Pen pen = new Pen(Theme.CardBorder, 5f))
            {
                g.DrawPath(pen, path);
            }
        }
    }

    internal sealed class FlatButton : Control
    {
        private readonly Color _base;
        private readonly Color _hot;
        private readonly Timer _timer;
        private float _hover;
        private float _target;
        private bool _down;

        public FlatButton(string text, Color baseColor, Color hotColor, float fontPixels)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Text = text;
            _base = baseColor;
            _hot = hotColor;
            Font = Theme.F(fontPixels, FontStyle.Bold);
            Cursor = Cursors.Hand;
            _timer = new Timer();
            _timer.Interval = 16;
            _timer.Tick += delegate
            {
                _hover += (_target - _hover) * 0.30f;
                if (Math.Abs(_target - _hover) < 0.02f)
                {
                    _hover = _target;
                    _timer.Stop();
                }
                Invalidate();
            };
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _timer != null) _timer.Dispose();
            base.Dispose(disposing);
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _target = 1f; _timer.Start(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _target = 0f; _down = false; _timer.Start(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) { _down = true; Invalidate(); } }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _down = false; Invalidate(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Card);

            Color fill = Enabled ? Theme.Lerp(_base, _hot, _hover) : Color.FromArgb(46, 51, 59);
            if (_down && Enabled) fill = Theme.Lerp(fill, Color.Black, 0.22f);

            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 2);
            if (r.Width < 4 || r.Height < 4) return;

            using (GraphicsPath shadow = Theme.Round(new Rectangle(0, 1, Width - 1, Height - 2), 6))
            using (SolidBrush sb = new SolidBrush(Color.FromArgb(70, 0, 0, 0)))
            {
                g.FillPath(sb, shadow);
            }
            using (GraphicsPath path = Theme.Round(r, 6))
            using (LinearGradientBrush lb = new LinearGradientBrush(r, Theme.Lerp(fill, Color.White, 0.12f), fill, 90f))
            {
                g.FillPath(lb, path);
            }

            Color textColor = Enabled ? Color.White : Color.FromArgb(120, 128, 140);
            Theme.Label(g, Text, Font, r, textColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    internal sealed class TabButton : Control
    {
        private readonly Timer _timer;
        private float _hover;
        private float _target;
        private bool _active;

        public TabButton(string text)
        {
            SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Color.Transparent;
            Text = text;
            Font = Theme.F(30, FontStyle.Bold);
            Cursor = Cursors.Hand;
            Size sz = TextRenderer.MeasureText(text, Font, new Size(1000, 100), TextFormatFlags.NoPadding);
            Size = new Size(sz.Width + 6, 52);
            _timer = new Timer();
            _timer.Interval = 16;
            _timer.Tick += delegate
            {
                _hover += (_target - _hover) * 0.30f;
                if (Math.Abs(_target - _hover) < 0.02f)
                {
                    _hover = _target;
                    _timer.Stop();
                }
                Invalidate();
            };
        }

        public void SetCaption(string value)
        {
            Text = value;
            Size sz = TextRenderer.MeasureText(value, Font, new Size(1000, 100), TextFormatFlags.NoPadding);
            Size = new Size(sz.Width + 6, 52);
            Invalidate();
        }

        public bool Active
        {
            get { return _active; }
            set { _active = value; Invalidate(); }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _timer != null) _timer.Dispose();
            base.Dispose(disposing);
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _target = 1f; _timer.Start(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _target = 0f; _timer.Start(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color c = _active ? Color.White : Theme.Lerp(Color.FromArgb(142, 148, 158), Color.White, _hover * 0.85f);
            Theme.Label(g, Text, Font, new Rectangle(0, 0, Width, Height - 8), c,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            if (_active)
            {
                using (SolidBrush b = new SolidBrush(Theme.Gold))
                {
                    g.FillRectangle(b, 0, Height - 6, Width, 4);
                }
            }
            else if (_hover > 0.02f)
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(120 * _hover), 255, 255, 255)))
                {
                    g.FillRectangle(b, 0, Height - 6, (int)(Width * _hover), 3);
                }
            }
        }
    }

    internal sealed class CaptionButton : Control
    {
        private readonly bool _close;
        private bool _hover;

        public CaptionButton(bool close)
        {
            SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Color.Transparent;
            _close = close;
            Size = new Size(44, 30);
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (_hover)
            {
                using (SolidBrush b = new SolidBrush(_close ? Color.FromArgb(220, 196, 43, 28) : Color.FromArgb(50, 255, 255, 255)))
                {
                    g.FillRectangle(b, ClientRectangle);
                }
            }
            using (Pen p = new Pen(_hover ? Color.White : Color.FromArgb(190, 196, 206), 1.6f))
            {
                int cx = Width / 2;
                int cy = Height / 2;
                if (_close)
                {
                    g.DrawLine(p, cx - 5, cy - 5, cx + 5, cy + 5);
                    g.DrawLine(p, cx - 5, cy + 5, cx + 5, cy - 5);
                }
                else
                {
                    g.DrawLine(p, cx - 6, cy + 3, cx + 6, cy + 3);
                }
            }
        }
    }


    internal sealed class SummerLinkRuntimeBootstrap
    {
        private const string MissingConfigMarker = "doorstop_config_msccoop.missing";
        private const string RuntimePreloaderPath = @"mysummercar_Data\Managed\WreckMP.Preloader.dll";

        public string GameDirectory { get; private set; }

        public SummerLinkRuntimeBootstrap()
        {
            GameDirectory = FindGameDirectory();
        }

        public static string FindGameDirectory()
        {
            List<string> steamRoots = new List<string>();
            try
            {
                object value = Microsoft.Win32.Registry.GetValue(
                    @"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null);
                if (value != null) steamRoots.Add(value.ToString().Replace('/', '\\'));
            }
            catch { }
            try
            {
                object value = Microsoft.Win32.Registry.GetValue(
                    @"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null);
                if (value != null) steamRoots.Add(value.ToString());
            }
            catch { }
            steamRoots.Add(@"C:\Program Files (x86)\Steam");
            steamRoots.Add(@"C:\Program Files\Steam");

            List<string> libraries = new List<string>();
            for (int i = 0; i < steamRoots.Count; i++)
            {
                string root = steamRoots[i];
                if (String.IsNullOrEmpty(root)) continue;
                libraries.Add(root);
                try
                {
                    string vdf = Path.Combine(root, Path.Combine("steamapps", "libraryfolders.vdf"));
                    if (!File.Exists(vdf)) continue;
                    string[] lines = File.ReadAllLines(vdf);
                    for (int lineIndex = 0; lineIndex < lines.Length; lineIndex++)
                    {
                        string line = lines[lineIndex];
                        int pathToken = line.IndexOf("\"path\"", StringComparison.OrdinalIgnoreCase);
                        if (pathToken < 0) continue;
                        int firstQuote = line.IndexOf('"', pathToken + 6);
                        if (firstQuote < 0) continue;
                        int secondQuote = line.IndexOf('"', firstQuote + 1);
                        if (secondQuote <= firstQuote) continue;
                        string library = line.Substring(firstQuote + 1, secondQuote - firstQuote - 1)
                            .Replace("\\\\", "\\");
                        if (!String.IsNullOrEmpty(library)) libraries.Add(library);
                    }
                }
                catch { }
            }

            for (int i = 0; i < libraries.Count; i++)
            {
                string candidate = Path.Combine(libraries[i],
                    Path.Combine("steamapps", Path.Combine("common", "My Summer Car")));
                if (File.Exists(Path.Combine(candidate, "mysummercar.exe")))
                    return Path.GetFullPath(candidate);
            }
            return null;
        }

        public string ValidateInstall()
        {
            if (String.IsNullOrEmpty(GameDirectory))
                return "My Summer Car nao foi encontrado nas bibliotecas da Steam.";

            string[] required = new string[] {
                "mysummercar.exe",
                "winhttp.dll",
                Path.Combine("mysummercar_Data", Path.Combine("Managed", "MSCLoader.Preloader.dll")),
                Path.Combine("mysummercar_Data", Path.Combine("Managed", "WreckMP.Preloader.dll")),
                Path.Combine("mysummercar_Data", Path.Combine("Managed", "wreckmp_debug_handler")),

                Path.Combine("Mods", "MscCoop.dll"),
                Path.Combine("Mods", Path.Combine("References", "MscCoop.Protocol.dll"))
            };

            for (int i = 0; i < required.Length; i++)
            {
                string full = Path.Combine(GameDirectory, required[i]);
                if (!File.Exists(full))
                    return "Arquivo ausente: " + required[i] +
                        ". Execute o MSC-Coop-Setup para preparar todas as dependencias.";
            }
            return null;
        }

        public void Prepare()
        {
            string issue = ValidateInstall();
            if (issue != null) throw new InvalidOperationException(issue);

            string configPath = Path.Combine(GameDirectory, "doorstop_config.ini");
            string backupPath = Path.Combine(GameDirectory, "doorstop_config_mpb.bak");
            string missingMarkerPath = Path.Combine(GameDirectory, MissingConfigMarker);
            if (File.Exists(backupPath) || File.Exists(missingMarkerPath))
                throw new InvalidOperationException(
                    "Foi encontrado um backup temporario de Doorstop. Feche My Summer Car e reinicie o MSC Coop Launcher para recuperar a configuracao.");

            try
            {
                if (File.Exists(configPath))
                {
                    // Keep an exact backup. The temporary file only changes the active
                    // Doorstop target; WreckMP.Preloader loads MSCLoader itself.
                    File.Copy(configPath, backupPath, true);
                    string[] originalLines = File.ReadAllLines(configPath);
                    List<string> updatedLines = new List<string>();
                    bool inGeneral = false;
                    bool generalFound = false;
                    bool targetWritten = false;
                    string targetLine = "target_assembly = " + RuntimePreloaderPath;

                    for (int i = 0; i < originalLines.Length; i++)
                    {
                        string line = originalLines[i];
                        string trimmed = line.Trim();

                        if (trimmed.StartsWith("[", StringComparison.Ordinal) &&
                            trimmed.EndsWith("]", StringComparison.Ordinal))
                        {
                            if (inGeneral && !targetWritten)
                            {
                                updatedLines.Add(targetLine);
                                targetWritten = true;
                            }

                            string sectionName = trimmed.Substring(1, trimmed.Length - 2).Trim();
                            inGeneral = String.Equals(sectionName, "General", StringComparison.OrdinalIgnoreCase);
                            if (inGeneral) generalFound = true;
                            updatedLines.Add(line);
                            continue;
                        }

                        if (inGeneral &&
                            (trimmed.StartsWith("target_assembly", StringComparison.OrdinalIgnoreCase) ||
                             trimmed.StartsWith("targetAssembly", StringComparison.OrdinalIgnoreCase)))
                        {
                            if (!targetWritten)
                            {
                                updatedLines.Add(targetLine);
                                targetWritten = true;
                            }
                            continue;
                        }

                        updatedLines.Add(line);
                    }

                    if (inGeneral && !targetWritten)
                    {
                        updatedLines.Add(targetLine);
                        targetWritten = true;
                    }

                    if (!generalFound)
                        throw new InvalidOperationException(
                            "A configuracao Doorstop nao contem uma secao [General] reconhecida.");

                    File.WriteAllLines(configPath, updatedLines.ToArray(), new UTF8Encoding(false));
                }
                else
                {
                    File.WriteAllText(configPath,
                        "[General]" + Environment.NewLine +
                        "enabled = true" + Environment.NewLine +
                        "target_assembly = " + RuntimePreloaderPath + Environment.NewLine +
                        "redirect_output_log = true" + Environment.NewLine +
                        "ignore_disable_switch = true" + Environment.NewLine,
                        new UTF8Encoding(false));
                    File.WriteAllText(missingMarkerPath,
                        "MSC Coop temporarily created the Doorstop configuration.",
                        new UTF8Encoding(false));
                }
            }
            catch
            {
                RestoreDoorstop();
                throw;
            }
        }
        public void RestoreDoorstop()
        {
            if (String.IsNullOrEmpty(GameDirectory)) return;
            string configPath = Path.Combine(GameDirectory, "doorstop_config.ini");
            string backupPath = Path.Combine(GameDirectory, "doorstop_config_mpb.bak");
            string missingMarkerPath = Path.Combine(GameDirectory, MissingConfigMarker);
            try
            {
                if (File.Exists(backupPath))
                {
                    if (File.Exists(configPath)) File.Delete(configPath);
                    File.Copy(backupPath, configPath, true);
                    File.Delete(backupPath);
                }
                else if (File.Exists(missingMarkerPath))
                {
                    if (File.Exists(configPath)) File.Delete(configPath);
                    File.Delete(missingMarkerPath);
                }
            }
            catch { }
        }

        public static void RestoreSaveBackups()
        {
            try
            {
                string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                string saveDirectory = Path.GetFullPath(Path.Combine(roaming,
                    Path.Combine("..", Path.Combine("LocalLow", Path.Combine("Amistech", "My summer car")))));
                if (!Directory.Exists(saveDirectory)) return;

                RestoreOneSave(saveDirectory, "defaultES2file");
                RestoreOneSave(saveDirectory, "items");
            }
            catch { }
        }

        private static void RestoreOneSave(string saveDirectory, string baseName)
        {
            string backup = Path.Combine(saveDirectory, baseName + ".bak");
            string target = Path.Combine(saveDirectory, baseName + ".txt");
            if (!File.Exists(backup)) return;
            File.Copy(backup, target, true);
            File.Delete(backup);
        }

        public void RecoverInterruptedLaunch()
        {
            if (IsGameRunning()) return;
            if (String.IsNullOrEmpty(GameDirectory))
                GameDirectory = FindGameDirectory();

            if (!String.IsNullOrEmpty(GameDirectory))
            {
                string backup = Path.Combine(GameDirectory, "doorstop_config_mpb.bak");
                string missingMarker = Path.Combine(GameDirectory, MissingConfigMarker);
                bool interrupted = File.Exists(backup) || File.Exists(missingMarker);
                if (interrupted)
                {
                    RestoreDoorstop();
                    RestoreSaveBackups();
                }
            }
        }

        private static bool IsGameRunning()
        {
            Process[] processes = null;
            try
            {
                processes = Process.GetProcessesByName("mysummercar");
                return processes != null && processes.Length > 0;
            }
            catch { return false; }
            finally
            {
                if (processes != null)
                    for (int i = 0; i < processes.Length; i++) processes[i].Dispose();
            }
        }
    }
    internal sealed class LauncherForm : Form
    {
        private const int W = 1040;
        private const int H = 620;
        private const int HeaderH = 108;
        private const string Version = "0.2.34";

        private readonly string _root;
        private readonly string _inbox;
        private readonly string _statusPath;
        private readonly Timer _refreshTimer;
        private readonly Timer _fadeTimer;
        private readonly TabButton[] _tabs = new TabButton[3];
        private readonly List<Control>[] _pages = new List<Control>[] { new List<Control>(), new List<Control>(), new List<Control>() };
        private CardPanel _lobbyCard;
        private CardPanel _statusCard;
        private Bitmap _backdrop;
        private TextBox _lobbyCodeInput;
        private CardPanel _createChoicePanel;
        private NumericUpDown _lobbyPlayerCountInput;
        private FlatButton _createButton;
        private FlatButton _newWorldButton;
        private FlatButton _continueWorldButton;
        private FlatButton _confirmNewWorldButton;
        private FlatButton _backCreateButton;
        private FlatButton _copyButton;
        private FlatButton _joinButton;
        private FlatButton _languageButton;
        private RichTextBox _changelogText;
        private ListBox _modsList;
        private Label _modsInfo;
        private readonly Dictionary<string, string> _modPaths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private bool _confirmFreshWorld;
        private bool _english = true;
        private string _languagePath;
        private Label _lobbyCodeValue;
        private string _lobbyCode = String.Empty;

        private string _statusText = "Game not connected to launcher yet";
        private string _steamText = "-";
        private string _gameText = "-";
        private string _friendText = "N\u00e3o conectado";
        private Color _steamColor = Theme.Muted;
        private Color _gameColor = Theme.Muted;
        private Color _friendColor = Theme.Muted;
        private string _signature = "";
        private DateTime _transientUntil = DateTime.MinValue;
        private readonly SummerLinkRuntimeBootstrap _summerLinkRuntimeBootstrap = new SummerLinkRuntimeBootstrap();
        private bool _launchPrepared;
        private bool _gameSeenRunning;
        private DateTime _launchStartedAt;

        public LauncherForm()
        {
            Text = "SummerLink Launcher";
            try
            {
                using (Stream iconStream = typeof(LauncherForm).Assembly.GetManifestResourceStream("SummerLink-icon.ico"))
                    if (iconStream != null) Icon = new Icon(iconStream);
            }
            catch { }
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.None;
            ClientSize = new Size(W, H);
            MaximizeBox = false;
            DoubleBuffered = true;
            BackColor = Color.FromArgb(12, 16, 24);
            ForeColor = Theme.Text;
            Font = new Font("Segoe UI", 9F);
            Opacity = 0;

            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            _root = Path.Combine(local, "MSC-Coop");
            _languagePath = Path.Combine(_root, "language.ini");
            _english = !String.Equals(ReadLanguage(), "pt-BR", StringComparison.OrdinalIgnoreCase);
            _inbox = Path.Combine(_root, "Inbox");
            _statusPath = Path.Combine(_root, "status.ini");
            Directory.CreateDirectory(_inbox);
            RefreshApplicationIcon();

            _summerLinkRuntimeBootstrap.RecoverInterruptedLaunch();
            BuildInterface();
            SwitchTab(0);
            RefreshStatus();

            _refreshTimer = new Timer();
            _refreshTimer.Interval = 750;
            _refreshTimer.Tick += delegate { RefreshStatus(); };
            _refreshTimer.Start();

            _fadeTimer = new Timer();
            _fadeTimer.Interval = 16;
            _fadeTimer.Tick += delegate
            {
                double next = Opacity + 0.09;
                if (next >= 1.0) { next = 1.0; _fadeTimer.Stop(); }
                Opacity = next;
            };
        }

        private void RefreshApplicationIcon()
        {
            string iconPath = Path.Combine(_root, "SummerLink-icon-" + Version + ".ico");
            string tempIconPath = iconPath + ".new";
            try
            {
                using (Stream iconStream = typeof(LauncherForm).Assembly.GetManifestResourceStream("SummerLink-icon.ico"))
                {
                    if (iconStream == null) return;
                    using (FileStream output = new FileStream(tempIconPath, FileMode.Create, FileAccess.Write, FileShare.None))
                        iconStream.CopyTo(output);
                }

                if (File.Exists(iconPath)) File.Delete(iconPath);
                File.Move(tempIconPath, iconPath);
                using (Icon updatedIcon = new Icon(iconPath))
                    Icon = (Icon)updatedIcon.Clone();

                string launcherPath = Path.Combine(_root, "MSC-Coop-Launcher.exe");
                string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                string programs = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
                string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                bool allShortcutDirectoriesChecked = MigrateApplicationShortcuts(launcherPath, iconPath);

                string[] shortcutDirectories = new string[] {
                    desktop,
                    Path.Combine(programs, "SummerLink"),
                    Path.Combine(programs, "MSC Coop"),
                    Path.Combine(appData, "Microsoft", "Internet Explorer", "Quick Launch", "User Pinned", "TaskBar")
                };

                for (int i = 0; i < shortcutDirectories.Length; i++)
                {
                    string directory = shortcutDirectories[i];
                    if (!Directory.Exists(directory)) continue;
                    string[] shortcuts;
                    try { shortcuts = Directory.GetFiles(directory, "*.lnk", SearchOption.TopDirectoryOnly); }
                    catch
                    {
                        allShortcutDirectoriesChecked = false;
                        continue;
                    }

                    for (int j = 0; j < shortcuts.Length; j++)
                        if (!RefreshShortcutIcon(shortcuts[j], launcherPath, iconPath))
                            allShortcutDirectoriesChecked = false;
                }

                // Keep old icons if any known shortcut location could not be checked or updated.
                // This prevents breaking a shortcut that may still reference an older version.
                if (allShortcutDirectoriesChecked)
                    CleanupObsoleteApplicationIcons(_root, iconPath);
            }
            catch
            {
                try { if (File.Exists(tempIconPath)) File.Delete(tempIconPath); } catch { }
            }
        }

        private static bool RefreshShortcutIcon(string shortcutPath, string launcherPath, string iconPath)
        {
            object shell = null;
            object shortcut = null;
            try
            {
                if (!File.Exists(shortcutPath)) return true;
                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null) return false;
                shell = Activator.CreateInstance(shellType);
                shortcut = shellType.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod,
                    null, shell, new object[] { shortcutPath });
                Type shortcutType = shortcut.GetType();
                object targetValue = shortcutType.InvokeMember("TargetPath", System.Reflection.BindingFlags.GetProperty,
                    null, shortcut, new object[0]);
                string target = Convert.ToString(targetValue);
                if (String.IsNullOrEmpty(target) ||
                    !String.Equals(Path.GetFullPath(target), Path.GetFullPath(launcherPath), StringComparison.OrdinalIgnoreCase))
                    return true;

                shortcutType.InvokeMember("IconLocation", System.Reflection.BindingFlags.SetProperty,
                    null, shortcut, new object[] { iconPath + ",0" });
                shortcutType.InvokeMember("Save", System.Reflection.BindingFlags.InvokeMethod,
                    null, shortcut, new object[0]);
                try { SHChangeNotify(0x00002000, 0x0005, shortcutPath, IntPtr.Zero); } catch { }
                return true;
            }
            catch { return false; }
            finally
            {
                try { if (shortcut != null && Marshal.IsComObject(shortcut)) Marshal.FinalReleaseComObject(shortcut); } catch { }
                try { if (shell != null && Marshal.IsComObject(shell)) Marshal.FinalReleaseComObject(shell); } catch { }
            }
        }

        private static bool MigrateApplicationShortcuts(string launcherPath, string iconPath)
        {
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string programs = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
            string oldMenu = Path.Combine(programs, "MSC Coop");
            string newMenu = Path.Combine(programs, "SummerLink");
            bool success = true;

            if (!MigrateShortcut(Path.Combine(desktop, "MSC Coop.lnk"),
                Path.Combine(desktop, "SummerLink.lnk"), launcherPath, iconPath, "SummerLink"))
                success = false;
            if (!MigrateShortcut(Path.Combine(oldMenu, "MSC Coop Launcher.lnk"),
                Path.Combine(newMenu, "SummerLink Launcher.lnk"), launcherPath, iconPath, "SummerLink Launcher"))
                success = false;

            // Remove only the old, now-empty application folder. Never recursively delete user content.
            try
            {
                if (Directory.Exists(oldMenu) && Directory.GetFileSystemEntries(oldMenu).Length == 0)
                    Directory.Delete(oldMenu, false);
            }
            catch { success = false; }

            return success;
        }

        private static bool MigrateShortcut(string legacyPath, string currentPath,
            string launcherPath, string iconPath, string description)
        {
            object shell = null;
            object shortcut = null;
            try
            {
                // Respect shortcuts the user intentionally deleted: migrate only when an old or new
                // SummerLink-owned shortcut is already present.
                if (!File.Exists(legacyPath) && !File.Exists(currentPath))
                    return true;

                Directory.CreateDirectory(Path.GetDirectoryName(currentPath));

                // Do not overwrite an unrelated shortcut that happens to use the new display name.
                if (File.Exists(currentPath) && !ShortcutTargetsLauncher(currentPath, launcherPath))
                    return false;

                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null) return false;
                shell = Activator.CreateInstance(shellType);
                shortcut = shellType.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod,
                    null, shell, new object[] { currentPath });
                Type shortcutType = shortcut.GetType();
                shortcutType.InvokeMember("TargetPath", System.Reflection.BindingFlags.SetProperty,
                    null, shortcut, new object[] { launcherPath });
                shortcutType.InvokeMember("WorkingDirectory", System.Reflection.BindingFlags.SetProperty,
                    null, shortcut, new object[] { Path.GetDirectoryName(launcherPath) });
                shortcutType.InvokeMember("Description", System.Reflection.BindingFlags.SetProperty,
                    null, shortcut, new object[] { description });
                shortcutType.InvokeMember("IconLocation", System.Reflection.BindingFlags.SetProperty,
                    null, shortcut, new object[] { iconPath + ",0" });
                shortcutType.InvokeMember("Save", System.Reflection.BindingFlags.InvokeMethod,
                    null, shortcut, new object[0]);

                // Delete the legacy shortcut only after the replacement has been saved successfully,
                // and only when it points to this exact SummerLink launcher.
                if (!String.Equals(currentPath, legacyPath, StringComparison.OrdinalIgnoreCase) &&
                    File.Exists(legacyPath) && ShortcutTargetsLauncher(legacyPath, launcherPath))
                    File.Delete(legacyPath);

                try { SHChangeNotify(0x00002000, 0x0005, currentPath, IntPtr.Zero); } catch { }
                if (!String.Equals(currentPath, legacyPath, StringComparison.OrdinalIgnoreCase))
                    try { SHChangeNotify(0x00002000, 0x0005, legacyPath, IntPtr.Zero); } catch { }
                return true;
            }
            catch { return false; }
            finally
            {
                try { if (shortcut != null && Marshal.IsComObject(shortcut)) Marshal.FinalReleaseComObject(shortcut); } catch { }
                try { if (shell != null && Marshal.IsComObject(shell)) Marshal.FinalReleaseComObject(shell); } catch { }
            }
        }

        private static bool ShortcutTargetsLauncher(string shortcutPath, string launcherPath)
        {
            object shell = null;
            object shortcut = null;
            try
            {
                if (!File.Exists(shortcutPath)) return false;
                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null) return false;
                shell = Activator.CreateInstance(shellType);
                shortcut = shellType.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod,
                    null, shell, new object[] { shortcutPath });
                object value = shortcut.GetType().InvokeMember("TargetPath",
                    System.Reflection.BindingFlags.GetProperty, null, shortcut, new object[0]);
                string target = Convert.ToString(value);
                return !String.IsNullOrEmpty(target) &&
                    String.Equals(Path.GetFullPath(target), Path.GetFullPath(launcherPath), StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
            finally
            {
                try { if (shortcut != null && Marshal.IsComObject(shortcut)) Marshal.FinalReleaseComObject(shortcut); } catch { }
                try { if (shell != null && Marshal.IsComObject(shell)) Marshal.FinalReleaseComObject(shell); } catch { }
            }
        }

        private static void CleanupObsoleteApplicationIcons(string appDirectory, string currentIconPath)
        {
            string currentFullPath;
            try { currentFullPath = Path.GetFullPath(currentIconPath); }
            catch { return; }

            string[] oldIcons;
            try { oldIcons = Directory.GetFiles(appDirectory, "SummerLink-icon-*.ico", SearchOption.TopDirectoryOnly); }
            catch { return; }

            for (int i = 0; i < oldIcons.Length; i++)
            {
                try
                {
                    if (!String.Equals(Path.GetFullPath(oldIcons[i]), currentFullPath, StringComparison.OrdinalIgnoreCase))
                        File.Delete(oldIcons[i]);
                }
                catch { }
            }

            // Remove abandoned temporary icon files left by an interrupted previous launch.
            string[] abandonedTemps;
            try { abandonedTemps = Directory.GetFiles(appDirectory, "SummerLink-icon-*.ico.new", SearchOption.TopDirectoryOnly); }
            catch { return; }
            for (int i = 0; i < abandonedTemps.Length; i++)
            {
                try { File.Delete(abandonedTemps[i]); } catch { }
            }
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern void SHChangeNotify(uint eventId, uint flags, string itemPath, IntPtr item);

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.Style |= 0x20000;       // WS_MINIMIZEBOX (taskbar minimize)
                cp.ClassStyle |= 0x20000;  // CS_DROPSHADOW
                return cp;
            }
        }

        public void ShowCreatePreview() { ShowCreateChoicePanel(true); }
        public void ShowModsPreview() { SwitchTab(2); RefreshModsList(); }
        public void Snapshot(string path)
        {
            Opacity = 1;
            Show();
            Application.DoEvents();
            using (Bitmap bmp = new Bitmap(W, H))
            {
                DrawToBitmap(bmp, new Rectangle(0, 0, W, H));
                bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
            }
            Close();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _fadeTimer.Start();
            CheckForSummerLinkUpdates();
        }

        private void BuildInterface()
        {
            string[] names = new string[] { T("JOGO", "GAME"), T("NOVIDADES", "NEWS"), "MODS" };
            int x = 214;
            for (int i = 0; i < names.Length; i++)
            {
                TabButton tab = new TabButton(names[i]);
                tab.Location = new Point(x, 44);
                int index = i;
                tab.Click += delegate { SwitchTab(index); };
                Controls.Add(tab);
                _tabs[i] = tab;
                x += tab.Width + 40;
            }

             _languageButton = new FlatButton(_english ? "PT-BR" : "EN", Theme.Blue, Theme.BlueHot, 12);
            _languageButton.SetBounds(W - 188, 14, 76, 28);
            _languageButton.Click += delegate { ToggleLanguage(); };
            Controls.Add(_languageButton);

            CaptionButton min = new CaptionButton(false);
            min.Location = new Point(W - 88, 0);
            min.Click += delegate { WindowState = FormWindowState.Minimized; };
            Controls.Add(min);

            CaptionButton close = new CaptionButton(true);
            close.Location = new Point(W - 44, 0);
            close.Click += delegate { Close(); };
            Controls.Add(close);

            BuildGamePage();
            BuildChangelogPage();
            BuildModsPage();
        }

        private void BuildGamePage()
        {
            CardPanel news = new CardPanel();
            news.Location = new Point(32, 122);
            news.Size = new Size(440, 458);
            news.FooterHeight = 0;
            news.FooterText = "MSC Coop";
            news.Content = delegate(Graphics g, Rectangle b)
            {
                Theme.DrawBanner(g, new Rectangle(4, 4, b.Width - 8, 236));
                Theme.Label(g, "SUMMERLINK", Theme.F(25, FontStyle.Bold),
                    new Rectangle(12, 248, b.Width - 24, 30), Color.White,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                Theme.Label(g, "MY SUMMER CAR MULTIPLAYER", Theme.F(13, FontStyle.Bold),
                    new Rectangle(12, 278, b.Width - 24, 20), Color.FromArgb(206, 216, 230),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                Theme.Label(g, T("Entre no My Summer Car com seu amigo usando uma sala compartilhada. Crie ou entre em uma partida pelo SummerLink.", "Play My Summer Car with a friend through a shared lobby. Create a lobby or join an existing session with SummerLink."),
                    Theme.F(16, FontStyle.Regular), new Rectangle(32, 304, b.Width - 64, 88),
                    Color.FromArgb(230, 234, 240), TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.WordBreak);
                Theme.Label(g, T("Use sempre o SummerLink Launcher para iniciar o jogo, criar uma sala ou entrar na partida.", "Always use the SummerLink Launcher to start the game, create a lobby, or join a session."),
                    Theme.F(14, FontStyle.Regular), new Rectangle(32, 404, b.Width - 64, 48),
                    Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.WordBreak);
            };
            Controls.Add(news);
            _pages[0].Add(news);

            CardPanel launch = new CardPanel();
            launch.Location = new Point(492, 122);
            launch.Size = new Size(516, 390);
            launch.FooterHeight = 0;
            launch.FooterText = "Multiplayer";
            launch.Content = delegate(Graphics g, Rectangle b)
            {
                Theme.Label(g, T("MY SUMMER CAR", "MY SUMMER CAR"), Theme.F(32, FontStyle.Bold),
                    new Rectangle(0, 20, b.Width, 46), Color.White,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                Theme.Label(g, _statusText, Theme.F(14, FontStyle.Bold),
                    new Rectangle(26, 68, b.Width - 52, 28), Theme.Gold,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                Theme.Label(g, T("Abra o jogo, crie uma sala para voce e um amigo ou entre com o codigo da sala.", "Open the game, create a lobby for you and a friend, or join with a lobby code."),
                    Theme.F(14, FontStyle.Regular), new Rectangle(34, 103, b.Width - 68, 42),
                    Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.WordBreak);
                if (_createChoicePanel == null || !_createChoicePanel.Visible) Theme.Label(g, T("CODIGO DA SALA", "LOBBY CODE"), Theme.F(12, FontStyle.Bold),
                    new Rectangle(30, 274, 250, 22), Theme.Muted,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            };
            Controls.Add(launch);
            _pages[0].Add(launch);
            _lobbyCard = launch;

            FlatButton play = new FlatButton(T("ABRIR JOGO", "PLAY GAME"), Theme.Blue, Theme.BlueHot, 19);
            play.SetBounds(30, 153, 456, 46);
            play.Click += delegate { LaunchGame(); RefreshStatus(); };
            launch.Controls.Add(play);

             _createButton = new FlatButton(T("CRIAR SALA", "CREATE LOBBY"), Theme.Play, Theme.PlayHot, 18);
            _createButton.SetBounds(30, 211, 210, 46);
            _createButton.Click += delegate { ShowCreateChoicePanel(!_createChoicePanel.Visible); };
            launch.Controls.Add(_createButton);

            _lobbyCodeInput = new TextBox();
            _lobbyCodeInput.SetBounds(252, 211, 150, 46);
            _lobbyCodeInput.MaxLength = 16;
            _lobbyCodeInput.TextAlign = HorizontalAlignment.Center;
            _lobbyCodeInput.BorderStyle = BorderStyle.FixedSingle;
            _lobbyCodeInput.BackColor = Color.FromArgb(14, 18, 25);
            _lobbyCodeInput.ForeColor = Theme.Text;
            _lobbyCodeInput.Font = new Font("Segoe UI", 16F, FontStyle.Bold, GraphicsUnit.Pixel);
            launch.Controls.Add(_lobbyCodeInput);

            _joinButton = new FlatButton(T("ENTRAR", "JOIN"), Theme.Orange, Theme.OrangeHot, 16);
            _joinButton.SetBounds(414, 211, 72, 46);
            _joinButton.Click += delegate { JoinSummerLinkLobby(); };
            launch.Controls.Add(_joinButton);

            _lobbyCodeValue = new Label();
            _lobbyCodeValue.SetBounds(30, 296, 338, 42);
            _lobbyCodeValue.Text = "--";
            _lobbyCodeValue.ForeColor = Theme.Gold;
            _lobbyCodeValue.BackColor = Color.Transparent;
            _lobbyCodeValue.Font = new Font("Segoe UI", 20F, FontStyle.Bold, GraphicsUnit.Pixel);
            _lobbyCodeValue.TextAlign = ContentAlignment.MiddleLeft;
            launch.Controls.Add(_lobbyCodeValue);

            FlatButton copy = new FlatButton(T("COPIAR", "COPY"), Theme.Blue, Theme.BlueHot, 14);
            _copyButton = new FlatButton(T("COPIAR", "COPY"), Theme.Blue, Theme.BlueHot, 14);
            _copyButton.SetBounds(382, 299, 104, 36);
            _copyButton.Click += delegate { CopyLobbyCode(); };
            launch.Controls.Add(_copyButton);

            _createChoicePanel = new CardPanel();
            _createChoicePanel.Location = new Point(18, 260);
            _createChoicePanel.Size = new Size(480, 130);
            _createChoicePanel.FooterHeight = 0;
            _createChoicePanel.Content = delegate(Graphics g, Rectangle b)
            {
                string heading = _confirmFreshWorld ? T("CONFIRMAR NOVO MUNDO", "CONFIRM NEW WORLD") : T("ESCOLHA COMO DESEJA JOGAR", "CHOOSE HOW TO PLAY");
                string detail = _confirmFreshWorld
                    ? T("O save atual do host sera arquivado antes de iniciar um mundo limpo.", "The host's current save will be archived before a clean world starts.")
                    : T("Novo mundo arquiva o save atual do host. Continuar preserva o progresso.", "New world archives the host current save. Continue keeps your progress.");
                Theme.Label(g, heading, Theme.F(14, FontStyle.Bold), new Rectangle(14, 8, b.Width - 28, 22), Color.White, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
                Theme.Label(g, detail, Theme.F(11, FontStyle.Regular), new Rectangle(14, 32, b.Width - 28, 28), Theme.Muted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
                Theme.Label(g, T("JOGADORES (incluindo host)", "PLAYERS (including host)"), Theme.F(11, FontStyle.Bold), new Rectangle(14, 62, 205, 22), Theme.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
                Theme.Label(g, "2–200", Theme.F(10, FontStyle.Regular), new Rectangle(322, 62, 70, 22), Theme.Muted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            };
            _lobbyPlayerCountInput = new NumericUpDown();
            _lobbyPlayerCountInput.SetBounds(224, 60, 88, 28);
            _lobbyPlayerCountInput.Minimum = 2;
            _lobbyPlayerCountInput.Maximum = 200;
            _lobbyPlayerCountInput.Value = 4;
            _lobbyPlayerCountInput.TextAlign = HorizontalAlignment.Center;
            _lobbyPlayerCountInput.BackColor = Color.FromArgb(14, 18, 25);
            _lobbyPlayerCountInput.ForeColor = Theme.Gold;
            _lobbyPlayerCountInput.Font = new Font("Segoe UI", 13F, FontStyle.Bold, GraphicsUnit.Pixel);
            _lobbyPlayerCountInput.BorderStyle = BorderStyle.FixedSingle;
            _createChoicePanel.Controls.Add(_lobbyPlayerCountInput);
            _createChoicePanel.Visible = false;
            _newWorldButton = new FlatButton(T("NOVO MUNDO", "NEW WORLD"), Theme.Danger, Theme.DangerHot, 13);
            _newWorldButton.SetBounds(14, 94, 218, 32);
            _newWorldButton.Click += delegate { _confirmFreshWorld = true; UpdateCreateChoicePanel(); };
            _createChoicePanel.Controls.Add(_newWorldButton);
            _continueWorldButton = new FlatButton(T("CONTINUAR MUNDO ATUAL", "CONTINUE CURRENT WORLD"), Theme.Play, Theme.PlayHot, 12);
            _continueWorldButton.SetBounds(244, 94, 218, 32);
            _continueWorldButton.Click += delegate { ShowCreateChoicePanel(false); QueueThenLaunch(BuildCreateSummerLinkLobbyCommand(false)); };
            _createChoicePanel.Controls.Add(_continueWorldButton);
            _confirmNewWorldButton = new FlatButton(T("CONFIRMAR E CRIAR", "CONFIRM & CREATE"), Theme.Danger, Theme.DangerHot, 13);
            _confirmNewWorldButton.SetBounds(14, 94, 218, 32);
            _confirmNewWorldButton.Visible = false;
            _confirmNewWorldButton.Click += delegate { ShowCreateChoicePanel(false); QueueThenLaunch(BuildCreateSummerLinkLobbyCommand(true)); };
            _createChoicePanel.Controls.Add(_confirmNewWorldButton);
            _backCreateButton = new FlatButton(T("VOLTAR", "BACK"), Theme.Blue, Theme.BlueHot, 13);
            _backCreateButton.SetBounds(244, 94, 218, 32);
            _backCreateButton.Visible = false;
            _backCreateButton.Click += delegate { _confirmFreshWorld = false; UpdateCreateChoicePanel(); };
            _createChoicePanel.Controls.Add(_backCreateButton);
            launch.Controls.Add(_createChoicePanel);

            CardPanel status = new CardPanel();
            status.Location = new Point(492, 518);
            status.Size = new Size(516, 68);
            status.Content = delegate(Graphics g, Rectangle b)
            {
                string[] caps = new string[] { "Steam", T("Jogo", "Game"), T("Sala", "Lobby"), "Multiplayer" };
                string code = String.IsNullOrEmpty(_lobbyCode) ? "--" : _lobbyCode;
                string[] vals = new string[] { _steamText, _gameText, code, _friendText };
                Color[] cols = new Color[] { _steamColor, _gameColor, Theme.Gold, _friendColor };
                for (int i = 0; i < caps.Length; i++)
                {
                    int y = 5 + i * 14;
                    Theme.Label(g, caps[i], Theme.F(11, FontStyle.Regular), new Rectangle(26, y, 100, 14),
                        Theme.Muted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
                    Theme.Label(g, vals[i], Theme.F(11, FontStyle.Bold), new Rectangle(140, y, b.Width - 166, 14),
                        cols[i], TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                }
            };
            Controls.Add(status);
            _pages[0].Add(status);
            _statusCard = status;
        }
        private void BuildModsPage()
        {
            CardPanel card = new CardPanel();
            card.Location = new Point(32, 122);
            card.Size = new Size(976, 458);
            card.FooterHeight = 0;
            card.Content = delegate(Graphics g, Rectangle b)
            {
                Theme.Label(g, T("GERENCIADOR DE MODS", "MOD MANAGER"), Theme.F(28, FontStyle.Bold),
                    new Rectangle(28, 18, 620, 38), Color.White, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
                Theme.Label(g, T("Instale, desative e organize mods locais. O jogo precisa estar fechado para alterar arquivos.", "Install, disable and organize local mods. The game must be closed before changing files."),
                    Theme.F(13, FontStyle.Regular), new Rectangle(30, 58, 900, 28), Theme.Muted,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
                Theme.Label(g, T("MODS INSTALADOS", "INSTALLED MODS"), Theme.F(12, FontStyle.Bold),
                    new Rectangle(30, 92, 560, 20), Theme.Gold, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
                Theme.Label(g, T("AÇÕES", "ACTIONS"), Theme.F(12, FontStyle.Bold),
                    new Rectangle(640, 92, 280, 20), Theme.Gold, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
                Theme.Label(g, T("Instale somente mods de fontes confiáveis. Dependências podem exigir instalação separada.", "Install mods only from trusted sources. Dependencies may require separate installation."),
                    Theme.F(11, FontStyle.Regular), new Rectangle(630, 382, 310, 48), Theme.Muted,
                    TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak);
            };
            Controls.Add(card);
            _pages[2].Add(card);

            _modsList = new ListBox();
            _modsList.SetBounds(30, 118, 570, 292);
            _modsList.BackColor = Color.FromArgb(13, 17, 24);
            _modsList.ForeColor = Theme.Text;
            _modsList.BorderStyle = BorderStyle.FixedSingle;
            _modsList.Font = new Font("Segoe UI", 12F, FontStyle.Regular, GraphicsUnit.Pixel);
            _modsList.IntegralHeight = false;
            _modsList.SelectedIndexChanged += delegate { UpdateModSelectionInfo(); };
            card.Controls.Add(_modsList);

            _modsInfo = new Label();
            _modsInfo.SetBounds(30, 416, 570, 28);
            _modsInfo.ForeColor = Theme.Muted;
            _modsInfo.BackColor = Color.Transparent;
            _modsInfo.Font = new Font("Segoe UI", 10F, FontStyle.Regular, GraphicsUnit.Pixel);
            _modsInfo.Text = T("Selecione um mod para ver as opções.", "Select a mod to see available actions.");
            card.Controls.Add(_modsInfo);

            FlatButton install = new FlatButton(T("INSTALAR MOD (.DLL)", "INSTALL MOD (.DLL)"), Theme.Play, Theme.PlayHot, 14);
            install.SetBounds(630, 122, 310, 42);
            install.Click += delegate { InstallModDll(); };
            card.Controls.Add(install);

            FlatButton toggle = new FlatButton(T("ATIVAR / DESATIVAR", "ENABLE / DISABLE"), Theme.Blue, Theme.BlueHot, 14);
            toggle.SetBounds(630, 174, 310, 42);
            toggle.Click += delegate { ToggleSelectedMod(); };
            card.Controls.Add(toggle);

            FlatButton remove = new FlatButton(T("REMOVER (FAZER BACKUP)", "REMOVE (BACK UP)"), Theme.Danger, Theme.DangerHot, 13);
            remove.SetBounds(630, 226, 310, 42);
            remove.Click += delegate { BackupSelectedMod(); };
            card.Controls.Add(remove);

            FlatButton folder = new FlatButton(T("ABRIR PASTA DE MODS", "OPEN MODS FOLDER"), Theme.Orange, Theme.OrangeHot, 14);
            folder.SetBounds(630, 278, 310, 42);
            folder.Click += delegate { OpenModsFolder(); };
            card.Controls.Add(folder);

            FlatButton refresh = new FlatButton(T("ATUALIZAR LISTA", "REFRESH LIST"), Theme.Blue, Theme.BlueHot, 14);
            refresh.SetBounds(630, 330, 310, 42);
            refresh.Click += delegate { RefreshModsList(); };
            card.Controls.Add(refresh);

            RefreshModsList();
        }
        private void BuildChangelogPage()
        {
            CardPanel card = new CardPanel();
            card.Location = new Point(32, 122);
            card.Size = new Size(976, 458);
            card.FooterHeight = 0;
            card.FooterText = "Changelog";
            card.Content = delegate(Graphics g, Rectangle b)
            {
                Theme.Label(g, T("NOVIDADES", "NEWS"), Theme.F(30, FontStyle.Bold), new Rectangle(32, 18, 600, 40),
                    Color.White, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            };
            Controls.Add(card);
            _pages[1].Add(card);

            RichTextBox text = new RichTextBox();
            text.ReadOnly = true;
            text.BorderStyle = BorderStyle.None;
            text.ScrollBars = RichTextBoxScrollBars.Vertical;
            text.DetectUrls = false;
            text.BackColor = Theme.Card;
            text.ForeColor = Color.FromArgb(214, 219, 226);
            text.Font = new Font("Segoe UI", 14F, FontStyle.Regular, GraphicsUnit.Pixel);
            text.SetBounds(34, 76, 906, 360);
            text.Margin = new Padding(0);
            _changelogText = text;
            SetReleaseNotes(SelectReleaseNotes(_lastReleaseBody));
            card.Controls.Add(text);
        }

        private void CheckForSummerLinkUpdates()
        {
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;
                    HttpWebRequest request = (HttpWebRequest)WebRequest.Create("https://api.github.com/repos/blaackwood/SummerLink/releases/latest");
                    request.UserAgent = "SummerLink-Launcher";
                    request.Timeout = 15000;
                    string json;
                    using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
                    using (StreamReader reader = new StreamReader(response.GetResponseStream()))
                        json = reader.ReadToEnd();
                    JavaScriptSerializer serializer = new JavaScriptSerializer();
                    Dictionary<string, object> release = serializer.Deserialize<Dictionary<string, object>>(json);
                    string tag = Convert.ToString(release["tag_name"]).Trim();
                    string releaseBody = release.ContainsKey("body") ? Convert.ToString(release["body"]) : String.Empty;
                    _lastReleaseBody = releaseBody;
                    if (!String.IsNullOrWhiteSpace(releaseBody))
                    {
                        string notes = SelectReleaseNotes(releaseBody);
                        try { BeginInvoke((MethodInvoker)delegate { if (!IsDisposed && _changelogText != null) SetReleaseNotes(notes); }); } catch { }
                    }
                    string remoteVersion = tag.TrimStart('v', 'V');
                    Version latest, current;
                    if (!System.Version.TryParse(remoteVersion, out latest) || !System.Version.TryParse(Version.Split('-')[0], out current) || latest <= current)
                        return;
                    IEnumerable assets = release["assets"] as IEnumerable;
                    string download = null;
                    if (assets != null)
                    {
                        foreach (object assetItem in assets)
                        {
                            Dictionary<string, object> asset = assetItem as Dictionary<string, object>;
                            if (asset != null && String.Equals(Convert.ToString(asset["name"]), "SummerLink-update.zip", StringComparison.OrdinalIgnoreCase))
                                download = Convert.ToString(asset["browser_download_url"]);
                        }
                    }
                    if (String.IsNullOrEmpty(download)) return;
                    BeginInvoke((MethodInvoker)delegate
                    {
                        if (IsDisposed || IsProcessRunning("mysummercar")) return;
                        DialogResult answer = MessageBox.Show(this,
                            T("Uma nova versao do SummerLink (" + tag + ") esta disponivel." + Environment.NewLine + "Deseja baixar e instalar agora? O jogo precisa estar fechado.",
                              "A new SummerLink version (" + tag + ") is available." + Environment.NewLine + "Download and install it now? The game must be closed."),
                            T("Atualizacao do SummerLink", "SummerLink update"), MessageBoxButtons.YesNo, MessageBoxIcon.Information);
                        if (answer != DialogResult.Yes) return;
                        System.Threading.ThreadPool.QueueUserWorkItem(delegate
                        {
                            try
                            {
                                string helper = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "SummerLinkUpdater.exe");
                                if (!File.Exists(helper)) throw new FileNotFoundException("Auxiliar de atualizacao ausente. Reinstale o SummerLink usando o instalador mais recente.", helper);
                                string zip = Path.Combine(Path.GetTempPath(), "SummerLink-update-" + Guid.NewGuid().ToString("N") + ".zip");
                                using (WebClient client = new WebClient())
                                {
                                    client.Headers.Add("User-Agent", "SummerLink-Launcher");
                                    client.DownloadFile(download, zip);
                                }
                                string game = _summerLinkRuntimeBootstrap.GameDirectory;
                                if (String.IsNullOrEmpty(game) || !Directory.Exists(game))
                                    throw new InvalidOperationException("Nao foi possivel localizar a pasta do My Summer Car.");
                                ProcessStartInfo start = new ProcessStartInfo();
                                start.FileName = helper;
                                start.Arguments = "--apply " + Quote(zip) + " " + Quote(game) + " " +
                                    Quote(Application.ExecutablePath) + " " + Process.GetCurrentProcess().Id.ToString();
                                start.UseShellExecute = true;
                                start.Verb = "runas";
                                Process.Start(start);
                                BeginInvoke((MethodInvoker)delegate { Close(); });
                            }
                            catch (Exception ex)
                            {
                                try { BeginInvoke((MethodInvoker)delegate {
                                    if (!IsDisposed) MessageBox.Show(this, "Nao foi possivel atualizar o SummerLink:" + Environment.NewLine + ex.Message,
                                        "Atualizacao", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                                }); } catch { }
                            }
                        });
                    });
                }
                catch (WebException ex)
                {
                    System.Diagnostics.Debug.WriteLine("SummerLink update check: " + ex.Message);
                }
                catch (Exception ex) { System.Diagnostics.Debug.WriteLine("SummerLink update check: " + ex.Message); }
            });
        }

        private static string Quote(string value) { return "\"" + (value ?? String.Empty).Replace("\"", "\\\"") + "\""; }
        private string ReadChangelog()
        {
            string[] candidates = new string[] {
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Changelog.txt"),
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Path.Combine("..", Path.Combine("..", Path.Combine("Docs", "Changelog.txt")))) };
            for (int i = 0; i < candidates.Length; i++)
            {
                try
                {
                    if (File.Exists(candidates[i]))
                        return File.ReadAllText(candidates[i]).Replace("\r\n", "\n").Replace("\n", "\r\n");
                }
                catch { }
            }
            return "MSC Coop - vers\u00e3o de desenvolvimento " + Version + "\r\n\r\n" +
                   "Nenhum Changelog.txt foi encontrado.\r\n" +
                   "Crie um arquivo chamado Changelog.txt na mesma pasta deste launcher\r\n" +
                   "e o conte\u00fado dele aparecer\u00e1 aqui.";
        }

        private void LayoutTabs()
        {
            int x = 214;
            for (int i = 0; i < _tabs.Length; i++)
            {
                if (_tabs[i] == null) continue;
                _tabs[i].Location = new Point(x, 44);
                x += _tabs[i].Width + 40;
            }
        }
        private void SwitchTab(int index)
        {
            for (int i = 0; i < _pages.Length; i++)
            {
                bool on = i == index;
                _tabs[i].Active = on;
                for (int k = 0; k < _pages[i].Count; k++) _pages[i][k].Visible = on;
            }
        }

        // ---------- painting ----------

                private Bitmap BuildBackdrop()
        {
            if (Assets.Hero != null)
            {
                using (Bitmap small = new Bitmap(W / 4, H / 4))
                {
                    using (Graphics sg = Graphics.FromImage(small))
                    {
                        Theme.DrawCover(sg, Assets.Hero, new Rectangle(0, 0, W / 4, H / 4), 0.62f);
                    }
                    Bitmap res = new Bitmap(W, H);
                    using (Graphics rg = Graphics.FromImage(res))
                    {
                        rg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        rg.PixelOffsetMode = PixelOffsetMode.Half;
                        rg.DrawImage(small, new Rectangle(0, 0, W, H));
                    }
                    return res;
                }
            }
            // Render the scene small, shrink it again and stretch it back up: a cheap blur.
            using (Bitmap scene = new Bitmap(440, 262))
            {
                using (Graphics g = Graphics.FromImage(scene))
                {
                    Theme.DrawBanner(g, new Rectangle(0, 0, 440, 262));
                }
                using (Bitmap tiny = new Bitmap(36, 22))
                {
                    using (Graphics g = Graphics.FromImage(tiny))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.DrawImage(scene, new Rectangle(0, 0, 36, 22));
                    }
                    Bitmap result = new Bitmap(W, H);
                    using (Graphics g = Graphics.FromImage(result))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = PixelOffsetMode.Half;
                        g.DrawImage(tiny, new Rectangle(0, 0, W, H));
                    }
                    return result;
                }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle rc = new Rectangle(0, 0, W, H);

            if (_backdrop == null) _backdrop = BuildBackdrop();
            g.DrawImageUnscaled(_backdrop, 0, 0);

            using (LinearGradientBrush shade = new LinearGradientBrush(rc, Color.FromArgb(70, 8, 12, 20), Color.FromArgb(115, 6, 8, 13), 90f))
            {
                g.FillRectangle(shade, rc);
            }

            // header
            using (SolidBrush b = new SolidBrush(Color.FromArgb(214, 8, 10, 15)))
            {
                g.FillRectangle(b, 0, 0, W, HeaderH);
            }
            Rectangle accent = new Rectangle(0, HeaderH - 3, W, 3);
            using (LinearGradientBrush ab = new LinearGradientBrush(accent, Theme.Gold, Theme.Orange, 0f))
            {
                g.FillRectangle(ab, accent);
            }

            // logo
            if (Assets.Logo != null)
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(Assets.Logo, new Rectangle(16, 4, 172, 97));
            }
            else
            {            Rectangle lg = new Rectangle(28, 16, 76, 76);
            using (LinearGradientBrush b = new LinearGradientBrush(lg, Color.FromArgb(255, 200, 64), Theme.Orange, 60f))
            {
                g.FillEllipse(b, lg);
            }
            Rectangle inner = new Rectangle(lg.X + 7, lg.Y + 7, lg.Width - 14, lg.Height - 14);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(18, 32, 52)))
            {
                g.FillEllipse(b, inner);
            }
            using (Pen p = new Pen(Theme.Blue, 3f))
            {
                g.DrawEllipse(p, inner);
            }
            Theme.Label(g, "MSC", Theme.F(26, FontStyle.Bold | FontStyle.Italic), new Rectangle(lg.X, lg.Y + 12, lg.Width, 34),
                Color.FromArgb(124, 214, 70), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            Theme.Label(g, "COOP", Theme.F(13, FontStyle.Bold), new Rectangle(lg.X, lg.Y + 44, lg.Width, 18),
                Theme.OrangeHot, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

            }

            // build tag (top right, under the window buttons)
            Theme.Label(g, T("SUMMERLINK BETA  ", "SUMMERLINK BETA  ") + Version, Theme.F(13, FontStyle.Bold), new Rectangle(W - 360, 58, 328, 22),
                Theme.Gold, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);

            // footer
            Theme.Label(g, T("MSC Coop e um projeto independente.", "An independent multiplayer project."), Theme.F(13, FontStyle.Regular), new Rectangle(36, H - 33, 500, 24),
                Color.FromArgb(158, 166, 178), TextFormatFlags.Left | TextFormatFlags.VerticalCenter);

            using (Pen p = new Pen(Color.FromArgb(48, 58, 72), 1f))
            {
                g.DrawRectangle(p, 0, 0, W - 1, H - 1);
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && e.Y < HeaderH)
            {
                Native.ReleaseCapture();
                Native.SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero); // WM_NCLBUTTONDOWN, HTCAPTION
            }
        }

        // ---------- launcher logic (same behaviour as the original launcher) ----------

        private string BuildCreateSummerLinkLobbyCommand(bool newWorld)
        {
            int playerLimit = _lobbyPlayerCountInput != null
                ? Decimal.ToInt32(_lobbyPlayerCountInput.Value)
                : 4;
            string command = newWorld ? "CREATE_SUMMERLINK_LOBBY_NEW" : "CREATE_SUMMERLINK_LOBBY";
            return command + "|" + playerLimit.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        private void QueueThenLaunch(string command)
        {
            QueueCommand(command);
            if (IsProcessRunning("mysummercar"))
                SetTransientStatus("Comando enviado ao My Summer Car. Aguardando resposta...");
            else
                LaunchGame();
            RefreshStatus();
        }

        private string ReadLanguage()
        {
            try { if (File.Exists(_languagePath)) return File.ReadAllText(_languagePath).Trim(); } catch { }
            return "en";
        }

        private string T(string portuguese, string english)
        {
            return _english ? english : portuguese;
        }

        private void ToggleLanguage()
        {
            _english = !_english;
            try { File.WriteAllText(_languagePath, _english ? "en" : "pt-BR", new UTF8Encoding(false)); } catch { }
            if (_languageButton != null) _languageButton.Text = _english ? "PT-BR" : "EN";
            if (_tabs[0] != null) _tabs[0].SetCaption(T("JOGO", "GAME"));
            if (_tabs[1] != null) _tabs[1].SetCaption(T("NOVIDADES", "NEWS"));
            if (_tabs[2] != null) _tabs[2].SetCaption("MODS");
            LayoutTabs();
            TranslateControlTree(this);
            if (_createChoicePanel != null) _createChoicePanel.Invalidate();
            if (_changelogText != null && !String.IsNullOrWhiteSpace(_lastReleaseBody))
                SetReleaseNotes(SelectReleaseNotes(_lastReleaseBody));
            RefreshModsList();
            Invalidate(true);
        }

        private void TranslateControlTree(Control parent)
        {
            for (int i = 0; i < parent.Controls.Count; i++)
            {
                Control c = parent.Controls[i];
                string pt = c.Text;
                if (pt == "ABRIR JOGO" || pt == "PLAY GAME") c.Text = T("ABRIR JOGO", "PLAY GAME");
                else if (c == _createButton) c.Text = _createChoicePanel != null && _createChoicePanel.Visible ? T("CANCELAR", "CANCEL") : T("CRIAR SALA", "CREATE LOBBY");
                else if (pt == "CRIAR SALA" || pt == "CREATE LOBBY") c.Text = T("CRIAR SALA", "CREATE LOBBY");
                else if (pt == "ENTRAR" || pt == "JOIN") c.Text = T("ENTRAR", "JOIN");
                else if (pt == "COPIAR" || pt == "COPY") c.Text = T("COPIAR", "COPY");
                else if (pt == "NOVO MUNDO" || pt == "NEW WORLD") c.Text = T("NOVO MUNDO", "NEW WORLD");
                else if (pt == "CONTINUAR MUNDO ATUAL" || pt == "CONTINUE CURRENT WORLD") c.Text = T("CONTINUAR MUNDO ATUAL", "CONTINUE CURRENT WORLD");
                else if (pt == "CONFIRMAR E CRIAR" || pt == "CONFIRM & CREATE") c.Text = T("CONFIRMAR E CRIAR", "CONFIRM & CREATE");
                else if (pt == "VOLTAR" || pt == "BACK") c.Text = T("VOLTAR", "BACK");
                else if (pt == "INSTALAR MOD (.DLL)" || pt == "INSTALL MOD (.DLL)") c.Text = T("INSTALAR MOD (.DLL)", "INSTALL MOD (.DLL)");
                else if (pt == "ATIVAR / DESATIVAR" || pt == "ENABLE / DISABLE") c.Text = T("ATIVAR / DESATIVAR", "ENABLE / DISABLE");
                else if (pt == "REMOVER (FAZER BACKUP)" || pt == "REMOVE (BACK UP)") c.Text = T("REMOVER (FAZER BACKUP)", "REMOVE (BACK UP)");
                else if (pt == "ABRIR PASTA DE MODS" || pt == "OPEN MODS FOLDER") c.Text = T("ABRIR PASTA DE MODS", "OPEN MODS FOLDER");
                else if (pt == "ATUALIZAR LISTA" || pt == "REFRESH LIST") c.Text = T("ATUALIZAR LISTA", "REFRESH LIST");
                TranslateControlTree(c);
            }
        }

        private string _lastReleaseBody = String.Empty;
        private void SetReleaseNotes(string notes)
        {
            if (_changelogText == null) return;
            _changelogText.SuspendLayout();
            _changelogText.Clear();
            string[] lines = (notes ?? String.Empty).Replace("\r\n", "\n").Replace("\r", "\n").Split('\n');
            bool titleWritten = false;
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0) { _changelogText.AppendText("\n"); continue; }
                if (!titleWritten)
                {
                    while (line.StartsWith("#")) line = line.Substring(1).Trim();
                    _changelogText.SelectionFont = new Font("Segoe UI", 19F, FontStyle.Bold, GraphicsUnit.Pixel);
                    _changelogText.SelectionColor = Theme.Gold;
                    _changelogText.AppendText(line + "\n");
                    titleWritten = true;
                }
                else if (line.StartsWith("- ") || line.StartsWith("* "))
                {
                    _changelogText.SelectionIndent = 18;
                    _changelogText.SelectionHangingIndent = 12;
                    _changelogText.SelectionFont = new Font("Segoe UI", 13F, FontStyle.Regular, GraphicsUnit.Pixel);
                    _changelogText.SelectionColor = Color.FromArgb(224, 229, 237);
                    _changelogText.AppendText("•  " + line.Substring(2).Trim() + "\n");
                    _changelogText.SelectionIndent = 0;
                    _changelogText.SelectionHangingIndent = 0;
                }
                else if (line.StartsWith("Note:", StringComparison.OrdinalIgnoreCase) ||
                         line.StartsWith("Observação:", StringComparison.OrdinalIgnoreCase) ||
                         line.StartsWith("Observacao:", StringComparison.OrdinalIgnoreCase))
                {
                    _changelogText.SelectionFont = new Font("Segoe UI", 13F, FontStyle.Bold, GraphicsUnit.Pixel);
                    _changelogText.SelectionColor = Theme.Gold;
                    _changelogText.AppendText(line + "\n");
                }
                else if (line.StartsWith("This is a beta", StringComparison.OrdinalIgnoreCase) ||
                         line.StartsWith("Esta é uma versão beta", StringComparison.OrdinalIgnoreCase) ||
                         line.StartsWith("Esta e uma versao beta", StringComparison.OrdinalIgnoreCase))
                {
                    _changelogText.SelectionFont = new Font("Segoe UI", 12F, FontStyle.Italic, GraphicsUnit.Pixel);
                    _changelogText.SelectionColor = Theme.Muted;
                    _changelogText.AppendText(line + "\n");
                }
                else
                {
                    _changelogText.SelectionFont = new Font("Segoe UI", 13F, FontStyle.Regular, GraphicsUnit.Pixel);
                    _changelogText.SelectionColor = Color.FromArgb(214, 219, 226);
                    _changelogText.AppendText(line + "\n");
                }
            }
            _changelogText.SelectionStart = 0;
            _changelogText.SelectionLength = 0;
            _changelogText.ResumeLayout();
        }
        private string SelectReleaseNotes(string body)
        {
            if (String.IsNullOrWhiteSpace(body)) body = ReadChangelog();
            string begin = _english ? "[EN]" : "[PT-BR]";
            string end = _english ? "[/EN]" : "[/PT-BR]";
            int a = body.IndexOf(begin, StringComparison.OrdinalIgnoreCase);
            int b = a >= 0 ? body.IndexOf(end, a + begin.Length, StringComparison.OrdinalIgnoreCase) : -1;
            if (a >= 0 && b > a) return body.Substring(a + begin.Length, b - a - begin.Length).Trim();
            return body.Trim();
        }

        private void ShowCreateChoicePanel(bool show)
        {
            _confirmFreshWorld = false;
            if (_createChoicePanel != null) _createChoicePanel.Visible = show;
            if (_lobbyCodeInput != null) _lobbyCodeInput.Visible = !show;
            if (_lobbyCodeValue != null) _lobbyCodeValue.Visible = !show;
            if (_copyButton != null) _copyButton.Visible = !show;
            if (_joinButton != null) _joinButton.Visible = !show;
            if (_createButton != null) _createButton.Text = show ? T("CANCELAR", "CANCEL") : T("CRIAR SALA", "CREATE LOBBY");
            if (_createChoicePanel != null) UpdateCreateChoicePanel();
            if (show) SetTransientStatus(T("Escolha como deseja iniciar a sala.", "Choose how to start your lobby."));
        }

        private void UpdateCreateChoicePanel()
        {
            if (_newWorldButton == null) return;
            _newWorldButton.Visible = !_confirmFreshWorld;
            _continueWorldButton.Visible = !_confirmFreshWorld;
            _confirmNewWorldButton.Visible = _confirmFreshWorld;
            _backCreateButton.Visible = _confirmFreshWorld;
            _createChoicePanel.Invalidate();
        }
        private string GetModsDirectory()
        {
            string game = _summerLinkRuntimeBootstrap.GameDirectory;
            if (String.IsNullOrEmpty(game)) return null;
            return Path.Combine(game, "Mods");
        }

        private bool EnsureGameClosedForModChanges()
        {
            if (!IsProcessRunning("mysummercar")) return true;
            MessageBox.Show(this,
                T("Feche o My Summer Car antes de instalar, desativar ou remover mods.", "Close My Summer Car before installing, disabling, or removing mods."),
                T("Jogo em execução", "Game is running"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            return false;
        }

        private void RefreshModsList()
        {
            if (_modsList == null) return;
            _modsList.BeginUpdate();
            _modsList.Items.Clear();
            _modPaths.Clear();
            string folder = GetModsDirectory();
            if (String.IsNullOrEmpty(folder) || !Directory.Exists(folder))
            {
                if (_modsInfo != null) _modsInfo.Text = T("Pasta Mods não encontrada. Faça a instalação inicial primeiro.", "Mods folder not found. Run the initial setup first.");
                _modsList.EndUpdate();
                return;
            }
            try
            {
                AddModFiles(Directory.GetFiles(folder, "*.dll", SearchOption.TopDirectoryOnly), false);
                AddModFiles(Directory.GetFiles(folder, "*.dll.disabled", SearchOption.TopDirectoryOnly), true);
                if (_modsList.Items.Count == 0)
                {
                    _modsList.Items.Add(T("Nenhum mod externo encontrado.", "No external mods found."));
                    if (_modsInfo != null) _modsInfo.Text = T("Use INSTALAR MOD para adicionar um arquivo DLL confiável.", "Use INSTALL MOD to add a trusted DLL file.");
                }
                else if (_modsInfo != null)
                    _modsInfo.Text = T("Mods externos encontrados: ", "External mods found: ") + _modsList.Items.Count.ToString();
            }
            catch (Exception ex)
            {
                if (_modsInfo != null) _modsInfo.Text = T("Falha ao ler a pasta Mods: ", "Could not read Mods folder: ") + ex.Message;
            }
            _modsList.EndUpdate();
            UpdateModSelectionInfo();
        }

        private void AddModFiles(string[] files, bool disabled)
        {
            for (int i = 0; i < files.Length; i++)
            {
                string name = Path.GetFileName(files[i]);
                if (String.Equals(name, "MscCoop.dll", StringComparison.OrdinalIgnoreCase) ||
                    String.Equals(name, "MscCoop.Protocol.dll", StringComparison.OrdinalIgnoreCase))
                    continue;
                string label = disabled ? name + "  [" + T("DESATIVADO", "DISABLED") + "]" : name;
                _modPaths[label] = files[i];
                _modsList.Items.Add(label);
            }
        }

        private string GetSelectedModPath()
        {
            if (_modsList == null || _modsList.SelectedItem == null) return null;
            string label = Convert.ToString(_modsList.SelectedItem);
            string path;
            return _modPaths.TryGetValue(label, out path) ? path : null;
        }

        private void UpdateModSelectionInfo()
        {
            if (_modsInfo == null) return;
            string path = GetSelectedModPath();
            if (String.IsNullOrEmpty(path)) return;
            FileInfo info = new FileInfo(path);
            _modsInfo.Text = Path.GetFileName(path) + "  |  " + (info.Length / 1024L).ToString() + " KB";
        }

        private static bool IsProtectedModName(string name)
        {
            string[] protectedNames = new string[] {
                "MscCoop.dll", "MscCoop.Protocol.dll", "MSCLoader.dll",
                "MSCLoader.Preloader.dll", "WreckMP.dll", "WreckMP.Preloader.dll"
            };
            for (int i = 0; i < protectedNames.Length; i++)
                if (String.Equals(name, protectedNames[i], StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private void InstallModDll()
        {
            if (!EnsureGameClosedForModChanges()) return;
            string folder = GetModsDirectory();
            if (String.IsNullOrEmpty(folder) || !Directory.Exists(folder))
            {
                MessageBox.Show(this, T("A pasta Mods não foi encontrada. Execute o instalador do SummerLink primeiro.", "The Mods folder was not found. Run the SummerLink setup first."),
                    "SummerLink", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Title = T("Selecione o arquivo DLL do mod", "Select the mod DLL file");
                dialog.Filter = "Mod DLL (*.dll)|*.dll";
                dialog.Multiselect = false;
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                string name = Path.GetFileName(dialog.FileName);
                if (IsProtectedModName(name))
                {
                    MessageBox.Show(this, T("Esse arquivo pertence ao SummerLink ou a um componente essencial e não pode ser substituído por esta tela.", "This file belongs to SummerLink or an essential component and cannot be replaced here."),
                        "SummerLink", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                DialogResult trust = MessageBox.Show(this,
                    T("Mods são códigos de terceiros. Instale apenas arquivos DLL de autores ou fontes em que você confia. Deseja continuar?", "Mods are third-party code. Only install DLL files from authors or sources you trust. Continue?"),
                    T("Aviso de segurança", "Security warning"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                if (trust != DialogResult.Yes) return;
                string target = Path.Combine(folder, name);
                try
                {
                    if (File.Exists(target))
                    {
                        DialogResult overwrite = MessageBox.Show(this,
                            T("Já existe um arquivo com esse nome. Deseja substituir? O anterior será guardado em backup.", "A file with this name already exists. Replace it? The previous file will be backed up."),
                            T("Substituir mod", "Replace mod"), MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                        if (overwrite != DialogResult.Yes) return;
                        BackupModFile(target);
                    }
                    File.Copy(dialog.FileName, target, true);
                    RefreshModsList();
                    MessageBox.Show(this, T("Mod instalado. Confira as dependências e a compatibilidade com a versão do jogo.", "Mod installed. Check its dependencies and compatibility with your game version."),
                        "SummerLink", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, T("Não foi possível instalar o mod: ", "Could not install mod: ") + ex.Message,
                        "SummerLink", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void ToggleSelectedMod()
        {
            if (!EnsureGameClosedForModChanges()) return;
            string path = GetSelectedModPath();
            if (String.IsNullOrEmpty(path)) return;
            try
            {
                string target = path.EndsWith(".dll.disabled", StringComparison.OrdinalIgnoreCase)
                    ? path.Substring(0, path.Length - ".disabled".Length)
                    : path + ".disabled";
                if (File.Exists(target)) throw new IOException(T("Já existe um arquivo no destino.", "A file already exists at the destination."));
                File.Move(path, target);
                RefreshModsList();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, T("Não foi possível alterar o mod: ", "Could not change mod: ") + ex.Message,
                    "SummerLink", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void BackupModFile(string path)
        {
            string backupRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                Path.Combine("MSC-Coop", Path.Combine("ModBackups", DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"))));
            Directory.CreateDirectory(backupRoot);
            string destination = Path.Combine(backupRoot, Path.GetFileName(path));
            int suffix = 1;
            while (File.Exists(destination))
            {
                destination = Path.Combine(backupRoot, Path.GetFileNameWithoutExtension(path) + "-" + suffix.ToString() + Path.GetExtension(path));
                suffix++;
            }
            File.Move(path, destination);
        }

        private void BackupSelectedMod()
        {
            if (!EnsureGameClosedForModChanges()) return;
            string path = GetSelectedModPath();
            if (String.IsNullOrEmpty(path)) return;
            DialogResult answer = MessageBox.Show(this,
                T("O arquivo DLL será movido para um backup em AppData. Os arquivos de configuração e dependências não serão apagados. Continuar?", "The DLL will be moved to an AppData backup. Configuration files and dependencies will not be deleted. Continue?"),
                T("Remover mod", "Remove mod"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (answer != DialogResult.Yes) return;
            try { BackupModFile(path); RefreshModsList(); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "SummerLink", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        }

        private void OpenModsFolder()
        {
            string folder = GetModsDirectory();
            if (String.IsNullOrEmpty(folder) || !Directory.Exists(folder))
            {
                MessageBox.Show(this, T("A pasta Mods não foi encontrada.", "Mods folder was not found."),
                    "SummerLink", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            Process.Start("explorer.exe", "\"" + folder + "\"");
        }
        private void JoinSummerLinkLobby()
        {
            string code = (_lobbyCodeInput != null ? _lobbyCodeInput.Text : String.Empty).Trim();
            if (code.Length < 4 || code.Length > 16)
            {
                MessageBox.Show(this, "Digite o codigo da sala exatamente como foi enviado (4 a 16 caracteres).",
                    "MSC Coop Launcher", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            QueueThenLaunch("JOIN_SUMMERLINK|" + code);
        }

        private void CopyLobbyCode()
        {
            if (String.IsNullOrEmpty(_lobbyCode) || _lobbyCode.Length < 4)
            {
                SetTransientStatus("O codigo da sala ainda nao foi recebido.");
                return;
            }
            try
            {
                Clipboard.SetText(_lobbyCode);
                SetTransientStatus("Codigo da sala copiado. Envie-o ao seu amigo.");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Nao foi possivel copiar o codigo:" + Environment.NewLine + ex.Message,
                    "MSC Coop Launcher", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
        private void QueueCommand(string command)
        {
            try
            {
                Directory.CreateDirectory(_inbox);
                string name = DateTime.UtcNow.Ticks.ToString() + "_" + Guid.NewGuid().ToString("N") + ".cmd";
                string target = Path.Combine(_inbox, name);
                string temp = target + ".tmp";
                File.WriteAllText(temp, command, new UTF8Encoding(false));
                File.Move(temp, target);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "N\u00e3o foi poss\u00edvel enviar o comando ao jogo:\r\n" + ex.Message,
                    "MSC Coop Launcher", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void LaunchGame()
        {
            if (IsProcessRunning("mysummercar"))
            {
                SetTransientStatus("My Summer Car ja esta aberto. Feche-o para iniciar uma nova sessao por este launcher.");
                return;
            }

            try
            {
                string issue = _summerLinkRuntimeBootstrap.ValidateInstall();
                if (issue != null)
                {
                    MessageBox.Show(this,
                        issue + "\r\n\r\nDepois da instalacao inicial, use somente o MSC Coop Launcher para abrir o jogo.",
                        "MSC Coop Launcher", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    SetTransientStatus("SummerLink: componente de multiplayer ausente ou incompleto.");
                    return;
                }

                _summerLinkRuntimeBootstrap.Prepare();

                string flagDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MSC-Coop");
                Directory.CreateDirectory(flagDir);
                string flagPath = Path.Combine(flagDir, "launch.flag");
                File.WriteAllText(flagPath, DateTime.UtcNow.ToString("o"), new UTF8Encoding(false));

                ProcessStartInfo start = new ProcessStartInfo();
                // Same Steam entry point used by the WreckMP launcher's Play button.
                start.FileName = "steam://rungameid/516750/";
                start.UseShellExecute = true;
                Process.Start(start);

                _launchPrepared = true;
                _gameSeenRunning = false;
                _launchStartedAt = DateTime.UtcNow;
                SetTransientStatus("Preparando o SummerLink e abrindo My Summer Car...");
            }
            catch (Exception ex)
            {
                try
                {
                    string flagPath = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        Path.Combine("MSC-Coop", "launch.flag"));
                    if (File.Exists(flagPath)) File.Delete(flagPath);
                }
                catch { }
                _summerLinkRuntimeBootstrap.RestoreDoorstop();
                MessageBox.Show(this,
                    "Nao foi possivel iniciar o SummerLink pelo SummerLink Launcher.\r\n\r\n" + ex.Message,
                    "MSC Coop Launcher", MessageBoxButtons.OK, MessageBoxIcon.Error);
                SetTransientStatus("Falha ao iniciar o multiplayer.");
            }
        }
        private static bool IsProcessRunning(string name)
        {
            try
            {
                Process[] processes = Process.GetProcessesByName(name);
                bool running = processes != null && processes.Length > 0;
                if (processes != null)
                {
                    for (int i = 0; i < processes.Length; i++) processes[i].Dispose();
                }
                return running;
            }
            catch { return false; }
        }

        private void JoinById(string rawId)
        {
            ulong value;
            if (!UInt64.TryParse((rawId ?? String.Empty).Trim(), out value) || value == 0)
            {
                MessageBox.Show(this, "Digite um ID de lobby da Steam v\u00e1lido.", "MSC Coop Launcher",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            QueueThenLaunch("JOIN_LOBBY|" + value.ToString());
        }

        private void RefreshStatus()
        {
            Dictionary<string, string> values = ReadIni(_statusPath);
            string modVersion = Get(values, "version", String.Empty);
            bool statusCurrent = modVersion.StartsWith("0.2.16", StringComparison.Ordinal);
            string latestLobbyCode = statusCurrent ? Get(values, "lobby_id", String.Empty) : String.Empty;
            if (!String.Equals(_lobbyCode, latestLobbyCode, StringComparison.Ordinal))
            {
                _lobbyCode = latestLobbyCode;
                if (_lobbyCodeValue != null)
                    _lobbyCodeValue.Text = String.IsNullOrEmpty(_lobbyCode) ? "--" : _lobbyCode;
                if (_statusCard != null) _statusCard.Invalidate();
            }
            bool gameRunning = IsProcessRunning("mysummercar");
            MonitorSummerLinkRuntimeLaunch(gameRunning);
            bool steamRunning = IsProcessRunning("steam");

            string status = statusCurrent ? Get(values, "status",
                gameRunning ? "My Summer Car iniciado; aguardando a sessão SummerLink..." :
                "SummerLink pronto. Inicie por este launcher.") :
                (gameRunning ? "My Summer Car iniciado; aguardando MSC Coop 0.2.16..." :
                T("Pronto para iniciar pelo MSC Coop Launcher.", "Ready to start from the SummerLink Launcher."));
            if (DateTime.UtcNow > _transientUntil)
                _statusText = TrStatus(status);

            _steamText = steamRunning ? T("Ativa", "Online") : T("Offline", "Offline");
            _steamColor = steamRunning ? Theme.Good : Theme.Bad;
            _gameText = gameRunning ? T("Rodando", "Running") : T("Fechado", "Closed");
            _gameColor = gameRunning ? Theme.Good : Theme.Muted;

            string connection = Get(values, "connected", "0");
            bool modLoaded = gameRunning && statusCurrent;
            if (connection == "1")
                _friendText = T("Conectado", "Connected");
            else if (gameRunning && modLoaded)
                _friendText = T("Aguardando lobby", "Waiting for lobby");
            else if (gameRunning)
                _friendText = T("Carregando SummerLink", "Loading SummerLink");
            else
                _friendText = T("Pronto para iniciar", "Ready to start");
            _friendColor = connection == "1" ? Theme.Good : Theme.Muted;

            string signature = _statusText + "|" + _steamText + "|" + _gameText + "|" + _friendText + "|" + _lobbyCode;
            if (signature != _signature)
            {
                _signature = signature;
                if (_lobbyCard != null) _lobbyCard.Invalidate();
                if (_statusCard != null) _statusCard.Invalidate();
            }
        }

        private void MonitorSummerLinkRuntimeLaunch(bool gameRunning)
        {
            if (!_launchPrepared) return;
            if (gameRunning)
            {
                _gameSeenRunning = true;
                return;
            }

            if (_gameSeenRunning || DateTime.UtcNow - _launchStartedAt > TimeSpan.FromMinutes(5))
            {
                bool hadGame = _gameSeenRunning;
                _summerLinkRuntimeBootstrap.RestoreDoorstop();
                SummerLinkRuntimeBootstrap.RestoreSaveBackups();
                _launchPrepared = false;
                _gameSeenRunning = false;
                SetTransientStatus(hadGame
                    ? "Sessao encerrada; configuracao e backups restaurados."
                    : "O jogo nao iniciou; configuracao original restaurada.");
            }
        }
        private string TrStatus(string s)
        {
            if (String.IsNullOrEmpty(s)) return s;
            if (s.StartsWith("Steam connected as ", StringComparison.Ordinal)) return T("Steam conectada como ", "Steam connected as ") + s.Substring(20);
            if (s.IndexOf("Multiplayer pronto. Crie ou entre em uma sala pelo launcher.", StringComparison.OrdinalIgnoreCase) >= 0)
                return T("Multiplayer pronto. Crie ou entre em uma sala pelo launcher.", "Multiplayer is ready. Create or join a lobby from the launcher.");
            if (s.IndexOf("SummerLink pronto", StringComparison.OrdinalIgnoreCase) >= 0)
                return T("SummerLink pronto. Inicie por este launcher.", "SummerLink is ready. Start the game from this launcher.");
            if (s.IndexOf("My Summer Car iniciado; aguardando", StringComparison.OrdinalIgnoreCase) >= 0)
                return T("My Summer Car iniciado; aguardando a sessao SummerLink...", "My Summer Car started; waiting for the SummerLink session...");
            return s;
        } private Dictionary<string, string> ReadIni(string path)
        {
            Dictionary<string, string> result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (!File.Exists(path)) return result;
                string[] lines = File.ReadAllLines(path);
                for (int i = 0; i < lines.Length; i++)
                {
                    int split = lines[i].IndexOf('=');
                    if (split <= 0) continue;
                    result[lines[i].Substring(0, split).Trim()] = lines[i].Substring(split + 1).Trim();
                }
            }
            catch { }
            return result;
        }

        private static string Get(Dictionary<string, string> values, string key, string fallback)
        {
            string value;
            return values.TryGetValue(key, out value) && !String.IsNullOrEmpty(value) ? value : fallback;
        }

        private void SetTransientStatus(string value)
        {
            _statusText = value;
            _transientUntil = DateTime.UtcNow.AddSeconds(4);
            if (_lobbyCard != null) _lobbyCard.Invalidate();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (_refreshTimer != null) _refreshTimer.Stop();
            if (_fadeTimer != null) _fadeTimer.Stop();
            if (_backdrop != null) _backdrop.Dispose();
            if (!IsProcessRunning("mysummercar") && _launchPrepared)
            {
                _summerLinkRuntimeBootstrap.RestoreDoorstop();
                SummerLinkRuntimeBootstrap.RestoreSaveBackups();
            }
            base.OnFormClosed(e);
        }
    }
}




















