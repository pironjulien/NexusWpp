using System;
using System.Runtime.InteropServices;

// Every native library of the host is a Windows system DLL: never search the application folder or PATH.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace DesktopHtmlHost
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
        public unsafe MEMORYSTATUSEX()
        {
            dwLength = (uint)sizeof(MEMORYSTATUSEX);
        }
    }

    internal static partial class Win32
    {
        [LibraryImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static partial bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

        // Each FILETIME is read as one 64-bit count of 100 ns intervals (low part first).
        [LibraryImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static partial bool GetSystemTimes(out ulong lpIdleTime, out ulong lpKernelTime, out ulong lpUserTime);

        [LibraryImport("powrprof.dll")]
        public static partial uint PowerGetActiveScheme(IntPtr UserRootPowerKey, out IntPtr ActivePolicyGuid);

        [LibraryImport("powrprof.dll")]
        public static partial uint PowerSetActiveScheme(IntPtr UserRootPowerKey, in Guid ActiveSchemeGuid);

        [LibraryImport("kernel32.dll")]
        public static partial IntPtr LocalFree(IntPtr hMem);

        [LibraryImport("kernel32.dll")]
        public static partial ulong GetTickCount64();

        [LibraryImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static partial bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS lpSystemPowerStatus);

        [LibraryImport("wtsapi32.dll", EntryPoint = "WTSQuerySessionInformationW")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool WTSQuerySessionInformation(IntPtr server, int sessionId, int infoClass, out IntPtr buffer, out int bytes);

        [LibraryImport("wtsapi32.dll")]
        private static partial void WTSFreeMemory(IntPtr memory);

        // Session of this process: its number, WTS_CONNECTSTATE_CLASS and lock flags (WTSINFOEX level 1).
        public static bool TryGetSessionState(out int sessionId, out int state, out int flags)
        {
            const int WTS_CURRENT_SESSION = -1, WTSSessionInfoEx = 25;
            sessionId = state = flags = -1;
            if (!WTSQuerySessionInformation(IntPtr.Zero, WTS_CURRENT_SESSION, WTSSessionInfoEx, out IntPtr buffer, out int bytes)) return false;
            try
            {
                // The level is followed by a structure aligned on 8 bytes: SessionId, SessionState, SessionFlags.
                if (bytes < 20 || Marshal.ReadInt32(buffer) != 1) return false;
                sessionId = Marshal.ReadInt32(buffer, 8);
                state = Marshal.ReadInt32(buffer, 12);
                flags = Marshal.ReadInt32(buffer, 16);
                return true;
            }
            finally { WTSFreeMemory(buffer); }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct SYSTEM_POWER_STATUS
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public int BatteryLifeTime;
        public int BatteryFullLifeTime;
    }
}
