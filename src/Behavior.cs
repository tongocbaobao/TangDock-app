// Auto-hide, screen-edge activation, hot key, tray icon and window stacking.
using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace TangDock
{
    public partial class DockWindow
    {
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr hwnd, int index, int value);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int max);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint modifiers, uint key);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
        [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }

        internal static readonly string[] Hotkeys = { "", "Ctrl+Alt+D", "Ctrl+Alt+Space", "Ctrl+F12", "Alt+F12" };

        System.Windows.Forms.NotifyIcon tray;
        bool trayEnglish;
        IntPtr handle;
        bool hidden;
        bool raised;
        IntPtr lastNormal; // last ordinary (not always-on-top) window the user worked in
        DateTime lastActive = DateTime.Now;
        DateTime forcedUntil = DateTime.MinValue;
        DateTime bumpSince = DateTime.MaxValue;
        DateTime hoverSince = DateTime.MaxValue;

        void StartBehavior()
        {
            Topmost = config.Topmost;
            SourceInitialized += delegate
            {
                handle = new WindowInteropHelper(this).Handle;
                // Tool window: keeps the dock out of Alt+Tab.
                SetWindowLong(handle, -20, GetWindowLong(handle, -20) | 0x80);
                HwndSource.FromHwnd(handle).AddHook(OnMessage);
                ApplyShell();
            };
            Closed += delegate
            {
                if (tray != null) { tray.Visible = false; tray.Dispose(); tray = null; }
                if (settings != null) settings.Close();
            };
            if (headless) return;
            DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
            timer.Tick += delegate { Watch(); };
            timer.Start();
        }

        // Hot key and tray icon follow the current settings.
        void ApplyShell()
        {
            if (headless) return;
            UnregisterHotKey(handle, 1);
            if (!String.IsNullOrEmpty(config.Hotkey))
            {
                uint modifiers = 0, key = 0;
                foreach (string part in config.Hotkey.Split('+'))
                {
                    if (part == "Ctrl") modifiers |= 2;
                    else if (part == "Alt") modifiers |= 1;
                    else if (part == "Space") key = 0x20;
                    else if (part == "F12") key = 0x7B;
                    else key = part[0];
                }
                if (!RegisterHotKey(handle, 1, modifiers, key))
                    MessageBox.Show(L.T("Phím tắt ", "Hot key ") + config.Hotkey + L.T(" đang được ứng dụng khác dùng.", " is already used by another application."), "TangDock");
            }

            // The tray menu is built once, so it is rebuilt after a language change.
            if (tray != null && trayEnglish != L.En) { tray.Visible = false; tray.Dispose(); tray = null; }

            if (config.TrayIcon && tray == null)
            {
                tray = new System.Windows.Forms.NotifyIcon();
                trayEnglish = L.En;
                tray.Text = Config.Number == 0 ? "TangDock" : "TangDock " + Config.Number;
                tray.Icon = System.Drawing.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location);
                System.Windows.Forms.ContextMenu menu = new System.Windows.Forms.ContextMenu();
                menu.MenuItems.Add(L.T("Hiện dock", "Show dock"), delegate { Summon(); });
                menu.MenuItems.Add(L.T("Cài đặt...", "Settings..."), delegate { ShowSettings(); });
                menu.MenuItems.Add(L.T("Thoát", "Quit"), delegate { Close(); });
                tray.ContextMenu = menu;
                tray.DoubleClick += delegate { Summon(); };
                tray.Visible = true;
            }
            else if (!config.TrayIcon && tray != null)
            {
                tray.Visible = false;
                tray.Dispose();
                tray = null;
            }
        }

        IntPtr OnMessage(IntPtr h, int message, IntPtr w, IntPtr l, ref bool handled)
        {
            if (message == 0x0312) // WM_HOTKEY
            {
                Summon();
                handled = true;
            }
            return IntPtr.Zero;
        }

        // Show the dock and put it above other windows for a few seconds.
        void Summon()
        {
            forcedUntil = DateTime.Now.AddSeconds(3);
            lastActive = DateTime.Now;
            SetHidden(false);
            Raise();
        }

        void Raise()
        {
            raised = true;
            Topmost = true;
        }

        // A window the dock can safely be placed behind. Inserting after an always-on-top window
        // (taskbar, Start menu...) would make the dock always-on-top too, and it would stay there.
        bool IsOrdinary(IntPtr h)
        {
            if (h == IntPtr.Zero || h == handle || !IsWindowVisible(h) || IsIconic(h)) return false;
            if ((GetWindowLong(h, -20) & 0x8) != 0) return false; // WS_EX_TOPMOST
            StringBuilder cls = new StringBuilder(64);
            GetClassName(h, cls, cls.Capacity);
            return cls.ToString() != "Progman" && cls.ToString() != "WorkerW";
        }

        void Lower(IntPtr foreground)
        {
            raised = false;
            if (config.Topmost) return;
            Topmost = false;
            SetWindowPos(handle, new IntPtr(-2), 0, 0, 0, 0, 0x13); // HWND_NOTOPMOST
            // Put the dock back behind the window the user is working in (no activation).
            IntPtr target = IsOrdinary(foreground) ? foreground : lastNormal;
            if (foreground != handle && IsOrdinary(target))
                SetWindowPos(handle, target, 0, 0, 0, 0, 0x13);
        }

        void SetHidden(bool hide)
        {
            if (hidden == hide) return;
            hidden = hide;
            double to = hide ? 0 : 1;
            if (config.Animations)
                panel.BeginAnimation(OpacityProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(220)));
            else
            {
                panel.BeginAnimation(OpacityProperty, null);
                panel.Opacity = to;
            }
        }

        void Watch()
        {
            PresentationSource source = PresentationSource.FromVisual(this);
            if (source == null) return;
            DateTime now = DateTime.Now;
            System.Windows.Media.Matrix scale = source.CompositionTarget.TransformFromDevice;
            POINT p;
            GetCursorPos(out p);
            Point mouse = scale.Transform(new Point(p.X, p.Y));
            bool over = mouse.X >= Left && mouse.X <= Left + ActualWidth && mouse.Y >= Top && mouse.Y <= Top + ActualHeight;

            if (quitAll.WaitOne(0)) { Close(); return; }
            WatchSub(over, now);

            IntPtr foreground = GetForegroundWindow();
            if (IsOrdinary(foreground)) lastNormal = foreground;
            StringBuilder cls = new StringBuilder(64);
            GetClassName(foreground, cls, cls.Capacity);
            bool desktop = cls.ToString() == "Progman" || cls.ToString() == "WorkerW";
            bool covers = false, fullScreen = false;
            RECT r;
            if (!desktop && foreground != handle && foreground != IntPtr.Zero && GetWindowRect(foreground, out r))
            {
                Point a = scale.Transform(new Point(r.Left, r.Top)), b = scale.Transform(new Point(r.Right, r.Bottom));
                covers = a.X < Left + ActualWidth && b.X > Left && a.Y < Top + ActualHeight && b.Y > Top;
                fullScreen = a.X <= 0 && a.Y <= 0 && b.X >= SystemParameters.PrimaryScreenWidth && b.Y >= SystemParameters.PrimaryScreenHeight;
            }

            // Pushing the pointer against the screen edge below (or above) the dock calls it.
            bool atEdge = config.DockEdge == 2
                ? mouse.Y <= SystemParameters.VirtualScreenTop + 1
                : mouse.Y >= SystemParameters.PrimaryScreenHeight - 2;
            bool bumping = config.EdgeBump && !fullScreen && atEdge && mouse.X >= Left && mouse.X <= Left + ActualWidth;
            if (!bumping) bumpSince = DateTime.MaxValue;
            else if (bumpSince == DateTime.MaxValue) bumpSince = now;
            if (bumping && (now - bumpSince).TotalMilliseconds >= config.BumpDelay) Summon();

            if (!over || fullScreen) hoverSince = DateTime.MaxValue;
            else if (hoverSince == DateTime.MaxValue) hoverSince = now;
            bool hovering = config.ForwardOnHover && hoverSince != DateTime.MaxValue && (now - hoverSince).TotalMilliseconds >= config.PopupDelay;

            bool forced = now < forcedUntil;
            if (hovering || (config.KeepOnShowDesktop && desktop)) Raise();
            else if (raised && !forced && !over && !menuOpen && subPopup == null) Lower(foreground);

            // While hidden the panel is fully transparent, so clicks pass through it.
            if (over || menuOpen || subPopup != null || forced || (settings != null && settings.IsActive)) lastActive = now;
            bool wanted = config.AutoHide && (!config.HideOnlyWhenCovered || covers);
            SetHidden(wanted && (now - lastActive).TotalMilliseconds >= config.HideDelay);
        }
    }
}
