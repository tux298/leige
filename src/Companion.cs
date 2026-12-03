using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Diagnostics;
using System.Resources;
using System.Threading;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            Native.SetProcessDPIAware();
            Application.EnableVisualStyles();
            bool timing = args.Length == 2 && args[0] == "--timing-check";
            bool smoke = timing || args.Length == 1 && args[0] == "--smoke";
            using (var spriteStream = typeof(Program).Assembly.GetManifestResourceStream("mascot.png"))
            using (var mascot = new Bitmap(spriteStream))
            {
                if (args.Length == 2 && args[0] == "--frames")
                {
                    MakeFrames(mascot, args[1]);
                    return 0;
                }
                if (args.Length == 1 && args[0] == "--gesture-check") return TestGesture();
                bool created;
                using (var instance = new Mutex(true, "Local\\ClassmatePointerCompanion" + (timing ? "Test" : ""), out created))
                {
                    if (!created) return smoke ? 2 : 0;
                    using (var window = new Companion(mascot, smoke, timing ? args[1] : null))
                    {
                        Application.Run(window);
                        return window.ExitCode;
                    }
                }
            }
        }
        catch (Exception error)
        {
            if (args.Length == 0) MessageBox.Show(error.Message, "同学鼠标伙伴");
            return 1;
        }
    }

    static int TestGesture()
    {
        var m = new Motion();
        var p = new PointF(100,100);
        m.Advance(p, false, false, 0, 1, false, false);
        m.Advance(p, true, false, .016f, 1, false, false);
        if (m.Drag != 0 || Math.Abs(m.Hop) > 1 || m.Grip != 1) return 1;
        m.Advance(p, true, false, .043f, 1, false, false);
        if (m.Hop <= 0 || m.SparkAge >= .1f) return 4;
        p.X += 9;
        m.Advance(p, true, false, .05f, 1, false, false);
        for (int i = 1; i <= 20; i++) m.Advance(p, true, false, .05f+i*.016f, 1, false, false);
        if (m.Drag < .98f || Math.Abs(m.Angle) < 23) return 2;
        for (int i = 1; i <= 20; i++) m.Advance(p, false, false, .37f+i*.016f, 1, false, false);
        if (m.Drag > .02f || m.Grip != 1) return 3;
        m.Advance(p, false, true, .71f, 1, false, false);
        m.Advance(p, false, true, .76f, 1, false, false);
        return m.SparkRight && Math.Abs(m.Angle + 10) >= 25 ? 0 : 5;
    }

    static void MakeFrames(Bitmap mascot, string directory)
    {
        Directory.CreateDirectory(directory);
        var motion = new Motion();
        PointF pointer = new PointF(90, 85);
        int[] clicks = {22, 105};
        for (int frame = 0; frame < 156; frame++)
        {
            float t = frame / 30f;
            if (frame < 20) pointer = new PointF(90 + frame * 4.2f, 82 + frame * .65f);
            if (frame >= 54 && frame < 91) pointer = new PointF(170 - (frame - 54) * 2.7f, 91 + (frame - 54) * .39f);
            bool left = frame == clicks[0] || frame >= 54 && frame < 96;
            bool right = frame == clicks[1];
            motion.Advance(pointer, left, right, t, 1.18f, false, false);
            using (var result = new Bitmap(355, 190))
            using (var g = Graphics.FromImage(result))
            using (var pen = new Pen(Color.FromArgb(226,217,203), 1))
            using (var title = new Font("Microsoft YaHei", 12, FontStyle.Bold))
            using (var note = new Font("Microsoft YaHei", 9))
            using (var ink = new SolidBrush(Color.FromArgb(39,32,29)))
            {
                g.Clear(Color.FromArgb(249,244,234));
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.DrawRectangle(pen, 7, 36, 340, 118);
                g.DrawString("同学鼠标伙伴", title, ink, 12, 9);
                string label = frame < 22 ? "移动 · 抱着光标晃动" : frame < 54 ? "左键 · 抱紧弹跳" : frame < 96 ? "拖动 · 挂在光标上" : frame < 105 ? "松手 · 恢复抱姿" : frame < 132 ? "右键 · 抱着光标摆动" : "停留 · 抱着光标休息";
                g.DrawString(label, note, ink, 12, 161);
                using (var layer = new Bitmap(Painter.Side, Painter.Side, PixelFormat.Format32bppPArgb))
                {
                    Painter.Draw(layer, mascot, motion, 1.18f);
                    g.DrawImageUnscaled(layer, motion.Origin.X, motion.Origin.Y);
                }
                g.TranslateTransform(pointer.X, pointer.Y);
                Point[] arrow = { new Point(0,0), new Point(18,13), new Point(11,14), new Point(14,21), new Point(10,23), new Point(6,16), new Point(0,20) };
                g.FillPolygon(Brushes.White, arrow);
                g.DrawPolygon(Pens.Black, arrow);
                result.Save(Path.Combine(directory, frame.ToString("000") + ".png"));
            }
        }
    }
}

