// Interface language: Vietnamese or English. Both texts sit next to each other at the call site.
using System;

namespace TangDock
{
    static class L
    {
        public static bool En;

        public static string T(string vi, string en)
        {
            return En ? en : vi;
        }

        // Widget names are saved in dock.json; show a default name in the current language,
        // but leave a name the user typed alone.
        static readonly string[,] WidgetNames =
        {
            { "clock", "Đồng hồ", "Clock" }, { "weather", "Thời tiết", "Weather" },
            { "netin", "Mạng xuống", "Download" }, { "netout", "Mạng lên", "Upload" },
            { "recycle", "Thùng rác", "Recycle Bin" }, { "tray", "Khay hệ thống ẩn", "Hidden tray" },
            { "volume", "Âm lượng", "Volume" }, { "battery", "Pin", "Battery" }
        };

        public static string Name(Item item)
        {
            if (item.Kind == "disk" && item.Path != null)
            {
                string drive = item.Path.TrimEnd('\\');
                if (item.Name == "Ổ " + drive || item.Name == "Drive " + drive) return T("Ổ ", "Drive ") + drive;
            }
            for (int i = 0; i < WidgetNames.GetLength(0); i++)
                if (item.Kind == WidgetNames[i, 0] && (item.Name == WidgetNames[i, 1] || item.Name == WidgetNames[i, 2]))
                    return T(WidgetNames[i, 1], WidgetNames[i, 2]);
            return item.Name;
        }
    }
}
