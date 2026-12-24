// Several independent docks: each is its own process with its own dockN.json.
// The main dock (dock.json) starts the others.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using IOPath = System.IO.Path;

namespace TangDock
{
    public partial class DockWindow
    {
        // Signalled by "quit all docks"; disappears once the last dock has closed.
        readonly EventWaitHandle quitAll = new EventWaitHandle(false, EventResetMode.ManualReset, "TangDock.QuitAll");

        static List<int> ExtraDocks()
        {
            List<int> list = new List<int>();
            foreach (string file in Directory.GetFiles(AppDomain.CurrentDomain.BaseDirectory, "dock*.json"))
            {
                Match m = Regex.Match(IOPath.GetFileName(file), @"^dock(\d+)\.json$");
                int n;
                if (m.Success && int.TryParse(m.Groups[1].Value, out n)) list.Add(n);
            }
            list.Sort();
            return list;
        }

        static void StartDock(int number)
        {
            try { Process.Start(Process.GetCurrentProcess().MainModule.FileName, "--dock " + number); }
            catch (Exception ex) { MessageBox.Show(L.T("Không mở được dock ", "Could not start dock ") + number + ":\n" + ex.Message, "TangDock"); }
        }

        internal void StartExtraDocks()
        {
            if (Config.Number != 0) return;
            foreach (int n in ExtraDocks()) StartDock(n);
        }

        void NewDock()
        {
            List<int> used = ExtraDocks();
            int number = 2;
            while (used.Contains(number)) number++;

            // Same look as this dock, empty, a little higher so both can be seen.
            Config c = Config.Read(Config.FilePath);
            c.Tiers = new List<List<Item>>();
            c.Tiers.Add(new List<Item>());
            c.WidgetsAdded = true;
            c.TrayIcon = false;
            c.Hotkey = "";
            c.RunningTier = false;
            c.DockEdge = 0;
            c.CenterX = config.CenterX;
            c.Bottom = Math.Max(200, config.Bottom - ActualHeight);
            try { c.SaveTo(Config.PathOf(number)); }
            catch (Exception ex) { MessageBox.Show(L.T("Không tạo được dock mới:\n", "Could not create the new dock:\n") + ex.Message, "TangDock"); return; }
            StartDock(number);
        }

        // The file is renamed, not deleted, so the icons can be brought back.
        void RemoveThisDock()
        {
            if (MessageBox.Show(L.T("Bỏ dock này? File cấu hình của nó được đổi tên để có thể lấy lại.", "Remove this dock? Its settings file is renamed so you can get it back."), "TangDock", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            try { File.Move(Config.FilePath, IOPath.Combine(AppDomain.CurrentDomain.BaseDirectory, "dock" + Config.Number + ".removed-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".json")); }
            catch (Exception ex) { MessageBox.Show(L.T("Không bỏ được dock:\n", "Could not remove the dock:\n") + ex.Message, "TangDock"); return; }
            Close();
        }

        void DockEntries(System.Windows.Controls.ItemCollection items)
        {
            Entry(items, L.T("Tạo dock mới (riêng)", "New separate dock"), delegate { config.Save(); NewDock(); });
            if (Config.Number != 0) Entry(items, L.T("Bỏ dock này...", "Remove this dock..."), delegate { RemoveThisDock(); });
            if (ExtraDocks().Count > 0) Entry(items, L.T("Thoát tất cả dock", "Quit all docks"), delegate { quitAll.Set(); Close(); });
        }
    }
}