sealed class Motion
{
    const float Never = -100;
    PointF previous, pressedAt;
    bool ready, previousLeft, previousRight, gripping;
    float previousTime, momentumY;
    int pullDirection;
    public float Grip { get { return 1; } }
    public float Drag { get; private set; }
    public int GripSide { get; private set; }
    public int GripVertical { get; private set; }
    float lean, leftSince = Never, rightSince = Never;
    public Point Origin { get; private set; }
    public PointF Character { get; private set; }
    public PointF Effect { get; private set; }
    public float Angle { get; private set; }
    public float Stretch { get; private set; }
    public float Hop { get; private set; }
    public float SparkAge { get; private set; }
    public bool SparkRight { get; private set; }

    public void Reset() { ready = false; }

    public void Advance(PointF pointer, bool left, bool right, float seconds, float scale, bool flipX, bool flipY)
    {
        if (!ready)
        {
            previous = pressedAt = pointer;
            previousTime = seconds;
            gripping = false;
            Drag = 0;
            momentumY = 0;
            pullDirection = 0;
            previousLeft = left;
            previousRight = right;
            leftSince = rightSince = Never;
            lean = 0;
            ready = true;
        }
        float dt = Math.Max(.001f, Math.Min(.05f, seconds - previousTime));
        if (left && !previousLeft)
        {
            leftSince = seconds;
            pressedAt = pointer;
        }
        float dragX = pointer.X - pressedAt.X;
        float dragY = pointer.Y - pressedAt.Y;
        if (!left) gripping = false;
        else if (dragX * dragX + dragY * dragY >= 16) gripping = true;
        Drag += ((gripping ? 1f : 0f) - Drag) * (1 - (float)Math.Exp(-dt * 25));
        GripSide = flipX ? -1 : 1;
        GripVertical = flipY ? -1 : 1;
        if (right && !previousRight) rightSince = seconds;
        float dx = pointer.X - previous.X;
        float dy = pointer.Y - previous.Y;
        float target = Math.Max(-23, Math.Min(23, dx * 1.05f));
        float response = 1 - (float)Math.Exp(-dt * 19);
        lean += (target - lean) * response;
        momentumY += (Math.Max(-13, Math.Min(13,dy * .75f)) - momentumY) * response;
        if (gripping && Math.Abs(dx) > 1.5f) pullDirection = Math.Sign(dx);
        if (!gripping) pullDirection = 0;
        float sway = (float)Math.Sin(seconds * 5.2f);
        float leftAge = seconds - leftSince, rightAge = seconds - rightSince;
        float jumpElapsed = leftAge / .36f;
        float jump = jumpElapsed < 1 ? (float)Math.Sin(jumpElapsed * Math.PI) : 0;
        float swing = rightAge < .61f ? (float)(Math.Sin(rightAge * 22) * (1 - rightAge / .61f)) : 0;
        int pull = pullDirection == 0 ? GripSide : pullDirection;
        Angle = -GripSide * 10 + lean + swing * 41 - pull * Drag * 25 + GripSide * jump * 17;
        Stretch = 1 + (float)Math.Sin(seconds * 5.5f) * .026f - jump * .11f + Drag * .09f;
        Hop = GripVertical * (jump * 10 + sway * .7f);
        Origin = new Point((int)Math.Round(pointer.X) - Painter.Side / 2, (int)Math.Round(pointer.Y) - Painter.Side / 2);
        Effect = new PointF(pointer.X - Origin.X, pointer.Y - Origin.Y);
        Character = new PointF(
            Effect.X + (GripSide * 22 - lean * .25f + swing * 12 - pull * Drag * 5) * scale,
            Effect.Y + (GripVertical * (8 + Drag * 6) - momentumY * .5f + Math.Abs(swing) * 4) * scale);
        SparkRight = rightAge < leftAge;
        SparkAge = Math.Min(leftAge, rightAge);
        previous = pointer;
        previousTime = seconds;
        previousLeft = left;
        previousRight = right;
    }
}

