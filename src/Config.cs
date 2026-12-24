// Settings file (dock.json) and shell icon loading.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using IOPath = System.IO.Path;

namespace TangDock
{
    public class Item
    {
        public string Name { get; set; }
        public string Path { get; set; }
        public string Args { get; set; }
        public string Icon { get; set; }
        // null for files and applications, otherwise the widget type.
        public string Kind { get; set; }
        // What a sub-dock ("sub") holds.
        public List<Item> Items { get; set; }
    }

    public class Config
    {
        // Values here are the defaults for anything missing from dock.json.
        public Config()
        {
            IconSize = 48;
            Magnify = true;
            Zoom = 40;
            Spacing = 6;
            Reflection = 50;
            BackOpacity = 84;
            BackColor = "#1E1E22";
            ShowIndicator = true;
            SwitchToRunning = true;
            ShowTooltips = true;
            KeepOnShowDesktop = true;
            EdgeBump = true;
            BumpDelay = 300;
            HideDelay = 1000;
            PopupDelay = 1000;
            Hotkey = "";
            LaunchBounce = true;
            DeleteFade = true;
            Animations = true;
            TrayIcon = true;
            WaterRipple = true;
            SoundVolume = 60;
            Corner = 16;
            BackColor2 = "";
            BorderColor = "#5AFFFFFF";
            AccentColor = "#00BFFF";
            Theme = "";
            Language = "vi";
        }

        public string Theme { get; set; }
        // "vi" or "en". A dock.json from before this setting stays Vietnamese.
        public string Language { get; set; }
        // A second background colour turns the background into a top-to-bottom gradient.
        public string BackColor2 { get; set; }
        public string BorderColor { get; set; }
        public string AccentColor { get; set; }
        public int Corner { get; set; }
        public bool WaterRipple { get; set; }
        public bool Sounds { get; set; }
        public bool HoverSound { get; set; }
        public int SoundVolume { get; set; }
        public string ClickSound { get; set; }

        public int IconSize { get; set; }
        public int Spacing { get; set; }
        public int Reflection { get; set; }
        public int BackOpacity { get; set; }
        public string BackColor { get; set; }
        public bool Shadows { get; set; }
        // 0 = under the icon, 1 = on mouse over, 2 = never.
        public int Labels { get; set; }
        public bool HideNames { get; set; }
        public bool ShowTooltips { get; set; }
        public bool ShowIndicator { get; set; }

        // 0 = floating, 1 = bottom edge, 2 = top edge.
        public int DockEdge { get; set; }
        public bool LockPosition { get; set; }
        public bool Topmost { get; set; }
        public double CenterX { get; set; }
        public double Bottom { get; set; }

        public bool AutoHide { get; set; }
        public bool HideOnlyWhenCovered { get; set; }
        public int HideDelay { get; set; }
        public bool EdgeBump { get; set; }
        public int BumpDelay { get; set; }
        public bool ForwardOnHover { get; set; }
        public int PopupDelay { get; set; }
        public string Hotkey { get; set; }
        public bool KeepOnShowDesktop { get; set; }
        public bool DoubleClick { get; set; }
        public bool SwitchToRunning { get; set; }
        public bool LockIcons { get; set; }
        public bool FolderMenu { get; set; }

        public bool Magnify { get; set; }
        public int Zoom { get; set; }
        public bool LaunchBounce { get; set; }
        public bool DeleteFade { get; set; }
        public bool Animations { get; set; }

        public bool RunningTier { get; set; }
        public bool TrayIcon { get; set; }

        public bool WidgetsAdded { get; set; }
        public string City { get; set; }
        public double Latitude { get; set; }
        public double Longitude { get; set; }

        // Tiers[0] is the top row on screen.
        public List<List<Item>> Tiers { get; set; }

        // 0 is the main dock (dock.json); extra docks are numbered from 2 (dock2.json...).
        public static int Number;

        public static string PathOf(int number)
        {
            return IOPath.Combine(AppDomain.CurrentDomain.BaseDirectory, "dock" + (number == 0 ? "" : number.ToString()) + ".json");
        }

        public static string FilePath
        {
            get { return PathOf(Number); }
        }

