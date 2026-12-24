// The dock window: tiers, icons, drag and drop, menus.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Microsoft.Win32;
using IOPath = System.IO.Path;

namespace TangDock
{
    public partial class DockWindow : Window
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string DragFormat = "TangDock.Item";

        Config config;
        readonly Border panel = new Border();
        readonly StackPanel rows = new StackPanel();
        readonly bool headless;
        Point dragStart;
        Item pressed;
        bool menuOpen;

        public DockWindow(Config c, bool snapshot)
        {
            config = c;
            headless = snapshot;
            Title = "TangDock";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            SizeToContent = SizeToContent.WidthAndHeight;
            WindowStartupLocation = WindowStartupLocation.Manual;

            panel.CornerRadius = new CornerRadius(16);
            panel.BorderBrush = new SolidColorBrush(Color.FromArgb(90, 255, 255, 255));
            panel.BorderThickness = new Thickness(1);
            panel.Padding = new Thickness(8, 6, 8, 6);
            panel.Child = rows;
            panel.AllowDrop = true;
            Grid root = new Grid();
            root.Children.Add(panel);
            root.Children.Add(ripples);
            Content = root;

            panel.MouseLeftButtonDown += delegate
            {
                if (pressed != null || config.LockPosition || config.DockEdge != 0) return;
                DragMove();
                RememberPosition();
            };
            panel.DragOver += OnDragOver;
            panel.Drop += delegate(object s, DragEventArgs e) { HandleDrop(e, config.Tiers.Count - 1, -1); };
            panel.MouseMove += delegate(object s, MouseEventArgs e) { Magnify(e); };
            panel.MouseLeave += delegate { ResetScale(); };
            panel.ContextMenu = BuildMenu(-1, null);

            L.En = config.Language == "en";
            AddWidgetsOnce();
            running = Windows.Scan();
            Rebuild();
            StartFeatures();
            SizeChanged += delegate { Place(); };
            Loaded += delegate { Place(); };
            StartBehavior();
        }

        void Place()
        {
            Rect area = SystemParameters.WorkArea;
            if (config.CenterX == 0 && config.Bottom == 0)
            {
                config.CenterX = area.Left + area.Width / 2;
                config.Bottom = area.Bottom;
            }
            double left = config.CenterX - ActualWidth / 2;
            double top = config.Bottom - ActualHeight;
            if (config.DockEdge != 0)
            {
                left = area.Left + (area.Width - ActualWidth) / 2;
                top = config.DockEdge == 1 ? area.Bottom - ActualHeight : area.Top;
            }
            // Keep the dock reachable after a screen or resolution change.
            double vl = SystemParameters.VirtualScreenLeft, vt = SystemParameters.VirtualScreenTop;
            Left = Math.Max(vl, Math.Min(left, vl + SystemParameters.VirtualScreenWidth - ActualWidth));
            Top = Math.Max(vt, Math.Min(top, vt + SystemParameters.VirtualScreenHeight - ActualHeight));
        }

        void RememberPosition()
        {
            config.CenterX = Left + ActualWidth / 2;
            config.Bottom = Top + ActualHeight;
            config.Save();
        }

        void ApplyLook()
        {
            Color back = Theme.Parse(config.BackColor, Color.FromRgb(30, 30, 34));
            back.A = (byte)Math.Max(1, Math.Min(255, config.BackOpacity * 255 / 100));
            panel.Background = new SolidColorBrush(back);
            if (!String.IsNullOrEmpty(config.BackColor2))
            {
                Color low = Theme.Parse(config.BackColor2, back);
                low.A = back.A;
                panel.Background = new LinearGradientBrush(back, low, 90);
            }
            panel.CornerRadius = new CornerRadius(config.Corner);
            panel.BorderBrush = new SolidColorBrush(Theme.Parse(config.BorderColor, Color.FromArgb(90, 255, 255, 255)));
            // Room around the panel so magnified icons are not clipped.
            double room = config.Magnify ? config.IconSize * config.Zoom / 100.0 + 8 : 8;
            panel.Margin = new Thickness(room, config.DockEdge == 2 ? 2 : room + 4, room, config.DockEdge == 1 ? 2 : 8);
        }