static class Painter
{
    public const int Side = 224;
    public static void Draw(Bitmap layer, Bitmap mascot, Motion movement, float scale)
    {
        using (var g = Graphics.FromImage(layer))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            var center = movement.Character;
            g.TranslateTransform(center.X, center.Y - movement.Hop * scale);
            g.RotateTransform(movement.Angle);
            float height = (59 + movement.Grip * 8) * scale * movement.Stretch;
            float width = height * mascot.Width / mascot.Height / (movement.Stretch * movement.Stretch);
            g.DrawImage(mascot, new RectangleF(-width / 2, -height / 2, width, height));
            g.ResetTransform();
            DrawGrip(g, movement, scale);
            if (movement.SparkAge < .38f && movement.Drag < .35f)
            {
                float fraction = movement.SparkAge / .41f;
                int opacity = (int)(245 * (1 - fraction));
                Color tint = movement.SparkRight ? Color.FromArgb(130, 210, 255) : Color.FromArgb(255, 190, 40);
                using (var outline = new Pen(Color.FromArgb(opacity, 49, 39, 32), 3.8f * scale))
                using (var glow = new Pen(Color.FromArgb(opacity, tint), 2.25f * scale))
                {
                    outline.StartCap = outline.EndCap = LineCap.Round;
                    glow.StartCap = glow.EndCap = LineCap.Round;
                    for (int i = 0; i < 6; i++)
                    {
                        double angle = Math.PI * (i / 3.0 + .15);
                        float x = (float)Math.Cos(angle), y = (float)Math.Sin(angle);
                        float near = (9 + 16 * fraction) * scale;
                        float far = near + (5 + 2 * (1 - fraction)) * scale;
                        PointF p = movement.Effect;
                        g.DrawLine(outline, p.X + x * near, p.Y + y * near, p.X + x * far, p.Y + y * far);
                        g.DrawLine(glow, p.X + x * near, p.Y + y * near, p.X + x * far, p.Y + y * far);
                    }
                }
            }
        }
    }
    static void DrawGrip(Graphics g, Motion m, float scale)
    {
        var grip = m.Effect;
        float side = m.GripSide;
        float vertical = m.GripVertical;
        float amount = m.Grip;
        int alpha = (int)(255 * amount);
        double angle = m.Angle * Math.PI / 180;
        PointF shoulder = new PointF(m.Character.X - (float)Math.Sin(angle) * 11 * scale,
            m.Character.Y - m.Hop * scale + (float)Math.Cos(angle) * 11 * scale);
        PointF near = new PointF(grip.X + (side > 0 ? 3 : -4) * scale, grip.Y + (vertical > 0 ? 13 : -8) * scale);
        PointF far = new PointF(grip.X + (side > 0 ? 15 : 12) * scale, grip.Y + (vertical > 0 ? 18 : -2) * scale);
        using (var rim = new Pen(Color.FromArgb(alpha, 42, 29, 27), 8 * scale))
        using (var sleeve = new Pen(Color.FromArgb(alpha, 52, 47, 50), 5.5f * scale))
        using (var skin = new SolidBrush(Color.FromArgb(alpha, 239, 166, 112)))
        using (var handBorder = new Pen(Color.FromArgb(alpha, 78, 45, 33), 1.1f * scale))
        {
            rim.StartCap = rim.EndCap = LineCap.Round;
            sleeve.StartCap = sleeve.EndCap = LineCap.Round;
            foreach (PointF target in new[] { near, far })
            {
                PointF hand = new PointF(
                    shoulder.X + (target.X - shoulder.X) * amount,
                    shoulder.Y + (target.Y - shoulder.Y) * amount);
                var elbow = new PointF((shoulder.X + hand.X) * .5f, Math.Max(shoulder.Y, hand.Y) + 4 * scale);
                g.DrawBezier(rim, shoulder, elbow, elbow, hand);
                g.DrawBezier(sleeve, shoulder, elbow, elbow, hand);
                var palm = new RectangleF(hand.X - 3.8f*scale, hand.Y - 4.1f*scale, 7.6f*scale, 8.2f*scale);
                g.FillEllipse(skin, palm);
                g.DrawEllipse(handBorder, palm);
            }
        }
        if (m.Drag < .12f) return;
        using (var line = new Pen(Color.FromArgb((int)(alpha * m.Drag), 250, 181, 45), 1.6f*scale))
        {
            line.StartCap = line.EndCap = LineCap.Round;
            float x = grip.X - 7*scale, y = grip.Y + 7*vertical*scale;
            g.DrawLine(line,x,y,x-5*scale,y-3*scale);
            g.DrawLine(line,x-1*scale,y+6*scale,x-6*scale,y+7*scale);
        }
    }
}