        public static string BackupDir
        {
            get
            {
                string dir = IOPath.Combine(AppDomain.CurrentDomain.BaseDirectory, "backup");
                return Number == 0 ? dir : IOPath.Combine(dir, "dock" + Number);
            }
        }

        const int Backups = 20;

        // Keeps the previous dock.json whenever the icons are about to change. Moving the window
        // or changing a setting does not count, so those cannot push the useful copies out.
        void BackUpIcons()
        {
            try
            {
                if (!File.Exists(FilePath)) return;
                JavaScriptSerializer json = new JavaScriptSerializer();
                if (json.Serialize(Read(FilePath).Tiers) == json.Serialize(Tiers)) return;
                Directory.CreateDirectory(BackupDir);
                File.Copy(FilePath, IOPath.Combine(BackupDir, "dock-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".json"), true);
                string[] old = Directory.GetFiles(BackupDir, "dock-????????-??????-???.json");
                Array.Sort(old, StringComparer.Ordinal);
                for (int i = 0; i < old.Length - Backups; i++) File.Delete(old[i]);
            }
            // A failed backup must not stop the settings from being saved.
            catch (Exception) { }
        }

        public static Config Read(string file)
        {
            Config c = new JavaScriptSerializer().Deserialize<Config>(File.ReadAllText(file, Encoding.UTF8));
            if (c == null || c.Tiers == null) throw new InvalidDataException(L.T("Không phải file cấu hình TangDock.", "Not a TangDock settings file."));
            if (c.Tiers.Count == 0) c.Tiers.Add(new List<Item>());
            if (c.IconSize < 24) c.IconSize = 48;
            if (c.HideNames) { c.Labels = 2; c.HideNames = false; }
            return c;
        }

        public static Config Load()
        {
            if (File.Exists(FilePath))
            {
                try { return Read(FilePath); }
                catch (Exception ex)
                {
                    // Keep the unreadable file so the user's icons are not lost.
                    File.Copy(FilePath, FilePath + ".bad", true);
                    MessageBox.Show(L.T("Không đọc được dock.json, đã sao lưu thành dock.json.bad.\n", "Could not read dock.json; it was copied to dock.json.bad.\n") + ex.Message, "TangDock");
                }
            }
            return Default();
        }

        public void SaveTo(string file)
        {
            File.WriteAllText(file, new JavaScriptSerializer().Serialize(this), Encoding.UTF8);
        }

        public void Save()
        {
            BackUpIcons();
            try
            {
                string tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, new JavaScriptSerializer().Serialize(this), Encoding.UTF8);
                if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null);
                else File.Move(tmp, FilePath);
            }
            catch (Exception ex)
            {
                MessageBox.Show(L.T("Không lưu được cấu hình:\n", "Could not save the settings:\n") + ex.Message, "TangDock");
            }
        }

        static Config Default()
        {
            Config c = new Config();
            c.Tiers = new List<List<Item>>();
            // A first run follows the language of Windows.
            if (System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName != "vi") c.Language = "en";

            string pf = Environment.GetEnvironmentVariable("ProgramW6432") ?? Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

            List<Item> top = new List<Item>();
            Add(top, "This PC", "::{20D04FE0-3AEA-1069-A2D8-08002B30309D}");
            Add(top, "Control Panel", win + @"\System32\control.exe");
            Add(top, "Recycle Bin", "::{645FF040-5081-101B-9F08-00AA002F954E}");

            List<Item> bottom = new List<Item>();
            Add(bottom, "File Explorer", win + @"\explorer.exe");
            AddFirst(bottom, "Google Chrome", pf + @"\Google\Chrome\Application\chrome.exe", pf86 + @"\Google\Chrome\Application\chrome.exe");
            AddFirst(bottom, "Cốc Cốc", pf + @"\CocCoc\Browser\Application\browser.exe", pf86 + @"\CocCoc\Browser\Application\browser.exe", local + @"\CocCoc\Browser\Application\browser.exe");
            AddFirst(bottom, "Notepad++", pf + @"\Notepad++\notepad++.exe", pf86 + @"\Notepad++\notepad++.exe");

            c.Tiers.Add(top);
            c.Tiers.Add(bottom);
            return c;
        }

