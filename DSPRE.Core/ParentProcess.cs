using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace DSPRE
{
    /// <summary>The program that started DSPRE.</summary>
    public static class ParentProcess
    {
        private static readonly string[] HubNames = { "PokeHub", "PokeHub.App", "PokeHub.Mcp" };

        public static bool IsExternalLauncher()
        {
            string name = Name();
            return name != null && Array.Exists(HubNames, n => n.Equals(name, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>The parent's file name without extension, or null when it can't be read.</summary>
        public static string Name()
        {
            try
            {
                if (OperatingSystem.IsWindows()) return WindowsName();
                if (OperatingSystem.IsLinux()) return LinuxName();
            }
            catch (Exception ex) when (AppLogger.Noted("ParentProcess.Name", ex)) { }
            return null;
        }

        private static string LinuxName()
        {
            // Names can hold spaces, so read past the closing bracket.
            string stat = File.ReadAllText("/proc/self/stat");
            string[] fields = stat.Substring(stat.LastIndexOf(')') + 2).Split(' ');
            return File.ReadAllText($"/proc/{fields[1]}/comm").Trim();
        }

        private const uint SnapProcess = 2;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct ProcessEntry
        {
            public uint Size, Usage, ProcessId;
            public IntPtr DefaultHeapId;
            public uint ModuleId, Threads, ParentProcessId;
            public int PriorityBase;
            public uint Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string ExeFile;
        }

        [DllImport("kernel32.dll")] private static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint processId);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "Process32FirstW")] private static extern bool Process32First(IntPtr snapshot, ref ProcessEntry entry);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "Process32NextW")] private static extern bool Process32Next(IntPtr snapshot, ref ProcessEntry entry);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);

        private static string WindowsName()
        {
            IntPtr snapshot = CreateToolhelp32Snapshot(SnapProcess, 0);
            if (snapshot == new IntPtr(-1)) return null;
            try
            {
                uint self = (uint)Environment.ProcessId, parent = 0;
                Dictionary<uint, string> names = new Dictionary<uint, string>();
                ProcessEntry entry = new ProcessEntry { Size = (uint)Marshal.SizeOf<ProcessEntry>() };
                for (bool more = Process32First(snapshot, ref entry); more; more = Process32Next(snapshot, ref entry))
                {
                    names[entry.ProcessId] = entry.ExeFile;
                    if (entry.ProcessId == self) parent = entry.ParentProcessId;
                }
                return parent != 0 && names.TryGetValue(parent, out string exe) ? Path.GetFileNameWithoutExtension(exe) : null;
            }
            finally
            {
                CloseHandle(snapshot);
            }
        }
    }
}