sealed class Companion : Form
{
    readonly Bitmap mascot, layer;
    readonly Motion motion = new Motion();
    readonly Native.Layer surface = new Native.Layer();
    readonly Stopwatch clock = Stopwatch.StartNew();
    System.Threading.Timer timer;
    int queued;
    volatile bool ending;
    int displayDpi = 96;
    Rectangle bounds;
    long firstFrame;
    bool timerResolution;
    readonly NotifyIcon tray;
    readonly ContextMenuStrip menu;
    readonly bool smoke;
    readonly string timingFile;
    float size = 1;
    bool paused, suppressed;
    int frames;
    public int ExitCode { get; private set; }

    public Companion(Bitmap sprite, bool test, string timingPath)
    {
        mascot = sprite;
        smoke = test;
        timingFile = timingPath;
        ExitCode = test ? 3 : 0;
        layer = new Bitmap(Painter.Side, Painter.Side, PixelFormat.Format32bppPArgb);
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        Location = Cursor.Position;
        Size = new Size(Painter.Side, Painter.Side);
        menu = new ContextMenuStrip();
        var pause = new ToolStripMenuItem("暂停跟随");
        pause.Click += delegate
        {
            paused = !paused;
            pause.Text = paused ? "继续跟随" : "暂停跟随";
            if (paused) Hide(); else { Show(); motion.Reset(); }
        };
        menu.Items.Add(pause);
        var sizes = new ToolStripMenuItem("人物大小");
        sizes.DropDownItems.Add("小", null, delegate { size = .76f; });
        sizes.DropDownItems.Add("标准", null, delegate { size = 1f; });
        sizes.DropDownItems.Add("大", null, delegate { size = 1.35f; });
        menu.Items.Add(sizes);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("退出", null, delegate { Close(); });
        tray = new NotifyIcon { Text = "同学鼠标伙伴", Icon = SystemIcons.Application, Visible = !test, ContextMenuStrip = menu };
        menu.Opening += delegate { suppressed = true; motion.Reset(); ClearOverlay(); };
        menu.Closed += delegate { suppressed = false; motion.Reset(); };
        Shown += delegate
        {
            using (var display = Graphics.FromHwnd(Handle)) displayDpi = (int)display.DpiX;
            timerResolution = Native.timeBeginPeriod(1) == 0;
            timer = new System.Threading.Timer(QueueFrame, null, 0, 13);
        };
    }

    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams
    {
        get
        {
            var p = base.CreateParams;
            p.ExStyle |= Native.OverlayStyles;
            return p;
        }
    }

