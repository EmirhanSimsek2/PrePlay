using System;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace PrePlay
{
    public static class Program
    {
        private const string MutexName = "Local\\PrePlay_SingleInstance_Mutex";
        private const string ShowEventName = "Local\\PrePlay_ShowWindow_Event";
        private const string ToggleEventName = "Local\\PrePlay_ToggleMode_Event";

        [STAThread]
        public static void Main(string[] args)
        {
            bool toggleArg = false;
            bool minimizedArg = false;

            if (args != null)
            {
                foreach (string arg in args)
                {
                    if (string.Equals(arg, "--toggle", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(arg, "/toggle", StringComparison.OrdinalIgnoreCase))
                    {
                        toggleArg = true;
                    }
                    else if (string.Equals(arg, "--minimized", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(arg, "/minimized", StringComparison.OrdinalIgnoreCase))
                    {
                        minimizedArg = true;
                    }
                }
            }

            ConfigManager configManager = new ConfigManager();
            AppConfig initialCfg = configManager.LoadConfig();
            Strings.CurrentLanguage = initialCfg.Language;

            bool createdNew;
            using (Mutex mutex = new Mutex(true, MutexName, out createdNew))
            {
                if (!createdNew)
                {
                    string evtName = toggleArg ? ToggleEventName : ShowEventName;
                    for (int attempt = 0; attempt < 8; attempt++)
                    {
                        try
                        {
                            using (EventWaitHandle evt = EventWaitHandle.OpenExisting(evtName, EventWaitHandleRights.Modify))
                            {
                                evt.Set();
                                return;
                            }
                        }
                        catch
                        {
                            Thread.Sleep(100);
                        }
                    }
                    return;
                }

                StartupManager.Reconcile(initialCfg.StartWithWindows);

                EventWaitHandle showEvent = CreateCurrentUserEvent(ShowEventName);
                EventWaitHandle toggleEvent = CreateCurrentUserEvent(ToggleEventName);
                ManualResetEventSlim stopIpc = new ManualResetEventSlim(false);

                Application app = new Application();
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;

                MainWindow mainWindow = null;
                bool showingErrorDialog = false;
                DateTime lastErrorDialogUtc = DateTime.MinValue;
                app.DispatcherUnhandledException += delegate(object s, DispatcherUnhandledExceptionEventArgs e)
                {
                    configManager.LogError("DispatcherUnhandledException", e.Exception);
                    e.Handled = true;

                    if (showingErrorDialog || (DateTime.UtcNow - lastErrorDialogUtc).TotalSeconds < 10)
                        return;

                    showingErrorDialog = true;
                    lastErrorDialogUtc = DateTime.UtcNow;
                    try
                    {
                        // O13: Never steal fullscreen game focus with a modal MessageBox during Steam Game Mode
                        if (mainWindow != null && mainWindow.IsSteamGameModeActive)
                        {
                            mainWindow.NotifyErrorInTray(e.Exception.Message);
                        }
                        else
                        {
                            MessageBox.Show(
                                Strings.Format("DialogCrashBody", e.Exception.Message, configManager.LogFilePath),
                                Strings.Get("DialogCrashTitle"),
                                MessageBoxButton.OK,
                                MessageBoxImage.Warning);
                        }
                    }
                    finally
                    {
                        showingErrorDialog = false;
                    }
                };

                AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e)
                {
                    configManager.LogError("AppDomainUnhandledException", e.ExceptionObject as Exception);
                };

                TaskScheduler.UnobservedTaskException += delegate(object s, UnobservedTaskExceptionEventArgs e)
                {
                    configManager.LogError("UnobservedTaskException", e.Exception);
                    e.SetObserved();
                };

                ProcessManager processManager = new ProcessManager();
                TrayManager trayManager = new TrayManager();
                mainWindow = new MainWindow(configManager, processManager, trayManager);

                Thread ipcThread = new Thread(delegate()
                {
                    WaitHandle[] handles = new WaitHandle[] { showEvent, toggleEvent, stopIpc.WaitHandle };
                    while (true)
                    {
                        try
                        {
                            int idx = WaitHandle.WaitAny(handles);
                            if (idx == 0)
                            {
                                mainWindow.Dispatcher.BeginInvoke(new Action(mainWindow.ShowAndActivate));
                            }
                            else if (idx == 1)
                            {
                                mainWindow.TriggerToggleFromExternal();
                            }
                            else
                            {
                                break;
                            }
                        }
                        catch
                        {
                            break;
                        }
                    }
                });
                ipcThread.IsBackground = true;
                ipcThread.Start();

                if (toggleArg)
                {
                    mainWindow.TriggerToggleFromExternal();
                }
                else if (!minimizedArg)
                {
                    mainWindow.Show();
                }

                app.Run();

                try
                {
                    stopIpc.Set();
                    showEvent.Dispose();
                    toggleEvent.Dispose();
                    stopIpc.Dispose();
                }
                catch { }
            }
        }

        private static EventWaitHandle CreateCurrentUserEvent(string name)
        {
            try
            {
                EventWaitHandleSecurity security = new EventWaitHandleSecurity();
                using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
                {
                    if (identity != null && identity.User != null)
                    {
                        security.AddAccessRule(new EventWaitHandleAccessRule(
                            identity.User,
                            EventWaitHandleRights.FullControl,
                            AccessControlType.Allow));
                    }
                }
                bool created;
                return new EventWaitHandle(false, EventResetMode.AutoReset, name, out created, security);
            }
            catch
            {
                return new EventWaitHandle(false, EventResetMode.AutoReset, name);
            }
        }
    }
}