        void Rebuild()
        {
            L.En = config.Language == "en";
            CloseSub();
            subCells.Clear();
            ripples.Children.Clear();
            ApplyLook();
            rows.Children.Clear();
            watched.Clear();
            widgetUpdates.Clear();
            indicators.Clear();
            for (int t = 0; t < config.Tiers.Count; t++)
            {
                StackPanel row = NewRow();
                foreach (Item item in config.Tiers[t])
                    row.Children.Add(BuildCell(t, item));
                if (config.Tiers[t].Count == 0)
                {
                    TextBlock hint = new TextBlock();
                    hint.Text = L.T("Kéo file hoặc shortcut vào đây", "Drag files or shortcuts here");
                    hint.Foreground = new SolidColorBrush(Color.FromArgb(150, 255, 255, 255));
                    hint.Margin = new Thickness(16, config.IconSize / 3.0, 16, config.IconSize / 3.0);
                    row.Children.Add(hint);
                }
                AddBand(row, t);
            }
            if (config.RunningTier) AddRunningTier();
        }

        static StackPanel NewRow()
        {
            return new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        }

        // tier is -1 for the generated "running applications" row, which accepts no drops.
        void AddBand(StackPanel row, int tier)
        {
            Border band = new Border();
            band.Child = row;
            band.Background = Brushes.Transparent;
            band.MinWidth = 220;
            if (rows.Children.Count > 0)
            {
                band.BorderThickness = new Thickness(0, 1, 0, 0);
                band.BorderBrush = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255));
            }
            if (tier >= 0)
            {
                band.AllowDrop = true;
                band.DragOver += OnDragOver;
                band.Drop += delegate(object s, DragEventArgs e) { HandleDrop(e, tier, -1); };
            }
            band.ContextMenu = BuildMenu(tier, null);
            rows.Children.Add(band);
        }

        FrameworkElement BuildCell(int tier, Item item)
        {
            int size = config.IconSize;
            bool widget = item.Kind != null && item.Kind != "task" && item.Kind != "sub";
            ImageSource source = widget ? null : ShellIcon.Get(String.IsNullOrEmpty(item.Icon) ? item.Path : item.Icon);

            FrameworkElement face;
            if (widget)
            {
                face = BuildWidget(item);
            }
            else if (item.Kind == "sub" && String.IsNullOrEmpty(item.Icon))
            {
                face = SubTile(item);
            }
            else if (source != null)
            {
                Image img = new Image { Source = source };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                face = img;
            }
            else
            {
                // Missing target: show a placeholder so it can still be removed.
                face = new TextBlock { Text = "?", FontSize = size * 0.6, Foreground = Brushes.White, TextAlignment = TextAlignment.Center };
            }
            FrameworkElement picture = face;
            face.Width = size;
            face.Height = size;
            face.RenderTransform = new TranslateTransform();
            if (config.Shadows)
                face.Effect = new DropShadowEffect { BlurRadius = 8, ShadowDepth = 3, Opacity = 0.6 };

            StackPanel cell = new StackPanel();
            Grid holder = new Grid { Width = size, Height = size, HorizontalAlignment = HorizontalAlignment.Center };
            holder.Children.Add(face);
            cell.Children.Add(holder);
            if (config.Labels == 0)
            {
                // At most two lines, so every cell in a row has the same height.
                TextBlock label = new TextBlock();
                label.Text = L.Name(item);
                label.Width = Math.Max(size + 16, 64);
                label.Height = 30;
                label.FontSize = 11;
                label.LineHeight = 14;
                label.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
                label.Foreground = Brushes.White;
                label.TextAlignment = TextAlignment.Center;
                label.TextWrapping = TextWrapping.Wrap;
                label.TextTrimming = TextTrimming.CharacterEllipsis;
                label.Margin = new Thickness(0, 2, 0, 0);
                cell.Children.Add(label);
            }
            else if (config.Reflection > 0)
            {
                double part = config.Reflection * 0.0056;
                Rectangle mirror = new Rectangle { Width = size, Height = size * part };
                VisualBrush vb = new VisualBrush(face);
                vb.ViewboxUnits = BrushMappingMode.RelativeToBoundingBox;
                vb.Viewbox = new Rect(0, 1 - part, 1, part);
                vb.RelativeTransform = new ScaleTransform(1, -1, 0.5, 0.5);
                mirror.Fill = vb;
                mirror.OpacityMask = new LinearGradientBrush(Color.FromArgb(110, 0, 0, 0), Color.FromArgb(0, 0, 0, 0), 90);
                cell.Children.Add(mirror);
            }

            // Every cell keeps room for the "running" dot so the rows stay aligned.
            Ellipse dot = new Ellipse { Width = 5, Height = 5, Fill = new SolidColorBrush(Theme.Parse(config.AccentColor, Colors.DeepSkyBlue)), HorizontalAlignment = HorizontalAlignment.Center, Visibility = Visibility.Hidden };
            cell.Children.Add(dot);
            string exe = item.Kind == null ? Windows.ExecutableOf(item) : null;
            if (exe != null)
            {
                indicators.Add(new Indicator { Exe = exe, Dot = dot });
                if (config.ShowIndicator && running.ContainsKey(exe)) dot.Visibility = Visibility.Visible;
            }
            if (item.Kind == "task" && config.ShowIndicator) dot.Visibility = Visibility.Visible;

            cell.Margin = new Thickness(config.Spacing, 4, config.Spacing, 2);
            cell.Background = Brushes.Transparent;
            cell.Cursor = Cursors.Hand;
            if (config.ShowTooltips || config.Labels == 1) cell.ToolTip = L.Name(item);
            if (item.Kind == null) WatchFile(item, cell, holder, picture);
            cell.RenderTransformOrigin = new Point(0.5, config.DockEdge == 2 ? 0.2 : 0.8);
            cell.RenderTransform = new ScaleTransform(1, 1);
            cell.ContextMenu = BuildMenu(tier, item);
            WireMouse(cell, face, tier, item);
            if (item.Kind == "sub") subCells[item] = cell;
            cell.MouseEnter += delegate { Sound.Hover(config); };
            return cell;
        }

        void WireMouse(StackPanel cell, FrameworkElement face, int tier, Item item)
        {
            bool armed = false;
            cell.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                pressed = item;
                armed = !config.DoubleClick || e.ClickCount == 2;
                dragStart = e.GetPosition(this);
                e.Handled = true;
            };
            cell.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                bool click = pressed == item && armed;
                pressed = null;
                if (!click) return;
                Sound.Click(config);
                Ripple(cell);
                if (item.Kind == "sub") { ToggleSub(item); return; }
                CloseSub();
                if (config.LaunchBounce && config.Animations) Bounce(face);
                if (config.FolderMenu && item.Kind == null && Directory.Exists(item.Path)) OpenFolderMenu(cell, item);
                else Open(item);
            };
            if (tier < 0) return;

            cell.MouseMove += delegate(object s, MouseEventArgs e)
            {
                if (pressed != item || config.LockIcons) return;
                if (e.LeftButton != MouseButtonState.Pressed) { pressed = null; return; }
                Vector d = e.GetPosition(this) - dragStart;
                if (Math.Abs(d.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(d.Y) < SystemParameters.MinimumVerticalDragDistance) return;
                pressed = null;
                DragDrop.DoDragDrop(cell, new DataObject(DragFormat, item), DragDropEffects.Move);
            };
            cell.AllowDrop = true;
            cell.DragOver += OnDragOver;
            cell.Drop += delegate(object s, DragEventArgs e)
            {
                double x = e.GetPosition(cell).X / cell.ActualWidth;
                // The middle of a sub-dock icon puts things inside it, the sides place them next to it.
                if (item.Kind == "sub" && x > 0.2 && x < 0.8) { AddToSub(item, e); return; }
                int index = config.Tiers[tier].IndexOf(item);
                if (x > 0.5) index++;
                HandleDrop(e, tier, index);
            };
        }

        void Bounce(FrameworkElement face)
        {
            DoubleAnimation jump = new DoubleAnimation(0, -config.IconSize * 0.35, TimeSpan.FromMilliseconds(170));
            jump.AutoReverse = true;
            jump.RepeatBehavior = new RepeatBehavior(2);
            jump.EasingFunction = new QuadraticEase();
            jump.FillBehavior = FillBehavior.Stop;
            face.RenderTransform.BeginAnimation(TranslateTransform.YProperty, jump);
        }

        void OpenFolderMenu(FrameworkElement cell, Item item)
        {
            ContextMenu menu = new ContextMenu { PlacementTarget = cell };
            Entry(menu.Items, L.T("Mở thư mục", "Open folder"), delegate { Launch(item); });
            menu.Items.Add(new Separator());
            try
            {
                int shown = 0;
                foreach (string entry in Directory.GetFileSystemEntries(item.Path))
                {
                    if ((File.GetAttributes(entry) & FileAttributes.Hidden) != 0) continue;
                    if (shown++ == 30) { menu.Items.Add(new MenuItem { Header = "...", IsEnabled = false }); break; }
                    Item child = NewItem(entry);
                    // Underscores would otherwise be treated as access keys.
                    MenuItem m = Entry(menu.Items, IOPath.GetFileName(entry).Replace("_", "__"), delegate { Launch(child); });
                    ImageSource icon = ShellIcon.Get(entry);
                    if (icon != null) m.Icon = new Image { Source = icon, Width = 16, Height = 16 };
                }
            }
            catch (Exception ex)
            {
                menu.Items.Add(new MenuItem { Header = ex.Message, IsEnabled = false });
            }
            menu.Opened += delegate { menuOpen = true; };
            menu.Closed += delegate { menuOpen = false; };
            menu.IsOpen = true;
        }

        void Magnify(MouseEventArgs e)
        {
            if (!config.Magnify) return;
            double reach = config.IconSize * 1.8;
            foreach (Border band in rows.Children)
            {
                StackPanel row = (StackPanel)band.Child;
                double y = e.GetPosition(row).Y;
                bool active = y >= 0 && y <= row.ActualHeight;
                foreach (UIElement child in row.Children)
                {
                    StackPanel cell = child as StackPanel;
                    if (cell == null) continue;
                    Point center = cell.TranslatePoint(new Point(cell.ActualWidth / 2, 0), row);
                    double d = Math.Abs(e.GetPosition(row).X - center.X);
                    double k = active ? 1 + config.Zoom / 100.0 * Math.Max(0, 1 - d / reach) : 1;
                    ScaleTransform st = (ScaleTransform)cell.RenderTransform;
                    st.ScaleX = k;
                    st.ScaleY = k;
                    Panel.SetZIndex(cell, (int)(k * 100));
                }
            }
        }

        void ResetScale()
        {
            foreach (Border band in rows.Children)
                foreach (UIElement child in ((StackPanel)band.Child).Children)
                {
                    ScaleTransform st = child.RenderTransform as ScaleTransform;
                    if (st == null) continue;
                    st.ScaleX = 1;
                    st.ScaleY = 1;
                }
        }

        void OnDragOver(object sender, DragEventArgs e)
        {
            if (config.LockIcons) e.Effects = DragDropEffects.None;
            else if (e.Data.GetDataPresent(DragFormat)) e.Effects = DragDropEffects.Move;
            else if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effects = DragDropEffects.Copy | DragDropEffects.Link;
            else e.Effects = DragDropEffects.None;
            e.Handled = true;
        }

        void HandleDrop(DragEventArgs e, int tier, int index)
        {
            e.Handled = true;
            if (config.LockIcons) return;
            List<Item> target = config.Tiers[tier];
            if (index < 0 || index > target.Count) index = target.Count;

            Item moving = e.Data.GetData(DragFormat) as Item;
            if (moving != null)
            {
                foreach (List<Item> list in config.Tiers)
                {
                    int old = list.IndexOf(moving);
                    if (old < 0) continue;
                    list.RemoveAt(old);
                    if (list == target && old < index) index--;
                    break;
                }
                target.Insert(index, moving);
            }
            else
            {
                string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files == null) return;
                foreach (string f in files)
                    target.Insert(index++, NewItem(f));
            }
            Changed();
        }

        static Item NewItem(string path)
        {
            string name = IOPath.GetFileNameWithoutExtension(path);
            if (String.IsNullOrEmpty(name) || Directory.Exists(path))
                name = IOPath.GetFileName(path.TrimEnd('\\'));
            if (String.IsNullOrEmpty(name)) name = path;
            Item item = new Item { Name = name, Path = path };
            // The shortcut may be deleted later (a tidied Desktop); its target stays.
            Shortcut.Resolve(item);
            return item;
        }

        void Changed()
        {
            // Deferred: the element that raised the event is about to be replaced.
            Dispatcher.BeginInvoke(new Action(delegate
            {
                config.Save();
                Rebuild();
            }));
        }

        void Open(Item item)
        {
            if (item.Kind == "task") { ActivateTask(item); return; }
            if (item.Kind == "sub") { ToggleSub(item); return; }
            if (item.Kind != null) { ActivateWidget(item); return; }
            string exe = Windows.ExecutableOf(item);
            IntPtr window;
            if (config.SwitchToRunning && exe != null && (Keyboard.Modifiers & ModifierKeys.Shift) == 0 && Windows.Scan().TryGetValue(exe, out window))
                Windows.Activate(window);
            else
                Launch(item);
        }

        static void Run(string file, string arguments)
        {
            try { Process.Start(file, arguments); }
            catch (Exception ex) { MessageBox.Show(L.T("Không mở được ", "Could not open ") + file + ":\n" + ex.Message, "TangDock"); }
        }

        static void Launch(Item item)
        {
            try
            {
                if (Missing(item.Path))
                {
                    MessageBox.Show(L.T("Không mở được ", "Could not open ") + item.Name + L.T(" vì file sau không còn nữa:\n", " because this file no longer exists:\n") + item.Path +
                        L.T("\n\nCó thể nó đã bị xóa, đổi tên hoặc chuyển chỗ. Hãy xem trong Thùng rác.", "\n\nIt may have been deleted, renamed or moved. Check the Recycle Bin."), "TangDock");
                    return;
                }
                ProcessStartInfo psi = new ProcessStartInfo();
                if (item.Path.StartsWith("::"))
                {
                    psi.FileName = "explorer.exe";
                    psi.Arguments = "shell:" + item.Path;
                }
                else
                {
                    psi.FileName = item.Path;
                    psi.Arguments = item.Args ?? "";
                    if (File.Exists(item.Path)) psi.WorkingDirectory = IOPath.GetDirectoryName(item.Path);
                }
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                MessageBox.Show(L.T("Không mở được ", "Could not open ") + item.Name + ":\n" + ex.Message, "TangDock");
            }
        }

        ContextMenu BuildMenu(int tier, Item item)
        {
            ContextMenu menu = new ContextMenu();
            menu.Opened += delegate { menuOpen = true; FillMenu(menu, tier, item); };
            menu.Closed += delegate { menuOpen = false; };
            menu.Items.Add(new MenuItem());
            return menu;
        }

        void FillMenu(ContextMenu menu, int tier, Item item)
        {
            menu.Items.Clear();
            int target = tier >= 0 ? tier : config.Tiers.Count - 1;
            if (item != null && item.Kind == "task")
            {
                Entry(menu.Items, L.T("Chuyển tới", "Switch to"), delegate { ActivateTask(item); });
                Entry(menu.Items, L.T("Ghim vào dock", "Pin to dock"), delegate
                {
                    config.Tiers[target].Add(new Item { Name = item.Name, Path = item.Path });
                    Changed();
                });
                menu.Items.Add(new Separator());
            }
            else if (item != null)
            {
                Entry(menu.Items, L.T("Mở", "Open"), delegate { Open(item); });
                if (item.Kind == null) Entry(menu.Items, L.T("Mở cửa sổ mới", "Open new window"), delegate { Launch(item); });
                if (item.Kind == "recycle") Entry(menu.Items, L.T("Làm trống Thùng rác", "Empty Recycle Bin"), delegate { EmptyRecycleBin(); });
                Entry(menu.Items, L.T("Đổi tên...", "Rename..."), delegate
                {
                    string name = Prompt(L.T("Tên mới", "New name"), item.Name);
                    if (name != null) { item.Name = name; Changed(); }
                });
                if (item.Kind == null || item.Kind == "sub") Entry(menu.Items, L.T("Đổi icon...", "Change icon..."), delegate
                {
                    OpenFileDialog d = new OpenFileDialog();
                    d.Filter = L.T("Icon / ảnh|*.ico;*.png;*.jpg;*.exe;*.lnk|Tất cả|*.*", "Icons / images|*.ico;*.png;*.jpg;*.exe;*.lnk|All files|*.*");
                    d.DereferenceLinks = false;
                    if (d.ShowDialog() == true) { item.Icon = d.FileName; Changed(); }
                });
                Entry(menu.Items, L.T("Xóa khỏi dock", "Remove from dock"), delegate
                {
                    int inside = item.Items == null ? 0 : item.Items.Count;
                    if (inside > 0 && MessageBox.Show(L.T("Xóa sub-dock này cùng ", "Remove this sub-dock and the ") + inside + L.T(" icon bên trong?", " icon(s) inside it?"), "TangDock", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
                    Remove(tier, item);
                });
                menu.Items.Add(new Separator());
            }

            Entry(menu.Items, L.T("Thêm file / ứng dụng...", "Add file / application..."), delegate
            {
                OpenFileDialog d = new OpenFileDialog();
                d.Multiselect = true;
                d.DereferenceLinks = false;
                if (d.ShowDialog() != true) return;
                foreach (string f in d.FileNames) config.Tiers[target].Add(NewItem(f));
                Changed();
            });
            Entry(menu.Items, L.T("Thêm thư mục...", "Add folder..."), delegate
            {
                using (System.Windows.Forms.FolderBrowserDialog d = new System.Windows.Forms.FolderBrowserDialog())
                {
                    if (d.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
                    config.Tiers[target].Add(NewItem(d.SelectedPath));
                    Changed();
                }
            });
            MenuItem widgets = new MenuItem { Header = L.T("Thêm tiện ích", "Add widget") };
            foreach (Item w in AllWidgets())
            {
                Item added = w;
                Entry(widgets.Items, added.Name, delegate { config.Tiers[target].Add(added); Changed(); });
            }
            menu.Items.Add(widgets);
            Entry(menu.Items, L.T("Thêm sub-dock...", "Add sub-dock..."), delegate
            {
                string name = Prompt(L.T("Tên sub-dock", "Sub-dock name"), L.T("Nhóm mới", "New group"));
                if (name == null) return;
                config.Tiers[target].Add(new Item { Kind = "sub", Name = name, Items = new List<Item>() });
                Changed();
            });
            Entry(menu.Items, L.T("Thêm tầng phía trên", "Add tier above"), delegate
            {
                config.Tiers.Insert(Math.Max(tier, 0), new List<Item>());
                Changed();
            });
            Entry(menu.Items, L.T("Thêm tầng phía dưới", "Add tier below"), delegate
            {
                config.Tiers.Insert(target + 1, new List<Item>());
                Changed();
            });
            if (tier >= 0 && config.Tiers.Count > 1)
                Entry(menu.Items, L.T("Xóa tầng này", "Remove this tier"), delegate
                {
                    int n = config.Tiers[tier].Count;
                    if (n > 0 && MessageBox.Show(L.T("Xóa tầng này cùng ", "Remove this tier and the ") + n + L.T(" icon trên đó?", " icon(s) on it?"), "TangDock", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
                    config.Tiers.RemoveAt(tier);
                    Changed();
                });
            menu.Items.Add(new Separator());
            DockEntries(menu.Items);
            menu.Items.Add(new Separator());
            Entry(menu.Items, L.T("Cài đặt...", "Settings..."), delegate { ShowSettings(); });
            Entry(menu.Items, L.T("Thoát", "Quit"), delegate { Close(); });
        }

        void Remove(int tier, Item item)
        {
            FrameworkElement cell = null;
            int index = config.Tiers[tier].IndexOf(item);
            if (index < 0) return;
            if (tier < rows.Children.Count)
                cell = ((StackPanel)((Border)rows.Children[tier]).Child).Children[index] as FrameworkElement;
            Action remove = delegate
            {
                config.Tiers[tier].Remove(item);
                Changed();
            };
            if (cell == null || !config.DeleteFade || !config.Animations) { remove(); return; }
            DoubleAnimation fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(220));
            fade.Completed += delegate { remove(); };
            cell.BeginAnimation(OpacityProperty, fade);
        }

        static MenuItem Entry(ItemCollection items, string header, Action action)
        {
            MenuItem m = new MenuItem { Header = header };
            m.Click += delegate(object s, RoutedEventArgs e) { e.Handled = true; action(); };
            items.Add(m);
            return m;
        }

        internal static bool IsStartup()
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey))
                return k != null && k.GetValue("TangDock") != null;
        }

        internal static void SetStartup(bool on)
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (on) k.SetValue("TangDock", "\"" + Process.GetCurrentProcess().MainModule.FileName + "\"");
                else k.DeleteValue("TangDock", false);
            }
        }

        string Prompt(string title, string value)
        {
            Window w = new Window { Title = title, Width = 320, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterScreen, ResizeMode = ResizeMode.NoResize, Topmost = true };
            TextBox box = new TextBox { Text = value, Margin = new Thickness(12) };
            Button ok = new Button { Content = "OK", IsDefault = true, Width = 80, Margin = new Thickness(12, 0, 12, 12), HorizontalAlignment = HorizontalAlignment.Right };
            ok.Click += delegate { w.DialogResult = true; };
            StackPanel p = new StackPanel();
            p.Children.Add(box);
            p.Children.Add(ok);
            w.Content = p;
            w.Loaded += delegate { box.Focus(); box.SelectAll(); };
            return w.ShowDialog() == true && box.Text.Trim().Length > 0 ? box.Text.Trim() : null;
        }
    }

    public static class Program
    {
        // Renders an element to a PNG (used to check the layout without screen capture).
        static void Snapshot(FrameworkElement element, string file)
        {
            element.UpdateLayout();
            RenderTargetBitmap bmp = new RenderTargetBitmap((int)Math.Ceiling(element.ActualWidth), (int)Math.Ceiling(element.ActualHeight), 96, 96, PixelFormats.Pbgra32);
            bmp.Render(element);
            PngBitmapEncoder enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using (FileStream fs = File.Create(file)) enc.Save(fs);
        }

        [STAThread]
        public static void Main(string[] args)
        {
            // --snapshot <png>            renders the dock and exits
            // --snapshot-settings <png> N renders tab N of the settings window and exits
            bool snapshot = args.Length >= 2 && args[0].StartsWith("--snapshot");
            // --dock N                    runs the extra dock stored in dockN.json
            if (args.Length == 2 && args[0] == "--dock" && !int.TryParse(args[1], out Config.Number)) return;
            // A removed dock must not come back empty.
            if (Config.Number != 0 && !File.Exists(Config.FilePath)) return;
            bool first;
            using (Mutex mutex = new Mutex(true, "TangDock.SingleInstance" + (Config.Number == 0 ? "" : "." + Config.Number), out first))
            {
                if (!first && !snapshot) return;
                Application app = new Application();
                app.ShutdownMode = ShutdownMode.OnMainWindowClose;
                DockWindow w = new DockWindow(Config.Load(), snapshot);
                if (snapshot)
                {
                    w.ContentRendered += delegate
                    {
                        if (args[0] == "--snapshot-settings")
                        {
                            Window s = w.CreateSettings(args.Length > 2 ? int.Parse(args[2]) : 0);
                            s.ContentRendered += delegate
                            {
                                Snapshot((FrameworkElement)s.Content, args[1]);
                                w.Close();
                            };
                            s.Show();
                        }
                        else
                        {
                            Snapshot(w, args[1]);
                            w.Close();
                        }
                    };
                }
                else w.StartExtraDocks();
                app.Run(w);
            }
        }
    }
}
