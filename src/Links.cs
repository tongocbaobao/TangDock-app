// Reading .lnk shortcuts, so the dock can keep the real target instead of the shortcut file.
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using IOPath = System.IO.Path;

namespace TangDock
{
    class Shortcut
    {
        public string Target, Args, WorkDir, IconFile;
        public int IconIndex;

        [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellLinkW
        {
            // Only the getters are used, but the order must match the COM interface.
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int max, IntPtr data, int flags);
            void GetIDList(out IntPtr list);
            void SetIDList(IntPtr list);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder text, int max);
            void SetDescription(string text);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder dir, int max);
            void SetWorkingDirectory(string dir);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder args, int max);
            void SetArguments(string args);
            void GetHotkey(out short key);
            void SetHotkey(short key);
            void GetShowCmd(out int cmd);
            void SetShowCmd(int cmd);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int max, out int index);
        }

        [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
        class ShellLink { }

        static bool IsShortcut(string path)
        {
            return path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase);
        }

        // Null when the file is not a readable shortcut.
        public static Shortcut Read(string path)
        {
            if (!IsShortcut(path)) return null;
            object link = null;
            try
            {
                link = new ShellLink();
                ((IPersistFile)link).Load(path, 0);
                IShellLinkW s = (IShellLinkW)link;
                Shortcut result = new Shortcut();
                StringBuilder b = new StringBuilder(2048);
                s.GetPath(b, b.Capacity, IntPtr.Zero, 0);
                result.Target = b.ToString();
                b.Length = 0;
                s.GetArguments(b, b.Capacity);
                result.Args = b.ToString();
                b.Length = 0;
                s.GetWorkingDirectory(b, b.Capacity);
                result.WorkDir = Environment.ExpandEnvironmentVariables(b.ToString());
                b.Length = 0;
                s.GetIconLocation(b, b.Capacity, out result.IconIndex);
                result.IconFile = Environment.ExpandEnvironmentVariables(b.ToString());
                return result;
            }
            catch (Exception) { return null; }
            finally
            {
                if (link != null) Marshal.ReleaseComObject(link);
            }
        }

        // "Run as administrator" (0x2000) and installer-advertised (0x1000) shortcuts
        // do things their target path alone does not.
        static bool Special(string path)
        {
            try
            {
                byte[] head = new byte[24];
                using (FileStream f = File.OpenRead(path))
                    if (f.Read(head, 0, head.Length) != head.Length) return true;
                return (BitConverter.ToInt32(head, 20) & 0x3000) != 0;
            }
            catch (Exception) { return true; }
        }

        // Points the item at the shortcut's target. Leaves it alone when that would change what
        // a click does or how the icon looks (Store apps, special shortcuts, custom icons).
        public static void Resolve(Item item)
        {
            Shortcut s = Read(item.Path);
            if (s == null || String.IsNullOrEmpty(s.Target) || Special(item.Path)) return;
            bool folder = Directory.Exists(s.Target);
            if (!folder && !File.Exists(s.Target)) return;

            if (!folder && s.Target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && s.WorkDir.Length > 0 &&
                !s.WorkDir.TrimEnd('\\').Equals(IOPath.GetDirectoryName(s.Target).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                return;

            string icon = null;
            if (s.IconFile.Length > 0 && !(s.IconIndex == 0 && s.IconFile.Equals(s.Target, StringComparison.OrdinalIgnoreCase)))
            {
                if (!s.IconFile.EndsWith(".ico", StringComparison.OrdinalIgnoreCase) || !File.Exists(s.IconFile)) return;
                icon = s.IconFile;
            }

            item.Path = s.Target;
            if (s.Args.Length > 0) item.Args = s.Args;
            if (icon != null) item.Icon = icon;
        }
    }
}
