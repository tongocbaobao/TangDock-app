// Settings window. Every change is applied to the dock immediately.
using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;

namespace TangDock
{
    public partial class DockWindow
    {
        Window settings;
        DispatcherTimer applyTimer;

        void ShowSettings()
        {
            if (settings != null) { settings.Activate(); return; }
            CreateSettings(0).Show();
        }

        // Sliders report many values while dragging, so apply shortly after the last one.
        void QueueApply()
        {
            if (applyTimer == null)
            {
                applyTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
                applyTimer.Tick += delegate { applyTimer.Stop(); Apply(); };
            }
            applyTimer.Stop();
            applyTimer.Start();
        }

        void Apply()
        {
            config.Save();
            if (!raised) Topmost = config.Topmost;
            running = Windows.Scan();
            Rebuild();
            Place();
            ApplyShell();
        }

        internal Window CreateSettings(int tab)
        {
            Window w = new Window { Title = L.T("TangDock - Cài đặt", "TangDock - Settings"), Width = 520, Height = 520, WindowStartupLocation = WindowStartupLocation.CenterScreen, ResizeMode = ResizeMode.CanMinimize };
            TabControl tabs = new TabControl { Margin = new Thickness(8) };

            StackPanel look = Page(tabs, L.T("Giao diện", "Appearance"));
            string[] themes = Array.ConvertAll(Theme.All, delegate(Theme t) { return t.Name; });
            string[] themeLabels = L.En ? new[] { "Default", "Black glass", "Ocean", "Sunset", "Forest", "Neon", "Flat square" } : themes;
            Choice(look, L.T("Theme (đổi màu nền, viền, góc bo)", "Theme (background, border, corners)"), themeLabels, Array.IndexOf(themes, config.Theme), delegate(int v)
            {
                Theme.All[v].ApplyTo(config);
                Apply();
                // Reopen so the other controls show the theme's values.
                Dispatcher.BeginInvoke(new Action(delegate { w.Close(); ShowSettings(); }));
            });
            Slide(look, L.T("Cỡ icon", "Icon size"), 24, 96, config.IconSize, "px", delegate(int v) { config.IconSize = v; });
            Slide(look, L.T("Khoảng cách icon", "Icon spacing"), 0, 24, config.Spacing, "px", delegate(int v) { config.Spacing = v; });
            Choice(look, L.T("Tên icon", "Icon names"), new[] { L.T("Hiện dưới icon", "Below the icon"), L.T("Chỉ hiện khi rê chuột", "Only on mouse over"), L.T("Không hiện", "Hidden") }, config.Labels, delegate(int v) { config.Labels = v; });
            Slide(look, L.T("Phản chiếu (khi không hiện tên dưới icon)", "Reflection (when names are not below)"), 0, 100, config.Reflection, "%", delegate(int v) { config.Reflection = v; });
            Slide(look, L.T("Độ đậm của nền", "Background opacity"), 0, 100, config.BackOpacity, "%", delegate(int v) { config.BackOpacity = v; });
            string[] colorNames = { L.T("Xám đen", "Dark gray"), L.T("Đen", "Black"), L.T("Xanh đêm", "Night blue"), L.T("Tím than", "Deep purple"), L.T("Xanh rêu", "Moss green"), L.T("Trắng mờ", "Frosted white") };
            string[] colors = { "#1E1E22", "#000000", "#0F2440", "#2A1B3D", "#16302A", "#8A8A92" };
            Choice(look, L.T("Màu nền", "Background colour"), colorNames, Array.IndexOf(colors, config.BackColor), delegate(int v) { config.BackColor = colors[v]; config.BackColor2 = ""; });
            Check(look, L.T("Đổ bóng cho icon", "Icon shadows"), config.Shadows, delegate(bool v) { config.Shadows = v; });
            Check(look, L.T("Hiện chú thích khi rê chuột", "Show tooltips"), config.ShowTooltips, delegate(bool v) { config.ShowTooltips = v; });

            StackPanel place = Page(tabs, L.T("Vị trí", "Position"));
            Choice(place, L.T("Đặt dock ở", "Dock location"), new[] { L.T("Tự do (kéo nền để di chuyển)", "Free (drag the background)"), L.T("Giữa mép dưới màn hình", "Bottom centre of the screen"), L.T("Giữa mép trên màn hình", "Top centre of the screen") }, config.DockEdge, delegate(int v) { config.DockEdge = v; });
            Check(place, L.T("Khóa vị trí, không cho kéo dock", "Lock the position"), config.LockPosition, delegate(bool v) { config.LockPosition = v; });
            Choice(place, L.T("Thứ tự cửa sổ", "Window order"), new[] { L.T("Như các cửa sổ khác", "Like other windows"), L.T("Luôn nổi trên cùng", "Always on top") }, config.Topmost ? 1 : 0, delegate(int v) { config.Topmost = v == 1; raised = false; });
            Check(place, L.T("Vẫn hiện khi bấm Win+D (về Desktop)", "Stay visible on Win+D (show desktop)"), config.KeepOnShowDesktop, delegate(bool v) { config.KeepOnShowDesktop = v; });
            Press(place, L.T("Đưa về giữa đáy màn hình", "Move to bottom centre"), delegate { config.CenterX = 0; config.Bottom = 0; Apply(); });

            StackPanel act = Page(tabs, L.T("Hành vi", "Behaviour"));
            Check(act, L.T("Tự ẩn dock", "Auto-hide the dock"), config.AutoHide, delegate(bool v) { config.AutoHide = v; });
            Check(act, L.T("Chỉ tự ẩn khi cửa sổ đang dùng che dock", "Hide only when the active window covers it"), config.HideOnlyWhenCovered, delegate(bool v) { config.HideOnlyWhenCovered = v; });
            Slide(act, L.T("Chờ trước khi ẩn", "Delay before hiding"), 200, 5000, config.HideDelay, "ms", delegate(int v) { config.HideDelay = v; });
            Check(act, L.T("Gọi dock khi đẩy chuột vào mép màn hình", "Call the dock by pushing the screen edge"), config.EdgeBump, delegate(bool v) { config.EdgeBump = v; });
            Slide(act, L.T("Độ trễ ở mép màn hình", "Screen edge delay"), 0, 1500, config.BumpDelay, "ms", delegate(int v) { config.BumpDelay = v; });
            Check(act, L.T("Đưa dock lên trước khi rê chuột vào phần còn lộ ra", "Bring forward when hovering its visible part"), config.ForwardOnHover, delegate(bool v) { config.ForwardOnHover = v; });
            Slide(act, L.T("Độ trễ đưa lên trước", "Bring-forward delay"), 0, 2000, config.PopupDelay, "ms", delegate(int v) { config.PopupDelay = v; });
            string[] keys = (string[])Hotkeys.Clone();
            keys[0] = L.T("Không dùng", "None");
            Choice(act, L.T("Phím tắt gọi dock", "Hot key"), keys, Math.Max(0, Array.IndexOf(Hotkeys, config.Hotkey ?? "")), delegate(int v) { config.Hotkey = Hotkeys[v]; });

            StackPanel open = Page(tabs, L.T("Mở ứng dụng", "Launching"));
            Check(open, L.T("Bấm đúp để mở (thay vì bấm một lần)", "Double-click to open"), config.DoubleClick, delegate(bool v) { config.DoubleClick = v; });
            Check(open, L.T("Ứng dụng đang chạy thì chuyển tới, không mở thêm", "Switch to a running app instead of opening another"), config.SwitchToRunning, delegate(bool v) { config.SwitchToRunning = v; });
            Check(open, L.T("Hiện chấm báo ứng dụng đang chạy", "Show running indicator"), config.ShowIndicator, delegate(bool v) { config.ShowIndicator = v; });
            Check(open, L.T("Thêm một tầng cho các ứng dụng đang chạy", "Add a tier for running apps"), config.RunningTier, delegate(bool v) { config.RunningTier = v; });
            Check(open, L.T("Mở thư mục dạng menu", "Open folders as menus"), config.FolderMenu, delegate(bool v) { config.FolderMenu = v; });
            Check(open, L.T("Khóa icon, không cho kéo thả", "Lock icons (no drag and drop)"), config.LockIcons, delegate(bool v) { config.LockIcons = v; });

            StackPanel fx = Page(tabs, L.T("Hiệu ứng", "Effects"));
            Check(fx, L.T("Phóng to khi rê chuột", "Magnify on mouse over"), config.Magnify, delegate(bool v) { config.Magnify = v; });
            Slide(fx, L.T("Mức phóng to", "Magnification"), 10, 80, config.Zoom, "%", delegate(int v) { config.Zoom = v; });
            Check(fx, L.T("Icon nảy khi mở ứng dụng", "Bounce on launch"), config.LaunchBounce, delegate(bool v) { config.LaunchBounce = v; });
            Check(fx, L.T("Mờ dần khi xóa icon", "Fade when removing"), config.DeleteFade, delegate(bool v) { config.DeleteFade = v; });
            Check(fx, L.T("Bật hoạt ảnh", "Animations"), config.Animations, delegate(bool v) { config.Animations = v; });
            Check(fx, L.T("Gợn sóng nước khi bấm icon", "Water ripple on click"), config.WaterRipple, delegate(bool v) { config.WaterRipple = v; });
            Check(fx, L.T("Âm thanh khi bấm icon", "Click sound"), config.Sounds, delegate(bool v) { config.Sounds = v; Sound.Click(config); });
            Check(fx, L.T("Thêm âm thanh khi rê chuột qua icon", "Also play a sound on mouse over"), config.HoverSound, delegate(bool v) { config.HoverSound = v; });
            Slide(fx, L.T("Âm lượng của tiếng mặc định", "Default sound volume"), 10, 100, config.SoundVolume, "%", delegate(int v) { config.SoundVolume = v; });
            Press(fx, L.T("Chọn file .wav cho tiếng bấm...", "Choose a .wav for clicks..."), delegate
            {
                OpenFileDialog d = new OpenFileDialog { Filter = "WAV|*.wav" };
                if (d.ShowDialog() != true) return;
                config.ClickSound = d.FileName;
                config.Save();
                Sound.Click(config);
            });
            Press(fx, L.T("Dùng tiếng mặc định", "Use the default sound"), delegate { config.ClickSound = null; config.Save(); Sound.Click(config); });

            StackPanel general = Page(tabs, L.T("Chung", "General"));
            Choice(general, "Ngôn ngữ / Language", new[] { "Tiếng Việt", "English" }, config.Language == "en" ? 1 : 0, delegate(int v)
            {
                config.Language = v == 1 ? "en" : "vi";
                L.En = v == 1;
                weatherNext = DateTime.MinValue;
                Apply();
                Dispatcher.BeginInvoke(new Action(delegate { w.Close(); CreateSettings(5).Show(); }));
            });
            Check(general, L.T("Chạy cùng Windows", "Start with Windows"), IsStartup(), delegate(bool v) { SetStartup(v); });
            Check(general, L.T("Hiện icon ở khay hệ thống", "Show tray icon"), config.TrayIcon, delegate(bool v) { config.TrayIcon = v; });
            Press(general, L.T("Sao lưu cấu hình...", "Back up settings..."), delegate
            {
                SaveFileDialog d = new SaveFileDialog { FileName = "tangdock-" + DateTime.Now.ToString("yyyyMMdd") + ".json", Filter = "JSON|*.json" };
                if (d.ShowDialog() != true) return;
                config.Save();
                try { File.Copy(Config.FilePath, d.FileName, true); }
                catch (Exception ex) { MessageBox.Show(L.T("Không sao lưu được:\n", "Could not back up:\n") + ex.Message, "TangDock"); }
            });
            Press(general, L.T("Khôi phục từ file sao lưu...", "Restore from a backup..."), delegate
            {
                OpenFileDialog d = new OpenFileDialog { Filter = "JSON|*.json" };
                if (Directory.Exists(Config.BackupDir)) d.InitialDirectory = Config.BackupDir;
                if (d.ShowDialog() != true) return;
                try { config = Config.Read(d.FileName); }
                catch (Exception ex) { MessageBox.Show(L.T("Không khôi phục được:\n", "Could not restore:\n") + ex.Message, "TangDock"); return; }
                Apply();
                // Reopen so the controls show the restored values.
                w.Close();
                ShowSettings();
            });

            tabs.SelectedIndex = Math.Max(0, Math.Min(tab, tabs.Items.Count - 1));
            w.Content = new Border { Background = SystemColors.ControlBrush, Child = tabs };
            w.Closed += delegate { if (settings == w) settings = null; };
            settings = w;
            return w;
        }

