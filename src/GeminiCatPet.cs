using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace GeminiCatPet
{
    enum PetState
    {
        IdleHappy,
        IdleHappyPaws,
        IdlePout,
        Sleep,
        WalkRight,
        WalkLeft,
        Drag,
        Petting,
        Thinking,
        Done,
        Error
    }

    struct Particle
    {
        public float X, Y, VX, VY, Life, MaxLife, Size;
        public int Kind; // 0 = heart, 1 = zzz, 2 = sparkle, 3 = glow dot
        public Color Color;
    }

    class PetConfig
    {
        public float Scale = 1.0f;
        public int WalkRange = 460;
        public int OffsetXFromCenter = 0;
        public int OffsetYFromBottom = 132;
        public bool AutoWalk = true;
        public bool FollowAntigravity = true;
        public bool ShowBubbles = true;
        public bool AlwaysTopmost = false;
        public bool EnableSound = true;
        public int UdpPort = 47829;

        public static string ConfigPath
        {
            get
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GeminiCatPet");
                Directory.CreateDirectory(dir);
                return Path.Combine(dir, "config.ini");
            }
        }

        public static PetConfig Load()
        {
            PetConfig cfg = new PetConfig();
            try
            {
                string p = ConfigPath;
                if (!File.Exists(p)) return cfg;
                foreach (string raw in File.ReadAllLines(p, Encoding.UTF8))
                {
                    int eq = raw.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = raw.Substring(0, eq).Trim();
                    string v = raw.Substring(eq + 1).Trim();
                    float fv; int iv; bool bv;
                    switch (k)
                    {
                        case "Scale": if (float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out fv)) cfg.Scale = Math.Max(0.6f, Math.Min(1.8f, fv)); break;
                        case "WalkRange": if (int.TryParse(v, out iv)) cfg.WalkRange = Math.Max(160, Math.Min(1400, iv)); break;
                        case "OffsetXFromCenter": if (int.TryParse(v, out iv)) cfg.OffsetXFromCenter = iv; break;
                        case "OffsetYFromBottom": if (int.TryParse(v, out iv)) cfg.OffsetYFromBottom = iv; break;
                        case "AutoWalk": if (bool.TryParse(v, out bv)) cfg.AutoWalk = bv; break;
                        case "FollowAntigravity": if (bool.TryParse(v, out bv)) cfg.FollowAntigravity = bv; break;
                        case "ShowBubbles": if (bool.TryParse(v, out bv)) cfg.ShowBubbles = bv; break;
                        case "AlwaysTopmost": if (bool.TryParse(v, out bv)) cfg.AlwaysTopmost = bv; break;
                        case "EnableSound": if (bool.TryParse(v, out bv)) cfg.EnableSound = bv; break;
                    }
                }
            }
            catch { }
            return cfg;
        }

        public void Save()
        {
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine("Scale=" + Scale.ToString("F2", CultureInfo.InvariantCulture));
                sb.AppendLine("WalkRange=" + WalkRange);
                sb.AppendLine("OffsetXFromCenter=" + OffsetXFromCenter);
                sb.AppendLine("OffsetYFromBottom=" + OffsetYFromBottom);
                sb.AppendLine("AutoWalk=" + AutoWalk);
                sb.AppendLine("FollowAntigravity=" + FollowAntigravity);
                sb.AppendLine("ShowBubbles=" + ShowBubbles);
                sb.AppendLine("AlwaysTopmost=" + AlwaysTopmost);
                sb.AppendLine("EnableSound=" + EnableSound);
                File.WriteAllText(ConfigPath, sb.ToString(), Encoding.UTF8);
            }
            catch { }
        }
    }

    static class Native
    {
        public const int WS_EX_LAYERED = 0x00080000;
        public const int WS_EX_TOOLWINDOW = 0x00000080;
        public const int WS_EX_TOPMOST = 0x00000008;
        public const int WS_EX_NOACTIVATE = 0x08000000;
        public const int WS_POPUP = unchecked((int)0x80000000);

        public const int ULW_ALPHA = 0x00000002;
        public const byte AC_SRC_OVER = 0x00;
        public const byte AC_SRC_ALPHA = 0x01;

        public const int WM_MOUSEACTIVATE = 0x0021;
        public const int MA_NOACTIVATE = 3;

        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        public static readonly IntPtr HWND_TOP = new IntPtr(0);
        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_NOMOVE = 0x0002;
        public const uint SWP_NOACTIVATE = 0x0010;
        public const uint SWP_SHOWWINDOW = 0x0040;
        public const uint SWP_HIDEWINDOW = 0x0080;

        public const uint GW_HWNDPREV = 3;
        public const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
        public const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; public POINT(int x, int y) { X = x; Y = y; } }
        [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int CX, CY; public SIZE(int cx, int cy) { CX = cx; CY = cy; } }
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        public struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }

        public delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)] public static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr hDC);
        [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr hDC);
        [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObj);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr hObj);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);
        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
        [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] public static extern IntPtr SetProcessDpiAwarenessContext(IntPtr value);
        [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out RECT pvAttribute, int cbAttribute);
        [DllImport("user32.dll")] public static extern int GetWindowTextLength(IntPtr hWnd);
        [DllImport("kernel32.dll")] public static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern bool QueryFullProcessImageName(IntPtr hProc, int flags, StringBuilder exeName, ref int size);
        [DllImport("winmm.dll", SetLastError = true)] public static extern bool PlaySound(IntPtr pszSound, IntPtr hmod, uint fdwSound);
    }

    sealed class PetSounds : IDisposable
    {
        const int SampleRate = 22050;
        const uint SND_ASYNC = 0x0001;
        const uint SND_NODEFAULT = 0x0002;
        const uint SND_MEMORY = 0x0004;

        struct Entry
        {
            public byte[] Wav;
            public GCHandle Pin;
        }

        readonly Dictionary<string, Entry> _entries = new Dictionary<string, Entry>();
        readonly Dictionary<string, double> _lastPlayed = new Dictionary<string, double>();
        readonly object _lock = new object();
        bool _disposed = false;

        public PetSounds()
        {
            Register("open_panel", SynthChime(new[] { 1318.5, 1975.5 }, new[] { 0.0, 0.055 }, new[] { 0.11, 0.12 }, 0.15, 0.22));
            Register("close_panel", SynthChime(new[] { 987.8, 659.3 }, new[] { 0.0, 0.045 }, new[] { 0.09, 0.10 }, 0.13, 0.16));
            Register("click", SynthGlide(520.0, 700.0, 0.048, 0.14, 0.0));
            Register("toggle_on", SynthChime(new[] { 880.0, 1174.7 }, new[] { 0.0, 0.042 }, new[] { 0.075, 0.085 }, 0.14, 0.15));
            Register("toggle_off", SynthChime(new[] { 880.0, 698.5 }, new[] { 0.0, 0.042 }, new[] { 0.075, 0.085 }, 0.13, 0.10));
            Register("pet", SynthMeowChirp());
            Register("done", SynthChime(new[] { 1046.5, 1318.5, 1568.0, 2093.0 }, new[] { 0.0, 0.068, 0.136, 0.204 }, new[] { 0.16, 0.16, 0.18, 0.24 }, 0.16, 0.28));
            Register("thinking", SynthChime(new[] { 784.0, 880.0 }, new[] { 0.0, 0.075 }, new[] { 0.11, 0.13 }, 0.11, 0.14));
            Register("error", SynthChime(new[] { 659.3, 554.4, 493.9 }, new[] { 0.0, 0.075, 0.150 }, new[] { 0.11, 0.11, 0.16 }, 0.15, 0.08));
            Register("pout", SynthGlide(698.5, 554.4, 0.115, 0.14, 0.14));
            Register("sleep", SynthChime(new[] { 784.0, 523.3 }, new[] { 0.0, 0.110 }, new[] { 0.16, 0.22 }, 0.12, 0.10));
            Register("wake", SynthChime(new[] { 523.3, 659.3, 784.0 }, new[] { 0.0, 0.060, 0.120 }, new[] { 0.11, 0.11, 0.15 }, 0.13, 0.18));
            Register("drop", SynthGlide(330.0, 510.0, 0.090, 0.15, 0.08));
        }

        void Register(string name, float[] samples)
        {
            byte[] wav = EncodeWav(samples);
            GCHandle pin = GCHandle.Alloc(wav, GCHandleType.Pinned);
            _entries[name] = new Entry { Wav = wav, Pin = pin };
        }

        public void Play(string name, double nowSec, double cooldownSec, bool enabled)
        {
            if (!enabled || _disposed) return;
            lock (_lock)
            {
                Entry ent;
                if (!_entries.TryGetValue(name, out ent)) return;
                double last;
                if (_lastPlayed.TryGetValue(name, out last) && (nowSec - last) < cooldownSec) return;
                _lastPlayed[name] = nowSec;
                try
                {
                    Native.PlaySound(ent.Pin.AddrOfPinnedObject(), IntPtr.Zero, SND_MEMORY | SND_ASYNC | SND_NODEFAULT);
                }
                catch { }
            }
        }

        static float[] SynthChime(double[] freqs, double[] starts, double[] durs, double gain, double sparkle)
        {
            double total = 0;
            for (int i = 0; i < freqs.Length; i++) total = Math.Max(total, starts[i] + durs[i]);
            int n = (int)Math.Ceiling((total + 0.03) * SampleRate);
            float[] buf = new float[n];
            for (int k = 0; k < freqs.Length; k++)
            {
                int i0 = (int)(starts[k] * SampleRate);
                int len = (int)(durs[k] * SampleRate);
                double f = freqs[k];
                for (int i = 0; i < len && (i0 + i) < n; i++)
                {
                    double t = (double)i / SampleRate;
                    double u = (double)i / Math.Max(1, len);
                    double env = Math.Min(1.0, t / 0.008) * Math.Exp(-u * 4.2) * (1.0 - Math.Pow(u, 4));
                    double s = Math.Sin(2.0 * Math.PI * f * t)
                             + sparkle * Math.Sin(2.0 * Math.PI * f * 2.0 * t) * Math.Exp(-u * 6.0);
                    buf[i0 + i] += (float)(s * env * gain);
                }
            }
            return buf;
        }

        static float[] SynthGlide(double f0, double f1, double dur, double gain, double harm)
        {
            int n = (int)Math.Ceiling((dur + 0.015) * SampleRate);
            float[] buf = new float[n];
            double phase = 0;
            int len = (int)(dur * SampleRate);
            for (int i = 0; i < len && i < n; i++)
            {
                double t = (double)i / SampleRate;
                double u = (double)i / Math.Max(1, len);
                double f = f0 + (f1 - f0) * Math.Pow(u, 0.72);
                phase += 2.0 * Math.PI * f / SampleRate;
                double env = Math.Min(1.0, t / 0.006) * Math.Sin(Math.PI * Math.Pow(u, 0.65));
                double s = Math.Sin(phase) + harm * Math.Sin(phase * 2.0) * (1.0 - u);
                buf[i] = (float)(s * env * gain);
            }
            return buf;
        }

        static float[] SynthMeowChirp()
        {
            double dur = 0.25;
            int n = (int)Math.Ceiling((dur + 0.02) * SampleRate);
            float[] buf = new float[n];
            double phase = 0;
            int len = (int)(dur * SampleRate);
            for (int i = 0; i < len && i < n; i++)
            {
                double t = (double)i / SampleRate;
                double u = (double)i / Math.Max(1, len);
                // Cute soft "mrr-ow~" pitch contour with gentle vibrato
                double contour = u < 0.42
                    ? (600.0 + 340.0 * Math.Sin(u / 0.42 * Math.PI * 0.5))
                    : (940.0 - 180.0 * Math.Pow((u - 0.42) / 0.58, 1.1));
                double f = contour + Math.Sin(2.0 * Math.PI * 16.0 * t) * 14.0 * u;
                phase += 2.0 * Math.PI * f / SampleRate;
                double purr = 0.88 + 0.12 * Math.Sin(2.0 * Math.PI * 28.0 * t);
                double env = Math.Min(1.0, t / 0.018) * Math.Pow(1.0 - u, 1.25) * purr;
                double s = Math.Sin(phase) + 0.20 * Math.Sin(phase * 2.0) + 0.06 * Math.Sin(phase * 3.0);
                buf[i] = (float)(s * env * 0.145);
            }
            return buf;
        }

        static byte[] EncodeWav(float[] samples)
        {
            int dataBytes = samples.Length * 2;
            using (var ms = new MemoryStream(44 + dataBytes))
            using (var bw = new BinaryWriter(ms))
            {
                bw.Write(Encoding.ASCII.GetBytes("RIFF"));
                bw.Write(36 + dataBytes);
                bw.Write(Encoding.ASCII.GetBytes("WAVE"));
                bw.Write(Encoding.ASCII.GetBytes("fmt "));
                bw.Write(16);
                bw.Write((short)1); // PCM
                bw.Write((short)1); // mono
                bw.Write(SampleRate);
                bw.Write(SampleRate * 2);
                bw.Write((short)2);
                bw.Write((short)16);
                bw.Write(Encoding.ASCII.GetBytes("data"));
                bw.Write(dataBytes);
                for (int i = 0; i < samples.Length; i++)
                {
                    float v = Math.Max(-0.88f, Math.Min(0.88f, samples[i]));
                    bw.Write((short)Math.Round(v * 32767f));
                }
                return ms.ToArray();
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try { Native.PlaySound(IntPtr.Zero, IntPtr.Zero, 0); } catch { }
            lock (_lock)
            {
                foreach (var kv in _entries)
                {
                    if (kv.Value.Pin.IsAllocated) kv.Value.Pin.Free();
                }
                _entries.Clear();
            }
        }
    }

    class AnimSheet
    {
        public Bitmap Sheet;
        public int Cols = 8, Rows = 6, FrameCount = 48;
        public int CellW, CellH;
        public float Fps = 12f;
    }

    class PetForm : Form
    {
        const int SPR_W = 512, SPR_H = 430, SPR_BASE_Y = 412;

        PetConfig _cfg;
        Dictionary<string, Bitmap> _sprites = new Dictionary<string, Bitmap>();
        Dictionary<string, AnimSheet> _anims = new Dictionary<string, AnimSheet>();
        Bitmap _starSprite;
        NotifyIcon _tray;
        PetPanelForm _panel;
        PetSounds _sounds;
        double _panelLastClosedAt = -10;
        bool _mouseInsideWin = false;
        bool _hoverStar = false;
        float _hoverStarBlend = 0f;
        double _hoverStarSince = -10;
        bool _starClickCandidate = false;
        RectangleF _lastBubbleRect = RectangleF.Empty;
        System.Windows.Forms.Timer _animTimer;
        System.Windows.Forms.Timer _winTimer;
        Stopwatch _sw = new Stopwatch();
        double _lastFrameSec = 0;
        UdpClient _udp;
        Thread _udpThread;
        volatile bool _running = true;
        readonly object _stateLock = new object();
        Queue<string> _pendingEvents = new Queue<string>();

        // State machine
        PetState _state = PetState.IdleHappy;
        PetState _lastLying = PetState.IdleHappy;
        double _time = 0;
        double _nextIdleShift = 6.0;
        double _nextWalkAt = 12.0;
        double _lastActivityTime = 0;
        double _doneUntil = 0;
        double _petUntil = 0;
        double _errorUntil = 0;
        double _thinkExpireAt = 0;
        string _bubbleText = "";
        double _bubbleStart = 0;
        double _bubbleUntil = 0;
        bool _bubbleIsThought = false;
        bool _isHookWorking = false;

        // Smooth crossfade & elastic spring pop
        string _curSprKey = "idle_happy";
        string _prevSprKey = "idle_happy";
        double _curAnimTime = 0;
        double _prevAnimTime = 0;
        float _fadeT = 1.0f;
        float _prevLyingBlend = 1.0f;
        float _curLyingBlend = 1.0f;
        float _popImpulse = 0f;
        float _popVel = 0f;

        // Walking & position
        float _curWalkOffsetX = 0;
        float _walkTargetX = 0;
        float _walkStartX = 0;
        float _walkSpeed = 54f;
        float _dpiScale = 1.25f;

        // Window tracking
        IntPtr _agHwnd = IntPtr.Zero;
        Native.RECT _agRect;
        bool _agFound = false;
        bool _agMinimized = false;
        bool _hiddenByUser = false;
        bool _currentlyShown = false;

        // Dragging
        bool _mouseDown = false;
        bool _dragging = false;
        Point _dragStartScreen;
        Point _dragWinStart;
        int _curWinX, _curWinY;
        float _dragVelX = 0;
        float _dragTilt = 0;
        int _lastMouseScreenX;
        double _lastDragTick = 0;
        double _lastClickTime = -10;
        bool _dragMovedEnough = false;

        // Floating star spring & trail
        float _starX = 0, _starY = 0;
        float _starTrailX = 0;
        double _nextStarDustAt = 0;

        // Particles
        List<Particle> _particles = new List<Particle>();
        double _nextParticleAt = 0;
        Random _rng = new Random();

        // Rendering cache
        Bitmap _frameBmp;
        int _winW = 360, _winH = 290;
        int _drawSprW = 190, _drawSprH = 160;
        int _sprOriginX = 85, _sprOriginY = 92;
        int _baselineOffsetInWin = 245;
        int _lastUlwErr = 0;

        // Cached fonts
        Font _bubbleFont;
        Font _zzzFont;

        public PetForm(string spriteDir, bool showStartupGreeting)
        {
            _cfg = PetConfig.Load();
            _sounds = new PetSounds();
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;

            LoadSprites(spriteDir);
            DetectDpi();
            RecalcWindowMetrics();
            BuildTrayAndMenu();
            LocateAntigravity();
            SnapWindowToAnchor();

            _sw.Start();
            _lastFrameSec = _sw.Elapsed.TotalSeconds;

            if (showStartupGreeting)
            {
                ShowBubble("喵~ 我趴好啦", 3.4, false);
            }

            _nextIdleShift = 5.5 + _rng.NextDouble() * 5.0;
            _nextWalkAt = 11.0 + _rng.NextDouble() * 8.0;

            StartUdpListener();

            // ~60 fps high-smoothness loop driven by real Stopwatch dt
            _animTimer = new System.Windows.Forms.Timer { Interval = 16 };
            _animTimer.Tick += OnAnimTick;
            _animTimer.Start();

            _winTimer = new System.Windows.Forms.Timer { Interval = 36 };
            _winTimer.Tick += OnWindowPoll;
            _winTimer.Start();

            MouseDown += OnPetMouseDown;
            MouseMove += OnPetMouseMove;
            MouseUp += OnPetMouseUp;
            MouseEnter += (s, e) => { _mouseInsideWin = true; };
            MouseLeave += (s, e) => { _mouseInsideWin = false; _hoverStar = false; };
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.Style = Native.WS_POPUP;
                cp.ExStyle = Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW | Native.WS_EX_TOPMOST | Native.WS_EX_NOACTIVATE;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_MOUSEACTIVATE)
            {
                m.Result = new IntPtr(Native.MA_NOACTIVATE);
                return;
            }
            base.WndProc(ref m);
        }

        void LoadSprites(string dir)
        {
            string[] keys = {
                "idle_pout", "idle_happy", "idle_happy_paws", "sleep", "pet_headpat",
                "walk_right", "walk_left", "think_work", "happy_done_a", "drag_dangle"
            };
            foreach (string k in keys)
            {
                string path = Path.Combine(dir, k + ".png");
                if (File.Exists(path))
                {
                    byte[] bytes = File.ReadAllBytes(path);
                    using (var ms = new MemoryStream(bytes))
                    using (var tmp = new Bitmap(ms))
                    {
                        var copy = new Bitmap(tmp.Width, tmp.Height, PixelFormat.Format32bppPArgb);
                        using (Graphics g = Graphics.FromImage(copy)) g.DrawImage(tmp, 0, 0, tmp.Width, tmp.Height);
                        _sprites[k] = copy;
                    }
                }
            }
            string sp = Path.Combine(dir, "star_buddy.png");
            if (File.Exists(sp))
            {
                byte[] bytes = File.ReadAllBytes(sp);
                using (var ms = new MemoryStream(bytes))
                using (var tmp = new Bitmap(ms))
                {
                    var copy = new Bitmap(tmp.Width, tmp.Height, PixelFormat.Format32bppPArgb);
                    using (Graphics g = Graphics.FromImage(copy)) g.DrawImage(tmp, 0, 0, tmp.Width, tmp.Height);
                    _starSprite = copy;
                }
            }

            // Load any 8x6 animated sprite sheets from sprites/anim/<key>_sheet.png
            string animDir = Path.Combine(dir, "anim");
            if (Directory.Exists(animDir))
            {
                foreach (string file in Directory.GetFiles(animDir, "*_sheet.png"))
                {
                    string fn = Path.GetFileNameWithoutExtension(file);
                    if (!fn.EndsWith("_sheet")) continue;
                    string key = fn.Substring(0, fn.Length - "_sheet".Length);
                    try
                    {
                        byte[] bytes = File.ReadAllBytes(file);
                        using (var ms = new MemoryStream(bytes))
                        using (var tmp = new Bitmap(ms))
                        {
                            var copy = new Bitmap(tmp.Width, tmp.Height, PixelFormat.Format32bppPArgb);
                            using (Graphics g = Graphics.FromImage(copy)) g.DrawImage(tmp, 0, 0, tmp.Width, tmp.Height);
                            _anims[key] = new AnimSheet
                            {
                                Sheet = copy,
                                Cols = 8,
                                Rows = 6,
                                FrameCount = 48,
                                CellW = copy.Width / 8,
                                CellH = copy.Height / 6,
                                Fps = (key.StartsWith("walk") || key == "drag_dangle") ? 14f : 12f
                            };
                        }
                    }
                    catch (Exception ex) { LogError("Load anim " + key + " failed: " + ex.Message); }
                }
            }
        }

        void DetectDpi()
        {
            try
            {
                uint dpi = 0;
                if (_agHwnd != IntPtr.Zero) dpi = Native.GetDpiForWindow(_agHwnd);
                if (dpi == 0 && IsHandleCreated) dpi = Native.GetDpiForWindow(Handle);
                if (dpi >= 96 && dpi <= 384) _dpiScale = dpi / 96.0f;
            }
            catch { }
        }

        void RecalcWindowMetrics()
        {
            float eff = _dpiScale * _cfg.Scale;
            _drawSprW = (int)Math.Round(186f * eff);
            _drawSprH = (int)Math.Round(_drawSprW * (float)SPR_H / SPR_W);
            int padSide = (int)Math.Round(76f * eff);
            int padTop = (int)Math.Round(70f * eff);
            int padBot = (int)Math.Round(26f * eff); // room for soft contact shadow underneath

            _winW = _drawSprW + padSide * 2;
            _winH = _drawSprH + padTop + padBot;
            _sprOriginX = padSide;
            _sprOriginY = padTop;
            _baselineOffsetInWin = _sprOriginY + (int)Math.Round(_drawSprH * (float)SPR_BASE_Y / SPR_H);

            if (_frameBmp != null) _frameBmp.Dispose();
            _frameBmp = new Bitmap(_winW, _winH, PixelFormat.Format32bppPArgb);

            if (_bubbleFont != null) _bubbleFont.Dispose();
            _bubbleFont = new Font("Microsoft YaHei UI", Math.Max(11f, 12.2f * _dpiScale), FontStyle.Regular, GraphicsUnit.Pixel);
            if (_zzzFont != null) _zzzFont.Dispose();
            _zzzFont = new Font("Segoe UI", 13.5f * eff, FontStyle.Bold, GraphicsUnit.Pixel);
            if (_panel != null) _panel.UpdateDpi(_dpiScale);
        }

        Icon BuildTrayIcon()
        {
            try
            {
                if (_starSprite != null)
                {
                    using (Bitmap bm = new Bitmap(32, 32, PixelFormat.Format32bppArgb))
                    using (Graphics g = Graphics.FromImage(bm))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.DrawImage(_starSprite, 0, 0, 32, 32);
                        IntPtr hIcon = bm.GetHicon();
                        return Icon.FromHandle(hIcon);
                    }
                }
            }
            catch { }
            return SystemIcons.Application;
        }

        void BuildTrayAndMenu()
        {
            _panel = new PetPanelForm(this, _starSprite, _dpiScale);
            _panel.PanelClosed += () =>
            {
                _panelLastClosedAt = _sw.Elapsed.TotalSeconds;
                PlaySfx("close_panel", 0.12);
            };

            _tray = new NotifyIcon
            {
                Icon = BuildTrayIcon(),
                Text = "Gemini 小猫桌宠（点击星星或右键打开调试面板）",
                Visible = true
            };
            _tray.MouseUp += (s, e) =>
            {
                if (e.Button == MouseButtons.Right)
                {
                    TogglePanelNearTray();
                }
            };
            _tray.DoubleClick += (s, e) => { _hiddenByUser = false; UpdateVisibility(); TriggerDoneCheer("喵呜~ 我在呢"); };
        }

        internal PetConfig Config { get { return _cfg; } }
        internal bool IsHiddenByUser { get { return _hiddenByUser; } }
        internal bool IsSleeping { get { return _state == PetState.Sleep; } }
        internal PetState CurrentState { get { return _state; } }

        internal string GetStateLabel()
        {
            switch (_state)
            {
                case PetState.IdleHappy:
                case PetState.IdleHappyPaws: return "待机中";
                case PetState.IdlePout: return "嘟嘟嘴";
                case PetState.Sleep: return "打盹中";
                case PetState.WalkRight:
                case PetState.WalkLeft: return "散步中";
                case PetState.Drag: return "被拎起";
                case PetState.Petting: return "摸头中";
                case PetState.Thinking: return "思考中";
                case PetState.Done: return "干完啦";
                case PetState.Error: return "报错喵";
                default: return "待机中";
            }
        }

        internal void PanelActionPet() { TriggerPet(); }
        internal void PanelActionWalk() { StartWalk(); }
        internal void PanelActionToggleSleep() { ToggleSleep(); }
        internal void PanelActionPreviewEvent(string ev)
        {
            if (ev == "pout")
            {
                _isHookWorking = false;
                SetState(PetState.IdlePout, 0.45f);
                _lastLying = PetState.IdlePout;
                _lastActivityTime = _time;
                ShowBubble("哼~ 嘟嘟嘴喵", 2.6, false);
                PlaySfx("pout", 0.25);
            }
            else
            {
                EnqueueEvent(ev);
            }
        }
        internal void PanelActionSetScale(float scale)
        {
            _cfg.Scale = scale;
            _cfg.Save();
            RecalcWindowMetrics();
            SnapWindowToAnchor();
        }
        internal void PanelActionSetRange(int range)
        {
            _cfg.WalkRange = range;
            _cfg.Save();
            _curWalkOffsetX = Math.Max(-range / 2f, Math.Min(range / 2f, _curWalkOffsetX));
        }
        internal void PanelActionToggleAutoWalk() { _cfg.AutoWalk = !_cfg.AutoWalk; _cfg.Save(); }
        internal void PanelActionToggleFollow() { _cfg.FollowAntigravity = !_cfg.FollowAntigravity; _cfg.Save(); UpdateVisibility(); }
        internal void PanelActionToggleTopmost() { _cfg.AlwaysTopmost = !_cfg.AlwaysTopmost; _cfg.Save(); }
        internal void PanelActionToggleBubbles() { _cfg.ShowBubbles = !_cfg.ShowBubbles; _cfg.Save(); }
        internal void PanelActionToggleSound() { _cfg.EnableSound = !_cfg.EnableSound; _cfg.Save(); }
        internal void PlaySfx(string name, double cooldownSec)
        {
            if (_sounds != null && _cfg.EnableSound)
                _sounds.Play(name, _sw.Elapsed.TotalSeconds, cooldownSec, true);
        }
        internal void PanelActionReset()
        {
            _cfg.OffsetXFromCenter = 0;
            _cfg.OffsetYFromBottom = 132;
            _curWalkOffsetX = 0;
            _cfg.Save();
            _hiddenByUser = false;
            SnapWindowToAnchor();
            UpdateVisibility();
            TriggerPop(0.9f);
            ShowBubble("回到对话框上啦~", 2.0, false);
            PlaySfx("drop", 0.2);
        }
        internal void PanelActionToggleHide() { _hiddenByUser = !_hiddenByUser; UpdateVisibility(); }
        internal void PanelActionExit() { ExitApp(); }

        void RefreshMenuChecks()
        {
            if (_panel != null && _panel.Visible) _panel.RefreshVisual();
        }

        bool IsPointOnStar(Point localPt)
        {
            if (_starSprite == null || (_starX == 0 && _starY == 0)) return false;
            float hitR = 31f * _dpiScale * _cfg.Scale;
            float dx = localPt.X - _starX;
            float dy = localPt.Y - _starY;
            return (dx * dx + dy * dy) <= hitR * hitR;
        }

        void TogglePanelAtStar()
        {
            if (_panel == null) return;
            if (_panel.Visible)
            {
                _panel.HidePanel();
                return;
            }
            if (_sw.Elapsed.TotalSeconds - _panelLastClosedAt < 0.22) return;

            Point anchorScreen = new Point(
                _curWinX + (int)Math.Round(_starX),
                _curWinY + (int)Math.Round(_starY)
            );
            int padGap = (int)Math.Round(30f * _dpiScale * _cfg.Scale);
            PlaySfx("open_panel", 0.12);
            _panel.ShowNear(anchorScreen, padGap, false);
        }

        void TogglePanelNearTray()
        {
            if (_panel == null) return;
            if (_panel.Visible)
            {
                _panel.HidePanel();
                return;
            }
            if (_sw.Elapsed.TotalSeconds - _panelLastClosedAt < 0.22) return;
            PlaySfx("open_panel", 0.12);
            _panel.ShowNear(Cursor.Position, (int)Math.Round(8f * _dpiScale), true);
        }

        void ShowBubble(string text, double duration, bool isThought)
        {
            _bubbleText = text;
            _bubbleStart = _time;
            _bubbleUntil = _time + duration;
            _bubbleIsThought = isThought;
        }

        void TriggerPop(float strength)
        {
            _popVel -= strength * 9.5f; // squash down then rebound!
        }

        static bool IsLyingState(PetState st)
        {
            return st == PetState.IdleHappy || st == PetState.IdleHappyPaws ||
                   st == PetState.IdlePout || st == PetState.Sleep ||
                   st == PetState.Petting || st == PetState.Error;
        }

        static string SpriteKeyForState(PetState st)
        {
            switch (st)
            {
                case PetState.IdleHappy: return "idle_happy";
                case PetState.IdleHappyPaws: return "idle_happy_paws";
                case PetState.IdlePout:
                case PetState.Error: return "idle_pout";
                case PetState.Sleep: return "sleep";
                case PetState.WalkRight: return "walk_right";
                case PetState.WalkLeft: return "walk_left";
                case PetState.Drag: return "drag_dangle";
                case PetState.Petting: return "pet_headpat";
                case PetState.Thinking: return "think_work";
                case PetState.Done: return "happy_done_a"; // Consistent original rainbow skirt colors!
                default: return "idle_happy";
            }
        }

        void SetState(PetState next, float popStrength)
        {
            if (next == _state) return;
            string oldKey = SpriteKeyForState(_state);
            string newKey = SpriteKeyForState(next);
            float oldLying = IsLyingState(_state) ? 1f : 0f;
            float newLying = IsLyingState(next) ? 1f : 0f;

            _state = next;
            if (newKey != oldKey)
            {
                _prevSprKey = oldKey;
                _prevAnimTime = _curAnimTime;
                _curSprKey = newKey;
                _curAnimTime = 0;
                _prevLyingBlend = oldLying;
                _curLyingBlend = newLying;
                _fadeT = 0f;
            }
            if (popStrength > 0.01f) TriggerPop(popStrength);
        }

        void StartUdpListener()
        {
            try
            {
                _udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, _cfg.UdpPort));
                _udp.Client.ReceiveTimeout = 500;
                _udpThread = new Thread(() =>
                {
                    IPEndPoint ep = new IPEndPoint(IPAddress.Any, 0);
                    while (_running)
                    {
                        try
                        {
                            byte[] data = _udp.Receive(ref ep);
                            if (data != null && data.Length > 0 && data.Length <= 64)
                            {
                                string msg = Encoding.ASCII.GetString(data).Trim().ToLowerInvariant();
                                EnqueueEvent(msg);
                            }
                        }
                        catch (SocketException) { }
                        catch (ObjectDisposedException) { break; }
                        catch { }
                    }
                });
                _udpThread.IsBackground = true;
                _udpThread.Start();
            }
            catch { }
        }

        void EnqueueEvent(string ev)
        {
            lock (_stateLock)
            {
                if (_pendingEvents.Count < 16) _pendingEvents.Enqueue(ev);
            }
        }

        void ProcessPendingEvents()
        {
            string ev;
            while (true)
            {
                lock (_stateLock)
                {
                    if (_pendingEvents.Count == 0) break;
                    ev = _pendingEvents.Dequeue();
                }
                if (_dragging) continue;
                _lastActivityTime = _time;

                switch (ev)
                {
                    case "session_start":
                        TriggerDoneCheer("新对话开张啦喵~");
                        break;
                    case "thinking":
                    case "working":
                        _isHookWorking = true;
                        _thinkExpireAt = _time + 45.0;
                        if (_state != PetState.Petting && _state != PetState.Thinking)
                        {
                            SetState(PetState.Thinking, 0.7f);
                            PlaySfx("thinking", 8.0);
                        }
                        if (ev == "working") ShowBubble("认真干活中...", 2.8, true);
                        else if (_time > _bubbleUntil) ShowBubble("思考中喵...", 2.4, true);
                        break;
                    case "done":
                        _isHookWorking = false;
                        TriggerDoneCheer("完成啦喵~");
                        break;
                    case "error":
                        _isHookWorking = false;
                        SetState(PetState.Error, 0.85f);
                        _errorUntil = _time + 4.5;
                        ShowBubble("哎呀报错了喵", 4.0, true);
                        PlaySfx("error", 4.0);
                        break;
                    case "wake":
                        if (_state == PetState.Sleep)
                        {
                            SetState(PetState.IdleHappy, 0.6f);
                            PlaySfx("wake", 0.4);
                        }
                        break;
                    case "pet": TriggerPet(); break;
                    case "walk": StartWalk(); break;
                    case "sleep": SetState(PetState.Sleep, 0.35f); break;
                    case "quit": ExitApp(); break;
                }
            }
        }

        void TriggerPet()
        {
            SetState(PetState.Petting, 0.45f);
            _petUntil = _time + (_anims.ContainsKey("pet_headpat") ? 4.0 : 2.8);
            _lastActivityTime = _time;
            ShowBubble("呼噜呼噜~", 2.8, false);
            PlaySfx("pet", 0.35);
            for (int i = 0; i < 4; i++) SpawnHeart();
        }

        void TriggerDoneCheer(string text)
        {
            SetState(PetState.Done, 1.0f);
            _doneUntil = _time + 4.0;
            _lastActivityTime = _time;
            ShowBubble(text, 3.4, false);
            PlaySfx("done", 2.5);
            for (int i = 0; i < 7; i++) SpawnSparkle();
        }

        void ToggleSleep()
        {
            if (_state == PetState.Sleep)
            {
                SetState(PetState.IdleHappy, 0.65f);
                _lastLying = PetState.IdleHappy;
                ShowBubble("早安喵~", 2.0, false);
                PlaySfx("wake", 0.3);
            }
            else
            {
                SetState(PetState.Sleep, 0.35f);
                ShowBubble("晚安喵...", 2.2, true);
                PlaySfx("sleep", 0.3);
            }
            _lastActivityTime = _time;
        }

        void StartWalk()
        {
            float half = _cfg.WalkRange / 2f;
            float target = (float)(_rng.NextDouble() * _cfg.WalkRange - half);
            if (Math.Abs(target - _curWalkOffsetX) < 60f)
                target = (_curWalkOffsetX >= 0) ? -Math.Min(half, 140f) : Math.Min(half, 140f);
            _walkStartX = _curWalkOffsetX;
            _walkTargetX = target;
            SetState((target >= _curWalkOffsetX) ? PetState.WalkRight : PetState.WalkLeft, 0.7f);
            _lastActivityTime = _time;
        }

        void SpawnHeart()
        {
            float headY = IsLyingState(_state) ? 0.44f : 0.24f;
            _particles.Add(new Particle
            {
                X = _sprOriginX + _drawSprW * (0.34f + (float)_rng.NextDouble() * 0.34f),
                Y = _sprOriginY + _drawSprH * headY,
                VX = (float)(_rng.NextDouble() - 0.5) * 18f * _dpiScale,
                VY = (-32f - (float)_rng.NextDouble() * 20f) * _dpiScale,
                Life = 0,
                MaxLife = 1.25f + (float)_rng.NextDouble() * 0.45f,
                Size = (12f + (float)_rng.NextDouble() * 6f) * _dpiScale * _cfg.Scale,
                Kind = 0,
                Color = (_rng.Next(2) == 0) ? Color.FromArgb(242, 128, 172) : Color.FromArgb(255, 162, 198)
            });
        }

        void SpawnZzz()
        {
            _particles.Add(new Particle
            {
                X = _sprOriginX + _drawSprW * 0.65f,
                Y = _sprOriginY + _drawSprH * 0.42f,
                VX = 12f * _dpiScale,
                VY = -20f * _dpiScale,
                Life = 0,
                MaxLife = 2.1f,
                Size = (12f + (float)_rng.NextDouble() * 5f) * _dpiScale * _cfg.Scale,
                Kind = 1,
                Color = Color.FromArgb(148, 128, 212)
            });
        }

        void SpawnSparkle()
        {
            Color[] pal = {
                Color.FromArgb(255, 206, 92),
                Color.FromArgb(245, 146, 190),
                Color.FromArgb(128, 208, 170),
                Color.FromArgb(136, 168, 240)
            };
            _particles.Add(new Particle
            {
                X = _sprOriginX + _drawSprW * (0.20f + (float)_rng.NextDouble() * 0.60f),
                Y = _sprOriginY + _drawSprH * (0.16f + (float)_rng.NextDouble() * 0.34f),
                VX = (float)(_rng.NextDouble() - 0.5) * 40f * _dpiScale,
                VY = (-26f - (float)_rng.NextDouble() * 28f) * _dpiScale,
                Life = 0,
                MaxLife = 0.95f + (float)_rng.NextDouble() * 0.45f,
                Size = (7.5f + (float)_rng.NextDouble() * 5f) * _dpiScale * _cfg.Scale,
                Kind = 2,
                Color = pal[_rng.Next(pal.Length)]
            });
        }

        void SpawnStarDust(float sx, float sy)
        {
            Color[] pal = {
                Color.FromArgb(255, 218, 118),
                Color.FromArgb(250, 168, 208),
                Color.FromArgb(142, 224, 194),
                Color.FromArgb(158, 184, 248)
            };
            _particles.Add(new Particle
            {
                X = sx + (float)(_rng.NextDouble() - 0.5) * 14f * _dpiScale,
                Y = sy + (float)(_rng.NextDouble() - 0.5) * 10f * _dpiScale,
                VX = (float)(_rng.NextDouble() - 0.5) * 8f * _dpiScale,
                VY = (6f + (float)_rng.NextDouble() * 8f) * _dpiScale,
                Life = 0,
                MaxLife = 0.85f + (float)_rng.NextDouble() * 0.4f,
                Size = (2.6f + (float)_rng.NextDouble() * 2.4f) * _dpiScale * _cfg.Scale,
                Kind = 3,
                Color = pal[_rng.Next(pal.Length)]
            });
        }

        void LocateAntigravity()
        {
            IntPtr best = IntPtr.Zero;
            int bestArea = 0;
            Native.RECT bestRect = new Native.RECT();

            Native.EnumWindows((hwnd, lParam) =>
            {
                if (!Native.IsWindowVisible(hwnd)) return true;
                if (Native.GetWindowTextLength(hwnd) == 0) return true;
                uint pid;
                Native.GetWindowThreadProcessId(hwnd, out pid);
                string procName = "";
                IntPtr hp = Native.OpenProcess(Native.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
                if (hp != IntPtr.Zero)
                {
                    try
                    {
                        StringBuilder sb = new StringBuilder(512);
                        int sz = sb.Capacity;
                        if (Native.QueryFullProcessImageName(hp, 0, sb, ref sz))
                            procName = Path.GetFileNameWithoutExtension(sb.ToString());
                    }
                    finally { Native.CloseHandle(hp); }
                }
                if (!string.Equals(procName, "Antigravity", StringComparison.OrdinalIgnoreCase)) return true;
                if (Native.IsIconic(hwnd))
                {
                    if (best == IntPtr.Zero) { best = hwnd; bestRect = new Native.RECT(); }
                    return true;
                }
                Native.RECT r;
                if (Native.DwmGetWindowAttribute(hwnd, Native.DWMWA_EXTENDED_FRAME_BOUNDS, out r, Marshal.SizeOf(typeof(Native.RECT))) != 0)
                    Native.GetWindowRect(hwnd, out r);
                int w = r.Right - r.Left, h = r.Bottom - r.Top;
                if (w < 300 || h < 200) return true;
                if (w * h > bestArea) { bestArea = w * h; best = hwnd; bestRect = r; }
                return true;
            }, IntPtr.Zero);

            _agHwnd = best;
            _agFound = (best != IntPtr.Zero);
            _agMinimized = _agFound && Native.IsIconic(best);
            if (_agFound && !_agMinimized) _agRect = bestRect;
        }

        void SnapWindowToAnchor()
        {
            Rectangle refRect = (_agFound && !_agMinimized)
                ? Rectangle.FromLTRB(_agRect.Left, _agRect.Top, _agRect.Right, _agRect.Bottom)
                : Screen.PrimaryScreen.WorkingArea;

            float centerX = refRect.Left + refRect.Width / 2f + (_cfg.OffsetXFromCenter + _curWalkOffsetX) * _dpiScale;
            float baseY = refRect.Bottom - _cfg.OffsetYFromBottom * _dpiScale;

            _curWinX = (int)Math.Round(centerX - _winW / 2f);
            _curWinY = (int)Math.Round(baseY - _baselineOffsetInWin);

            Rectangle vs = SystemInformation.VirtualScreen;
            _curWinX = Math.Max(vs.Left - _sprOriginX / 2, Math.Min(vs.Right - _winW + _sprOriginX / 2, _curWinX));
            _curWinY = Math.Max(vs.Top - _sprOriginY / 2, Math.Min(vs.Bottom - _winH + 20, _curWinY));
        }

        void UpdateVisibility()
        {
            bool shouldShow = !_hiddenByUser;
            if (_cfg.FollowAntigravity) shouldShow = shouldShow && _agFound && !_agMinimized;
            if (shouldShow && !_currentlyShown)
            {
                Native.SetWindowPos(Handle, Native.HWND_TOPMOST, _curWinX, _curWinY, _winW, _winH, Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
                _currentlyShown = true;
                RenderFrame();
            }
            else if (!shouldShow && _currentlyShown)
            {
                Native.SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_HIDEWINDOW);
                _currentlyShown = false;
            }
        }

        void SyncZOrder()
        {
            if (!_currentlyShown) return;
            if (_panel != null && _panel.Visible)
            {
                // Keep pet layered cleanly underneath the open debug panel
                Native.SetWindowPos(Handle, _panel.Handle, _curWinX, _curWinY, _winW, _winH, Native.SWP_NOACTIVATE);
                return;
            }
            if (_cfg.AlwaysTopmost || !_agFound || _agMinimized)
            {
                Native.SetWindowPos(Handle, Native.HWND_TOPMOST, _curWinX, _curWinY, _winW, _winH, Native.SWP_NOACTIVATE);
                return;
            }
            IntPtr fg = Native.GetForegroundWindow();
            if (fg == _agHwnd || fg == Handle)
            {
                Native.SetWindowPos(Handle, Native.HWND_TOPMOST, _curWinX, _curWinY, _winW, _winH, Native.SWP_NOACTIVATE);
            }
            else
            {
                IntPtr prev = Native.GetWindow(_agHwnd, Native.GW_HWNDPREV);
                if (prev == Handle) return;
                Native.SetWindowPos(Handle, prev != IntPtr.Zero ? prev : Native.HWND_TOP, _curWinX, _curWinY, _winW, _winH, Native.SWP_NOACTIVATE);
            }
        }

        void OnWindowPoll(object sender, EventArgs e)
        {
            LocateAntigravity();
            if (!_dragging)
            {
                uint newDpi = 0;
                if (_agHwnd != IntPtr.Zero && !_agMinimized) newDpi = Native.GetDpiForWindow(_agHwnd);
                if (newDpi >= 96 && newDpi <= 384 && Math.Abs(newDpi / 96.0f - _dpiScale) > 0.01f)
                {
                    _dpiScale = newDpi / 96.0f;
                    RecalcWindowMetrics();
                }
                SnapWindowToAnchor();
            }
            UpdateVisibility();
            SyncZOrder();
        }

        void OnPetMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right)
            {
                TogglePanelAtStar();
                return;
            }
            if (e.Button == MouseButtons.Left)
            {
                _mouseDown = true;
                _starClickCandidate = IsPointOnStar(e.Location);
                _dragMovedEnough = false;
                _dragStartScreen = Cursor.Position;
                _dragWinStart = new Point(_curWinX, _curWinY);
                _lastMouseScreenX = Cursor.Position.X;
                _lastDragTick = _time;
                Capture = true;
            }
        }

        void OnPetMouseMove(object sender, MouseEventArgs e)
        {
            if (!_mouseDown)
            {
                bool onStar = IsPointOnStar(e.Location);
                if (onStar && !_hoverStar) _hoverStarSince = _time;
                _hoverStar = onStar;
                Cursor = Cursors.Hand;
                return;
            }
            Point cur = Cursor.Position;
            int dx = cur.X - _dragStartScreen.X;
            int dy = cur.Y - _dragStartScreen.Y;
            if (!_dragMovedEnough && (dx * dx + dy * dy) > 25)
            {
                _dragMovedEnough = true;
                _starClickCandidate = false;
                _hoverStar = false;
                _dragging = true;
                if (_panel != null && _panel.Visible) _panel.HidePanel();
                SetState(PetState.Drag, 0.8f);
                _lastActivityTime = _time;
                _bubbleText = "";
                _bubbleUntil = 0;
            }
            if (_dragging)
            {
                _curWinX = _dragWinStart.X + dx;
                _curWinY = _dragWinStart.Y + dy;
                double dt = Math.Max(0.012, _time - _lastDragTick);
                float instVx = (cur.X - _lastMouseScreenX) / (float)dt;
                _dragVelX = _dragVelX * 0.65f + instVx * 0.35f;
                _lastMouseScreenX = cur.X;
                _lastDragTick = _time;
                _starTrailX = Math.Max(-30f, Math.Min(30f, _starTrailX - instVx * 0.012f));
                Native.SetWindowPos(Handle, Native.HWND_TOPMOST, _curWinX, _curWinY, _winW, _winH, Native.SWP_NOACTIVATE);
            }
        }

        void OnPetMouseUp(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            bool wasDrag = _dragging;
            bool wasStarClick = _starClickCandidate;
            _mouseDown = false;
            _dragging = false;
            _starClickCandidate = false;
            Capture = false;

            if (wasDrag)
            {
                Rectangle refRect = (_agFound && !_agMinimized)
                    ? Rectangle.FromLTRB(_agRect.Left, _agRect.Top, _agRect.Right, _agRect.Bottom)
                    : Screen.PrimaryScreen.WorkingArea;
                float centerX = _curWinX + _winW / 2f;
                float baseY = _curWinY + _baselineOffsetInWin;
                _cfg.OffsetXFromCenter = (int)Math.Round((centerX - (refRect.Left + refRect.Width / 2f)) / _dpiScale);
                _cfg.OffsetYFromBottom = (int)Math.Round((refRect.Bottom - baseY) / _dpiScale);
                _curWalkOffsetX = 0;
                _cfg.Save();

                _dragVelX = 0;
                SetState(_isHookWorking ? PetState.Thinking : _lastLying, 1.15f);
                _lastActivityTime = _time;
                _nextWalkAt = _time + 12.0 + _rng.NextDouble() * 8.0;
                ShowBubble("放好啦喵~", 1.7, false);
                PlaySfx("drop", 0.2);
                return;
            }

            if (wasStarClick)
            {
                _lastClickTime = -10;
                TogglePanelAtStar();
                return;
            }

            if (_time - _lastClickTime < 0.36)
            {
                _lastClickTime = -10;
                TriggerDoneCheer("比耶~ 陪你写代码!");
            }
            else
            {
                _lastClickTime = _time;
                TriggerPet();
            }
        }

        void OnAnimTick(object sender, EventArgs e)
        {
            double nowSec = _sw.Elapsed.TotalSeconds;
            float dt = (float)(nowSec - _lastFrameSec);
            _lastFrameSec = nowSec;
            if (dt < 0.004f) dt = 0.004f;
            if (dt > 0.05f) dt = 0.05f;

            _time += dt;
            _curAnimTime += dt;
            _prevAnimTime += dt;
            ProcessPendingEvents();

            // Smooth crossfade progress (0.18s)
            if (_fadeT < 1f)
            {
                _fadeT = Math.Min(1f, _fadeT + dt / 0.18f);
            }

            // Spring-damper squash/stretch pop impulse
            const float springK = 220f, damping = 16f;
            float acc = -springK * _popImpulse - damping * _popVel;
            _popVel += acc * dt;
            _popImpulse += _popVel * dt;
            if (Math.Abs(_popImpulse) < 0.001f && Math.Abs(_popVel) < 0.001f)
            {
                _popImpulse = 0; _popVel = 0;
            }

            float targetTilt = _dragging ? Math.Max(-18f, Math.Min(18f, -_dragVelX * 0.024f)) : 0f;
            _dragTilt += (targetTilt - _dragTilt) * Math.Min(1f, dt * 13f);
            _dragVelX *= (float)Math.Pow(0.06, dt);
            _starTrailX *= (float)Math.Pow(0.08, dt);

            // State machine transitions
            if (!_dragging)
            {
                if (_state == PetState.Petting && _time >= _petUntil)
                    SetState(_isHookWorking ? PetState.Thinking : _lastLying, 0.45f);
                else if (_state == PetState.Done && _time >= _doneUntil)
                    SetState(_lastLying, 0.8f);
                else if (_state == PetState.Error && _time >= _errorUntil)
                {
                    _lastLying = PetState.IdlePout;
                    SetState(PetState.IdlePout, 0.35f);
                }
                else if (_state == PetState.Thinking && _time >= _thinkExpireAt)
                {
                    _isHookWorking = false;
                    SetState(_lastLying, 0.5f);
                }
                else if (_state == PetState.WalkRight || _state == PetState.WalkLeft)
                {
                    float dir = (_state == PetState.WalkRight) ? 1f : -1f;
                    float total = Math.Max(1f, Math.Abs(_walkTargetX - _walkStartX));
                    float prog = Math.Abs(_curWalkOffsetX - _walkStartX) / total;
                    // Smooth ease-in-out speed envelope
                    float speedMul = 0.65f + 0.55f * (float)Math.Sin(Math.Max(0.08f, Math.Min(0.92f, prog)) * Math.PI);
                    _curWalkOffsetX += dir * _walkSpeed * speedMul * dt;
                    if ((dir > 0 && _curWalkOffsetX >= _walkTargetX) || (dir < 0 && _curWalkOffsetX <= _walkTargetX))
                    {
                        _curWalkOffsetX = _walkTargetX;
                        SetState(_lastLying, 0.85f);
                        _nextWalkAt = _time + 12.0 + _rng.NextDouble() * 10.0;
                    }
                    SnapWindowToAnchor();
                }
                else if (_state == PetState.IdleHappy || _state == PetState.IdleHappyPaws || _state == PetState.IdlePout)
                {
                    if (_time - _lastActivityTime > 95.0)
                    {
                        SetState(PetState.Sleep, 0.3f);
                    }
                    else
                    {
                        if (_time >= _nextIdleShift)
                        {
                            double r = _rng.NextDouble();
                            bool hasIdleAnim = _anims.ContainsKey("idle_happy");
                            PetState next;
                            if (hasIdleAnim)
                                next = (r < 0.84) ? PetState.IdleHappy : (r < 0.90 ? PetState.IdleHappyPaws : PetState.IdlePout);
                            else
                                next = (r < 0.42) ? PetState.IdleHappy : (r < 0.78 ? PetState.IdleHappyPaws : PetState.IdlePout);
                            _lastLying = next;
                            SetState(next, next == PetState.IdleHappy ? 0f : 0.25f);
                            _nextIdleShift = _time + (hasIdleAnim ? (11.0 + _rng.NextDouble() * 8.0) : (6.0 + _rng.NextDouble() * 7.0));
                        }
                        if (_cfg.AutoWalk && _time >= _nextWalkAt)
                        {
                            StartWalk();
                        }
                    }
                }
            }

            // Star position (smoothly blended lying<->standing height)
            float lyingBlend = Lerp(_prevLyingBlend, _curLyingBlend, SmoothStep(_fadeT));
            float starSpeed = (_state == PetState.Thinking) ? 2.8f : (_state == PetState.Sleep ? 0.85f : (_state == PetState.Done ? 3.8f : 1.55f));
            float starBaseX = _sprOriginX + _drawSprW * Lerp(0.89f, 0.92f, lyingBlend);
            float starBaseY = (_state == PetState.Sleep)
                ? (_sprOriginY + _drawSprH * 0.47f)
                : (_sprOriginY + _drawSprH * Lerp(0.17f, 0.33f, lyingBlend));
            float orbX = (_state == PetState.Thinking) ? (float)Math.Sin(_time * 1.9) * 14f : (float)Math.Cos(_time * starSpeed * 0.65) * 6f;
            float orbY = (float)Math.Sin(_time * starSpeed) * (_state == PetState.Sleep ? 4f : 8f);
            float tx = starBaseX + orbX * _dpiScale * _cfg.Scale + _starTrailX * _dpiScale;
            float ty = starBaseY + orbY * _dpiScale * _cfg.Scale;
            if (_starX == 0 && _starY == 0) { _starX = tx; _starY = ty; }
            _starX += (tx - _starX) * Math.Min(1f, dt * 10f);
            _starY += (ty - _starY) * Math.Min(1f, dt * 10f);

            // Track live hover state when cursor rests over floating star
            if (_mouseInsideWin && !_dragging)
            {
                Point pt = new Point(Cursor.Position.X - _curWinX, Cursor.Position.Y - _curWinY);
                bool nowOver = IsPointOnStar(pt);
                if (nowOver && !_hoverStar) _hoverStarSince = _time;
                _hoverStar = nowOver;
            }
            float hoverTarget = (_hoverStar || (_panel != null && _panel.Visible)) ? 1f : 0f;
            _hoverStarBlend += (hoverTarget - _hoverStarBlend) * Math.Min(1f, dt * 12f);

            // Ambient particles & star dust
            if (_time >= _nextStarDustAt && _state != PetState.Sleep)
            {
                SpawnStarDust(_starX, _starY);
                _nextStarDustAt = _time + (_state == PetState.Thinking || _state == PetState.Done ? 0.16 : 0.42);
            }
            if (_time >= _nextParticleAt)
            {
                if (_state == PetState.Sleep) { SpawnZzz(); _nextParticleAt = _time + 1.05; }
                else if (_state == PetState.Petting) { SpawnHeart(); _nextParticleAt = _time + 0.42; }
                else if (_state == PetState.Done) { SpawnSparkle(); _nextParticleAt = _time + 0.34; }
                else _nextParticleAt = _time + 0.45;
            }

            // Update particles
            for (int i = _particles.Count - 1; i >= 0; i--)
            {
                var p = _particles[i];
                p.Life += dt;
                if (p.Life >= p.MaxLife) { _particles.RemoveAt(i); continue; }
                p.X += p.VX * dt;
                p.Y += p.VY * dt;
                if (p.Kind == 1) p.X += (float)Math.Sin(_time * 2.4 + i) * 14f * dt;
                _particles[i] = p;
            }

            RenderFrame();
        }

        static float Lerp(float a, float b, float t) { return a + (b - a) * t; }
        static float SmoothStep(float t) { t = Math.Max(0f, Math.Min(1f, t)); return t * t * (3f - 2f * t); }

        void DrawSpriteWithAlpha(Graphics g, string key, double animTime, float alpha)
        {
            if (alpha <= 0.01f) return;
            float dx = -_drawSprW / 2f;
            float dy = -(_baselineOffsetInWin - _sprOriginY);

            AnimSheet anim;
            if (_anims.TryGetValue(key, out anim) && anim.Sheet != null)
            {
                int idx = ((int)(animTime * anim.Fps)) % anim.FrameCount;
                if (idx < 0) idx = 0;
                int col = idx % anim.Cols;
                int row = idx / anim.Cols;
                Rectangle srcRect = new Rectangle(col * anim.CellW, row * anim.CellH, anim.CellW, anim.CellH);
                Rectangle dstRect = new Rectangle((int)Math.Round(dx), (int)Math.Round(dy), _drawSprW, _drawSprH);
                if (alpha >= 0.99f)
                {
                    g.DrawImage(anim.Sheet, dstRect, srcRect, GraphicsUnit.Pixel);
                }
                else
                {
                    using (ImageAttributes attr = new ImageAttributes())
                    {
                        ColorMatrix cm = new ColorMatrix();
                        cm.Matrix33 = alpha;
                        attr.SetColorMatrix(cm, ColorMatrixFlag.Default, ColorAdjustType.Bitmap);
                        g.DrawImage(anim.Sheet, dstRect, srcRect.X, srcRect.Y, srcRect.Width, srcRect.Height, GraphicsUnit.Pixel, attr);
                    }
                }
                return;
            }

            Bitmap spr;
            if (!_sprites.TryGetValue(key, out spr)) return;
            if (alpha >= 0.99f)
            {
                g.DrawImage(spr, dx, dy, _drawSprW, _drawSprH);
            }
            else
            {
                using (ImageAttributes attr = new ImageAttributes())
                {
                    ColorMatrix cm = new ColorMatrix();
                    cm.Matrix33 = alpha;
                    attr.SetColorMatrix(cm, ColorMatrixFlag.Default, ColorAdjustType.Bitmap);
                    g.DrawImage(spr, new Rectangle((int)Math.Round(dx), (int)Math.Round(dy), _drawSprW, _drawSprH), 0, 0, spr.Width, spr.Height, GraphicsUnit.Pixel, attr);
                }
            }
        }

        void DrawContactShadow(Graphics g, float lyingBlend, float hopLiftPx, bool dragActive)
        {
            if (dragActive)
            {
                // Soft pastel perch guide pill while dragging so alignment feels effortless
                float pw = _drawSprW * 0.68f;
                float ph = 3f * _dpiScale;
                float px = _sprOriginX + (_drawSprW - pw) / 2f;
                float py = _baselineOffsetInWin - ph / 2f;
                using (GraphicsPath p = RoundedRect(px, py, pw, ph, ph / 2f))
                using (LinearGradientBrush br = new LinearGradientBrush(
                    new PointF(px, py), new PointF(px + pw, py),
                    Color.FromArgb(0, 146, 126, 214), Color.FromArgb(0, 146, 126, 214)))
                {
                    ColorBlend cb = new ColorBlend(3);
                    cb.Positions = new[] { 0f, 0.5f, 1f };
                    cb.Colors = new[] { Color.FromArgb(15, 146, 126, 214), Color.FromArgb(170, 146, 126, 214), Color.FromArgb(15, 146, 126, 214) };
                    br.InterpolationColors = cb;
                    g.FillPath(br, p);
                }
                return;
            }

            float liftFactor = Math.Max(0.45f, 1f - hopLiftPx / (28f * _dpiScale));
            float sw = _drawSprW * Lerp(0.44f, 0.72f, lyingBlend) * liftFactor;
            float sh = (Lerp(11f, 13.5f, lyingBlend)) * _dpiScale * _cfg.Scale * liftFactor;
            float sx = _sprOriginX + _drawSprW / 2f - sw / 2f;
            float sy = _baselineOffsetInWin - sh * 0.38f;
            int centerAlpha = (int)Math.Round(Lerp(68f, 56f, 1f - liftFactor));

            using (GraphicsPath ell = new GraphicsPath())
            {
                ell.AddEllipse(sx, sy, sw, sh);
                using (PathGradientBrush pgb = new PathGradientBrush(ell))
                {
                    pgb.CenterColor = Color.FromArgb(centerAlpha, 98, 82, 132);
                    pgb.SurroundColors = new[] { Color.FromArgb(0, 98, 82, 132) };
                    pgb.FocusScales = new PointF(0.42f, 0.2f);
                    g.FillPath(pgb, ell);
                }
            }
        }

        void RenderFrame()
        {
            if (!_currentlyShown || _frameBmp == null) return;

            float eff = _dpiScale * _cfg.Scale;
            float lyingBlend = Lerp(_prevLyingBlend, _curLyingBlend, SmoothStep(_fadeT));

            // Motion curves (keep subtle when real 48-frame hand-animated sheet drives the pose!)
            bool curHasSheet = _anims.ContainsKey(_curSprKey);
            float sx = 1f, sy = 1f, bobY = 0f, rotDeg = _dragTilt;
            if (_state == PetState.WalkLeft || _state == PetState.WalkRight)
            {
                if (curHasSheet)
                {
                    // Real alternating footsteps! Tiny subtle cadence only
                    bobY = -(float)Math.Abs(Math.Sin(_time * 6.0)) * 1.6f * eff;
                }
                else
                {
                    float phase = (float)(_time * 8.0);
                    float rawSin = (float)Math.Abs(Math.Sin(phase));
                    bobY = -(float)Math.Pow(rawSin, 0.85) * 9f * eff;
                    float dir = (_state == PetState.WalkRight) ? 1f : -1f;
                    rotDeg += dir * 2.8f + (float)Math.Sin(phase) * 2.4f;
                    float plant = 1f - rawSin;
                    sx = 1f + plant * 0.045f;
                    sy = 1f - plant * 0.042f;
                }
            }
            else if (_state == PetState.Done)
            {
                float phase = (float)(_time * 6.5);
                float h = (float)Math.Abs(Math.Sin(phase));
                bobY = -h * (curHasSheet ? 4f : 13f) * eff;
                if (!curHasSheet)
                {
                    sx = 1f + (0.5f - h) * 0.06f;
                    sy = 1f - (0.5f - h) * 0.055f;
                    rotDeg += (float)Math.Sin(phase) * 3.0f;
                }
            }
            else if (_state == PetState.Sleep)
            {
                float br = (float)Math.Sin(_time * 1.45) * (curHasSheet ? 0.006f : 0.022f);
                sx = 1f + br * 0.5f; sy = 1f - br;
            }
            else if (_state == PetState.Petting)
            {
                float br = (float)Math.Sin(_time * 5.2) * (curHasSheet ? 0.005f : 0.02f);
                sx = 1f + br * 0.5f; sy = 1f - br;
                if (!curHasSheet) rotDeg += (float)Math.Sin(_time * 5.5) * 1.6f;
            }
            else if (_state == PetState.Thinking)
            {
                float br = (float)Math.Sin(_time * 2.5) * (curHasSheet ? 0.005f : 0.014f);
                sx = 1f + br * 0.4f; sy = 1f - br;
                if (!curHasSheet) rotDeg += (float)Math.Sin(_time * 1.6) * 1.6f;
            }
            else if (_state != PetState.Drag)
            {
                float br = (float)Math.Sin(_time * 2.0) * (curHasSheet ? 0.005f : 0.016f);
                sx = 1f + br * 0.4f; sy = 1f - br;
            }

            // Apply rubbery spring transition pop
            sx -= _popImpulse * 0.085f;
            sy += _popImpulse * 0.095f;

            using (Graphics g = Graphics.FromImage(_frameBmp))
            {
                g.Clear(Color.Transparent);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = TextRenderingHint.AntiAlias;

                // 1) Grounded soft contact shadow
                DrawContactShadow(g, lyingBlend, Math.Max(0f, -bobY), _dragging);

                // 2) Star buddy ambient glow + trail dust behind character/star
                if (_starSprite != null)
                {
                    float glowR = (31f + (float)Math.Sin(_time * 3.0) * 3.5f + _hoverStarBlend * 6f) * eff;
                    if (_state == PetState.Thinking || _state == PetState.Done) glowR *= 1.16f;
                    int glowA = (_state == PetState.Sleep) ? 32 : (_state == PetState.Done ? 82 : 56);
                    glowA = Math.Min(138, glowA + (int)Math.Round(_hoverStarBlend * 48f));
                    using (GraphicsPath ge = new GraphicsPath())
                    {
                        ge.AddEllipse(_starX - glowR, _starY - glowR, glowR * 2f, glowR * 2f);
                        using (PathGradientBrush gb = new PathGradientBrush(ge))
                        {
                            gb.CenterColor = Color.FromArgb(glowA, 200, 178, 255);
                            gb.SurroundColors = new[] { Color.FromArgb(0, 200, 178, 255) };
                            g.FillPath(gb, ge);
                        }
                    }
                    if (_hoverStarBlend > 0.04f)
                    {
                        float ringR = (25f + _hoverStarBlend * 4f) * eff;
                        using (Pen ringPen = new Pen(Color.FromArgb((int)Math.Round(175 * _hoverStarBlend), 178, 156, 236), 1.35f * _dpiScale))
                        {
                            ringPen.DashStyle = DashStyle.Dash;
                            ringPen.DashPattern = new[] { 3.0f, 2.2f };
                            ringPen.DashOffset = (float)(_time * 3.0);
                            g.DrawEllipse(ringPen, _starX - ringR, _starY - ringR, ringR * 2f, ringR * 2f);
                        }
                    }
                }

                // 3) Catgirl sprite with smooth crossfade between outgoing & incoming pose
                float pivotX = _sprOriginX + _drawSprW / 2f;
                float pivotY = _baselineOffsetInWin;
                var gs = g.Save();
                g.TranslateTransform(pivotX, pivotY + bobY);
                g.RotateTransform(rotDeg);
                g.ScaleTransform(sx, sy);
                if (_fadeT < 0.99f && _prevSprKey != _curSprKey)
                {
                    float e = SmoothStep(_fadeT);
                    DrawSpriteWithAlpha(g, _prevSprKey, _prevAnimTime, 1f - e);
                    DrawSpriteWithAlpha(g, _curSprKey, _curAnimTime, e);
                }
                else
                {
                    DrawSpriteWithAlpha(g, _curSprKey, _curAnimTime, 1f);
                }
                g.Restore(gs);

                // 4) Particles (dust behind star, hearts/zzz/sparkles above)
                foreach (var p in _particles)
                {
                    float t = p.Life / p.MaxLife;
                    float alphaF = (t < 0.18f ? t / 0.18f : (float)Math.Pow(1f - (t - 0.18f) / 0.82f, 1.3));
                    int alpha = (int)Math.Round(Math.Max(0f, Math.Min(1f, alphaF)) * (p.Kind == 3 ? 190f : 235f));
                    Color c = Color.FromArgb(alpha, p.Color);
                    if (p.Kind == 1)
                    {
                        using (SolidBrush br = new SolidBrush(c)) g.DrawString("z", _zzzFont, br, p.X, p.Y);
                    }
                    else if (p.Kind == 0)
                    {
                        DrawVectorHeart(g, p.X, p.Y, p.Size * (0.75f + 0.35f * (float)Math.Sin(t * Math.PI)), c);
                    }
                    else if (p.Kind == 2)
                    {
                        DrawSparkle(g, p.X, p.Y, p.Size * (0.65f + 0.35f * (1f - t)), c);
                    }
                    else
                    {
                        float r = p.Size * (1f - 0.4f * t);
                        using (SolidBrush br = new SolidBrush(c)) g.FillEllipse(br, p.X - r, p.Y - r, r * 2f, r * 2f);
                    }
                }

                // 5) Independent floating rainbow star buddy
                if (_starSprite != null)
                {
                    float starSz = 53f * eff * (1f + (float)Math.Sin(_time * 2.6) * 0.03f + _hoverStarBlend * 0.14f);
                    float starRot = (float)Math.Sin(_time * (_state == PetState.Thinking ? 2.6f : 1.3f)) * 9f;
                    var ss = g.Save();
                    g.TranslateTransform(_starX, _starY);
                    g.RotateTransform(starRot);
                    g.DrawImage(_starSprite, -starSz / 2f, -starSz / 2f, starSz, starSz);
                    g.Restore(ss);
                }

                // 6) Refined pastel storybook speech/thought bubble with pop-in spring & tail
                _lastBubbleRect = RectangleF.Empty;
                if (_cfg.ShowBubbles && _bubbleText.Length > 0 && _time < _bubbleUntil)
                {
                    float age = (float)(_time - _bubbleStart);
                    float remain = (float)(_bubbleUntil - _time);
                    float fade = remain < 0.38f ? Math.Max(0f, remain / 0.38f) : Math.Min(1f, age / 0.14f);
                    // Elastic pop-in curve
                    float pop = 1f;
                    if (age < 0.28f)
                    {
                        float u = age / 0.28f;
                        pop = 1f - (float)Math.Pow(1f - u, 3) * (float)Math.Cos(u * Math.PI * 1.4) * 0.32f;
                    }
                    float bubbleBottomY = Lerp(_sprOriginY + 12f * eff, _sprOriginY + _drawSprH * 0.27f, lyingBlend);
                    if (_state == PetState.Petting) bubbleBottomY -= 15f * eff;
                    _lastBubbleRect = DrawRefinedBubble(g, _bubbleText, _sprOriginX + _drawSprW * 0.43f, bubbleBottomY, fade, pop, _bubbleIsThought);
                }

                // 7) Soft pill hint for star (placed above star; shifts cleanly below if bubble overlaps)
                if (_starSprite != null)
                {
                    bool panelOpen = (_panel != null && _panel.Visible);
                    if (!panelOpen && _hoverStar && !_dragging)
                    {
                        float hAge = (float)(_time - _hoverStarSince);
                        if (hAge > 0.12f)
                        {
                            float hFade = Math.Min(1f, (hAge - 0.12f) / 0.16f);
                            float starSzNow = 53f * eff * (1f + (float)Math.Sin(_time * 2.6) * 0.03f + _hoverStarBlend * 0.14f);
                            DrawStarTooltip(g, "调试面板", _starX, _starY, starSzNow, hFade, _lastBubbleRect);
                        }
                    }
                }
            }

            // Push frame via UpdateLayeredWindow
            IntPtr hdcScreen = Native.GetDC(IntPtr.Zero);
            IntPtr hdcMem = Native.CreateCompatibleDC(hdcScreen);
            IntPtr hBmp = _frameBmp.GetHbitmap(Color.FromArgb(0));
            IntPtr oldObj = Native.SelectObject(hdcMem, hBmp);
            try
            {
                Native.POINT ptDst = new Native.POINT(_curWinX, _curWinY);
                Native.SIZE sz = new Native.SIZE(_winW, _winH);
                Native.POINT ptSrc = new Native.POINT(0, 0);
                Native.BLENDFUNCTION blend = new Native.BLENDFUNCTION
                {
                    BlendOp = Native.AC_SRC_OVER,
                    BlendFlags = 0,
                    SourceConstantAlpha = 255,
                    AlphaFormat = Native.AC_SRC_ALPHA
                };
                bool ok = Native.UpdateLayeredWindow(Handle, hdcScreen, ref ptDst, ref sz, hdcMem, ref ptSrc, 0, ref blend, Native.ULW_ALPHA);
                if (!ok && _lastUlwErr == 0)
                {
                    _lastUlwErr = Marshal.GetLastWin32Error();
                    LogError("UpdateLayeredWindow failed err=" + _lastUlwErr);
                }
            }
            finally
            {
                Native.SelectObject(hdcMem, oldObj);
                Native.DeleteObject(hBmp);
                Native.DeleteDC(hdcMem);
                Native.ReleaseDC(IntPtr.Zero, hdcScreen);
            }
        }

        void DrawVectorHeart(Graphics g, float cx, float cy, float size, Color c)
        {
            float s = size * 0.5f;
            using (GraphicsPath hp = new GraphicsPath())
            {
                hp.StartFigure();
                hp.AddBezier(cx, cy + s * 0.8f, cx - s * 1.15f, cy + s * 0.05f, cx - s * 1.05f, cy - s * 0.95f, cx, cy - s * 0.25f);
                hp.AddBezier(cx, cy - s * 0.25f, cx + s * 1.05f, cy - s * 0.95f, cx + s * 1.15f, cy + s * 0.05f, cx, cy + s * 0.8f);
                hp.CloseFigure();
                using (SolidBrush br = new SolidBrush(c)) g.FillPath(br, hp);
            }
        }

        void DrawSparkle(Graphics g, float cx, float cy, float r, Color c)
        {
            float ri = r * 0.30f;
            PointF[] pts = {
                new PointF(cx, cy - r), new PointF(cx + ri, cy - ri),
                new PointF(cx + r, cy), new PointF(cx + ri, cy + ri),
                new PointF(cx, cy + r), new PointF(cx - ri, cy + ri),
                new PointF(cx - r, cy), new PointF(cx - ri, cy - ri),
            };
            using (SolidBrush br = new SolidBrush(c)) g.FillPolygon(br, pts);
        }

        RectangleF DrawRefinedBubble(Graphics g, string text, float cx, float anchorBottomY, float fade, float popScale, bool isThought)
        {
            SizeF sz = g.MeasureString(text, _bubbleFont, 400, StringFormat.GenericTypographic);
            float padX = 11f * _dpiScale;
            float padY = 5.5f * _dpiScale;
            float pw = sz.Width + padX * 2f;
            float ph = sz.Height + padY * 2f;
            float tailGap = (isThought ? 11f : 7f) * _dpiScale;

            float bx = Math.Max(6f, Math.Min(_winW - pw - 6f, cx - pw / 2f));
            float by = Math.Max(6f, anchorBottomY - ph - tailGap);
            float pivX = bx + pw / 2f;
            float pivY = by + ph + tailGap * 0.6f;

            var st = g.Save();
            g.TranslateTransform(pivX, pivY);
            g.ScaleTransform(popScale, popScale);
            g.TranslateTransform(-pivX, -pivY);

            int shadowA = (int)Math.Round(34 * fade);
            int bgA = (int)Math.Round(246 * fade);
            int brdA = (int)Math.Round(218 * fade);
            int txA = (int)Math.Round(245 * fade);

            // Soft drop shadow
            using (GraphicsPath sp = RoundedRect(bx, by + 2.2f * _dpiScale, pw, ph, ph / 2f))
            using (SolidBrush sb = new SolidBrush(Color.FromArgb(shadowA, 92, 74, 136)))
                g.FillPath(sb, sp);

            // Tail (either thought dots or cute curved speech triangle)
            if (isThought)
            {
                float d1 = 3.6f * _dpiScale, d2 = 2.2f * _dpiScale;
                float tx1 = pivX + 2f * _dpiScale, ty1 = by + ph + 3.2f * _dpiScale;
                float tx2 = pivX + 5.5f * _dpiScale, ty2 = by + ph + 8.6f * _dpiScale;
                using (SolidBrush bg1 = new SolidBrush(Color.FromArgb(bgA, 255, 252, 249)))
                using (Pen p1 = new Pen(Color.FromArgb(brdA, 178, 162, 228), 1.15f * _dpiScale))
                {
                    g.FillEllipse(bg1, tx1 - d1, ty1 - d1, d1 * 2, d1 * 2);
                    g.DrawEllipse(p1, tx1 - d1, ty1 - d1, d1 * 2, d1 * 2);
                    g.FillEllipse(bg1, tx2 - d2, ty2 - d2, d2 * 2, d2 * 2);
                    g.DrawEllipse(p1, tx2 - d2, ty2 - d2, d2 * 2, d2 * 2);
                }
            }
            else
            {
                float tc = bx + pw * 0.50f;
                PointF[] tail = {
                    new PointF(tc - 5f * _dpiScale, by + ph - 1.5f * _dpiScale),
                    new PointF(tc + 1.5f * _dpiScale, by + ph + 6.5f * _dpiScale),
                    new PointF(tc + 6f * _dpiScale, by + ph - 1.5f * _dpiScale)
                };
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(bgA, 250, 246, 255)))
                using (Pen tp = new Pen(Color.FromArgb(brdA, 178, 162, 228), 1.25f * _dpiScale))
                {
                    g.FillPolygon(tb, tail);
                    g.DrawLine(tp, tail[0], tail[1]);
                    g.DrawLine(tp, tail[1], tail[2]);
                }
            }

            // Main pill body with gentle warm cream->lavender tint
            using (GraphicsPath path = RoundedRect(bx, by, pw, ph, ph / 2f))
            using (LinearGradientBrush bg = new LinearGradientBrush(
                new PointF(bx, by), new PointF(bx, by + ph),
                Color.FromArgb(bgA, 255, 253, 250), Color.FromArgb(bgA, 247, 242, 255)))
            using (Pen pen = new Pen(Color.FromArgb(brdA, 178, 162, 228), 1.25f * _dpiScale))
            using (SolidBrush txtBrush = new SolidBrush(Color.FromArgb(txA, 82, 70, 118)))
            {
                g.FillPath(bg, path);
                g.DrawPath(pen, path);
                // Re-blend seam above speech tail cleanly
                if (!isThought)
                {
                    float tc = bx + pw * 0.50f;
                    using (SolidBrush seam = new SolidBrush(Color.FromArgb(bgA, 248, 243, 255)))
                        g.FillRectangle(seam, tc - 4.2f * _dpiScale, by + ph - 2.6f * _dpiScale, 9.2f * _dpiScale, 2.8f * _dpiScale);
                }
                g.DrawString(text, _bubbleFont, txtBrush, bx + padX, by + (ph - sz.Height) / 2f - 0.5f, StringFormat.GenericTypographic);
            }

            g.Restore(st);
            return new RectangleF(bx - 4f * _dpiScale, by - 4f * _dpiScale, pw + 8f * _dpiScale, ph + tailGap + 6f * _dpiScale);
        }

        void DrawStarTooltip(Graphics g, string text, float starX, float starY, float starSz, float fade, RectangleF avoidRect)
        {
            using (Font f = new Font("Microsoft YaHei UI", Math.Max(9.5f, 10.2f * _dpiScale), FontStyle.Regular, GraphicsUnit.Pixel))
            {
                SizeF sz = g.MeasureString(text, f, 200, StringFormat.GenericTypographic);
                float padX = 7.5f * _dpiScale;
                float padY = 3.2f * _dpiScale;
                float pw = sz.Width + padX * 2f;
                float ph = sz.Height + padY * 2f;
                float bx = Math.Max(4f, Math.Min(_winW - pw - 4f, starX - pw / 2f));
                float by = Math.Max(4f, starY - starSz * 0.54f - 4f * _dpiScale - ph);
                RectangleF tipRect = new RectangleF(bx, by, pw, ph);
                if (!avoidRect.IsEmpty && tipRect.IntersectsWith(avoidRect))
                {
                    // Avoid speech bubble overlap by placing cleanly below the star
                    by = Math.Min(_winH - ph - 4f, starY + starSz * 0.50f + 5f * _dpiScale);
                }
                int bgA = (int)Math.Round(242 * fade);
                int brdA = (int)Math.Round(215 * fade);
                int txA = (int)Math.Round(240 * fade);
                using (GraphicsPath sh = RoundedRect(bx, by + 1.5f * _dpiScale, pw, ph, ph / 2f))
                using (SolidBrush sb = new SolidBrush(Color.FromArgb((int)Math.Round(30 * fade), 92, 74, 136)))
                    g.FillPath(sb, sh);
                using (GraphicsPath p = RoundedRect(bx, by, pw, ph, ph / 2f))
                using (LinearGradientBrush bg = new LinearGradientBrush(
                    new PointF(bx, by), new PointF(bx, by + ph),
                    Color.FromArgb(bgA, 255, 253, 250), Color.FromArgb(bgA, 245, 239, 255)))
                using (Pen pen = new Pen(Color.FromArgb(brdA, 178, 162, 228), 1.1f * _dpiScale))
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(txA, 86, 70, 128)))
                {
                    g.FillPath(bg, p);
                    g.DrawPath(pen, p);
                    g.DrawString(text, f, tb, bx + padX, by + (ph - sz.Height) / 2f - 0.3f, StringFormat.GenericTypographic);
                }
            }
        }

        internal static GraphicsPath RoundedRect(float x, float y, float w, float h, float r)
        {
            float d = r * 2f;
            GraphicsPath path = new GraphicsPath();
            path.AddArc(x, y, d, d, 180, 90);
            path.AddArc(x + w - d, y, d, d, 270, 90);
            path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            path.AddArc(x, y + h - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void LogError(string msg)
        {
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GeminiCatPet");
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "error.log"), DateTime.Now.ToString("s") + " " + msg + Environment.NewLine, Encoding.UTF8);
            }
            catch { }
        }

        public void RenderShowcase(string bgPath, string outPath)
        {
            using (Bitmap bg = new Bitmap(bgPath))
            using (Bitmap outBmp = new Bitmap(bg.Width, bg.Height + 180, PixelFormat.Format32bppArgb))
            using (Graphics g = Graphics.FromImage(outBmp))
            {
                g.Clear(bg.GetPixel(4, 4));
                g.DrawImage(bg, 0, 180, bg.Width, bg.Height);
                _currentlyShown = true;

                // Show idle_happy on left, think_work on right with thought bubble!
                _state = PetState.IdleHappy; _curSprKey = "idle_happy"; _prevSprKey = "idle_happy"; _fadeT = 1f;
                _curLyingBlend = 1f; _prevLyingBlend = 1f;
                _starX = _sprOriginX + _drawSprW * 0.92f; _starY = _sprOriginY + _drawSprH * 0.33f;
                _time = 1.0; _bubbleStart = 0.0; _bubbleUntil = 10.0; _bubbleText = "喵~ 我趴好啦"; _bubbleIsThought = false;
                RenderFrame();
                g.DrawImage(_frameBmp, (int)(outBmp.Width * 0.30f) - _winW / 2, 204 - _baselineOffsetInWin, _winW, _winH);

                _state = PetState.Thinking; _curSprKey = "think_work"; _prevSprKey = "think_work"; _fadeT = 1f;
                _curLyingBlend = 0f; _prevLyingBlend = 0f;
                _starX = _sprOriginX + _drawSprW * 0.89f; _starY = _sprOriginY + _drawSprH * 0.17f;
                _bubbleStart = 0.0; _bubbleUntil = 10.0; _bubbleText = "认真干活中..."; _bubbleIsThought = true;
                RenderFrame();
                g.DrawImage(_frameBmp, (int)(outBmp.Width * 0.72f) - _winW / 2, 204 - _baselineOffsetInWin, _winW, _winH);

                outBmp.Save(outPath, ImageFormat.Png);
            }
        }

        public void RenderPanelPreview(string outPath)
        {
            // Render both cream courtyard and dark backdrops side by side with live cat + hovered star + panel!
            int halfW = 700, h = 680;
            using (Bitmap outBmp = new Bitmap(halfW * 2, h, PixelFormat.Format32bppArgb))
            using (Graphics g = Graphics.FromImage(outBmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;

                Color[] bgs = { Color.FromArgb(243, 236, 222), Color.FromArgb(30, 39, 43) };
                Color[] composerFills = { Color.FromArgb(251, 246, 236), Color.FromArgb(38, 49, 54) };
                Color[] composerBrds = { Color.FromArgb(120, 140, 123, 96), Color.FromArgb(100, 139, 162, 173) };
                Color[] labelCols = { Color.FromArgb(120, 104, 84), Color.FromArgb(170, 184, 192) };
                string[] titles = { "浅色主题 (午憩小院 · 奶油薰衣草面板)", "深色主题 (午憩小院夜 · 悬浮对比)" };

                _currentlyShown = true;
                _state = PetState.IdleHappy; _curSprKey = "idle_happy"; _prevSprKey = "idle_happy"; _fadeT = 1f;
                _curLyingBlend = 1f; _prevLyingBlend = 1f;
                _starX = _sprOriginX + _drawSprW * 0.92f; _starY = _sprOriginY + _drawSprH * 0.33f;
                _hoverStar = true; _hoverStarBlend = 1f; _hoverStarSince = 0.0;
                _time = 1.0; _bubbleStart = 0.0; _bubbleUntil = 10.0; _bubbleText = "点星星打开面板喵~"; _bubbleIsThought = false;
                RenderFrame();

                using (Bitmap panelBmp = _panel.RenderPreviewBitmap(1)) // simulate hovering preview chip "干完啦"
                using (Font tf = new Font("Microsoft YaHei UI", 13f, FontStyle.Bold, GraphicsUnit.Pixel))
                {
                    for (int i = 0; i < 2; i++)
                    {
                        int ox = i * halfW;
                        using (SolidBrush bgb = new SolidBrush(bgs[i])) g.FillRectangle(bgb, ox, 0, halfW, h);
                        using (SolidBrush lb = new SolidBrush(labelCols[i])) g.DrawString(titles[i], tf, lb, ox + 24, 16);

                        // Fake composer card at bottom so alignment matches real usage
                        int compY = 532;
                        using (GraphicsPath cp = RoundedRect(ox + 28, compY, halfW - 56, 108, 22))
                        using (SolidBrush cb = new SolidBrush(composerFills[i]))
                        using (Pen cpen = new Pen(composerBrds[i], 1.2f))
                        {
                            g.FillPath(cb, cp);
                            g.DrawPath(cpen, cp);
                        }

                        // Cat sitting on composer top edge
                        int catCenterX = ox + 150;
                        g.DrawImage(_frameBmp, catCenterX - _winW / 2, compY - _baselineOffsetInWin, _winW, _winH);

                        // Panel floating cleanly beside the star
                        int px = ox + halfW - panelBmp.Width - 26;
                        int py = Math.Max(40, (h - panelBmp.Height) / 2);
                        g.DrawImage(panelBmp, px, py);
                    }
                }
                outBmp.Save(outPath, ImageFormat.Png);
            }
        }

        void ExitApp()
        {
            _running = false;
            try { if (_panel != null) { _panel.Dispose(); _panel = null; } } catch { }
            try { if (_sounds != null) { _sounds.Dispose(); _sounds = null; } } catch { }
            try { if (_udp != null) _udp.Close(); } catch { }
            try { if (_tray != null) { _tray.Visible = false; _tray.Dispose(); } } catch { }
            Application.Exit();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _running = false;
                try { if (_animTimer != null) _animTimer.Dispose(); } catch { }
                try { if (_winTimer != null) _winTimer.Dispose(); } catch { }
                try { if (_panel != null) _panel.Dispose(); } catch { }
                try { if (_sounds != null) _sounds.Dispose(); } catch { }
                try { if (_udp != null) _udp.Close(); } catch { }
                try { if (_tray != null) _tray.Dispose(); } catch { }
                try { if (_frameBmp != null) _frameBmp.Dispose(); } catch { }
                try { if (_bubbleFont != null) _bubbleFont.Dispose(); } catch { }
                try { if (_zzzFont != null) _zzzFont.Dispose(); } catch { }
                foreach (var kv in _sprites) kv.Value.Dispose();
                foreach (var kv in _anims) if (kv.Value.Sheet != null) kv.Value.Sheet.Dispose();
                if (_starSprite != null) _starSprite.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    class PetPanelForm : Form
    {
        struct HitItem
        {
            public string Id;
            public RectangleF Rect;
        }

        readonly PetForm _owner;
        readonly Bitmap _starSprite;
        float _dpi = 1.25f;
        Bitmap _bmp;
        int _winW, _winH;
        int _cardX, _cardY, _cardW, _cardH;
        readonly List<HitItem> _hits = new List<HitItem>();
        string _hoverId = null;
        string _pressedId = null;
        bool _isShown = false;
        float _openAnim = 1f;
        readonly float[] _togglePos = new float[5];
        System.Windows.Forms.Timer _fxTimer;
        readonly Stopwatch _fxSw = new Stopwatch();
        double _fxLastSec = 0;

        Font _titleFont;
        Font _badgeFont;
        Font _secFont;
        Font _secValFont;
        Font _btnFont;
        Font _rowFont;
        Font _footFont;

        public event Action PanelClosed;

        const float CW = 282f;
        const float CH = 494f;
        const float SH_L = 16f, SH_R = 16f, SH_T = 12f, SH_B = 20f;
        const float PX = 16f;
        const float IW = CW - PX * 2f;

        static readonly float[] ScaleValues = { 0.8f, 1.0f, 1.2f, 1.4f };
        static readonly int[] RangeValues = { 280, 460, 680, 960 };
        static readonly string[] RangeLabels = { "紧凑", "适中", "宽敞", "超宽" };

        public PetPanelForm(PetForm owner, Bitmap starSprite, float dpi)
        {
            _owner = owner;
            _starSprite = starSprite;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            KeyPreview = true;

            SyncToggleTargetsImmediate();
            UpdateDpi(dpi);

            _fxTimer = new System.Windows.Forms.Timer { Interval = 16 };
            _fxTimer.Tick += OnFxTick;

            MouseMove += OnPanelMouseMove;
            MouseLeave += (s, e) => { if (_hoverId != null) { _hoverId = null; RenderPanel(); } };
            MouseDown += OnPanelMouseDown;
            MouseUp += OnPanelMouseUp;
            KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) HidePanel(); };
            Deactivate += (s, e) => { if (_isShown) HidePanel(); };
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.Style = Native.WS_POPUP;
                cp.ExStyle = Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW | Native.WS_EX_TOPMOST;
                return cp;
            }
        }

        void SyncToggleTargetsImmediate()
        {
            _togglePos[0] = _owner.Config.AutoWalk ? 1f : 0f;
            _togglePos[1] = _owner.Config.FollowAntigravity ? 1f : 0f;
            _togglePos[2] = _owner.Config.AlwaysTopmost ? 1f : 0f;
            _togglePos[3] = _owner.Config.ShowBubbles ? 1f : 0f;
            _togglePos[4] = _owner.Config.EnableSound ? 1f : 0f;
        }

        public void UpdateDpi(float dpi)
        {
            _dpi = Math.Max(1.0f, Math.Min(3.0f, dpi));
            _cardX = (int)Math.Round(SH_L * _dpi);
            _cardY = (int)Math.Round(SH_T * _dpi);
            _cardW = (int)Math.Round(CW * _dpi);
            _cardH = (int)Math.Round(CH * _dpi);
            _winW = (int)Math.Round((CW + SH_L + SH_R) * _dpi);
            _winH = (int)Math.Round((CH + SH_T + SH_B) * _dpi);

            if (_bmp != null) _bmp.Dispose();
            _bmp = new Bitmap(_winW, _winH, PixelFormat.Format32bppPArgb);

            DisposeFonts();
            _titleFont = new Font("Microsoft YaHei UI", 13.0f * _dpi, FontStyle.Bold, GraphicsUnit.Pixel);
            _badgeFont = new Font("Microsoft YaHei UI", 10.0f * _dpi, FontStyle.Bold, GraphicsUnit.Pixel);
            _secFont = new Font("Microsoft YaHei UI", 10.5f * _dpi, FontStyle.Bold, GraphicsUnit.Pixel);
            _secValFont = new Font("Microsoft YaHei UI", 10.2f * _dpi, FontStyle.Regular, GraphicsUnit.Pixel);
            _btnFont = new Font("Microsoft YaHei UI", 11.2f * _dpi, FontStyle.Regular, GraphicsUnit.Pixel);
            _rowFont = new Font("Microsoft YaHei UI", 11.4f * _dpi, FontStyle.Regular, GraphicsUnit.Pixel);
            _footFont = new Font("Microsoft YaHei UI", 10.8f * _dpi, FontStyle.Regular, GraphicsUnit.Pixel);

            if (_isShown) RenderPanel();
        }

        void DisposeFonts()
        {
            if (_titleFont != null) { _titleFont.Dispose(); _titleFont = null; }
            if (_badgeFont != null) { _badgeFont.Dispose(); _badgeFont = null; }
            if (_secFont != null) { _secFont.Dispose(); _secFont = null; }
            if (_secValFont != null) { _secValFont.Dispose(); _secValFont = null; }
            if (_btnFont != null) { _btnFont.Dispose(); _btnFont = null; }
            if (_rowFont != null) { _rowFont.Dispose(); _rowFont = null; }
            if (_footFont != null) { _footFont.Dispose(); _footFont = null; }
        }

        public void ShowNear(Point anchorScreen, int gapPx, bool fromTray)
        {
            SyncToggleTargetsImmediate();
            Rectangle wa = Screen.FromPoint(anchorScreen).WorkingArea;
            int px, py;
            if (fromTray)
            {
                px = anchorScreen.X - _winW + _cardX + (int)Math.Round(36f * _dpi);
                py = anchorScreen.Y - _winH + (int)Math.Round(6f * _dpi);
            }
            else
            {
                // Prefer right of the star; flip cleanly to the left if tight
                px = anchorScreen.X + gapPx - _cardX;
                if (px + _winW - _cardX > wa.Right - 8)
                {
                    px = anchorScreen.X - (int)Math.Round(160f * _dpi) - _winW + _cardX;
                    if (px < wa.Left - _cardX + 8)
                        px = anchorScreen.X - gapPx - _winW + _cardX;
                }
                py = anchorScreen.Y - (int)Math.Round(110f * _dpi) - _cardY;
            }

            // Clamp visual card strictly within the monitor working area
            int minX = wa.Left + 8 - _cardX;
            int maxX = wa.Right - 8 - (_cardX + _cardW);
            int minY = wa.Top + 8 - _cardY;
            int maxY = wa.Bottom - 8 - (_cardY + _cardH);
            if (maxX >= minX) px = Math.Max(minX, Math.Min(maxX, px));
            if (maxY >= minY) py = Math.Max(minY, Math.Min(maxY, py));

            Location = new Point(px, py);
            Size = new Size(_winW, _winH);
            _hoverId = null;
            _pressedId = null;
            _openAnim = 0.0f;
            _isShown = true;

            if (!Visible) Show();
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, px, py, _winW, _winH, Native.SWP_SHOWWINDOW);
            Native.SetForegroundWindow(Handle);
            Activate();

            _fxSw.Restart();
            _fxLastSec = 0;
            RenderPanel();
            _fxTimer.Start();
        }

        public void HidePanel()
        {
            if (!_isShown && !Visible) return;
            _isShown = false;
            _fxTimer.Stop();
            Hide();
            if (PanelClosed != null) PanelClosed();
        }

        public void RefreshVisual()
        {
            if (!_isShown) return;
            RenderPanel();
            if (!_fxTimer.Enabled)
            {
                _fxSw.Restart();
                _fxLastSec = 0;
                _fxTimer.Start();
            }
        }

        void OnFxTick(object sender, EventArgs e)
        {
            double now = _fxSw.Elapsed.TotalSeconds;
            float dt = (float)Math.Max(0.008, Math.Min(0.05, now - _fxLastSec));
            _fxLastSec = now;

            bool needMore = false;
            if (_openAnim < 1f)
            {
                _openAnim = Math.Min(1f, _openAnim + dt / 0.14f);
                if (_openAnim < 1f) needMore = true;
            }

            float[] targets = {
                _owner.Config.AutoWalk ? 1f : 0f,
                _owner.Config.FollowAntigravity ? 1f : 0f,
                _owner.Config.AlwaysTopmost ? 1f : 0f,
                _owner.Config.ShowBubbles ? 1f : 0f,
                _owner.Config.EnableSound ? 1f : 0f
            };
            for (int i = 0; i < 5; i++)
            {
                float diff = targets[i] - _togglePos[i];
                if (Math.Abs(diff) > 0.008f)
                {
                    _togglePos[i] += diff * Math.Min(1f, dt * 18f);
                    needMore = true;
                }
                else
                {
                    _togglePos[i] = targets[i];
                }
            }

            RenderPanel();
            if (!needMore) _fxTimer.Stop();
        }

        string HitTest(Point pt)
        {
            for (int i = _hits.Count - 1; i >= 0; i--)
            {
                if (_hits[i].Rect.Contains(pt.X, pt.Y)) return _hits[i].Id;
            }
            return null;
        }

        void OnPanelMouseMove(object sender, MouseEventArgs e)
        {
            string h = HitTest(e.Location);
            Cursor = (h != null) ? Cursors.Hand : Cursors.Default;
            if (h != _hoverId)
            {
                _hoverId = h;
                RenderPanel();
            }
        }

        void OnPanelMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            _pressedId = HitTest(e.Location);
            if (_pressedId != null) RenderPanel();
        }

        void OnPanelMouseUp(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            string hit = HitTest(e.Location);
            string act = (_pressedId != null && _pressedId == hit) ? _pressedId : null;
            _pressedId = null;
            if (act != null)
            {
                ExecuteAction(act);
            }
            if (_isShown) RefreshVisual();
        }

        void ExecuteAction(string id)
        {
            if (id == "close") { HidePanel(); return; }
            if (id == "act:pet") { _owner.PanelActionPet(); return; }
            if (id == "act:walk") { _owner.PlaySfx("click", 0.08); _owner.PanelActionWalk(); return; }
            if (id == "act:sleep") { _owner.PanelActionToggleSleep(); return; }
            if (id.StartsWith("prev:")) { _owner.PanelActionPreviewEvent(id.Substring(5)); return; }
            if (id.StartsWith("scale:"))
            {
                float v;
                if (float.TryParse(id.Substring(6), NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                {
                    _owner.PlaySfx("click", 0.06);
                    _owner.PanelActionSetScale(v);
                }
                return;
            }
            if (id.StartsWith("range:"))
            {
                int r;
                if (int.TryParse(id.Substring(6), out r))
                {
                    _owner.PlaySfx("click", 0.06);
                    _owner.PanelActionSetRange(r);
                }
                return;
            }
            if (id == "tog:autoWalk") { _owner.PanelActionToggleAutoWalk(); _owner.PlaySfx(_owner.Config.AutoWalk ? "toggle_on" : "toggle_off", 0.06); return; }
            if (id == "tog:follow") { _owner.PanelActionToggleFollow(); _owner.PlaySfx(_owner.Config.FollowAntigravity ? "toggle_on" : "toggle_off", 0.06); return; }
            if (id == "tog:topmost") { _owner.PanelActionToggleTopmost(); _owner.PlaySfx(_owner.Config.AlwaysTopmost ? "toggle_on" : "toggle_off", 0.06); return; }
            if (id == "tog:bubbles") { _owner.PanelActionToggleBubbles(); _owner.PlaySfx(_owner.Config.ShowBubbles ? "toggle_on" : "toggle_off", 0.06); return; }
            if (id == "tog:sound") { _owner.PanelActionToggleSound(); if (_owner.Config.EnableSound) _owner.PlaySfx("toggle_on", 0.06); return; }
            if (id == "foot:reset") { _owner.PanelActionReset(); return; }
            if (id == "foot:hide") { _owner.PlaySfx("click", 0.08); _owner.PanelActionToggleHide(); return; }
            if (id == "foot:exit") { HidePanel(); _owner.PanelActionExit(); return; }
        }

        public Bitmap RenderPreviewBitmap(int fakeHoverIdx)
        {
            SyncToggleTargetsImmediate();
            float prevOpen = _openAnim;
            string prevHover = _hoverId;
            _openAnim = 1f;
            _hoverId = (fakeHoverIdx == 1) ? "prev:done" : null;
            Bitmap copy = new Bitmap(_winW, _winH, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(copy))
            {
                DrawCard(g);
            }
            _openAnim = prevOpen;
            _hoverId = prevHover;
            return copy;
        }

        void RenderPanel()
        {
            if (_bmp == null || !_isShown) return;
            using (Graphics g = Graphics.FromImage(_bmp))
            {
                DrawCard(g);
            }

            float e = 1f - (float)Math.Pow(1f - _openAnim, 3);
            byte constAlpha = (byte)Math.Round(255f * Math.Max(0.08f, e));
            int slideY = (int)Math.Round((1f - e) * 6f * _dpi);

            IntPtr hdcScreen = Native.GetDC(IntPtr.Zero);
            IntPtr hdcMem = Native.CreateCompatibleDC(hdcScreen);
            IntPtr hBmp = _bmp.GetHbitmap(Color.FromArgb(0));
            IntPtr oldObj = Native.SelectObject(hdcMem, hBmp);
            try
            {
                Native.POINT ptDst = new Native.POINT(Left, Top + slideY);
                Native.SIZE sz = new Native.SIZE(_winW, _winH);
                Native.POINT ptSrc = new Native.POINT(0, 0);
                Native.BLENDFUNCTION blend = new Native.BLENDFUNCTION
                {
                    BlendOp = Native.AC_SRC_OVER,
                    BlendFlags = 0,
                    SourceConstantAlpha = constAlpha,
                    AlphaFormat = Native.AC_SRC_ALPHA
                };
                Native.UpdateLayeredWindow(Handle, hdcScreen, ref ptDst, ref sz, hdcMem, ref ptSrc, 0, ref blend, Native.ULW_ALPHA);
            }
            finally
            {
                Native.SelectObject(hdcMem, oldObj);
                Native.DeleteObject(hBmp);
                Native.DeleteDC(hdcMem);
                Native.ReleaseDC(IntPtr.Zero, hdcScreen);
            }
        }

        void AddHit(string id, RectangleF rect)
        {
            _hits.Add(new HitItem { Id = id, Rect = rect });
        }

        void DrawCard(Graphics g)
        {
            _hits.Clear();
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

            float d = _dpi;
            float cx = _cardX, cy = _cardY, cw = _cardW, ch = _cardH;
            float cr = 20f * d;

            // Layered soft lilac drop shadow matching bubble aesthetic
            int[] shAlpha = { 12, 18, 24, 30 };
            float[] shGrow = { 8f, 5.2f, 2.8f, 1.0f };
            float[] shOffY = { 6.5f, 4.5f, 3.0f, 1.6f };
            for (int i = 0; i < 4; i++)
            {
                float gr = shGrow[i] * d;
                using (GraphicsPath sp = PetForm.RoundedRect(cx - gr, cy - gr * 0.5f + shOffY[i] * d, cw + gr * 2f, ch + gr * 1.4f, cr + gr * 0.7f))
                using (SolidBrush sb = new SolidBrush(Color.FromArgb(shAlpha[i], 88, 70, 134)))
                    g.FillPath(sb, sp);
            }

            // Main storybook card: cream #FFFDFA -> soft lavender #F6EFFD
            using (GraphicsPath cardPath = PetForm.RoundedRect(cx, cy, cw, ch, cr))
            using (LinearGradientBrush cardBg = new LinearGradientBrush(
                new PointF(cx, cy), new PointF(cx, cy + ch),
                Color.FromArgb(250, 255, 253, 250), Color.FromArgb(250, 245, 239, 255)))
            {
                g.FillPath(cardBg, cardPath);

                // Subtle clipped pastel rainbow ribbon along top edge (echoing rainbow star buddy)
                var gs = g.Save();
                g.SetClip(cardPath);
                float rbW = cw - 48f * d;
                float rbX = cx + 24f * d;
                float rbY = cy + 1.8f * d;
                float rbH = 2.8f * d;
                using (GraphicsPath rbp = PetForm.RoundedRect(rbX, rbY, rbW, rbH, rbH / 2f))
                using (LinearGradientBrush rbb = new LinearGradientBrush(
                    new PointF(rbX, rbY), new PointF(rbX + rbW, rbY),
                    Color.FromArgb(215, 255, 222, 125), Color.FromArgb(215, 148, 188, 248)))
                {
                    ColorBlend cb = new ColorBlend(5);
                    cb.Positions = new[] { 0f, 0.25f, 0.50f, 0.75f, 1f };
                    cb.Colors = new[] {
                        Color.FromArgb(220, 255, 218, 124),
                        Color.FromArgb(220, 246, 158, 200),
                        Color.FromArgb(220, 180, 152, 238),
                        Color.FromArgb(220, 134, 214, 188),
                        Color.FromArgb(220, 144, 184, 246)
                    };
                    rbb.InterpolationColors = cb;
                    g.FillPath(rbb, rbp);
                }
                g.Restore(gs);

                // Crisp inner pearl rim + outer lavender border
                using (GraphicsPath inner = PetForm.RoundedRect(cx + 1.2f * d, cy + 1.2f * d, cw - 2.4f * d, ch - 2.4f * d, cr - 1.2f * d))
                using (Pen inPen = new Pen(Color.FromArgb(170, 255, 255, 255), 1.0f * d))
                    g.DrawPath(inPen, inner);
                using (Pen brdPen = new Pen(Color.FromArgb(230, 178, 162, 228), 1.35f * d))
                    g.DrawPath(brdPen, cardPath);
            }

            float lx = cx + PX * d;
            float iw = IW * d;
            Color inkMain = Color.FromArgb(74, 60, 114);
            Color inkSub = Color.FromArgb(132, 116, 170);
            Color inkMute = Color.FromArgb(158, 145, 192);
            Color divCol = Color.FromArgb(226, 217, 244);

            // 1) Header
            float hy = cy + 13f * d;
            float hh = 30f * d;
            if (_starSprite != null)
            {
                g.DrawImage(_starSprite, lx - 2f * d, hy + 1f * d, 28f * d, 28f * d);
            }
            string title = "Gemini 小猫";
            SizeF tsz = g.MeasureString(title, _titleFont, 200, StringFormat.GenericTypographic);
            using (SolidBrush tb = new SolidBrush(inkMain))
                g.DrawString(title, _titleFont, tb, lx + 29f * d, hy + (hh - tsz.Height) / 2f - 0.5f * d, StringFormat.GenericTypographic);

            // Live state badge pill next to title
            string stLbl = _owner.GetStateLabel();
            Color badgeDot = GetBadgeColor(_owner.CurrentState);
            SizeF bsz = g.MeasureString(stLbl, _badgeFont, 120, StringFormat.GenericTypographic);
            float bpw = bsz.Width + 20f * d;
            float bph = 18.5f * d;
            float bpx = lx + 35f * d + tsz.Width;
            float bpy = hy + (hh - bph) / 2f;
            using (GraphicsPath bp = PetForm.RoundedRect(bpx, bpy, bpw, bph, bph / 2f))
            using (SolidBrush bb = new SolidBrush(Color.FromArgb(38, badgeDot)))
            using (Pen bpen = new Pen(Color.FromArgb(115, badgeDot), 1.0f * d))
            {
                g.FillPath(bb, bp);
                g.DrawPath(bpen, bp);
            }
            using (SolidBrush db = new SolidBrush(badgeDot))
                g.FillEllipse(db, bpx + 6.5f * d, bpy + (bph - 5.5f * d) / 2f, 5.5f * d, 5.5f * d);
            using (SolidBrush btb = new SolidBrush(Color.FromArgb(245, 78, 62, 122)))
                g.DrawString(stLbl, _badgeFont, btb, bpx + 14.5f * d, bpy + (bph - bsz.Height) / 2f - 0.3f * d, StringFormat.GenericTypographic);

            // Circular close button
            float csz = 23f * d;
            RectangleF closeRect = new RectangleF(cx + cw - PX * d - csz, hy + (hh - csz) / 2f, csz, csz);
            bool chov = (_hoverId == "close");
            using (GraphicsPath cp = new GraphicsPath())
            {
                cp.AddEllipse(closeRect);
                using (SolidBrush cb = new SolidBrush(chov ? Color.FromArgb(255, 251, 232, 241) : Color.FromArgb(190, 238, 231, 252)))
                    g.FillPath(cb, cp);
                if (chov)
                {
                    using (Pen cpPen = new Pen(Color.FromArgb(215, 224, 152, 182), 1.0f * d))
                        g.DrawPath(cpPen, cp);
                }
            }
            using (Pen xp = new Pen(chov ? Color.FromArgb(194, 78, 118) : Color.FromArgb(136, 120, 178), 1.6f * d))
            {
                xp.StartCap = LineCap.Round;
                xp.EndCap = LineCap.Round;
                float m = 7.2f * d;
                g.DrawLine(xp, closeRect.Left + m, closeRect.Top + m, closeRect.Right - m, closeRect.Bottom - m);
                g.DrawLine(xp, closeRect.Right - m, closeRect.Top + m, closeRect.Left + m, closeRect.Bottom - m);
            }
            AddHit("close", closeRect);

            DrawDivider(g, lx, cy + 49f * d, iw, divCol);

            // 2) Quick action pill buttons
            float qy = cy + 57f * d;
            float qh = 30f * d;
            float qgap = 7f * d;
            float qw = (iw - qgap * 2f) / 3f;
            DrawActionPill(g, "act:pet", new RectangleF(lx, qy, qw, qh), "摸摸头", Color.FromArgb(238, 130, 174), 0);
            DrawActionPill(g, "act:walk", new RectangleF(lx + qw + qgap, qy, qw, qh), "散步一圈", Color.FromArgb(118, 184, 166), 1);
            DrawActionPill(g, "act:sleep", new RectangleF(lx + (qw + qgap) * 2f, qy, qw, qh), _owner.IsSleeping ? "醒醒" : "打盹", Color.FromArgb(150, 128, 220), _owner.IsSleeping ? 3 : 2);

            // 3) Preview state chips (2x2)
            float pyLbl = cy + 97f * d;
            DrawSectionHeader(g, lx, pyLbl, iw, "预览联动状态", "点击即刻触发", inkSub, inkMute);

            string[] pKeys = { "thinking", "done", "error", "pout" };
            string[] pNames = { "思考中", "干完啦", "报错喵", "嘟嘟嘴" };
            Color[] pCols = {
                Color.FromArgb(112, 144, 232),
                Color.FromArgb(84, 186, 144),
                Color.FromArgb(228, 114, 140),
                Color.FromArgb(182, 128, 218)
            };
            PetState[] pMatch = { PetState.Thinking, PetState.Done, PetState.Error, PetState.IdlePout };
            float chipGapX = 8f * d, chipGapY = 6.5f * d;
            float chipW = (iw - chipGapX) / 2f;
            float chipH = 27f * d;
            float chipY0 = cy + 116f * d;
            for (int i = 0; i < 4; i++)
            {
                int col = i % 2, row = i / 2;
                RectangleF r = new RectangleF(lx + col * (chipW + chipGapX), chipY0 + row * (chipH + chipGapY), chipW, chipH);
                DrawStateChip(g, "prev:" + pKeys[i], r, pNames[i], pCols[i], _owner.CurrentState == pMatch[i]);
            }

            // 4) Scale segmented control
            float syLbl = cy + 183f * d;
            int curScalePct = (int)Math.Round(_owner.Config.Scale * 100);
            DrawSectionHeader(g, lx, syLbl, iw, "体型大小", curScalePct + "%", inkSub, Color.FromArgb(124, 104, 198));
            float segH = 28f * d;
            RectangleF scaleBar = new RectangleF(lx, cy + 202f * d, iw, segH);
            int selScale = 1;
            for (int i = 0; i < ScaleValues.Length; i++)
                if (Math.Abs(_owner.Config.Scale - ScaleValues[i]) < 0.05f) selScale = i;
            string[] scaleLabels = { "80%", "100%", "120%", "140%" };
            string[] scaleIds = { "scale:0.8", "scale:1.0", "scale:1.2", "scale:1.4" };
            DrawSegmentedBar(g, scaleBar, scaleIds, scaleLabels, selScale);

            // 5) Walk range segmented control
            float ryLbl = cy + 240f * d;
            DrawSectionHeader(g, lx, ryLbl, iw, "散步范围", _owner.Config.WalkRange + "px", inkSub, Color.FromArgb(124, 104, 198));
            RectangleF rangeBar = new RectangleF(lx, cy + 259f * d, iw, segH);
            int selRange = 1;
            for (int i = 0; i < RangeValues.Length; i++)
                if (_owner.Config.WalkRange == RangeValues[i]) selRange = i;
            string[] rangeIds = { "range:280", "range:460", "range:680", "range:960" };
            DrawSegmentedBar(g, rangeBar, rangeIds, RangeLabels, selRange);

            DrawDivider(g, lx, cy + 298f * d, iw, divCol);

            // 6) Toggle switches
            string[] tIds = { "tog:autoWalk", "tog:follow", "tog:topmost", "tog:bubbles", "tog:sound" };
            string[] tLabels = { "自主在框上溜达", "仅跟随 Antigravity 窗口", "始终置顶（覆盖其他软件）", "显示状态小气泡", "播放互动音效" };
            float ty0 = cy + 305f * d;
            float trowH = 27.5f * d;
            for (int i = 0; i < 5; i++)
            {
                RectangleF rr = new RectangleF(lx - 4f * d, ty0 + i * trowH, iw + 8f * d, trowH);
                DrawToggleRow(g, tIds[i], rr, tLabels[i], _togglePos[i], inkMain);
            }

            DrawDivider(g, lx, cy + 448f * d, iw, divCol);

            // 7) Footer actions
            float fy = cy + 456f * d;
            float fh = 27f * d;
            float fgap = 6.5f * d;
            float wReset = 92f * d;
            float wExit = 54f * d;
            float wHide = iw - wReset - wExit - fgap * 2f;
            DrawFooterPill(g, "foot:reset", new RectangleF(lx, fy, wReset, fh), "重置位置", false);
            DrawFooterPill(g, "foot:hide", new RectangleF(lx + wReset + fgap, fy, wHide, fh), _owner.IsHiddenByUser ? "显示猫猫" : "隐藏猫猫", false);
            DrawFooterPill(g, "foot:exit", new RectangleF(lx + wReset + wHide + fgap * 2f, fy, wExit, fh), "退出", true);
        }

        Color GetBadgeColor(PetState st)
        {
            switch (st)
            {
                case PetState.Thinking: return Color.FromArgb(112, 144, 232);
                case PetState.Done: return Color.FromArgb(84, 186, 144);
                case PetState.Error: return Color.FromArgb(228, 114, 140);
                case PetState.IdlePout: return Color.FromArgb(182, 128, 218);
                case PetState.Petting: return Color.FromArgb(238, 130, 174);
                case PetState.Sleep: return Color.FromArgb(148, 132, 212);
                default: return Color.FromArgb(164, 138, 224);
            }
        }

        void DrawDivider(Graphics g, float x, float y, float w, Color c)
        {
            using (LinearGradientBrush br = new LinearGradientBrush(
                new PointF(x, y), new PointF(x + w, y),
                Color.FromArgb(0, c), Color.FromArgb(0, c)))
            {
                ColorBlend cb = new ColorBlend(3);
                cb.Positions = new[] { 0f, 0.5f, 1f };
                cb.Colors = new[] { Color.FromArgb(20, c), Color.FromArgb(230, c), Color.FromArgb(20, c) };
                br.InterpolationColors = cb;
                using (Pen p = new Pen(br, 1.0f * _dpi))
                    g.DrawLine(p, x, y, x + w, y);
            }
        }

        void DrawSectionHeader(Graphics g, float x, float y, float w, string title, string rightTxt, Color leftCol, Color rightCol)
        {
            using (SolidBrush lb = new SolidBrush(leftCol))
                g.DrawString(title, _secFont, lb, x + 2f * _dpi, y, StringFormat.GenericTypographic);
            SizeF rsz = g.MeasureString(rightTxt, _secValFont, 150, StringFormat.GenericTypographic);
            using (SolidBrush rb = new SolidBrush(rightCol))
                g.DrawString(rightTxt, _secValFont, rb, x + w - rsz.Width - 2f * _dpi, y, StringFormat.GenericTypographic);
        }

        void DrawActionPill(Graphics g, string id, RectangleF rect, string label, Color accent, int iconKind)
        {
            bool hov = (_hoverId == id);
            bool prs = (_pressedId == id);
            float d = _dpi;
            float r = rect.Height / 2f;

            using (GraphicsPath p = PetForm.RoundedRect(rect.X, rect.Y, rect.Width, rect.Height, r))
            {
                Color topC = prs ? Color.FromArgb(255, 232, 223, 250) : (hov ? Color.FromArgb(255, 249, 243, 255) : Color.FromArgb(245, 255, 255, 255));
                Color botC = prs ? Color.FromArgb(255, 226, 214, 248) : (hov ? Color.FromArgb(255, 239, 231, 254) : Color.FromArgb(245, 247, 242, 255));
                using (LinearGradientBrush bg = new LinearGradientBrush(new PointF(rect.X, rect.Y), new PointF(rect.X, rect.Bottom), topC, botC))
                    g.FillPath(bg, p);
                using (Pen pen = new Pen(hov ? Color.FromArgb(230, accent) : Color.FromArgb(190, 198, 184, 236), (hov ? 1.25f : 1.0f) * d))
                    g.DrawPath(pen, p);
            }

            SizeF tsz = g.MeasureString(label, _btnFont, 100, StringFormat.GenericTypographic);
            float iconW = 10f * d;
            float gap = 3.5f * d;
            float totalW = iconW + gap + tsz.Width;
            float sx = rect.X + (rect.Width - totalW) / 2f;
            float cy = rect.Y + rect.Height / 2f;

            DrawMiniIcon(g, iconKind, sx + iconW / 2f, cy, accent);
            using (SolidBrush tb = new SolidBrush(Color.FromArgb(74, 60, 114)))
                g.DrawString(label, _btnFont, tb, sx + iconW + gap, rect.Y + (rect.Height - tsz.Height) / 2f - 0.4f * d, StringFormat.GenericTypographic);

            AddHit(id, rect);
        }

        void DrawMiniIcon(Graphics g, int kind, float cx, float cy, Color col)
        {
            float d = _dpi;
            using (SolidBrush br = new SolidBrush(col))
            {
                if (kind == 0) // Heart
                {
                    float s = 4.5f * d;
                    using (GraphicsPath hp = new GraphicsPath())
                    {
                        hp.StartFigure();
                        hp.AddBezier(cx, cy + s * 0.78f, cx - s * 1.15f, cy + s * 0.05f, cx - s * 1.05f, cy - s * 0.9f, cx, cy - s * 0.22f);
                        hp.AddBezier(cx, cy - s * 0.22f, cx + s * 1.05f, cy - s * 0.9f, cx + s * 1.15f, cy + s * 0.05f, cx, cy + s * 0.78f);
                        hp.CloseFigure();
                        g.FillPath(br, hp);
                    }
                }
                else if (kind == 1) // Mini paw print
                {
                    g.FillEllipse(br, cx - 2.6f * d, cy - 0.3f * d, 5.2f * d, 4.0f * d);
                    g.FillEllipse(br, cx - 3.9f * d, cy - 2.9f * d, 2.2f * d, 2.3f * d);
                    g.FillEllipse(br, cx - 1.1f * d, cy - 4.0f * d, 2.2f * d, 2.4f * d);
                    g.FillEllipse(br, cx + 1.7f * d, cy - 2.9f * d, 2.2f * d, 2.3f * d);
                }
                else if (kind == 2) // Crescent moon
                {
                    using (GraphicsPath mp = new GraphicsPath())
                    {
                        mp.AddEllipse(cx - 4.2f * d, cy - 4.2f * d, 8.4f * d, 8.4f * d);
                        using (Region rg = new Region(mp))
                        using (GraphicsPath cut = new GraphicsPath())
                        {
                            cut.AddEllipse(cx - 1.4f * d, cy - 5.2f * d, 7.6f * d, 7.6f * d);
                            rg.Exclude(cut);
                            g.FillRegion(br, rg);
                        }
                    }
                }
                else // Sparkle (wake)
                {
                    float r = 4.8f * d, ri = 1.6f * d;
                    PointF[] pts = {
                        new PointF(cx, cy - r), new PointF(cx + ri, cy - ri),
                        new PointF(cx + r, cy), new PointF(cx + ri, cy + ri),
                        new PointF(cx, cy + r), new PointF(cx - ri, cy + ri),
                        new PointF(cx - r, cy), new PointF(cx - ri, cy - ri)
                    };
                    g.FillPolygon(br, pts);
                }
            }
        }

        void DrawStateChip(Graphics g, string id, RectangleF rect, string label, Color accent, bool active)
        {
            bool hov = (_hoverId == id);
            float d = _dpi;
            float r = rect.Height / 2f;

            using (GraphicsPath p = PetForm.RoundedRect(rect.X, rect.Y, rect.Width, rect.Height, r))
            {
                if (active)
                {
                    using (SolidBrush bg = new SolidBrush(Color.FromArgb(46, accent)))
                        g.FillPath(bg, p);
                    using (Pen pen = new Pen(Color.FromArgb(205, accent), 1.3f * d))
                        g.DrawPath(pen, p);
                }
                else
                {
                    using (SolidBrush bg = new SolidBrush(hov ? Color.FromArgb(30, accent) : Color.FromArgb(220, 255, 255, 255)))
                        g.FillPath(bg, p);
                    using (Pen pen = new Pen(hov ? Color.FromArgb(165, accent) : Color.FromArgb(175, 208, 196, 238), 1.0f * d))
                        g.DrawPath(pen, p);
                }
            }

            float dotSz = 6.5f * d;
            float dotX = rect.X + 12f * d;
            float dotY = rect.Y + (rect.Height - dotSz) / 2f;
            using (SolidBrush glow = new SolidBrush(Color.FromArgb(active ? 75 : 42, accent)))
                g.FillEllipse(glow, dotX - 2f * d, dotY - 2f * d, dotSz + 4f * d, dotSz + 4f * d);
            using (SolidBrush db = new SolidBrush(accent))
                g.FillEllipse(db, dotX, dotY, dotSz, dotSz);

            Font f = active ? _secFont : _btnFont;
            SizeF tsz = g.MeasureString(label, f, 100, StringFormat.GenericTypographic);
            using (SolidBrush tb = new SolidBrush(active ? Color.FromArgb(62, 46, 104) : Color.FromArgb(84, 70, 124)))
                g.DrawString(label, f, tb, dotX + dotSz + 8f * d, rect.Y + (rect.Height - tsz.Height) / 2f - 0.3f * d, StringFormat.GenericTypographic);

            AddHit(id, rect);
        }

        void DrawSegmentedBar(Graphics g, RectangleF bar, string[] ids, string[] labels, int selectedIndex)
        {
            float d = _dpi;
            using (GraphicsPath bp = PetForm.RoundedRect(bar.X, bar.Y, bar.Width, bar.Height, bar.Height / 2f))
            {
                using (SolidBrush bg = new SolidBrush(Color.FromArgb(245, 237, 230, 250)))
                    g.FillPath(bg, bp);
                using (Pen pen = new Pen(Color.FromArgb(190, 212, 200, 238), 1.0f * d))
                    g.DrawPath(pen, bp);
            }

            float pad = 2.6f * d;
            float innerW = bar.Width - pad * 2f;
            float segW = innerW / ids.Length;
            float segH = bar.Height - pad * 2f;

            for (int i = 0; i < ids.Length; i++)
            {
                RectangleF sr = new RectangleF(bar.X + pad + i * segW, bar.Y + pad, segW, segH);
                bool active = (i == selectedIndex);
                bool hov = (_hoverId == ids[i]);

                if (active)
                {
                    using (GraphicsPath sh = PetForm.RoundedRect(sr.X, sr.Y + 1.2f * d, sr.Width, sr.Height, sr.Height / 2f))
                    using (SolidBrush sb = new SolidBrush(Color.FromArgb(46, 104, 80, 178)))
                        g.FillPath(sb, sh);
                    using (GraphicsPath sp = PetForm.RoundedRect(sr.X, sr.Y, sr.Width, sr.Height, sr.Height / 2f))
                    using (LinearGradientBrush sbg = new LinearGradientBrush(
                        new PointF(sr.X, sr.Y), new PointF(sr.Right, sr.Bottom),
                        Color.FromArgb(255, 130, 108, 212), Color.FromArgb(255, 172, 132, 224)))
                        g.FillPath(sbg, sp);
                }
                else if (hov)
                {
                    using (GraphicsPath sp = PetForm.RoundedRect(sr.X + 1f * d, sr.Y, sr.Width - 2f * d, sr.Height, sr.Height / 2f))
                    using (SolidBrush sbg = new SolidBrush(Color.FromArgb(135, 255, 255, 255)))
                        g.FillPath(sbg, sp);
                }

                Font f = active ? _secFont : _btnFont;
                SizeF tsz = g.MeasureString(labels[i], f, 80, StringFormat.GenericTypographic);
                Color tc = active ? Color.White : (hov ? Color.FromArgb(74, 58, 120) : Color.FromArgb(106, 92, 146));
                using (SolidBrush tb = new SolidBrush(tc))
                    g.DrawString(labels[i], f, tb, sr.X + (sr.Width - tsz.Width) / 2f, sr.Y + (sr.Height - tsz.Height) / 2f - 0.3f * d, StringFormat.GenericTypographic);

                AddHit(ids[i], sr);
            }
        }

        void DrawToggleRow(Graphics g, string id, RectangleF rowRect, string label, float tVal, Color inkMain)
        {
            float d = _dpi;
            bool hov = (_hoverId == id);
            if (hov)
            {
                using (GraphicsPath hp = PetForm.RoundedRect(rowRect.X, rowRect.Y + 1f * d, rowRect.Width, rowRect.Height - 2f * d, 9f * d))
                using (SolidBrush hb = new SolidBrush(Color.FromArgb(160, 237, 228, 254)))
                    g.FillPath(hb, hp);
            }

            SizeF tsz = g.MeasureString(label, _rowFont, 240, StringFormat.GenericTypographic);
            using (SolidBrush tb = new SolidBrush(inkMain))
                g.DrawString(label, _rowFont, tb, rowRect.X + 6f * d, rowRect.Y + (rowRect.Height - tsz.Height) / 2f - 0.3f * d, StringFormat.GenericTypographic);

            // Pill toggle track
            float tw = 34f * d, th = 18.5f * d;
            float tx = rowRect.Right - tw - 6f * d;
            float ty = rowRect.Y + (rowRect.Height - th) / 2f;
            using (GraphicsPath tp = PetForm.RoundedRect(tx, ty, tw, th, th / 2f))
            {
                Color offCol = Color.FromArgb(224, 215, 240);
                Color onColL = Color.FromArgb(132, 110, 214);
                Color onColR = Color.FromArgb(204, 142, 222);
                int cR1 = (int)Math.Round(offCol.R + (onColL.R - offCol.R) * tVal);
                int cG1 = (int)Math.Round(offCol.G + (onColL.G - offCol.G) * tVal);
                int cB1 = (int)Math.Round(offCol.B + (onColL.B - offCol.B) * tVal);
                int cR2 = (int)Math.Round(offCol.R + (onColR.R - offCol.R) * tVal);
                int cG2 = (int)Math.Round(offCol.G + (onColR.G - offCol.G) * tVal);
                int cB2 = (int)Math.Round(offCol.B + (onColR.B - offCol.B) * tVal);
                using (LinearGradientBrush tbg = new LinearGradientBrush(
                    new PointF(tx, ty), new PointF(tx + tw, ty + th),
                    Color.FromArgb(255, cR1, cG1, cB1), Color.FromArgb(255, cR2, cG2, cB2)))
                    g.FillPath(tbg, tp);
            }

            // Thumb knob with tiny soft shadow
            float pad = 2.2f * d;
            float kr = th - pad * 2f;
            float kx = tx + pad + (tw - pad * 2f - kr) * tVal;
            float ky = ty + pad;
            using (SolidBrush ks = new SolidBrush(Color.FromArgb(46, 70, 52, 118)))
                g.FillEllipse(ks, kx, ky + 1.0f * d, kr, kr);
            using (SolidBrush kb = new SolidBrush(Color.White))
                g.FillEllipse(kb, kx, ky, kr, kr);

            AddHit(id, rowRect);
        }

        void DrawFooterPill(Graphics g, string id, RectangleF rect, string label, bool isDanger)
        {
            float d = _dpi;
            bool hov = (_hoverId == id);
            using (GraphicsPath p = PetForm.RoundedRect(rect.X, rect.Y, rect.Width, rect.Height, rect.Height / 2f))
            {
                Color bgC = isDanger
                    ? (hov ? Color.FromArgb(255, 253, 232, 239) : Color.FromArgb(190, 255, 245, 248))
                    : (hov ? Color.FromArgb(255, 238, 229, 255) : Color.FromArgb(190, 255, 255, 255));
                Color brdC = isDanger
                    ? (hov ? Color.FromArgb(225, 224, 128, 156) : Color.FromArgb(170, 232, 184, 198))
                    : (hov ? Color.FromArgb(215, 166, 146, 226) : Color.FromArgb(175, 206, 194, 236));
                using (SolidBrush bg = new SolidBrush(bgC)) g.FillPath(bg, p);
                using (Pen pen = new Pen(brdC, 1.0f * d)) g.DrawPath(pen, p);
            }

            SizeF tsz = g.MeasureString(label, _footFont, 120, StringFormat.GenericTypographic);
            Color tc = isDanger
                ? (hov ? Color.FromArgb(182, 58, 94) : Color.FromArgb(166, 86, 112))
                : Color.FromArgb(84, 70, 124);
            using (SolidBrush tb = new SolidBrush(tc))
                g.DrawString(label, _footFont, tb, rect.X + (rect.Width - tsz.Width) / 2f, rect.Y + (rect.Height - tsz.Height) / 2f - 0.3f * d, StringFormat.GenericTypographic);

            AddHit(id, rect);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { if (_fxTimer != null) _fxTimer.Dispose(); } catch { }
                try { if (_bmp != null) _bmp.Dispose(); } catch { }
                DisposeFonts();
            }
            base.Dispose(disposing);
        }
    }

    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            try { Native.SetProcessDpiAwarenessContext(new IntPtr(-4)); }
            catch { try { Native.SetProcessDPIAware(); } catch { } }

            Application.ThreadException += (s, e) => PetForm.LogError("ThreadException: " + e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (s, e) => PetForm.LogError("Unhandled: " + e.ExceptionObject);

            string previewArg = null;
            string previewPanelArg = null;
            foreach (string a in args)
            {
                if (a.StartsWith("--preview=")) previewArg = a.Substring(10);
                else if (a.StartsWith("--preview-panel=")) previewPanelArg = a.Substring(16);
            }

            bool createdNew;
            using (Mutex mutex = new Mutex(true, "Local\\GeminiCatPet_Singleton_v1", out createdNew))
            {
                if (!createdNew && previewArg == null && previewPanelArg == null)
                {
                    try
                    {
                        using (UdpClient udp = new UdpClient())
                        {
                            byte[] b = Encoding.ASCII.GetBytes("done");
                            udp.Send(b, b.Length, new IPEndPoint(IPAddress.Loopback, 47829));
                        }
                    }
                    catch { }
                    return;
                }

                bool quiet = Array.IndexOf(args, "--quiet") >= 0;
                string exeDir = Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location);
                string[] candidates = {
                    Path.Combine(exeDir, "..", "assets", "sprites"),
                    Path.Combine(exeDir, "sprites"),
                    Path.Combine(exeDir, "..", "sprites")
                };
                string spriteDir = candidates[0];
                foreach (string c in candidates)
                {
                    if (Directory.Exists(c) && File.Exists(Path.Combine(c, "idle_happy.png")))
                    {
                        spriteDir = Path.GetFullPath(c);
                        break;
                    }
                }

                if (previewPanelArg != null)
                {
                    using (var pf = new PetForm(spriteDir, true))
                    {
                        pf.RenderPanelPreview(previewPanelArg);
                    }
                    return;
                }

                if (previewArg != null)
                {
                    string[] parts = previewArg.Split('|');
                    if (parts.Length == 2)
                    {
                        using (var pf = new PetForm(spriteDir, true))
                        {
                            pf.RenderShowcase(parts[0], parts[1]);
                        }
                    }
                    return;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new PetForm(spriteDir, !quiet));
            }
        }
    }
}
