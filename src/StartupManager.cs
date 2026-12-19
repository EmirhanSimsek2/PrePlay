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
