using System;
using System.Threading;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace PrePlay
{
    /// <summary>
    /// Event-driven zero-CPU Steam game detector using HKCU\Software\Valve\Steam\RunningAppID,
    /// Win32 RegNotifyChangeKeyValue, and Steam process handle SYNCHRONIZE monitoring (O2).
    /// Includes start/stop debouncing so launcher handoffs don't flicker Game Mode (O7).
    /// </summary>
    public class SteamWatcher : IDisposable
    {
        public const string DefaultSteamRegPath = @"Software\Valve\Steam";

        private sealed class ProcessWaitHandle : WaitHandle
        {
            public ProcessWaitHandle(IntPtr nativeHandle)
            {
                SafeWaitHandle = new SafeWaitHandle(nativeHandle, true);
            }
        }

        private readonly string _regPath;
        private readonly Func<int> _customAppIdReader;
        private readonly Func<int, string> _customNameReader;
        private readonly int _startDebounceMs;
        private readonly int _stopDebounceMs;
        private readonly object _stateLock = new object();
        private readonly ManualResetEventSlim _stopEvent = new ManualResetEventSlim(false);
        private readonly AutoResetEvent _wakeEvent = new AutoResetEvent(false);

        private Thread _workerThread;
        private volatile bool _enabled;
        private volatile bool _disposed;
        private int _adoptAppId;
        private volatile int _confirmedAppId;

        public event Action<int, string> GameStarted;
        public event Action<int> GameStopped;
        public event Action<Exception> WatcherError;

        public SteamWatcher(string registrySubKey = DefaultSteamRegPath, int startDebounceMs = 1500, int stopDebounceMs = 8000)
        {
            _regPath = string.IsNullOrWhiteSpace(registrySubKey) ? DefaultSteamRegPath : registrySubKey;
            _startDebounceMs = Math.Max(0, startDebounceMs);
            _stopDebounceMs = Math.Max(0, stopDebounceMs);
        }

        public SteamWatcher(Func<int> customAppIdReader, Func<int, string> customNameReader, int startDebounceMs = 150, int stopDebounceMs = 350)
        {
            _regPath = DefaultSteamRegPath;
            _customAppIdReader = customAppIdReader;
            _customNameReader = customNameReader;
            _startDebounceMs = Math.Max(0, startDebounceMs);
            _stopDebounceMs = Math.Max(0, stopDebounceMs);
        }

        /// <summary>
        /// Tells the watcher to adopt an already-running Steam game from a persisted auto-session
        /// so GameStopped will fire when that game exits (K1). Call BEFORE setting Enabled = true.
        /// </summary>
        public void AdoptActiveGame(int appId)
        {
            int adopted = appId > 0 ? appId : 0;
            Interlocked.Exchange(ref _adoptAppId, adopted);
            _confirmedAppId = adopted;
        }

        /// <summary>
        /// The game that is running after start/stop debouncing. Unlike ReadRunningAppId it does not drop to 0
        /// during a launcher handoff, so decisions based on it cannot end Game Mode mid-game (K1).
        /// </summary>
        public int ConfirmedAppId
        {
            get { return _confirmedAppId; }
        }

        public void NotifyStateChanged()
        {
            if (_disposed) return;
            try { _wakeEvent.Set(); } catch { }
        }

        public bool Enabled
        {
            get { return _enabled; }
            set
            {
                lock (_stateLock)
                {
                    if (_disposed) return;
                    if (_enabled == value && (!value || (_workerThread != null && _workerThread.IsAlive)))
                        return;

                    _enabled = value;
                    if (value && (_workerThread == null || !_workerThread.IsAlive))
                    {
                        _workerThread = new Thread(WatchLoop);
                        _workerThread.IsBackground = true;
                        _workerThread.Name = "PrePlay.SteamWatcher";
                        _workerThread.Start();
                    }
                    try { _wakeEvent.Set(); } catch { }
                }
            }
        }

        public int ReadRunningAppId()
        {
            if (_customAppIdReader != null)
            {
                try
                {
                    int v = _customAppIdReader();
                    return v > 0 ? v : 0;
                }
                catch { return 0; }
            }

            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(_regPath, false))
                {
                    if (key == null) return 0;
                    object val = key.GetValue("RunningAppID");
                    if (val == null) return 0;
                    int appId = Convert.ToInt32(val);
                    if (appId <= 0) return 0;

                    // O2: If ActiveProcess subkey exists and Steam PID is dead/0 (crashed Steam), treat as 0
                    bool hasActiveKey;
                    int steamPid = ReadSteamActivePid(out hasActiveKey);
                    if (hasActiveKey && !IsProcessAlive(steamPid))
                        return 0;

                    return appId;
                }
            }
            catch
            {
                return 0;
            }
        }

        public string TryReadGameName(int appId)
        {
            if (appId <= 0) return null;
            if (_customNameReader != null)
            {
                try { return _customNameReader(appId); }
                catch { return null; }
            }

            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(_regPath + @"\Apps\" + appId, false))
                {
                    if (key == null) return null;
                    string name = key.GetValue("Name") as string;
                    return string.IsNullOrWhiteSpace(name) ? null : name.Trim();
                }
            }
            catch
            {
                return null;
            }
        }

        private int ReadSteamActivePid(out bool keyExists)
        {
            keyExists = false;
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(_regPath + @"\ActiveProcess", false))
                {
                    if (key == null) return 0;
                    keyExists = true;
                    object val = key.GetValue("pid");
                    if (val == null) return 0;
                    int pid = Convert.ToInt32(val);
                    return pid > 0 ? pid : 0;
                }
            }
            catch
            {
                return 0;
            }
        }

        private static bool IsProcessAlive(int pid)
        {
            if (pid <= 0) return false;
            IntPtr h = IntPtr.Zero;
            try
            {
                h = NativeMethods.OpenProcess(NativeMethods.SYNCHRONIZE, false, pid);
                if (h == IntPtr.Zero) return false;
                return NativeMethods.WaitForSingleObject(h, 0) != NativeMethods.WAIT_OBJECT_0;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (h != IntPtr.Zero)
                    NativeMethods.CloseHandle(h);
            }
        }

        private ProcessWaitHandle TryOpenSteamProcessWaitHandle(out int pid)
        {
            pid = 0;
            bool keyExists;
            int steamPid = ReadSteamActivePid(out keyExists);
            if (!keyExists || steamPid <= 0) return null;

            IntPtr h = NativeMethods.OpenProcess(NativeMethods.SYNCHRONIZE, false, steamPid);
            if (h == IntPtr.Zero) return null;

            if (NativeMethods.WaitForSingleObject(h, 0) == NativeMethods.WAIT_OBJECT_0)
            {
                NativeMethods.CloseHandle(h);
                return null;
            }

            pid = steamPid;
            return new ProcessWaitHandle(h);
        }

        private bool WaitDebounce(int durationMs)
        {
            if (durationMs <= 0) return _enabled && !_disposed;

            DateTime deadline = DateTime.UtcNow.AddMilliseconds(durationMs);
            while (_enabled && !_disposed)
            {
                int remaining = (int)(deadline - DateTime.UtcNow).TotalMilliseconds;
                if (remaining <= 0) break;
                WaitHandle.WaitAny(new WaitHandle[] { _stopEvent.WaitHandle, _wakeEvent }, remaining);
                if (!_enabled || _disposed) return false;
            }
            return _enabled && !_disposed;
        }

        private void WatchLoop()
        {
            IntPtr hKey = IntPtr.Zero;
            bool regArmed = false;
            int missingKeyBackoffMs = 5000;
            AutoResetEvent regEvent = new AutoResetEvent(false);
            ProcessWaitHandle steamProcWait = null;
            int watchedSteamPid = 0;

            int trackedAppId = 0;
            bool notifiedStart = false;
            bool wasEnabled = false;

            try
            {
                while (!_disposed)
                {
                    try
                    {
                        if (!_enabled)
                        {
                            CloseKey(ref hKey);
                            regArmed = false;
                            DisposeSteamHandle(ref steamProcWait, ref watchedSteamPid);
                            wasEnabled = false;
                            trackedAppId = 0;
                            _confirmedAppId = 0;
                            notifiedStart = false;
                            WaitHandle.WaitAny(new WaitHandle[] { _stopEvent.WaitHandle, _wakeEvent });
                            continue;
                        }

                        if (!wasEnabled)
                        {
                            wasEnabled = true;
                            int adoptedAppId = Interlocked.Exchange(ref _adoptAppId, 0);
                            int runningNow = ReadRunningAppId();
                            // K1: Track an adopted game even if it is gone by now, so its stop is debounced and reported too
                            trackedAppId = runningNow > 0 ? runningNow : adoptedAppId;
                            _confirmedAppId = trackedAppId;
                            notifiedStart = adoptedAppId > 0;
                        }

                        bool useRegistry = _customAppIdReader == null;
                        if (useRegistry)
                        {
                            if (hKey == IntPtr.Zero)
                            {
                                IntPtr opened;
                                int rc = NativeMethods.RegOpenKeyEx(
                                    NativeMethods.HKEY_CURRENT_USER,
                                    _regPath,
                                    0,
                                    NativeMethods.KEY_NOTIFY | NativeMethods.KEY_QUERY_VALUE,
                                    out opened);

                                if (rc == 0 && opened != IntPtr.Zero)
                                {
                                    hKey = opened;
                                    regArmed = false;
                                    missingKeyBackoffMs = 5000;
                                }
                                else
                                {
                                    if (trackedAppId > 0)
                                    {
                                        // Steam's key is gone while a game is tracked: treat it like a game exit
                                        if (WaitDebounce(_stopDebounceMs) && ReadRunningAppId() == 0)
                                            ReportStopped(ref trackedAppId, ref notifiedStart);
                                        continue;
                                    }

                                    // L1: Exponential backoff (5s -> 60s) when Steam isn't installed
                                    WaitHandle.WaitAny(new WaitHandle[] { _stopEvent.WaitHandle, _wakeEvent }, missingKeyBackoffMs);
                                    missingKeyBackoffMs = Math.Min(60000, missingKeyBackoffMs * 2);
                                    continue;
                                }
                            }

                            // L2: Arm RegNotifyChangeKeyValue only when not already armed (avoids stacking on wakeups)
                            if (!regArmed)
                            {
                                regEvent.Reset();
                                int notifyRc = NativeMethods.RegNotifyChangeKeyValue(
                                    hKey,
                                    false,
                                    NativeMethods.REG_NOTIFY_CHANGE_LAST_SET,
                                    regEvent.SafeWaitHandle.DangerousGetHandle(),
                                    true);

                                if (notifyRc != 0)
                                {
                                    CloseKey(ref hKey);
                                    regArmed = false;
                                    WaitHandle.WaitAny(new WaitHandle[] { _stopEvent.WaitHandle, _wakeEvent }, 2000);
                                    continue;
                                }
                                regArmed = true;
                            }
                        }

                        int currentAppId = ReadRunningAppId();

                        if (trackedAppId == 0 && currentAppId > 0)
                        {
                            if (!WaitDebounce(_startDebounceMs))
                                continue;

                            int confirmed = ReadRunningAppId();
                            if (confirmed > 0)
                            {
                                trackedAppId = confirmed;
                                _confirmedAppId = confirmed;
                                notifiedStart = true;
                                string gameName = TryReadGameName(confirmed);
                                Action<int, string> handler = GameStarted;
                                if (handler != null)
                                {
                                    try { handler(confirmed, gameName); } catch { }
                                }
                                continue;
                            }
                        }
                        else if (trackedAppId > 0 && currentAppId == 0)
                        {
                            if (!WaitDebounce(_stopDebounceMs))
                                continue;

                            int confirmed = ReadRunningAppId();
                            if (confirmed == 0)
                            {
                                DisposeSteamHandle(ref steamProcWait, ref watchedSteamPid);
                                ReportStopped(ref trackedAppId, ref notifiedStart);
                                continue;
                            }
                            else
                            {
                                trackedAppId = confirmed;
                                _confirmedAppId = confirmed;
                                continue;
                            }
                        }
                        else if (trackedAppId > 0 && currentAppId > 0 && currentAppId != trackedAppId)
                        {
                            trackedAppId = currentAppId;
                            _confirmedAppId = currentAppId;
                        }

                        // O2: While a game is tracked in registry mode, also wait on Steam's process handle (0% CPU)
                        if (useRegistry && trackedAppId > 0)
                        {
                            if (steamProcWait == null)
                            {
                                steamProcWait = TryOpenSteamProcessWaitHandle(out watchedSteamPid);
                            }
                        }
                        else
                        {
                            DisposeSteamHandle(ref steamProcWait, ref watchedSteamPid);
                        }

                        // Sleep at 0% CPU until Steam updates registry, Steam crashes/exits, toggle changes, or exit
                        if (useRegistry)
                        {
                            int signaled;
                            if (steamProcWait != null)
                            {
                                signaled = WaitHandle.WaitAny(new WaitHandle[] { _stopEvent.WaitHandle, _wakeEvent, regEvent, steamProcWait });
                                if (signaled == 3)
                                    DisposeSteamHandle(ref steamProcWait, ref watchedSteamPid);
                            }
                            else
                            {
                                signaled = WaitHandle.WaitAny(new WaitHandle[] { _stopEvent.WaitHandle, _wakeEvent, regEvent });
                            }

                            if (signaled == 2)
                                regArmed = false;
                        }
                        else
                        {
                            WaitHandle.WaitAny(new WaitHandle[] { _stopEvent.WaitHandle, _wakeEvent });
                        }
                    }
                    catch (Exception ex)
                    {
                        // O8: Recover cleanly inside loop instead of permanently killing watcher thread
                        Action<Exception> errHandler = WatcherError;
                        if (errHandler != null)
                        {
                            try { errHandler(ex); } catch { }
                        }
                        CloseKey(ref hKey);
                        regArmed = false;
                        DisposeSteamHandle(ref steamProcWait, ref watchedSteamPid);
                        WaitHandle.WaitAny(new WaitHandle[] { _stopEvent.WaitHandle, _wakeEvent }, 2000);
                    }
                }
            }
            finally
            {
                CloseKey(ref hKey);
                DisposeSteamHandle(ref steamProcWait, ref watchedSteamPid);
                try { regEvent.Dispose(); } catch { }
                lock (_stateLock)
                {
                    if (_workerThread == Thread.CurrentThread)
                        _workerThread = null;
                }
            }
        }

        private void ReportStopped(ref int trackedAppId, ref bool notifiedStart)
        {
            int previous = trackedAppId;
            bool report = notifiedStart;
            trackedAppId = 0;
            _confirmedAppId = 0;
            notifiedStart = false;

            Action<int> handler = GameStopped;
            if (report && handler != null)
            {
                try { handler(previous); } catch { }
            }
        }

        private static void DisposeSteamHandle(ref ProcessWaitHandle handle, ref int pid)
        {
            if (handle != null)
            {
                try { handle.Dispose(); } catch { }
                handle = null;
            }
            pid = 0;
        }

        private static void CloseKey(ref IntPtr hKey)
        {
            if (hKey != IntPtr.Zero)
            {
                try { NativeMethods.RegCloseKey(hKey); } catch { }
                hKey = IntPtr.Zero;
            }
        }

        public void Dispose()
        {
            Thread toJoin = null;
            lock (_stateLock)
            {
                if (_disposed) return;
                _disposed = true;
                _enabled = false;
                toJoin = _workerThread;
                try { _stopEvent.Set(); } catch { }
                try { _wakeEvent.Set(); } catch { }
            }

            bool exited = true;
            if (toJoin != null && toJoin.IsAlive)
            {
                exited = toJoin.Join(1500);
            }

            if (exited)
            {
                try { _stopEvent.Dispose(); } catch { }
                try { _wakeEvent.Dispose(); } catch { }
            }
        }
    }
}
