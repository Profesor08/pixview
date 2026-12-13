using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace PixView
{
    // Per-user Start menu shortcut: without one, Windows Search does not find a portable exe.
    static class StartMenu
    {
        static string LinkPath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "PixView.lnk"); }
        }

        // the shortcut exists and starts this very exe (it goes stale when the exe is moved)
        public static bool HasShortcut
        {
            get
            {
                if (!File.Exists(LinkPath)) return false;
                try
                {
                    var link = (IShellLinkW)new ShellLink();
                    ((IPersistFile)link).Load(LinkPath, 0);
                    var sb = new StringBuilder(1024);
                    link.GetPath(sb, sb.Capacity, IntPtr.Zero, 0);
                    return string.Equals(sb.ToString(), Registration.ExePath, StringComparison.OrdinalIgnoreCase);
                }
                catch { return false; }
            }
        }

        public static void Add()
        {
            string exe = Registration.ExePath;
            var link = (IShellLinkW)new ShellLink();
            link.SetPath(exe);
            link.SetWorkingDirectory(Path.GetDirectoryName(exe));
            link.SetDescription(L.T("reg_desc"));
            Directory.CreateDirectory(Path.GetDirectoryName(LinkPath));
            ((IPersistFile)link).Save(LinkPath, true);
        }

        public static void Remove()
        {
            File.Delete(LinkPath);
        }

        // winget creates no shortcut for portable packages, so a winget copy adds its own, once:
        // a shortcut the user deleted later stays deleted. An exe started from any other folder
        // only gets one through Settings.
        public static void AddOnceForWinget()
        {
            if (AppSettings.ShortcutOffered || !IsWingetCopy(Registration.ExePath)) return;
            try
            {
                if (!File.Exists(LinkPath)) Add();
                AppSettings.ShortcutOffered = true;
            }
            catch { }   // not worth bothering the user: Settings has a button
        }

        // ...\WinGet\Packages\Profesor08.PixView_<source>\ or the ...\WinGet\Links\ symlink
        static bool IsWingetCopy(string exe)
        {
            return exe.IndexOf(@"\WinGet\Packages\Profesor08.PixView", StringComparison.OrdinalIgnoreCase) >= 0
                || exe.IndexOf(@"\WinGet\Links\", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
        class ShellLink { }

        // methods are listed in vtable order; the unused ones only keep their slots
        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
        interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int max, IntPtr findData, uint flags);
            void GetIDList(out IntPtr idl);
            void SetIDList(IntPtr idl);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder name, int max);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder dir, int max);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder args, int max);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
            void GetHotkey(out short hotkey);
            void SetHotkey(short hotkey);
            void GetShowCmd(out int cmd);
            void SetShowCmd(int cmd);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int max, out int index);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int index);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, uint reserved);
            void Resolve(IntPtr hwnd, uint flags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
        }
    }
}
