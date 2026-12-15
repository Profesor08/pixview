using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace PixView
{
    // Reads the order in which an open Explorer window shows a folder, so that browsing follows
    // whatever sorting, direction and grouping the user has chosen there.
    static class ExplorerOrder
    {
        const int TimeoutMs = 2000;

        // Full paths in view order, or null when no Explorer window shows the folder.
        public static List<string> Get(string folder)
        {
            List<string> result = null;
            // The shell objects live in explorer.exe: a hung Explorer must not hold up the list.
            var t = new Thread(() =>
            {
                try { result = Read(Normalize(folder)); }
                catch { }
            });
            t.SetApartmentState(ApartmentState.STA);
            t.IsBackground = true;
            t.Start();
            return t.Join(TimeoutMs) ? result : null;
        }

        static string Normalize(string path)
        {
            return Path.GetFullPath(path).TrimEnd('\\', '/');
        }

        static List<string> Read(string folder)
        {
            object shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
            object windows = Call(shell, "Windows", BindingFlags.InvokeMethod);
            int count = (int)Call(windows, "Count", BindingFlags.GetProperty);

            IFolderView best = null;
            int bestRank = int.MaxValue;
            for (int i = 0; i < count; i++)   // every tab is an entry of its own
            {
                try
                {
                    var view = ActiveView(Call(windows, "Item", BindingFlags.InvokeMethod, i));
                    if (view == null || !string.Equals(FolderPath(view), folder, StringComparison.OrdinalIgnoreCase)) continue;
                    int rank = Rank(view);
                    if (best != null && rank >= bestRank) continue;
                    best = view;
                    bestRank = rank;
                }
                catch { }   // closed meanwhile, or not a folder window
            }
            return best == null ? null : Items(best);
        }

        static object Call(object target, string name, BindingFlags kind, params object[] args)
        {
            return target.GetType().InvokeMember(name, kind, null, target, args);
        }

        static IFolderView ActiveView(object window)
        {
            var services = window as IServiceProvider;
            if (services == null) return null;
            Guid sid = SID_STopLevelBrowser, iid = typeof(IShellBrowser).GUID;
            object browser, view;
            if (services.QueryService(ref sid, ref iid, out browser) < 0) return null;
            if (((IShellBrowser)browser).QueryActiveShellView(out view) < 0) return null;
            return view as IFolderView;
        }

        static string FolderPath(IFolderView view)
        {
            Guid iid = typeof(IPersistFolder2).GUID;
            object folder;
            if (view.GetFolder(ref iid, out folder) < 0) return null;
            IntPtr pidl;
            if (((IPersistFolder2)folder).GetCurFolder(out pidl) < 0 || pidl == IntPtr.Zero) return null;
            try
            {
                var sb = new StringBuilder(32768);
                return SHGetPathFromIDListEx(pidl, sb, sb.Capacity, 0) ? Normalize(sb.ToString()) : null;
            }
            finally { Marshal.FreeCoTaskMem(pidl); }
        }

        // Several windows or tabs may show the folder: prefer the visible tab of the topmost window.
        static int Rank(IFolderView view)
        {
            IntPtr hwnd;
            var shellView = view as IShellView;   // Explorer's view does not answer for IOleWindow itself
            if (shellView == null || shellView.GetWindow(out hwnd) < 0) return int.MaxValue;
            int rank = IsWindowVisible(hwnd) ? 0 : 1000000;
            for (IntPtr w = GetAncestor(hwnd, GA_ROOT); w != IntPtr.Zero && rank < 2000000; w = GetWindow(w, GW_HWNDPREV)) rank++;
            return rank;
        }

        static List<string> Items(IFolderView view)
        {
            Guid iid = typeof(IShellItemArray).GUID;
            object o;
            if (view.Items(SVGIO_ALLVIEW | SVGIO_FLAG_VIEWORDER, ref iid, out o) < 0) return null;
            var array = (IShellItemArray)o;
            int count;
            if (array.GetCount(out count) < 0) return null;
            var list = new List<string>(count);
            for (int i = 0; i < count; i++)
            {
                IShellItem item;
                string path;
                if (array.GetItemAt(i, out item) < 0) continue;
                if (item.GetDisplayName(SIGDN_FILESYSPATH, out path) >= 0 && path != null) list.Add(path);
                Marshal.ReleaseComObject(item);
            }
            return list;
        }

        // ================================================================ interop

        static readonly Guid SID_STopLevelBrowser = new Guid("4C96BE40-915C-11CF-99D3-00AA004AE837");
        const uint SVGIO_ALLVIEW = 2, SVGIO_FLAG_VIEWORDER = 0x80000000, SIGDN_FILESYSPATH = 0x80058000;
        const uint GA_ROOT = 2, GW_HWNDPREV = 3;

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern bool SHGetPathFromIDListEx(IntPtr pidl, StringBuilder path, int size, int flags);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hwnd, uint cmd);

        // Only the vtable slots that are called are typed; the rest keep their positions.
        [ComImport, Guid("6d5140c1-7436-11ce-8034-00aa006009fa"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IServiceProvider
        {
            [PreserveSig] int QueryService(ref Guid service, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object obj);
        }

        [ComImport, Guid("000214E3-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellView
        {
            [PreserveSig] int GetWindow(out IntPtr hwnd);
        }

        [ComImport, Guid("000214E2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellBrowser
        {
            void GetWindow(); void ContextSensitiveHelp();
            void InsertMenusSB(); void SetMenuSB(); void RemoveMenusSB(); void SetStatusTextSB();
            void EnableModelessSB(); void TranslateAcceleratorSB(); void BrowseObject();
            void GetViewStateStream(); void GetControlWindow(); void SendControlMsg();
            [PreserveSig] int QueryActiveShellView([MarshalAs(UnmanagedType.IUnknown)] out object view);
        }

        [ComImport, Guid("cde725b0-ccc9-4519-917e-325d72fab4ce"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFolderView
        {
            void GetCurrentViewMode(); void SetCurrentViewMode();
            [PreserveSig] int GetFolder(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object folder);
            void Item(); void ItemCount();
            [PreserveSig] int Items(uint flags, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object items);
        }

        [ComImport, Guid("1AC3D9F0-175C-11d1-95BE-00609797EA4F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPersistFolder2
        {
            void GetClassID(); void Initialize();
            [PreserveSig] int GetCurFolder(out IntPtr pidl);
        }

        [ComImport, Guid("b63ea76d-1f85-456f-a19c-48159efa858b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItemArray
        {
            void BindToHandler(); void GetPropertyStore(); void GetPropertyDescriptionList(); void GetAttributes();
            [PreserveSig] int GetCount(out int count);
            [PreserveSig] int GetItemAt(int index, out IShellItem item);
        }

        [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem
        {
            void BindToHandler(); void GetParent();
            [PreserveSig] int GetDisplayName(uint kind, [MarshalAs(UnmanagedType.LPWStr)] out string name);
        }
    }
}
