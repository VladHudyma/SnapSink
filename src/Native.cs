using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace SnapSink
{
    static class Native
    {
        [DllImport("shell32.dll")] static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, out IntPtr path);
        [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
        [DllImport("user32.dll", SetLastError = true)] public static extern bool AddClipboardFormatListener(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern bool RemoveClipboardFormatListener(IntPtr hwnd);
        [DllImport("user32.dll")] static extern IntPtr GetClipboardOwner();
        [DllImport("user32.dll")] static extern bool GetUpdatedClipboardFormats([Out] uint[] formats, uint size, out uint count);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        public const int WM_CLIPBOARDUPDATE = 0x031D;
        public static readonly IntPtr HWND_MESSAGE = new IntPtr(-3);

        /// <summary>Windows' own Screenshots folder, created if this PC has never taken one.</summary>
        public static string ScreenshotsFolder()
        {
            const uint create = 0x8000;
            var hr = SHGetKnownFolderPath(new Guid("B7BEDE81-DF94-4682-A7D8-57A52620B86F"), create, IntPtr.Zero, out var p);
            try { return hr == 0 ? Marshal.PtrToStringUni(p) : null; }
            finally { Marshal.FreeCoTaskMem(p); }
        }

        /// <summary>True during games, full-screen video and presentations.</summary>
        public static bool UserIsBusy() => SHQueryUserNotificationState(out var s) == 0 && s >= 2 && s <= 4;

        static readonly HashSet<string> ShotTools = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "SnippingTool", "ScreenClippingHost", "ScreenSketch", "ShareX", "Lightshot", "Greenshot", "PicPick", "flameshot", "Snipaste" };

        /// <summary>
        /// Screenshot tools are known by name. The Print Screen key leaves no owner, but so do programs that hand
        /// their data over to Windows; those also add formats of their own, and Print Screen never does.
        /// </summary>
        public static bool ClipboardIsFromShotTool()
        {
            var owner = GetClipboardOwner();
            if (owner == IntPtr.Zero)
            {
                const uint firstRegistered = 0xC000;
                var formats = new uint[64];
                return GetUpdatedClipboardFormats(formats, 64, out var n) && Array.TrueForAll(formats, f => f < firstRegistered);
            }
            GetWindowThreadProcessId(owner, out var pid);
            try { using (var p = Process.GetProcessById((int)pid)) return ShotTools.Contains(p.ProcessName); }
            catch (ArgumentException) { return false; } // the process has already exited
        }

        /// <summary>Rounded corners on Windows 11; Windows 10 ignores the call.</summary>
        public static void RoundCorners(Window w)
        {
            int round = 2;
            DwmSetWindowAttribute(new WindowInteropHelper(w).Handle, 33, ref round, sizeof(int));
        }

        // --- Modern folder dialog (it has its own "New folder" button). WinForms on .NET Framework only offers the old tree. ---

        /// <summary>Returns null if the user cancels.</summary>
        public static string PickFolder(Window owner, string start)
        {
            var dialog = (IFileOpenDialog)new FileOpenDialogClass();
            try
            {
                const uint pickFolders = 0x20, forceFileSystem = 0x40;
                dialog.SetOptions(pickFolders | forceFileSystem);
                while (!string.IsNullOrEmpty(start) && !System.IO.Directory.Exists(start)) start = System.IO.Path.GetDirectoryName(start);
                if (!string.IsNullOrEmpty(start) &&
                    SHCreateItemFromParsingName(start, IntPtr.Zero, typeof(IShellItem).GUID, out var item) == 0)
                    dialog.SetFolder(item);
                if (dialog.Show(new WindowInteropHelper(owner).Handle) != 0) return null;
                dialog.GetResult(out var result);
                const uint fileSysPath = 0x80058000;
                result.GetDisplayName(fileSysPath, out var path);
                return path;
            }
            finally { Marshal.FinalReleaseComObject(dialog); }
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHCreateItemFromParsingName(string path, IntPtr ctx, [MarshalAs(UnmanagedType.LPStruct)] Guid iid, out IShellItem item);

        [ComImport, Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")] class FileOpenDialogClass { }

        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem
        {
            void BindToHandler(); void GetParent();
            void GetDisplayName(uint kind, [MarshalAs(UnmanagedType.LPWStr)] out string name);
        }

        // Unused members only keep the vtable order.
        [ComImport, Guid("42f85136-db7e-439c-85f1-e4075d135fc8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileOpenDialog
        {
            [PreserveSig] int Show(IntPtr owner);
            void SetFileTypes(); void SetFileTypeIndex(); void GetFileTypeIndex(); void Advise(); void Unadvise();
            void SetOptions(uint options);
            void GetOptions(); void SetDefaultFolder();
            void SetFolder(IShellItem item);
            void GetFolder(); void GetCurrentSelection(); void SetFileName(); void GetFileName();
            void SetTitle(); void SetOkButtonLabel(); void SetFileNameLabel();
            void GetResult(out IShellItem item);
        }
    }
}
