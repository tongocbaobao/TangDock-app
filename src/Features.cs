// Widgets (CPU, RAM, disk, clock, weather, Start) and the "application is running" indicator.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using IOPath = System.IO.Path;

namespace TangDock
{
    static class SystemInfo
    {
        [StructLayout(LayoutKind.Sequential)]
        struct MEMORYSTATUSEX
        {
            public uint dwLength, dwMemoryLoad;
            public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
        }

        [DllImport("kernel32.dll")]
        static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);
        [DllImport("kernel32.dll")]
        static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

        static long lastIdle, lastTotal;

        // Percentage of CPU time used since the previous call.
        public static int Cpu()
        {
            long idle, kernel, user;
            if (!GetSystemTimes(out idle, out kernel, out user)) return 0;
            long total = kernel + user;
            long dt = total - lastTotal, di = idle - lastIdle;
            bool first = lastTotal == 0;
            lastTotal = total;
            lastIdle = idle;
            if (first || dt <= 0) return 0;
            return (int)Math.Max(0, Math.Min(100, 100 * (dt - di) / dt));
        }

        public static void Memory(out int percent, out double usedGb)
        {
            MEMORYSTATUSEX m = new MEMORYSTATUSEX();
            m.dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
            GlobalMemoryStatusEx(ref m);
            percent = (int)m.dwMemoryLoad;
            usedGb = (m.ullTotalPhys - m.ullAvailPhys) / 1073741824.0;
        }
    }

    // Top-level application windows, grouped by the full path of their executable.
    static class Windows
    {
        delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr l);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int index);
        [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int max);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int value, int size);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder s, ref int size);

        public static Dictionary<string, IntPtr> Scan()
        {
            Dictionary<string, IntPtr> found = new Dictionary<string, IntPtr>(StringComparer.OrdinalIgnoreCase);
            EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                // Skip hidden, owned, tool, untitled and cloaked (other virtual desktop / suspended) windows.
                if (!IsWindowVisible(h) || GetWindow(h, 4) != IntPtr.Zero || (GetWindowLong(h, -20) & 0x80) != 0 || GetWindowTextLength(h) == 0) return true;
                int cloaked;
                if (DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return true;
                uint pid;
                GetWindowThreadProcessId(h, out pid);
                IntPtr process = OpenProcess(0x1000, false, pid);
                if (process == IntPtr.Zero) return true;
                StringBuilder path = new StringBuilder(1024);
                int size = path.Capacity;
                bool ok = QueryFullProcessImageName(process, 0, path, ref size);
                CloseHandle(process);
                if (!ok) return true;
                string exe = path.ToString();
                if (IOPath.GetFileName(exe).Equals("explorer.exe", StringComparison.OrdinalIgnoreCase))
                {
                    // Only folder windows count, not the desktop or the taskbar.
                    StringBuilder cls = new StringBuilder(64);
                    GetClassName(h, cls, cls.Capacity);
                    if (cls.ToString() != "CabinetWClass") return true;
                }
                // EnumWindows goes front to back, so the first window is the most recent one.
                if (!found.ContainsKey(exe)) found[exe] = h;
                return true;
            }, IntPtr.Zero);
            return found;
        }

        public static void Activate(IntPtr h)
        {
            if (IsIconic(h)) ShowWindow(h, 9);
            SetForegroundWindow(h);
        }

        // The executable an item stands for, or null when it is not a plain application.
        public static string ExecutableOf(Item item)
        {
            string path = item.Path;
            if (String.IsNullOrEmpty(path) || !String.IsNullOrEmpty(item.Args)) return null;
            if (path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                Shortcut link = Shortcut.Read(path);
                // A shortcut with arguments (browser profile, web app) must always be launched.
                if (link == null || link.Args.Length > 0) return null;
                path = link.Target;
            }
            return path != null && path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? path : null;
        }
    }

    public partial class DockWindow
    {
        [DllImport("user32.dll")]
        static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);

        class Indicator
        {
            public string Exe;
            public UIElement Dot;
        }

        readonly List<Action> widgetUpdates = new List<Action>();
        readonly List<Indicator> indicators = new List<Indicator>();
        Dictionary<string, IntPtr> running = new Dictionary<string, IntPtr>(StringComparer.OrdinalIgnoreCase);
        string weatherText = "--°";
        string weatherSky = "";
        DateTime weatherNext = DateTime.MinValue;

        void StartFeatures()
        {
            DispatcherTimer timer = new DispatcherTimer();
            timer.Interval = TimeSpan.FromSeconds(1.5);
            timer.Tick += delegate { RefreshFeatures(); };
            timer.Start();
            RefreshFeatures();
        }

        void RefreshFeatures()
        {
            running = Windows.Scan();
            if (config.RunningTier && TaskKey() != taskKey && !menuOpen && pressed == null) Rebuild();
            foreach (Indicator i in indicators)
                i.Dot.Visibility = config.ShowIndicator && running.ContainsKey(i.Exe) ? Visibility.Visible : Visibility.Hidden;
            foreach (Action update in widgetUpdates) update();
            CheckFiles();
        }

        class Watched
        {
            public string Path;
            public FrameworkElement Cell, Picture, Badge;
            public object Tip;
        }

        readonly List<Watched> watched = new List<Watched>();
        bool checking;

        // True for a local file or folder that is no longer there. Network locations are never
        // reported: asking about an unreachable one can block for a long time.
        static bool Missing(string path)
        {
            if (String.IsNullOrEmpty(path) || path.StartsWith("::") || path.StartsWith(@"\\")) return false;
            try
            {
                if (!IOPath.IsPathRooted(path)) return false;
                if (new DriveInfo(IOPath.GetPathRoot(path)).DriveType == DriveType.Network) return false;
                return !File.Exists(path) && !Directory.Exists(path);
            }
            catch (Exception) { return false; }
        }

        // Adds the "!" badge of a dock icon whose file is gone.
        void WatchFile(Item item, FrameworkElement cell, Grid holder, FrameworkElement picture)
        {
            double d = Math.Max(14, config.IconSize * 0.36);
            Border badge = new Border
            {
                Width = d,
                Height = d,
                CornerRadius = new CornerRadius(d / 2),
                Background = Brushes.Orange,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Child = new TextBlock { Text = "!", FontWeight = FontWeights.Bold, FontSize = d * 0.7, Foreground = Brushes.Black, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            };
            holder.Children.Add(badge);
            Watched w = new Watched { Path = item.Path, Cell = cell, Picture = picture, Badge = badge, Tip = cell.ToolTip };
            watched.Add(w);
            Mark(w, Missing(item.Path));
        }

        static void Mark(Watched w, bool missing)
        {
            w.Badge.Visibility = missing ? Visibility.Visible : Visibility.Hidden;
            w.Picture.Opacity = missing ? 0.35 : 1;
            w.Cell.ToolTip = missing ? L.T("File không còn:\n", "File is gone:\n") + w.Path : w.Tip;
        }

        // Off the UI thread: a sleeping hard disk can take seconds to answer.
        void CheckFiles()
        {
            if (checking || headless || watched.Count == 0) return;
            checking = true;
            Watched[] list = watched.ToArray();
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                bool[] gone = new bool[list.Length];
                for (int i = 0; i < list.Length; i++) gone[i] = Missing(list[i].Path);
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    checking = false;
                    bool reload = false;
                    for (int i = 0; i < list.Length; i++)
                    {
                        // A file that came back still shows the "?" placeholder: load its icon.
                        if (!gone[i] && list[i].Badge.Visibility == Visibility.Visible && list[i].Picture is TextBlock) reload = true;
                        Mark(list[i], gone[i]);
                    }
                    if (reload && !menuOpen && pressed == null) Rebuild();
                }));
            });
        }

        string taskKey = "";

        // Running applications that are not already pinned to the dock.
        List<string> Unpinned()
        {
            HashSet<string> pinned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Indicator i in indicators) pinned.Add(i.Exe);
            foreach (List<Item> tier in config.Tiers)
                foreach (Item item in tier)
                    if (item.Items != null)
                        foreach (Item child in item.Items)
                        {
                            string exe = Windows.ExecutableOf(child);
                            if (exe != null) pinned.Add(exe);
                        }
            List<string> list = new List<string>();
            foreach (string exe in running.Keys)
                if (!pinned.Contains(exe) && !IOPath.GetFileName(exe).Equals("TangDock.exe", StringComparison.OrdinalIgnoreCase))
                    list.Add(exe);
            // Sorted so icons do not jump around when the focus changes.
            list.Sort(StringComparer.OrdinalIgnoreCase);
            return list;
        }

        string TaskKey()
        {
            return String.Join("|", Unpinned().ToArray());
        }

        void AddRunningTier()
        {
            taskKey = TaskKey();
            List<string> list = Unpinned();
            if (list.Count == 0) return;
            StackPanel row = NewRow();
            foreach (string exe in list)
            {
                string name = IOPath.GetFileNameWithoutExtension(exe);
                try
                {
                    string description = System.Diagnostics.FileVersionInfo.GetVersionInfo(exe).FileDescription;
                    if (!String.IsNullOrEmpty(description)) name = description;
                }
                catch (Exception) { }
                row.Children.Add(BuildCell(-1, new Item { Kind = "task", Name = name, Path = exe }));
            }
            AddBand(row, -1);
        }

        void ActivateTask(Item item)
        {
            IntPtr window;
            if (Windows.Scan().TryGetValue(item.Path, out window)) Windows.Activate(window);
        }

        [StructLayout(LayoutKind.Sequential)]
        struct SHQUERYRBINFO { public int cbSize; public long size, items; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHQueryRecycleBin(string root, ref SHQUERYRBINFO info);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHEmptyRecycleBin(IntPtr window, string root, uint flags);

        static void EmptyRecycleBin()
        {
            // Windows asks for confirmation itself (flags = 0).
            SHEmptyRecycleBin(IntPtr.Zero, null, 0);
        }

        // Bytes per second over all active network adapters since the previous call.
        static Func<double> NetworkRate(bool download)
        {
            long last = -1;
            DateTime at = DateTime.Now;
            return delegate
            {
                long total = 0;
                foreach (NetworkInterface n in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    IPv4InterfaceStatistics s = n.GetIPv4Statistics();
                    total += download ? s.BytesReceived : s.BytesSent;
                }
                DateTime now = DateTime.Now;
                double seconds = (now - at).TotalSeconds;
                double rate = last < 0 || seconds <= 0 ? 0 : Math.Max(0, total - last) / seconds;
                last = total;
                at = now;
                return rate;
            };
        }

        static string Speed(double bytes)
        {
            if (bytes >= 1048576) return (bytes / 1048576).ToString("0.0") + "M";
            return (bytes / 1024).ToString("0") + "K";
        }

        static TextBlock Line(double size, bool bold)
        {
            TextBlock t = new TextBlock();
            t.FontSize = size;
            t.FontWeight = bold ? FontWeights.Bold : FontWeights.Normal;
            t.Foreground = Brushes.White;
            t.TextAlignment = TextAlignment.Center;
            return t;
        }

        static FrameworkElement StartLogo(int size)
        {
            Canvas c = new Canvas { Width = 100, Height = 100 };
            for (int i = 0; i < 4; i++)
            {
                Rectangle r = new Rectangle { Width = 43, Height = 43, Fill = new SolidColorBrush(Color.FromRgb(0, 120, 212)) };
                Canvas.SetLeft(r, 5 + (i % 2) * 47);
                Canvas.SetTop(r, 5 + (i / 2) * 47);
                c.Children.Add(r);
            }
            return new Viewbox { Child = c };
        }

        // A square tile with a value, a caption and (for percentages) a bar.
        FrameworkElement BuildWidget(Item item)
        {
            int size = config.IconSize;
            if (item.Kind == "start") return StartLogo(size);

            TextBlock value = Line(size * 0.27, true);
            TextBlock caption = Line(size * 0.18, false);
            caption.Opacity = 0.8;
            Rectangle fill = new Rectangle { Height = Math.Max(3, size * 0.08), HorizontalAlignment = HorizontalAlignment.Left, RadiusX = 2, RadiusY = 2 };
            Grid bar = new Grid { Width = size * 0.76, Margin = new Thickness(0, 3, 0, 0) };
            bar.Children.Add(new Rectangle { Height = fill.Height, Fill = new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)), RadiusX = 2, RadiusY = 2 });
            bar.Children.Add(fill);
            bool hasBar = item.Kind == "cpu" || item.Kind == "ram" || item.Kind == "disk" || item.Kind == "volume" || item.Kind == "battery";
            if (!hasBar) bar.Visibility = Visibility.Collapsed;

            StackPanel stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            stack.Children.Add(value);
            stack.Children.Add(caption);
            stack.Children.Add(bar);
            Border tile = new Border();
            tile.CornerRadius = new CornerRadius(size * 0.18);
            tile.Background = new SolidColorBrush(Color.FromArgb(255, 45, 45, 52));
            tile.Child = stack;

            Action<int> level = delegate(int percent)
            {
                fill.Width = bar.Width * percent / 100.0;
                fill.Fill = percent >= 90 ? Brushes.OrangeRed : percent >= 70 ? Brushes.Gold : Brushes.LimeGreen;
            };

            Action update;
            if (item.Kind == "cpu")
                update = delegate
                {
                    int p = SystemInfo.Cpu();
                    value.Text = p + "%";
                    caption.Text = "CPU";
                    level(p);
                };
            else if (item.Kind == "ram")
                update = delegate
                {
                    int p;
                    double used;
                    SystemInfo.Memory(out p, out used);
                    value.Text = p + "%";
                    caption.Text = "RAM " + used.ToString("0.0") + "G";
                    level(p);
                };
            else if (item.Kind == "disk")
                update = delegate
                {
                    try
                    {
                        DriveInfo d = new DriveInfo(item.Path);
                        value.Text = (d.AvailableFreeSpace / 1073741824.0).ToString("0") + "G";
                        caption.Text = L.T("Ổ ", "Drive ") + item.Path.TrimEnd('\\');
                        level((int)(100 - 100 * d.AvailableFreeSpace / d.TotalSize));
                    }
                    catch (Exception) { value.Text = "?"; }
                };
            else if (item.Kind == "clock")
                update = delegate
                {
                    value.Text = DateTime.Now.ToString("HH:mm");
                    caption.Text = DateTime.Now.ToString("dd/MM");
                };
            else if (item.Kind == "netin" || item.Kind == "netout")
            {
                Func<double> rate = NetworkRate(item.Kind == "netin");
                update = delegate
                {
                    value.Text = Speed(rate());
                    caption.Text = item.Kind == "netin" ? L.T("Tải xuống/s", "Down/s") : L.T("Tải lên/s", "Up/s");
                };
            }
            else if (item.Kind == "tray")
                update = delegate
                {
                    value.Text = "▲";
                    caption.Text = L.T("Khay ẩn", "Tray");
                };
            else if (item.Kind == "volume")
            {
                update = delegate
                {
                    int p;
                    bool mute;
                    if (!Volume.Read(out p, out mute)) { value.Text = "?"; caption.Text = L.T("Âm lượng", "Volume"); return; }
                    value.Text = p + "%";
                    caption.Text = mute ? L.T("Tắt tiếng", "Muted") : L.T("Âm lượng", "Volume");
                    fill.Width = bar.Width * p / 100.0;
                    fill.Fill = mute ? Brushes.Gray : Brushes.DeepSkyBlue;
                };
                Action refresh = update;
                // The mouse wheel changes the volume.
                tile.MouseWheel += delegate(object s, System.Windows.Input.MouseWheelEventArgs e)
                {
                    e.Handled = true;
                    Tap(e.Delta > 0 ? (byte)0xAF : (byte)0xAE);
                    refresh();
                };
            }
            else if (item.Kind == "battery")
                update = delegate
                {
                    System.Windows.Forms.PowerStatus power = System.Windows.Forms.SystemInformation.PowerStatus;
                    int p = (int)Math.Max(0, Math.Min(100, Math.Round(power.BatteryLifePercent * 100)));
                    value.Text = p + "%";
                    caption.Text = power.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Online ? L.T("Đang sạc", "Charging") : L.T("Pin", "Battery");
                    fill.Width = bar.Width * p / 100.0;
                    fill.Fill = p <= 20 ? Brushes.OrangeRed : Brushes.LimeGreen;
                };
            else if (item.Kind == "recycle")
                update = delegate
                {
                    SHQUERYRBINFO info = new SHQUERYRBINFO();
                    info.cbSize = Marshal.SizeOf(typeof(SHQUERYRBINFO));
                    SHQueryRecycleBin(null, ref info);
                    value.Text = info.items.ToString();
                    caption.Text = L.T("Thùng rác", "Recycle");
                };
            else
                update = delegate
                {
                    RefreshWeather();
                    value.Text = weatherText;
                    caption.Text = String.IsNullOrEmpty(config.City) ? L.T("Chọn TP", "Set city") : weatherSky;
                };
            widgetUpdates.Add(update);
            update();
            return tile;
        }

        void ActivateWidget(Item item)
        {
            if (item.Kind == "cpu" || item.Kind == "ram") Run("taskmgr.exe", "");
            else if (item.Kind == "disk") Run(item.Path, "");
            else if (item.Kind == "clock") Run("control.exe", "timedate.cpl");
            else if (item.Kind == "weather") AskCity();
            else if (item.Kind == "netin" || item.Kind == "netout") Run("control.exe", "ncpa.cpl");
            else if (item.Kind == "recycle") Run("explorer.exe", "shell:RecycleBinFolder");
            else if (item.Kind == "tray") OpenHiddenTray();
            else if (item.Kind == "volume") Run("sndvol.exe", "");
            else if (item.Kind == "battery") Run("explorer.exe", "ms-settings:powersleep");
            else if (item.Kind == "start")
            {
                keybd_event(0x5B, 0, 0, UIntPtr.Zero);
                keybd_event(0x5B, 0, 2, UIntPtr.Zero);
            }
        }

        static WebClient Web()
        {
            ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; // TLS 1.2
            WebClient w = new WebClient();
            w.Encoding = Encoding.UTF8;
            return w;
        }

        static IDictionary Json(string text)
        {
            return (IDictionary)new JavaScriptSerializer().DeserializeObject(text);
        }

        // Weather comes from open-meteo.com; only the chosen city's coordinates are sent.
        void RefreshWeather()
        {
            if (String.IsNullOrEmpty(config.City) || DateTime.Now < weatherNext) return;
            weatherNext = DateTime.Now.AddMinutes(30);
            string url = String.Format(CultureInfo.InvariantCulture, "https://api.open-meteo.com/v1/forecast?latitude={0}&longitude={1}&current_weather=true", config.Latitude, config.Longitude);
            WebClient w = Web();
            w.DownloadStringCompleted += delegate(object s, DownloadStringCompletedEventArgs e)
            {
                try
                {
                    IDictionary now = (IDictionary)Json(e.Result)["current_weather"];
                    weatherText = Math.Round(Convert.ToDouble(now["temperature"], CultureInfo.InvariantCulture)) + "°C";
                    weatherSky = Sky(Convert.ToInt32(now["weathercode"]));
                }
                catch (Exception)
                {
                    weatherSky = L.T("Mất mạng", "Offline");
                    weatherNext = DateTime.Now.AddMinutes(2);
                }
            };
            w.DownloadStringAsync(new Uri(url));
        }

        static string Sky(int code)
        {
            if (code == 0) return L.T("Quang", "Clear");
            if (code <= 3) return L.T("Có mây", "Cloudy");
            if (code <= 48) return L.T("Sương", "Fog");
            if (code <= 67) return L.T("Mưa", "Rain");
            if (code <= 77) return L.T("Tuyết", "Snow");
            if (code <= 82) return L.T("Mưa rào", "Showers");
            return L.T("Dông", "Storm");
        }

        void AskCity()
        {
            string city = Prompt(L.T("Tên thành phố (ví dụ: Ha Noi)", "City name (e.g. London)"), config.City ?? "");
            if (city == null) return;
            try
            {
                string url = "https://geocoding-api.open-meteo.com/v1/search?count=1&language=vi&name=" + Uri.EscapeDataString(city);
                IList results = Json(Web().DownloadString(url))["results"] as IList;
                if (results == null || results.Count == 0)
                {
                    MessageBox.Show(L.T("Không tìm thấy thành phố \"", "City not found: \"") + city + "\".", "TangDock");
                    return;
                }
                IDictionary place = (IDictionary)results[0];
                config.City = (string)place["name"];
                config.Latitude = Convert.ToDouble(place["latitude"], CultureInfo.InvariantCulture);
                config.Longitude = Convert.ToDouble(place["longitude"], CultureInfo.InvariantCulture);
                weatherNext = DateTime.MinValue;
                weatherSky = "...";
                config.Save();
                RefreshFeatures();
            }
            catch (Exception ex)
            {
                MessageBox.Show(L.T("Không lấy được thời tiết:\n", "Could not get the weather:\n") + ex.Message, "TangDock");
            }
        }

        static Item Widget(string kind, string name, string path)
        {
            return new Item { Kind = kind, Name = name, Path = path };
        }

        static Item[] AllWidgets()
        {
            string system = IOPath.GetPathRoot(Environment.SystemDirectory);
            List<Item> list = new List<Item>();
            list.Add(Widget("start", "Start", null));
            list.Add(Widget("cpu", "CPU", null));
            list.Add(Widget("ram", "RAM", null));
            foreach (DriveInfo d in DriveInfo.GetDrives())
                if (d.DriveType == DriveType.Fixed)
                    list.Add(Widget("disk", L.T("Ổ ", "Drive ") + d.Name.TrimEnd('\\'), d.Name));
            list.Add(Widget("clock", L.T("Đồng hồ", "Clock"), null));
            list.Add(Widget("weather", L.T("Thời tiết", "Weather"), null));
            list.Add(Widget("netin", L.T("Mạng xuống", "Download"), null));
            list.Add(Widget("netout", L.T("Mạng lên", "Upload"), null));
            list.Add(Widget("recycle", L.T("Thùng rác", "Recycle"), null));
            list.Add(Widget("tray", L.T("Khay hệ thống ẩn", "Hidden tray"), null));
            list.Add(Widget("volume", L.T("Âm lượng", "Volume"), null));
            if ((System.Windows.Forms.SystemInformation.PowerStatus.BatteryChargeStatus & System.Windows.Forms.BatteryChargeStatus.NoSystemBattery) == 0)
                list.Add(Widget("battery", L.T("Pin", "Battery"), null));
            return list.ToArray();
        }

        // Once only: put the widgets on a new top tier so existing tiers stay as they were.
        void AddWidgetsOnce()
        {
            if (config.WidgetsAdded) return;
            string system = IOPath.GetPathRoot(Environment.SystemDirectory);
            List<Item> tier = new List<Item>();
            foreach (Item w in AllWidgets())
                if (w.Kind != "netin" && w.Kind != "netout" && w.Kind != "recycle" && w.Kind != "tray" && w.Kind != "volume" && w.Kind != "battery" && (w.Kind != "disk" || w.Path.Equals(system, StringComparison.OrdinalIgnoreCase)))
                    tier.Add(w);
            config.Tiers.Insert(0, tier);
            config.WidgetsAdded = true;
        }
    }
}