        static StackPanel Page(TabControl tabs, string header)
        {
            StackPanel p = new StackPanel { Margin = new Thickness(12) };
            tabs.Items.Add(new TabItem { Header = header, Content = new ScrollViewer { Content = p, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } });
            return p;
        }

        void Check(Panel page, string text, bool value, Action<bool> set)
        {
            CheckBox box = new CheckBox { Content = text, IsChecked = value, Margin = new Thickness(0, 6, 0, 6) };
            box.Click += delegate { set(box.IsChecked == true); QueueApply(); };
            page.Children.Add(box);
        }

        void Slide(Panel page, string text, int min, int max, int value, string unit, Action<int> set)
        {
            TextBlock label = new TextBlock { Text = text + ": " + value + " " + unit, Margin = new Thickness(0, 6, 0, 2) };
            Slider slider = new Slider { Minimum = min, Maximum = max, Value = value, IsSnapToTickEnabled = true, TickFrequency = 1 };
            slider.ValueChanged += delegate
            {
                int v = (int)Math.Round(slider.Value);
                label.Text = text + ": " + v + " " + unit;
                set(v);
                QueueApply();
            };
            page.Children.Add(label);
            page.Children.Add(slider);
        }

        void Choice(Panel page, string text, string[] options, int selected, Action<int> set)
        {
            page.Children.Add(new TextBlock { Text = text, Margin = new Thickness(0, 6, 0, 2) });
            ComboBox box = new ComboBox { ItemsSource = options, SelectedIndex = selected };
            box.SelectionChanged += delegate { set(box.SelectedIndex); QueueApply(); };
            page.Children.Add(box);
        }

        static void Press(Panel page, string text, Action action)
        {
            Button b = new Button { Content = text, Margin = new Thickness(0, 10, 0, 0), Padding = new Thickness(12, 4, 12, 4), HorizontalAlignment = HorizontalAlignment.Left };
            b.Click += delegate { action(); };
            page.Children.Add(b);
        }
    }
}
