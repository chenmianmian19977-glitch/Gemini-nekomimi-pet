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
        ContextMenuStrip _menu;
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
            _menu = new ContextMenuStrip();
            _menu.Items.Add("摸摸头 (Pet)", null, (s, e) => TriggerPet());
            _menu.Items.Add("散步一圈", null, (s, e) => StartWalk());
            _menu.Items.Add("打盹 / 醒醒", null, (s, e) => ToggleSleep());
            _menu.Items.Add(new ToolStripSeparator());

            var testMenu = new ToolStripMenuItem("预览联动状态");
            testMenu.DropDownItems.Add("思考中 (thinking)", null, (s, e) => EnqueueEvent("thinking"));
            testMenu.DropDownItems.Add("干完啦 (done)", null, (s, e) => EnqueueEvent("done"));
            testMenu.DropDownItems.Add("报错喵 (error)", null, (s, e) => EnqueueEvent("error"));
            testMenu.DropDownItems.Add("嘟嘟嘴 (pout)", null, (s, e) => { SetState(PetState.IdlePout, 0.45f); _lastLying = PetState.IdlePout; _lastActivityTime = _time; });
            _menu.Items.Add(testMenu);

            var sizeMenu = new ToolStripMenuItem("体型大小");
            float[] scales = { 0.8f, 1.0f, 1.2f, 1.4f };
            foreach (float sc in scales)
            {
                float cap = sc;
                var mi = new ToolStripMenuItem(((int)Math.Round(sc * 100)) + "%", null, (s, e) =>
                {
                    _cfg.Scale = cap;
                    _cfg.Save();
                    RecalcWindowMetrics();
                    SnapWindowToAnchor();
                    RefreshMenuChecks();
                });
                mi.Tag = "scale:" + cap.ToString("F1", CultureInfo.InvariantCulture);
                sizeMenu.DropDownItems.Add(mi);
            }
            _menu.Items.Add(sizeMenu);

            var rangeMenu = new ToolStripMenuItem("散步范围");
            int[] ranges = { 280, 460, 680, 960 };
            string[] rLabels = { "紧凑 (280px)", "适中 (460px)", "宽敞 (680px)", "超宽 (960px)" };
            for (int i = 0; i < ranges.Length; i++)
            {
                int rr = ranges[i];
                var mi = new ToolStripMenuItem(rLabels[i], null, (s, e) =>
                {
                    _cfg.WalkRange = rr;
                    _cfg.Save();
                    _curWalkOffsetX = Math.Max(-rr / 2f, Math.Min(rr / 2f, _curWalkOffsetX));
                    RefreshMenuChecks();
                });
                mi.Tag = "range:" + rr;
                rangeMenu.DropDownItems.Add(mi);
            }
            _menu.Items.Add(rangeMenu);

            var autoWalkItem = new ToolStripMenuItem("自主在框上溜达", null, (s, e) => { _cfg.AutoWalk = !_cfg.AutoWalk; _cfg.Save(); RefreshMenuChecks(); });
            autoWalkItem.Tag = "autoWalk";
            _menu.Items.Add(autoWalkItem);

            var followItem = new ToolStripMenuItem("仅跟随 Antigravity 窗口", null, (s, e) => { _cfg.FollowAntigravity = !_cfg.FollowAntigravity; _cfg.Save(); UpdateVisibility(); RefreshMenuChecks(); });
            followItem.Tag = "follow";
            _menu.Items.Add(followItem);

            var topItem = new ToolStripMenuItem("始终置顶（覆盖其他软件）", null, (s, e) => { _cfg.AlwaysTopmost = !_cfg.AlwaysTopmost; _cfg.Save(); RefreshMenuChecks(); });
            topItem.Tag = "topmost";
            _menu.Items.Add(topItem);

            var bubbleItem = new ToolStripMenuItem("显示状态小气泡", null, (s, e) => { _cfg.ShowBubbles = !_cfg.ShowBubbles; _cfg.Save(); RefreshMenuChecks(); });
            bubbleItem.Tag = "bubbles";
            _menu.Items.Add(bubbleItem);

            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add("重置到对话框上方", null, (s, e) =>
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
            });
            _menu.Items.Add("隐藏 / 显示猫猫", null, (s, e) => { _hiddenByUser = !_hiddenByUser; UpdateVisibility(); });
            _menu.Items.Add("退出", null, (s, e) => ExitApp());

            RefreshMenuChecks();

            _tray = new NotifyIcon
            {
                Icon = BuildTrayIcon(),
                Text = "Gemini 小猫桌宠",
                ContextMenuStrip = _menu,
                Visible = true
            };
            _tray.DoubleClick += (s, e) => { _hiddenByUser = false; UpdateVisibility(); TriggerDoneCheer("喵呜~ 我在呢"); };
        }

        void RefreshMenuChecks()
        {
            foreach (ToolStripItem item in _menu.Items)
            {
                string tag = item.Tag as string;
                if (tag == "autoWalk") ((ToolStripMenuItem)item).Checked = _cfg.AutoWalk;
                else if (tag == "follow") ((ToolStripMenuItem)item).Checked = _cfg.FollowAntigravity;
                else if (tag == "topmost") ((ToolStripMenuItem)item).Checked = _cfg.AlwaysTopmost;
                else if (tag == "bubbles") ((ToolStripMenuItem)item).Checked = _cfg.ShowBubbles;

                var dd = item as ToolStripMenuItem;
                if (dd != null && dd.HasDropDownItems)
                {
                    foreach (ToolStripItem sub in dd.DropDownItems)
                    {
                        string stag = sub.Tag as string;
                        if (stag != null && stag.StartsWith("scale:"))
                        {
                            float v;
                            if (float.TryParse(stag.Substring(6), NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                                ((ToolStripMenuItem)sub).Checked = Math.Abs(_cfg.Scale - v) < 0.05f;
                        }
                        else if (stag != null && stag.StartsWith("range:"))
                        {
                            int r;
                            if (int.TryParse(stag.Substring(6), out r))
                                ((ToolStripMenuItem)sub).Checked = (_cfg.WalkRange == r);
                        }
                    }
                }
            }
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
                        break;
                    case "wake":
                        if (_state == PetState.Sleep) SetState(PetState.IdleHappy, 0.6f);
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
            for (int i = 0; i < 4; i++) SpawnHeart();
        }

        void TriggerDoneCheer(string text)
        {
            SetState(PetState.Done, 1.0f);
            _doneUntil = _time + 4.0;
            _lastActivityTime = _time;
            ShowBubble(text, 3.4, false);
            for (int i = 0; i < 7; i++) SpawnSparkle();
        }

        void ToggleSleep()
        {
            if (_state == PetState.Sleep)
            {
                SetState(PetState.IdleHappy, 0.65f);
                _lastLying = PetState.IdleHappy;
                ShowBubble("早安喵~", 2.0, false);
            }
            else
            {
                SetState(PetState.Sleep, 0.35f);
                ShowBubble("晚安喵...", 2.2, true);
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
                Native.SetForegroundWindow(Handle);
                _menu.Show(Cursor.Position);
                return;
            }
            if (e.Button == MouseButtons.Left)
            {
                _mouseDown = true;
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
                Cursor = Cursors.Hand;
                return;
            }
            Point cur = Cursor.Position;
            int dx = cur.X - _dragStartScreen.X;
            int dy = cur.Y - _dragStartScreen.Y;
            if (!_dragMovedEnough && (dx * dx + dy * dy) > 25)
            {
                _dragMovedEnough = true;
                _dragging = true;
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
            _mouseDown = false;
            _dragging = false;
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
                    float glowR = (28f + (float)Math.Sin(_time * 3.0) * 4f) * eff;
                    if (_state == PetState.Thinking || _state == PetState.Done) glowR *= 1.18f;
                    int glowA = (_state == PetState.Sleep) ? 28 : (_state == PetState.Done ? 78 : 52);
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
                    float starSz = 53f * eff * (1f + (float)Math.Sin(_time * 2.6) * 0.03f);
                    float starRot = (float)Math.Sin(_time * (_state == PetState.Thinking ? 2.6f : 1.3f)) * 9f;
                    var ss = g.Save();
                    g.TranslateTransform(_starX, _starY);
                    g.RotateTransform(starRot);
                    g.DrawImage(_starSprite, -starSz / 2f, -starSz / 2f, starSz, starSz);
                    g.Restore(ss);
                }

                // 6) Refined pastel storybook speech/thought bubble with pop-in spring & tail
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
                    DrawRefinedBubble(g, _bubbleText, _sprOriginX + _drawSprW * 0.43f, bubbleBottomY, fade, pop, _bubbleIsThought);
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

        void DrawRefinedBubble(Graphics g, string text, float cx, float anchorBottomY, float fade, float popScale, bool isThought)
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
        }

        static GraphicsPath RoundedRect(float x, float y, float w, float h, float r)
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

        void ExitApp()
        {
            _running = false;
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
            foreach (string a in args) if (a.StartsWith("--preview=")) previewArg = a.Substring(10);

            bool createdNew;
            using (Mutex mutex = new Mutex(true, "Local\\GeminiCatPet_Singleton_v1", out createdNew))
            {
                if (!createdNew && previewArg == null)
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
