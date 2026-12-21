// Clawd 時計: an always-on-top, resizable analog clock with the Clawd pixel mascot.
// Build with build.ps1 (uses the C# compiler that ships with Windows).
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: System.Reflection.AssemblyTitle("Clawd 時計")]
[assembly: System.Reflection.AssemblyProduct("Clawd 時計")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.0.0.0")]

static class Art
{
    public static readonly Color Face = Color.FromArgb(253, 247, 244);
    public static readonly Color Ink = Color.FromArgb(43, 42, 40);
    public static readonly Color Orange = Color.FromArgb(217, 119, 87);

    // Clawd, as the terminal draws him with block characters.
    static readonly string[] ART = { " ▐▛███▜▌", "▝▜█████▛▘", "  ▘▘ ▝▝" };

    // Each block character as four quarters: top-left, top-right, bottom-left, bottom-right.
    static string Quarters(char c)
    {
        switch (c)
        {
            case '█': return "1111";
            case '▐': return "0101";
            case '▌': return "1010";
            case '▛': return "1110";
            case '▜': return "1101";
            case '▝': return "0100";
            case '▘': return "1000";
            default: return "0000";
        }
    }

    // Draws Clawd centred on (cx, cy); each quarter is pw x ph.
    // eyesClosed fills the two eye holes (for blinking).
    public static void Clawd(Graphics g, Brush b, float cx, float cy, float pw, float ph, bool eyesClosed = false)
    {
        int cols = ART.Max(l => l.Length);
        float x0 = cx - cols * 2 * pw / 2, y0 = cy - ART.Length * 2 * ph / 2;
        var old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.None;
        for (int r = 0; r < ART.Length; r++)
            for (int c = 0; c < ART[r].Length; c++)
            {
                string q = Quarters(ART[r][c]);
                for (int i = 0; i < 4; i++)
                    if (q[i] == '1')
                        g.FillRectangle(b, x0 + (c * 2 + i % 2) * pw, y0 + (r * 2 + i / 2) * ph, pw + 0.05f, ph + 0.05f);
            }
        if (eyesClosed)
        {
            // the eyes are the missing lower quarters of '▛' (column 2) and '▜' (column 6) in the top row
            g.FillRectangle(b, x0 + 5 * pw, y0 + ph, pw + 0.05f, ph + 0.05f);
            g.FillRectangle(b, x0 + 12 * pw, y0 + ph, pw + 0.05f, ph + 0.05f);
        }
        g.SmoothingMode = old;
    }

    // The app icon: a clock face with Clawd.
    public static Bitmap IconBitmap(int n)
    {
        var bmp = new Bitmap(n, n, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        using (var face = new SolidBrush(Face))
        using (var ink = new Pen(Ink, 12))
        using (var orange = new SolidBrush(Orange))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            g.ScaleTransform(n / 256f, n / 256f);
            g.FillRectangle(face, 6, 6, 244, 244);
            g.DrawRectangle(ink, 6, 6, 244, 244);
            for (int i = 0; i < 12; i++)
            {
                double a = i * Math.PI / 6;
                g.DrawLine(ink, (float)(128 + 108 * Math.Sin(a)), (float)(128 - 108 * Math.Cos(a)),
                                (float)(128 + 86 * Math.Sin(a)), (float)(128 - 86 * Math.Cos(a)));
            }
            Clawd(g, orange, 128, 128, 9, 18);
        }
        return bmp;
    }

    // Writes a .ico holding one 256px PNG image (supported since Windows Vista).
    public static void SaveIco(string path)
    {
        using (var bmp = IconBitmap(256))
        using (var ms = new MemoryStream())
        {
            bmp.Save(ms, ImageFormat.Png);
            byte[] png = ms.ToArray();
            using (var w = new BinaryWriter(File.Create(path)))
            {
                w.Write((short)0); w.Write((short)1); w.Write((short)1);
                w.Write((byte)0); w.Write((byte)0); w.Write((byte)0); w.Write((byte)0);
                w.Write((short)1); w.Write((short)32); w.Write(png.Length); w.Write(22);
                w.Write(png);
            }
        }
    }
}

class ClockForm : Form
{
    static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ClawdClock");
    static readonly string Cfg = Path.Combine(Dir, "settings.ini");
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string RunName = "ClawdClock";

    readonly float dpi;
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    readonly NotifyIcon tray;
    readonly ContextMenuStrip menu;
    readonly ToolStripMenuItem topItem, startupItem;
    int lastMin = -1;
    DateTime hopStart = DateTime.MinValue;

    // Random moves every few minutes, always inside the dial
    enum Act { None, Jump, Walk, Blink, Spin }
    static readonly double[] ActSeconds = { 0, 1.2, 4.0, 0.9, 1.0 };
    readonly Random rnd = new Random();
    Act act = Act.None;
    DateTime actStart, nextAct;

    // CLAWD_DEMO=1 runs every move in turn, one second apart (for checking the animations)
    static readonly bool demo = Environment.GetEnvironmentVariable("CLAWD_DEMO") == "1";
    int demoNext = 1;

    void StartAct(Act a) { act = a; actStart = DateTime.Now; }
    Act PickAct() { if (!demo) return (Act)rnd.Next(1, 5); var a = (Act)demoNext; demoNext = demoNext % 4 + 1; return a; }
    void ScheduleNext() { nextAct = DateTime.Now.AddSeconds(demo ? 1 : rnd.Next(120, 301)); } // every 2 to 5 minutes

    int Px(int logical) { return (int)Math.Round(logical * dpi); }

    public ClockForm()
    {
        using (var g = CreateGraphics()) dpi = g.DpiX / 96f;
        Text = "Clawd 時計";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        MaximizeBox = false;
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = Art.Face;
        MinimumSize = new Size(Px(80), Px(80));
        using (var b = Art.IconBitmap(64)) Icon = Icon.FromHandle(b.GetHicon());

        menu = new ContextMenuStrip();
        topItem = new ToolStripMenuItem("最前面に表示", null, (s, e) => { TopMost = !TopMost; SaveSettings(); });
        var sizeItem = new ToolStripMenuItem("サイズ");
        foreach (var p in new[] { Tuple.Create("小", 110), Tuple.Create("中", 150), Tuple.Create("大", 200), Tuple.Create("特大", 300) })
        {
            int v = p.Item2;
            sizeItem.DropDownItems.Add(p.Item1, null, (s, e) => SetSide(Px(v)));
        }
        startupItem = new ToolStripMenuItem("Windows の起動時に表示", null, (s, e) => ToggleStartup());
        menu.Items.Add(topItem);
        menu.Items.Add(sizeItem);
        menu.Items.Add(startupItem);
        menu.Items.Add("Clawd を動かす", null, (s, e) => StartAct((Act)rnd.Next(1, 5)));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("終了", null, (s, e) => Close());
        menu.Opening += (s, e) => { topItem.Checked = TopMost; startupItem.Checked = IsStartup(); };

        tray = new NotifyIcon { Icon = Icon, Text = "Clawd 時計", ContextMenuStrip = menu, Visible = true };
        tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) { Show(); Activate(); } };

        LoadSettings();
        MouseWheel += (s, e) => SetSide(Width + (e.Delta > 0 ? Px(10) : -Px(10)));
        ResizeEnd += (s, e) => SaveSettings();
        ScheduleNext();
        timer.Interval = 40;
        timer.Tick += (s, e) => Invalidate();
        timer.Start();
    }

    void SetSide(int side)
    {
        side = Math.Max(MinimumSize.Width, side);
        int right = Right;
        Bounds = new Rectangle(right - side, Top, side, side);
        SaveSettings();
    }

    void LoadSettings()
    {
        int side = Px(150), x = int.MinValue, y = int.MinValue;
        bool top = true;
        try
        {
            if (File.Exists(Cfg))
                foreach (var line in File.ReadAllLines(Cfg))
                {
                    var kv = line.Split(new[] { '=' }, 2);
                    if (kv.Length != 2) continue;
                    int n;
                    if (kv[0] == "top") top = kv[1] == "1";
                    else if (int.TryParse(kv[1], out n))
                    {
                        if (kv[0] == "x") x = n;
                        else if (kv[0] == "y") y = n;
                        else if (kv[0] == "side") side = n;
                    }
                }
        }
        catch { }
        side = Math.Max(MinimumSize.Width, side);
        var area = Screen.PrimaryScreen.WorkingArea;
        var r = new Rectangle(x, y, side, side);
        if (x == int.MinValue || !Screen.AllScreens.Any(sc => sc.WorkingArea.IntersectsWith(r)))
            r = new Rectangle(area.Right - side - Px(24), area.Top + Px(24), side, side);
        Bounds = r;
        TopMost = top;
    }

    void SaveSettings()
    {
        try
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllLines(Cfg, new[] { "x=" + Left, "y=" + Top, "side=" + Width, "top=" + (TopMost ? "1" : "0") });
        }
        catch { }
    }

    bool IsStartup()
    {
        using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
            return k != null && k.GetValue(RunName) != null;
    }

    void ToggleStartup()
    {
        using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
        {
            if (k.GetValue(RunName) != null) k.DeleteValue(RunName);
            else k.SetValue(RunName, "\"" + Application.ExecutablePath + "\"");
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var now = DateTime.Now;
        g.Clear(Art.Face);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        if (now.Minute != lastMin)
        {
            if (lastMin != -1) hopStart = now; // Clawd hops once every minute
            lastMin = now.Minute;
            tray.Text = "Clawd 時計 " + now.ToString("H:mm");
        }

        float s = ClientSize.Width / 200f;
        g.ScaleTransform(s, s);

        // 60 ticks, every fifth longer and thicker
        using (var major = new Pen(Art.Ink, 2.2f))
        using (var minor = new Pen(Art.Ink, 0.9f))
            for (int i = 0; i < 60; i++)
            {
                bool big = i % 5 == 0;
                double a = i * Math.PI / 30;
                float r2 = big ? 80 : 86;
                g.DrawLine(big ? major : minor,
                    (float)(100 + 92 * Math.Sin(a)), (float)(100 - 92 * Math.Cos(a)),
                    (float)(100 + r2 * Math.Sin(a)), (float)(100 - r2 * Math.Cos(a)));
            }

        // Clawd: a small hop every minute, and a random move every few minutes
        if (act == Act.None && now >= nextAct) { StartAct(PickAct()); ScheduleNext(); }
        double ms = (now - hopStart).TotalMilliseconds;
        float dx = 0, dy = ms >= 0 && ms < 500 ? (float)(-6 * Math.Sin(Math.PI * ms / 500)) : 0;
        float flip = 1;
        bool eyesClosed = false;
        if (act != Act.None)
        {
            double t = (now - actStart).TotalSeconds / ActSeconds[(int)act];
            if (t >= 1) act = Act.None;
            else switch (act)
            {
                case Act.Jump: // two hops, the second higher
                    double h = t < 0.45 ? 7 : 12, p = t < 0.45 ? t / 0.45 : (t - 0.45) / 0.55;
                    dy = (float)(-h * Math.Sin(Math.PI * p));
                    break;
                case Act.Walk: // walk right, back, left, back, bobbing with each step
                    dx = (float)(38 * Math.Sin(2 * Math.PI * t));
                    flip = Math.Cos(2 * Math.PI * t) >= 0 ? 1 : -1;
                    dy = (float)(-1.6 * Math.Abs(Math.Sin(Math.PI * 12 * t)));
                    break;
                case Act.Blink: // blink twice
                    eyesClosed = (t > 0.1 && t < 0.28) || (t > 0.5 && t < 0.68);
                    break;
                case Act.Spin: // turn around once
                    double c = Math.Cos(2 * Math.PI * t);
                    flip = (float)(Math.Abs(c) < 0.06 ? 0.06 * Math.Sign(c == 0 ? 1 : c) : c);
                    dy = (float)(-4 * Math.Sin(Math.PI * t));
                    break;
            }
        }
        var cs = g.Save();
        g.TranslateTransform(100 + dx, 128 + dy);
        g.ScaleTransform(flip, 1);
        using (var orange = new SolidBrush(Art.Orange)) Art.Clawd(g, orange, 0, 0, 2.6f, 5.2f, eyesClosed);
        g.Restore(cs);

        double sec = now.Second + now.Millisecond / 1000.0;
        double min = now.Minute + sec / 60;
        double hr = now.Hour % 12 + min / 60;
        using (var ink = new SolidBrush(Art.Ink))
        {
            Hand(g, (float)(hr * 30), ink, new[] { new PointF(-5.5f, 8), new PointF(0, -48), new PointF(5.5f, 8) });
            Hand(g, (float)(min * 6), ink, new[] { new PointF(-3.6f, 9), new PointF(0, -74), new PointF(3.6f, 9) });
        }
        var st = g.Save();
        g.TranslateTransform(100, 100);
        g.RotateTransform((float)(sec * 6));
        using (var pen = new Pen(Art.Orange, 1.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            g.DrawLine(pen, 0, 16, 0, -80);
        using (var orange = new SolidBrush(Art.Orange)) g.FillEllipse(orange, -3, -3, 6, 6);
        g.Restore(st);

        // frame, one device pixel wide
        g.ResetTransform();
        using (var frame = new Pen(Art.Ink, Math.Max(1f, dpi))) g.DrawRectangle(frame, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
    }

    static void Hand(Graphics g, float deg, Brush b, PointF[] pts)
    {
        var st = g.Save();
        g.TranslateTransform(100, 100);
        g.RotateTransform(deg);
        g.FillPolygon(b, pts);
        g.Restore(st);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct RECT { public int Left, Top, Right, Bottom; }

    protected override void WndProc(ref Message m)
    {
        const int WM_NCHITTEST = 0x84, WM_NCRBUTTONUP = 0xA5, WM_SIZING = 0x214;
        if (m.Msg == WM_NCHITTEST)
        {
            long lp = m.LParam.ToInt64();
            var p = PointToClient(new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF)));
            int grip = Px(8);
            bool l = p.X < grip, r = p.X >= ClientSize.Width - grip, t = p.Y < grip, b = p.Y >= ClientSize.Height - grip;
            int hit = (t && l) ? 13 : (t && r) ? 14 : (b && l) ? 16 : (b && r) ? 17 : l ? 10 : r ? 11 : t ? 12 : b ? 15 : 2;
            m.Result = (IntPtr)hit; // edges resize, everything else drags the window
            return;
        }
        if (m.Msg == WM_NCRBUTTONUP)
        {
            menu.Show(Cursor.Position);
            return;
        }
        if (m.Msg == WM_SIZING)
        {
            // keep the window square while it is resized
            var rc = (RECT)Marshal.PtrToStructure(m.LParam, typeof(RECT));
            int w = rc.Right - rc.Left, h = rc.Bottom - rc.Top, edge = m.WParam.ToInt32();
            int side = Math.Max(MinimumSize.Width, (edge == 3 || edge == 6) ? h : (edge == 1 || edge == 2) ? w : Math.Max(w, h));
            if (edge == 1 || edge == 4 || edge == 7) rc.Left = rc.Right - side; else rc.Right = rc.Left + side;
            if (edge == 3 || edge == 4 || edge == 5) rc.Top = rc.Bottom - side; else rc.Bottom = rc.Top + side;
            Marshal.StructureToPtr(rc, m.LParam, false);
            m.Result = (IntPtr)1;
            return;
        }
        base.WndProc(ref m);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        SaveSettings();
        tray.Visible = false;
        tray.Dispose();
        base.OnFormClosing(e);
    }

    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    [STAThread]
    static void Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--make-icon") { Art.SaveIco(args[1]); return; }
        SetProcessDPIAware();
        bool created;
        using (var mutex = new Mutex(true, "ClawdClock.SingleInstance", out created))
        {
            if (!created) return; // already running
            Application.EnableVisualStyles();
            Application.Run(new ClockForm());
        }
    }
}