    void ClearOverlay()
    {
        if (!IsHandleCreated || paused) return;
        using (var g = Graphics.FromImage(layer)) g.Clear(Color.Transparent);
        surface.Present(Handle, layer, Location);
    }

    void QueueFrame(object unused)
    {
        if (ending || Interlocked.Exchange(ref queued, 1) != 0) return;
        try
        {
            BeginInvoke((MethodInvoker)delegate
            {
                try { if (!ending) Tick(); }
                finally { Interlocked.Exchange(ref queued, 0); }
            });
        }
        catch (InvalidOperationException) { Interlocked.Exchange(ref queued, 0); }
    }

    void Tick()
    {
        if (paused || suppressed) return;
        var cursor = new Native.CursorInfo { Size = Marshal.SizeOf(typeof(Native.CursorInfo)) };
        bool hasCursor = Native.GetCursorInfo(ref cursor);
        if (!smoke && (!hasCursor || (cursor.Flags & 1) == 0))
        {
            if (frames != 0) { ClearOverlay(); frames = 0; motion.Reset(); }
            return;
        }
        Point p = hasCursor ? cursor.Position : Cursor.Position;
        if (!bounds.Contains(p)) bounds = Screen.FromPoint(p).Bounds;
        float dpiSize = size * Math.Max(1, Math.Min(1.45f, displayDpi / 96f));
        motion.Advance(p, Native.IsDown(1), Native.IsDown(2), (float)clock.Elapsed.TotalSeconds, dpiSize,
            p.X > bounds.Right - 70 * dpiSize, p.Y > bounds.Bottom - 72 * dpiSize);
        Painter.Draw(layer, mascot, motion, dpiSize);
        bool shown = surface.Present(Handle, layer, motion.Origin);
        if (!shown && frames == 0)
        {
            if (!smoke) MessageBox.Show("Windows 无法显示鼠标伙伴。", "同学鼠标伙伴");
            Close();
            return;
        }
        if (!shown) return;
        if (frames == 0) firstFrame = clock.ElapsedTicks;
        frames++;
        double elapsed = (clock.ElapsedTicks - firstFrame) / (double)Stopwatch.Frequency;
        if (smoke && (timingFile == null ? frames >= 12 : elapsed >= 2) )
        {
            float centerX = motion.Character.X;
            float centerY = motion.Character.Y;
            var testPoint = new Point(motion.Origin.X + (int)centerX, motion.Origin.Y + (int)centerY - 8);
            bool transparent = Native.WindowFromPoint(testPoint) != Handle;
            int style = Native.GetWindowLong(Handle, -20);
            ExitCode = shown && transparent && (style & Native.OverlayStyles) == Native.OverlayStyles ? 0 : 4;
            if (timingFile != null) File.WriteAllText(timingFile, ((frames - 1) / elapsed).ToString("F1", System.Globalization.CultureInfo.InvariantCulture));
            Close();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            ending = true;
            if (timer != null) timer.Dispose();
            if (timerResolution) { Native.timeEndPeriod(1); timerResolution = false; }
            if (tray != null) { tray.Visible = false; tray.Dispose(); }
            if (menu != null) menu.Dispose();
            if (layer != null) layer.Dispose();
            if (surface != null) surface.Dispose();
        }
        base.Dispose(disposing);
    }
}