        static void Add(List<Item> list, string name, string path)
        {
            list.Add(new Item { Name = name, Path = path });
        }

        static void AddFirst(List<Item> list, string name, params string[] paths)
        {
            foreach (string p in paths)
                if (File.Exists(p)) { Add(list, name, p); return; }
        }
    }

    static class ShellIcon
    {
        [StructLayout(LayoutKind.Sequential)]
        struct SIZE { public int cx, cy; }

        [StructLayout(LayoutKind.Sequential)]
        struct BITMAP
        {
            public int bmType, bmWidth, bmHeight, bmWidthBytes;
            public ushort bmPlanes, bmBitsPixel;
            public IntPtr bmBits;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct BITMAPINFOHEADER
        {
            public int biSize, biWidth, biHeight;
            public short biPlanes, biBitCount;
            public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct DIBSECTION
        {
            public BITMAP dsBm;
            public BITMAPINFOHEADER dsBmih;
            public int f0, f1, f2;
            public IntPtr dshSection;
            public int dsOffset;
        }

        [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItemImageFactory
        {
            [PreserveSig]
            int GetImage(SIZE size, int flags, out IntPtr hbitmap);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        static extern void SHCreateItemFromParsingName(string path, IntPtr bc, [In] ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory item);

        [DllImport("gdi32.dll")]
        static extern int GetObject(IntPtr h, int size, out DIBSECTION obj);

        [DllImport("gdi32.dll")]
        static extern bool DeleteObject(IntPtr h);

        static readonly Dictionary<string, ImageSource> cache = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);

        // Cached: the settings sliders rebuild the dock many times.
        public static ImageSource Get(string path)
        {
            if (String.IsNullOrEmpty(path)) return null;
            ImageSource found;
            if (cache.TryGetValue(path, out found)) return found;
            found = Load(path, 256);
            if (found != null) cache[path] = found;
            return found;
        }

        static ImageSource Load(string path, int size)
        {
            IntPtr hbmp = IntPtr.Zero;
            try
            {
                Guid iid = typeof(IShellItemImageFactory).GUID;
                IShellItemImageFactory factory;
                SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out factory);
                SIZE s;
                s.cx = size;
                s.cy = size;
                if (factory.GetImage(s, 0, out hbmp) != 0 || hbmp == IntPtr.Zero) return null;

                DIBSECTION dib;
                if (GetObject(hbmp, Marshal.SizeOf(typeof(DIBSECTION)), out dib) == 0 || dib.dsBm.bmBits == IntPtr.Zero || dib.dsBm.bmBitsPixel != 32)
                    return Imaging.CreateBitmapSourceFromHBitmap(hbmp, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());

                int w = dib.dsBm.bmWidth, h = dib.dsBm.bmHeight, stride = w * 4;
                byte[] pixels = new byte[stride * h];
                Marshal.Copy(dib.dsBm.bmBits, pixels, 0, pixels.Length);
                // A positive biHeight means the rows are stored bottom-up.
                if (dib.dsBmih.biHeight > 0)
                {
                    byte[] flipped = new byte[pixels.Length];
                    for (int y = 0; y < h; y++)
                        Buffer.BlockCopy(pixels, y * stride, flipped, (h - 1 - y) * stride, stride);
                    pixels = flipped;
                }
                // Some shell bitmaps use straight alpha (folders showed a white box when read as
                // premultiplied): a colour above its alpha is only possible with straight alpha.
                PixelFormat format = PixelFormats.Pbgra32;
                for (int i = 0; i < pixels.Length; i += 4)
                {
                    byte a = pixels[i + 3];
                    if (pixels[i] > a || pixels[i + 1] > a || pixels[i + 2] > a) { format = PixelFormats.Bgra32; break; }
                }
                BitmapSource src = BitmapSource.Create(w, h, 96, 96, format, null, pixels, stride);
                src.Freeze();
                return src;
            }
            catch (Exception)
            {
                return null;
            }
            finally
            {
                if (hbmp != IntPtr.Zero) DeleteObject(hbmp);
            }
        }
    }
}
