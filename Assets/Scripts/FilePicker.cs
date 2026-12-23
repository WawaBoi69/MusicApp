using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace MusicApp
{
    /// <summary>Opens the standard Windows file and folder windows (editor and builds).</summary>
    public static class FilePicker
    {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        [StructLayout(LayoutKind.Sequential)]
        struct OpenFileName
        {
            public int structSize;
            public IntPtr owner, instance, filter, customFilter;
            public int maxCustomFilter, filterIndex;
            public IntPtr file;
            public int maxFile;
            public IntPtr fileTitle;
            public int maxFileTitle;
            public IntPtr initialDir, title;
            public int flags;
            public short fileOffset, fileExtension;
            public IntPtr defaultExtension, customData, hook, templateName, reserved;
            public int reserved2, flagsEx;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct BrowseInfo
        {
            public IntPtr owner, root, displayName, title;
            public uint flags;
            public IntPtr callback, param;
            public int image;
        }

        [DllImport("comdlg32.dll", CharSet = CharSet.Unicode)]
        static extern bool GetOpenFileNameW(ref OpenFileName data);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SHBrowseForFolderW(ref BrowseInfo info);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern bool SHGetPathFromIDListW(IntPtr id, IntPtr path);

        [DllImport("user32.dll")]
        static extern IntPtr GetActiveWindow();

        const int BufferChars = 65536; // room for a few hundred selected files

        /// <summary>Returns the chosen files, or an empty list if cancelled.</summary>
        public static List<string> PickSongs()
        {
            var result = new List<string>();
            var buffer = Marshal.AllocHGlobal(BufferChars * 2);
            var filter = Marshal.StringToHGlobalUni("Music\0*.mp3;*.ogg;*.wav;*.aif;*.aiff\0\0");
            try
            {
                Marshal.Copy(new byte[BufferChars * 2], 0, buffer, BufferChars * 2);
                var data = new OpenFileName
                {
                    owner = GetActiveWindow(),
                    filter = filter,
                    file = buffer,
                    maxFile = BufferChars,
                    // explorer style, multi-select, must exist, keep working directory
                    flags = 0x80000 | 0x200 | 0x1000 | 0x800 | 0x8
                };
                data.structSize = Marshal.SizeOf(typeof(OpenFileName));
                if (!GetOpenFileNameW(ref data)) return result;

                // One file: "full path". Several: "folder", "name1", "name2", ... each ending in \0.
                var parts = new List<string>();
                var p = buffer;
                while (true)
                {
                    var part = Marshal.PtrToStringUni(p);
                    if (string.IsNullOrEmpty(part)) break;
                    parts.Add(part);
                    p = new IntPtr(p.ToInt64() + (part.Length + 1) * 2);
                }
                if (parts.Count == 1) result.Add(parts[0]);
                for (int i = 1; i < parts.Count; i++) result.Add(Path.Combine(parts[0], parts[i]));
                return result;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
                Marshal.FreeHGlobal(filter);
            }
        }

        /// <summary>Returns the chosen folder, or null if cancelled.</summary>
        public static string PickFolder()
        {
            var title = Marshal.StringToHGlobalUni("Choose a music folder");
            var path = Marshal.AllocHGlobal(1024);
            try
            {
                var info = new BrowseInfo
                {
                    owner = GetActiveWindow(),
                    title = title,
                    flags = 0x1 | 0x40 // real folders only, resizable window
                };
                var id = SHBrowseForFolderW(ref info);
                if (id == IntPtr.Zero) return null;
                bool ok = SHGetPathFromIDListW(id, path);
                Marshal.FreeCoTaskMem(id);
                return ok ? Marshal.PtrToStringUni(path) : null;
            }
            finally
            {
                Marshal.FreeHGlobal(title);
                Marshal.FreeHGlobal(path);
            }
        }
#else
        public static List<string> PickSongs()
        {
            UnityEngine.Debug.LogWarning("The file picker only works on Windows.");
            return new List<string>();
        }

        public static string PickFolder()
        {
            UnityEngine.Debug.LogWarning("The folder picker only works on Windows.");
            return null;
        }
#endif
    }
}