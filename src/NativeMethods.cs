using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;

namespace PrePlay
{
    public static class NativeMethods
    {
        public const uint PROCESS_TERMINATE = 0x0001;
        public const uint PROCESS_QUERY_INFORMATION = 0x0400;
        public const uint PROCESS_VM_READ = 0x0010;
        public const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
        public const uint SYNCHRONIZE = 0x00100000;

        public const uint WAIT_OBJECT_0 = 0x00000000;
        public const uint WM_CLOSE = 0x0010;
        public const uint SMTO_ABORTIFHUNG = 0x0002;
        public const int GWL_EXSTYLE = -20;
        public const int WS_EX_TOOLWINDOW = 0x00000080;

        public const int DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1 = 19;
        public const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        public const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        public const int DWMWCP_ROUND = 2;

        public static readonly UIntPtr HKEY_CURRENT_USER = new UIntPtr(0x80000001u);
        public const int KEY_QUERY_VALUE = 0x0001;
        public const int KEY_NOTIFY = 0x0010;
        public const uint REG_NOTIFY_CHANGE_LAST_SET = 0x00000004;

        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        public class MEMORYSTATUSEX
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

            public MEMORYSTATUSEX()
            {
                dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct PROCESS_MEMORY_COUNTERS_EX
        {
            public uint cb;
            public uint PageFaultCount;
            public UIntPtr PeakWorkingSetSize;
            public UIntPtr WorkingSetSize;
            public UIntPtr QuotaPeakPagedPoolUsage;
            public UIntPtr QuotaPagedPoolUsage;
            public UIntPtr QuotaPeakNonPagedPoolUsage;
            public UIntPtr QuotaNonPagedPoolUsage;
            public UIntPtr PagefileUsage;
            public UIntPtr PeakPagefileUsage;
            public UIntPtr PrivateUsage;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct PROCESS_MEMORY_COUNTERS_EX2
        {
            public uint cb;
            public uint PageFaultCount;
            public UIntPtr PeakWorkingSetSize;
            public UIntPtr WorkingSetSize;
            public UIntPtr QuotaPeakPagedPoolUsage;
            public UIntPtr QuotaPagedPoolUsage;
            public UIntPtr QuotaPeakNonPagedPoolUsage;
            public UIntPtr QuotaNonPagedPoolUsage;
            public UIntPtr PagefileUsage;
            public UIntPtr PeakPagefileUsage;
            public UIntPtr PrivateUsage;
            public UIntPtr PrivateWorkingSetSize;
            public ulong SharedCommitUsage;
        }

        [DllImport("kernel32.dll")]
        public static extern ulong GetTickCount64();

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool CloseHandle(IntPtr hObject);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool TerminateProcess(IntPtr hProcess, uint uExitCode);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern uint WaitForSingleObject(IntPtr hHandle, uint dwMilliseconds);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool QueryFullProcessImageName(IntPtr hProcess, uint dwFlags, StringBuilder lpExeName, ref int lpdwSize);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetApplicationUserModelId(IntPtr hProcess, ref uint applicationUserModelIdLength, StringBuilder applicationUserModelId);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GlobalMemoryStatusEx([In, Out] MEMORYSTATUSEX lpBuffer);

        [DllImport("psapi.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetProcessMemoryInfo(IntPtr hProcess, out PROCESS_MEMORY_COUNTERS_EX2 counters, uint cb);

        [DllImport("psapi.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetProcessMemoryInfo(IntPtr hProcess, out PROCESS_MEMORY_COUNTERS_EX counters, uint cb);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool IsHungAppWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        public static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        public static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        public static bool IsProtectedSystemWindowClass(IntPtr hWnd)
        {
            try
            {
                StringBuilder className = new StringBuilder(256);
                if (GetClassName(hWnd, className, className.Capacity) == 0)
                    return false;

                string name = className.ToString();
                return name.Equals("IME", StringComparison.OrdinalIgnoreCase)
                    || name.Equals("MSCTFIME UI", StringComparison.OrdinalIgnoreCase)
                    || name.Equals("GDI+ Window", StringComparison.OrdinalIgnoreCase)
                    || name.StartsWith(".NET-BroadcastEventWindow", StringComparison.OrdinalIgnoreCase)
                    || name.Equals("OleMainThreadWndClass", StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        [DllImport("user32.dll", EntryPoint = "GetWindowLong")]
        private static extern int GetWindowLong32(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")]
        private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        public static extern IntPtr SendMessageTimeout(
            IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam,
            uint fuFlags, uint uTimeout, out IntPtr lpdwResult);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

        [DllImport("dwmapi.dll", PreserveSig = true)]
        public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        public static extern int RegOpenKeyEx(UIntPtr hKey, string lpSubKey, uint ulOptions, int samDesired, out IntPtr phkResult);

        [DllImport("advapi32.dll")]
        public static extern int RegCloseKey(IntPtr hKey);

        [DllImport("advapi32.dll")]
        public static extern int RegNotifyChangeKeyValue(
            IntPtr hKey,
            [MarshalAs(UnmanagedType.Bool)] bool bWatchSubtree,
            uint dwNotifyFilter,
            IntPtr hEvent,
            [MarshalAs(UnmanagedType.Bool)] bool fAsynchronous);

        private static long GetWindowLongPtr(IntPtr hWnd, int nIndex)
        {
            if (IntPtr.Size == 8)
                return GetWindowLongPtr64(hWnd, nIndex).ToInt64();
            return GetWindowLong32(hWnd, nIndex);
        }

        public static bool IsRunningAsAdministrator()
        {
            try
            {
                using (WindowsIdentity id = WindowsIdentity.GetCurrent())
                {
                    WindowsPrincipal principal = new WindowsPrincipal(id);
                    return principal.IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch
            {
                return false;
            }
        }

        public static long GetSystemBootTimeUtcTicks()
        {
            try
            {
                ulong uptimeMs = GetTickCount64();
                return DateTime.UtcNow.Ticks - (long)(uptimeMs * (ulong)TimeSpan.TicksPerMillisecond);
            }
            catch
            {
                return 0;
            }
        }

        public static long GetUptimeMs()
        {
            try { return (long)GetTickCount64(); }
            catch { return 0; }
        }

        /// <summary>
        /// Windows' own boot counter. Unlike a computed boot time it does not move when the clock is changed.
        /// Returns 0 when it is not available.
        /// </summary>
        public static int GetBootId()
        {
            try
            {
                object value = Microsoft.Win32.Registry.GetValue(
                    @"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management\PrefetchParameters",
                    "BootId", 0);
                return value is int ? (int)value : 0;
            }
            catch
            {
                return 0;
            }
        }

        public static bool IsDifferentBoot(
            int savedBootId, long savedUptimeMs, long savedBootTicks,
            int currentBootId, long currentUptimeMs, long currentBootTicks)
        {
            if (savedUptimeMs > 0 && currentUptimeMs > 0 && currentUptimeMs < savedUptimeMs)
                return true;
            if (savedBootId > 0 && currentBootId > 0)
                return savedBootId != currentBootId;
            // Sessions written by older versions, or no boot counter
            return savedBootTicks > 0 && currentBootTicks > 0 &&
                   Math.Abs(currentBootTicks - savedBootTicks) > TimeSpan.FromMinutes(2).Ticks;
        }

        /// <summary>
        /// Collects hidden ownerless top-level windows per PID so tray-minimized apps can receive
        /// a graceful WM_CLOSE before TerminateProcess (O1).
        /// </summary>
        public static Dictionary<int, List<IntPtr>> GetHiddenOwnerlessWindowsByPid()
        {
            Dictionary<int, List<IntPtr>> map = new Dictionary<int, List<IntPtr>>();
            try
            {
                EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
                {
                    if (IsWindowVisible(hWnd))
                        return true;
                    if (IsProtectedSystemWindowClass(hWnd))
                        return true;

                    // Include windows owned by hidden framework parking windows (WinForms/Qt tray apps with ShowInTaskbar=false)
                    IntPtr owner = GetWindow(hWnd, 4 /* GW_OWNER */);
                    if (owner != IntPtr.Zero && IsWindowVisible(owner))
                        return true;

                    long exStyle = GetWindowLongPtr(hWnd, GWL_EXSTYLE);
                    if ((exStyle & WS_EX_TOOLWINDOW) != 0)
                        return true;

                    uint pid;
                    GetWindowThreadProcessId(hWnd, out pid);
                    if (pid > 0)
                    {
                        int ipid = (int)pid;
                        List<IntPtr> list;
                        if (!map.TryGetValue(ipid, out list))
                        {
                            list = new List<IntPtr>();
                            map[ipid] = list;
                        }
                        list.Add(hWnd);
                    }
                    return true;
                }, IntPtr.Zero);
            }
            catch { }
            return map;
        }

        /// <summary>
        /// Single EnumWindows pass collecting visible top-level windows per PID (O6 & K1).
        /// </summary>
        public static Dictionary<int, List<IntPtr>> GetVisibleWindowsByPid()
        {
            Dictionary<int, List<IntPtr>> map = new Dictionary<int, List<IntPtr>>();
            try
            {
                EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
                {
                    if (!IsWindowVisible(hWnd))
                        return true;
                    if (IsProtectedSystemWindowClass(hWnd))
                        return true;

                    // If owned by ANOTHER visible window (e.g. a sub-dialog), skip sending duplicate WM_CLOSE;
                    // if owner is null or hidden (WinForms/Qt/Delphi parking window), treat as main visible window.
                    IntPtr owner = GetWindow(hWnd, 4 /* GW_OWNER */);
                    if (owner != IntPtr.Zero && IsWindowVisible(owner))
                        return true;

                    long exStyle = GetWindowLongPtr(hWnd, GWL_EXSTYLE);
                    if ((exStyle & WS_EX_TOOLWINDOW) != 0)
                        return true;

                    uint pid;
                    GetWindowThreadProcessId(hWnd, out pid);
                    if (pid > 0)
                    {
                        int ipid = (int)pid;
                        List<IntPtr> list;
                        if (!map.TryGetValue(ipid, out list))
                        {
                            list = new List<IntPtr>();
                            map[ipid] = list;
                        }
                        list.Add(hWnd);
                    }
                    return true;
                }, IntPtr.Zero);
            }
            catch { }
            return map;
        }

        public static bool ProcessHasAnyVisibleWindow(int targetPid, out bool anyHung)
        {
            bool found = false;
            bool hung = false;
            try
            {
                EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
                {
                    if (!IsWindowVisible(hWnd))
                        return true;
                    uint pid;
                    GetWindowThreadProcessId(hWnd, out pid);
                    if ((int)pid == targetPid)
                    {
                        long exStyle = GetWindowLongPtr(hWnd, GWL_EXSTYLE);
                        if ((exStyle & WS_EX_TOOLWINDOW) == 0)
                        {
                            found = true;
                            if (IsHungAppWindow(hWnd))
                                hung = true;
                            return false;
                        }
                    }
                    return true;
                }, IntPtr.Zero);
            }
            catch { }
            anyHung = hung;
            return found;
        }

        public static bool ProcessHasAnyVisibleWindow(int targetPid)
        {
            bool unused;
            return ProcessHasAnyVisibleWindow(targetPid, out unused);
        }

        public static string TryGetExecutablePath(IntPtr hProcess)
        {
            if (hProcess == IntPtr.Zero) return null;
            try
            {
                int capacity = 4096;
                StringBuilder sb = new StringBuilder(capacity);
                if (QueryFullProcessImageName(hProcess, 0, sb, ref capacity))
                {
                    return sb.ToString();
                }
            }
            catch { }
            return null;
        }

        public static string TryGetExecutablePath(int processId)
        {
            IntPtr handle = IntPtr.Zero;
            try
            {
                handle = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, processId);
                return TryGetExecutablePath(handle);
            }
            catch
            {
                return null;
            }
            finally
            {
                if (handle != IntPtr.Zero)
                    CloseHandle(handle);
            }
        }

        /// <summary>
        /// Gets Microsoft Store / MSIX AppUserModelId if process is a packaged app (O3).
        /// </summary>
        public static string TryGetAppUserModelId(IntPtr hProcess)
        {
            if (hProcess == IntPtr.Zero) return null;
            try
            {
                uint length = 260;
                StringBuilder sb = new StringBuilder((int)length);
                int rc = GetApplicationUserModelId(hProcess, ref length, sb);
                if (rc == 0 && sb.Length > 0)
                    return sb.ToString();
            }
            catch
            {
                // Pre-Win8 or unpackaged app
            }
            return null;
        }

        /// <summary>
        /// Checks whether current user can terminate this process without elevation (K3).
        /// </summary>
        public static bool CanTerminateProcess(int processId)
        {
            IntPtr handle = IntPtr.Zero;
            try
            {
                handle = OpenProcess(PROCESS_TERMINATE, false, processId);
                return handle != IntPtr.Zero;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (handle != IntPtr.Zero)
                    CloseHandle(handle);
            }
        }

        /// <summary>
        /// Reads Private Working Set (matching Task Manager's Memory column, avoiding shared DLL inflation - O9).
        /// Falls back to PrivateUsage or WorkingSetSize on older OS builds.
        /// </summary>
        public static long TryGetPrivateWorkingSetBytes(IntPtr hProcess, long fallbackBytes)
        {
            if (hProcess == IntPtr.Zero) return fallbackBytes;
            try
            {
                PROCESS_MEMORY_COUNTERS_EX2 ex2 = new PROCESS_MEMORY_COUNTERS_EX2();
                uint cb2 = (uint)Marshal.SizeOf(typeof(PROCESS_MEMORY_COUNTERS_EX2));
                ex2.cb = cb2;
                if (GetProcessMemoryInfo(hProcess, out ex2, cb2))
                {
                    ulong pws = ex2.PrivateWorkingSetSize.ToUInt64();
                    if (pws > 0) return (long)pws;
                    ulong priv = ex2.PrivateUsage.ToUInt64();
                    if (priv > 0) return (long)priv;
                }
            }
            catch { }

            try
            {
                PROCESS_MEMORY_COUNTERS_EX ex = new PROCESS_MEMORY_COUNTERS_EX();
                uint cb = (uint)Marshal.SizeOf(typeof(PROCESS_MEMORY_COUNTERS_EX));
                ex.cb = cb;
                if (GetProcessMemoryInfo(hProcess, out ex, cb))
                {
                    ulong priv = ex.PrivateUsage.ToUInt64();
                    if (priv > 0) return (long)priv;
                    ulong ws = ex.WorkingSetSize.ToUInt64();
                    if (ws > 0) return (long)ws;
                }
            }
            catch { }

            return fallbackBytes;
        }

        public static SystemMemoryInfo GetSystemMemoryInfo()
        {
            MEMORYSTATUSEX status = new MEMORYSTATUSEX();
            if (GlobalMemoryStatusEx(status))
            {
                return new SystemMemoryInfo
                {
                    TotalBytes = status.ullTotalPhys,
                    AvailableBytes = status.ullAvailPhys,
                    LoadPercent = (int)status.dwMemoryLoad
                };
            }
            return new SystemMemoryInfo();
        }

        public static void ApplyDarkTitleBar(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            try
            {
                int dark = 1;
                if (DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int)) != 0)
                {
                    DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1, ref dark, sizeof(int));
                }
                int corner = DWMWCP_ROUND;
                DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, sizeof(int));
            }
            catch { }
        }
    }
}
