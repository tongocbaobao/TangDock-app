// Sub-dock: an icon that opens a small dock of its own above (or below) the main one.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace TangDock
{
    public partial class DockWindow
    {
        readonly Dictionary<Item, FrameworkElement> subCells = new Dictionary<Item, FrameworkElement>();
        Popup subPopup;
        Item subOwner;
        FrameworkElement subBody;
        DateTime subSeen;

        // The icon of a sub-dock: a tile showing the first four things inside.
        FrameworkElement SubTile(Item item)
        {
            UniformGrid grid = new UniformGrid { Rows = 2, Columns = 2, Margin = new Thickness(config.IconSize * 0.1) };
            if (item.Items != null)
                foreach (Item child in item.Items)
                {
                    if (grid.Children.Count == 4) break;
                    grid.Children.Add(new Image { Source = ShellIcon.Get(IconPath(child)), Margin = new Thickness(1) });
                }
            return new Border
            {
                CornerRadius = new CornerRadius(config.IconSize * 0.18),
                Background = new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)),
                Child = grid
            };
        }

        static string IconPath(Item item)
        {
            return String.IsNullOrEmpty(item.Icon) ? item.Path : item.Icon;
        }

        void ToggleSub(Item owner)
        {
            bool same = subOwner == owner;
            CloseSub();
            if (!same) OpenSub(owner);
        }

        void CloseSub()
        {
            if (subPopup != null) subPopup.IsOpen = false;
            subPopup = null;
            subOwner = null;
            subBody = null;
        }

        // Closes the sub-dock shortly after the pointer has left both it and the dock.
        void WatchSub(bool overDock, DateTime now)
        {
            if (subPopup == null) return;
            if (overDock || menuOpen || subBody.IsMouseOver) subSeen = now;
            else if ((now - subSeen).TotalMilliseconds > 900) CloseSub();
        }

        void OpenSub(Item owner)
        {
            FrameworkElement cell;
            if (!subCells.TryGetValue(owner, out cell)) return;
            if (owner.Items == null) owner.Items = new List<Item>();

            WrapPanel list = new WrapPanel { MaxWidth = 6 * (config.IconSize + 32) };
            foreach (Item child in owner.Items) list.Children.Add(SubCell(owner, child));
            if (owner.Items.Count == 0)
                list.Children.Add(new TextBlock { Text = L.T("Kéo file vào đây", "Drag files here"), Foreground = Brushes.White, Margin = new Thickness(20) });

            Color back = Theme.Parse(config.BackColor, Color.FromRgb(30, 30, 34));
            back.A = 240;
            Border body = new Border
            {
                Child = list,
                Padding = new Thickness(8),
                CornerRadius = new CornerRadius(Math.Min(config.Corner, 16)),
                Background = new SolidColorBrush(back),
                BorderThickness = new Thickness(1),
                BorderBrush = new SolidColorBrush(Theme.Parse(config.BorderColor, Colors.Gray)),
                AllowDrop = true
            };
            body.DragOver += OnDragOver;
            body.Drop += delegate(object s, DragEventArgs e) { AddToSub(owner, e); };
            ContextMenu menu = new ContextMenu();
            menu.Opened += delegate { menuOpen = true; };
            menu.Closed += delegate { menuOpen = false; };
            Entry(menu.Items, L.T("Thêm file / ứng dụng...", "Add file / application..."), delegate
            {
                OpenFileDialog d = new OpenFileDialog { Multiselect = true, DereferenceLinks = false };
                if (d.ShowDialog() != true) return;
                foreach (string f in d.FileNames) owner.Items.Add(NewItem(f));
                SubChanged(owner);
            });
            body.ContextMenu = menu;

            subPopup = new Popup
            {
                PlacementTarget = cell,
                Placement = config.DockEdge == 2 ? PlacementMode.Bottom : PlacementMode.Top,
                AllowsTransparency = true,
                StaysOpen = true,
                Child = body
            };
            subOwner = owner;
            subBody = body;
            subSeen = DateTime.Now;
            subPopup.IsOpen = true;
        }

        FrameworkElement SubCell(Item owner, Item child)
        {
            int size = config.IconSize;
            ImageSource source = ShellIcon.Get(IconPath(child));
            FrameworkElement face = source != null
                ? (FrameworkElement)new Image { Source = source }
                : new TextBlock { Text = "?", FontSize = size * 0.6, Foreground = Brushes.White, TextAlignment = TextAlignment.Center };
            face.Width = size;
            face.Height = size;
            face.Opacity = Missing(child.Path) ? 0.35 : 1;

            StackPanel cell = new StackPanel { Margin = new Thickness(6), Width = size + 20, Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = child.Name };
            cell.Children.Add(face);
            cell.Children.Add(new TextBlock { Text = child.Name, FontSize = 11, Foreground = Brushes.White, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            cell.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                Sound.Click(config);
                CloseSub();
                Open(child);
            };

            ContextMenu menu = new ContextMenu();
            menu.Opened += delegate { menuOpen = true; };
            menu.Closed += delegate { menuOpen = false; };
            Entry(menu.Items, L.T("Mở", "Open"), delegate { CloseSub(); Open(child); });
            Entry(menu.Items, L.T("Đổi tên...", "Rename..."), delegate
            {
                string name = Prompt(L.T("Tên mới", "New name"), child.Name);
                if (name != null) { child.Name = name; SubChanged(owner); }
            });
            Entry(menu.Items, L.T("Đưa ra dock", "Move out to the dock"), delegate
            {
                foreach (List<Item> tier in config.Tiers)
                {
                    int at = tier.IndexOf(owner);
                    if (at < 0) continue;
                    owner.Items.Remove(child);
                    tier.Insert(at + 1, child);
                    Changed();
                    break;
                }
            });
            Entry(menu.Items, L.T("Xóa khỏi sub-dock", "Remove from sub-dock"), delegate { owner.Items.Remove(child); SubChanged(owner); });
            cell.ContextMenu = menu;
            return cell;
        }

        // A file from outside, or an icon dragged from the dock, dropped onto a sub-dock.
        void AddToSub(Item owner, DragEventArgs e)
        {
            e.Handled = true;
            if (config.LockIcons) return;
            if (owner.Items == null) owner.Items = new List<Item>();
            Item moving = e.Data.GetData(DragFormat) as Item;
            if (moving != null)
            {
                // Sub-docks are one level deep and widgets only work on the dock itself.
                if (moving.Kind != null) return;
                foreach (List<Item> tier in config.Tiers) tier.Remove(moving);
                owner.Items.Add(moving);
            }
            else
            {
                string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files == null) return;
                foreach (string f in files) owner.Items.Add(NewItem(f));
            }
            SubChanged(owner);
        }

        // Saves, rebuilds the dock and opens the same sub-dock again.
        void SubChanged(Item owner)
        {
            Changed();
            Dispatcher.BeginInvoke(new Action(delegate { OpenSub(owner); }));
        }
    }
}