static class Native
{
    public const int OverlayStyles = 0x08000000 | 0x00080000 | 0x00000080 | 0x00000020;
    [StructLayout(LayoutKind.Sequential)]
    public struct CursorInfo { public int Size, Flags; public IntPtr Cursor; public Point Position; }
    [StructLayout(LayoutKind.Sequential)]
    struct BitmapInfo { public int Size, Width, Height; public short Planes, Bits; public int Compression, ImageSize, X, Y, Used, Important; }
    [StructLayout(LayoutKind.Sequential, Pack=1)]
    struct Blend { public byte Operation, Flags, Alpha, Format; }
    [DllImport("winmm")] public static extern uint timeBeginPeriod(uint period);
    [DllImport("winmm")] public static extern uint timeEndPeriod(uint period);
    [DllImport("kernel32", EntryPoint="RtlMoveMemory")] static extern void CopyMemory(IntPtr destination, IntPtr source, UIntPtr bytes);
    [DllImport("user32")] public static extern bool SetProcessDPIAware();
    [DllImport("user32")] public static extern bool GetCursorInfo(ref CursorInfo info);
    [DllImport("user32")] public static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32", EntryPoint="GetWindowLongW")] public static extern int GetWindowLong(IntPtr window, int index);
    [DllImport("user32")] static extern short GetAsyncKeyState(int key);
    [DllImport("gdi32")] static extern IntPtr CreateCompatibleDC(IntPtr source);
    [DllImport("gdi32")] static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapInfo info, uint usage, out IntPtr pixels, IntPtr mapping, uint offset);
    [DllImport("gdi32")] static extern IntPtr SelectObject(IntPtr dc, IntPtr value);
    [DllImport("gdi32")] static extern bool DeleteObject(IntPtr value);
    [DllImport("gdi32")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("user32", SetLastError=true)]
    static extern bool UpdateLayeredWindow(IntPtr window, IntPtr destination, ref Point origin, ref Size size,
        IntPtr source, ref Point sourceOrigin, int colorKey, ref Blend blend, int flags);
    public static bool IsDown(int button) { return (GetAsyncKeyState(button) & 0x8000) != 0; }

    public sealed class Layer : IDisposable
    {
        IntPtr dc, bitmap, previous, pixels;
        const int ColorBytes = Painter.Side * Painter.Side * 4;
        public Layer()
        {
            dc = CreateCompatibleDC(IntPtr.Zero);
            var info = new BitmapInfo { Size = Marshal.SizeOf(typeof(BitmapInfo)), Width = Painter.Side, Height = -Painter.Side, Planes = 1, Bits = 32 };
            if (dc != IntPtr.Zero) bitmap = CreateDIBSection(dc, ref info, 0, out pixels, IntPtr.Zero, 0);
            if (bitmap != IntPtr.Zero) previous = SelectObject(dc, bitmap);
            if (previous == IntPtr.Zero || previous == new IntPtr(-1))
            {
                Dispose();
                throw new InvalidOperationException("无法创建透明桌面图层。");
            }
        }
        public bool Present(IntPtr window, Bitmap frame, Point point)
        {
            var dimensions = new Size(Painter.Side, Painter.Side);
            var data = frame.LockBits(new Rectangle(Point.Empty, dimensions), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            try { CopyMemory(pixels, data.Scan0, (UIntPtr)ColorBytes); }
            finally { frame.UnlockBits(data); }
            var offset = Point.Empty;
            var blend = new Blend { Alpha = 255, Format = 1 };
            return UpdateLayeredWindow(window, IntPtr.Zero, ref point, ref dimensions, dc, ref offset, 0, ref blend, 2);
        }
        public void Dispose()
        {
            if (previous != IntPtr.Zero && previous != new IntPtr(-1)) SelectObject(dc, previous);
            if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
            if (dc != IntPtr.Zero) DeleteDC(dc);
            previous = bitmap = dc = IntPtr.Zero;
        }
    }
}
