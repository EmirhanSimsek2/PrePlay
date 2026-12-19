using System;
using System.IO;
using Microsoft.Win32;

namespace PrePlay
{
    public static class StartupManager
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValueName = "PrePlay";

        public static string BuildStartupCommand(string exePath)
        {
            if (string.IsNullOrWhiteSpace(exePath))
                return null;
            return "\"" + exePath + "\" --minimized";
        }

        public static string GetRegisteredCommand()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                {
                    if (key == null)
                        return null;
                    object value = key.GetValue(RunValueName, null);
                    return value == null ? null : value.ToString();
                }
            }
            catch
            {
                return null;
            }
        }

        public static bool CommandsNeedReconcile(string registered, string expected)
        {
            return !string.Equals(registered, expected, StringComparison.OrdinalIgnoreCase);
        }

        public static bool Reconcile(bool enabled)
        {
            string exePath = System.Reflection.Assembly.GetEntryAssembly().Location;
            string expected = BuildStartupCommand(exePath);
            string registered = GetRegisteredCommand();
            if (enabled)
            {
                if (string.Equals(registered, expected, StringComparison.OrdinalIgnoreCase))
                    return true;
                return SetEnabled(true);
            }
            if (string.IsNullOrEmpty(registered))
                return true;
            return SetEnabled(false);
        }

        public static bool SetEnabled(bool enabled)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKeyPath))
                {
                    if (key == null)
                        return false;

                    if (enabled)
                    {
                        string exePath = System.Reflection.Assembly.GetEntryAssembly().Location;
                        if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
                            return false;
                        key.SetValue(RunValueName, BuildStartupCommand(exePath), RegistryValueKind.String);
                    }
                    else
                    {
                        key.DeleteValue(RunValueName, false);
                    }
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }
    }
}
