using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace PrePlay
{
    public static class ShortcutHelper
    {
        public static string[] GetDesktopShortcutNames()
        {
            return new string[] { "PrePlay.lnk", "PrePlay - Game Mode.lnk" };
        }

        public static string[] GetLegacyDesktopShortcutNames()
        {
            return new string[]
            {
                "PrePlay — Game Mode (1-Click).lnk",
                "PrePlay — Oyun Modu (Tek Tık).lnk"
            };
        }

        public static string CreateDesktopShortcuts()
        {
            string exePath = Assembly.GetExecutingAssembly().Location;
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string workDir = Path.GetDirectoryName(exePath);

            RemoveLegacyLanguageShortcuts(desktop);
            string appShortcut = Path.Combine(desktop, "PrePlay.lnk");
            string toggleShortcut = Path.Combine(desktop, "PrePlay - Game Mode.lnk");

            CreateShortcut(appShortcut, exePath, "", workDir, Strings.Get("ShortcutAppDesc"));
            CreateShortcut(toggleShortcut, exePath, "--toggle", workDir, Strings.Get("ShortcutToggleDesc"));

            return desktop;
        }

        public static bool IsPrePlayShortcut(string lnkPath)
        {
            if (string.IsNullOrWhiteSpace(lnkPath) || !File.Exists(lnkPath))
                return false;

            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null)
                return false;

            object shell = null;
            object shortcut = null;
            try
            {
                shell = Activator.CreateInstance(shellType);
                shortcut = shellType.InvokeMember(
                    "CreateShortcut",
                    BindingFlags.InvokeMethod,
                    null,
                    shell,
                    new object[] { lnkPath });
                Type scType = shortcut.GetType();
                object target = scType.InvokeMember("TargetPath", BindingFlags.GetProperty, null, shortcut, null);
                if (target == null)
                    return false;
                string targetName = Path.GetFileName(target.ToString());
                return string.Equals(targetName, "PrePlay.exe", StringComparison.OrdinalIgnoreCase) ||
                       string.Equals(targetName, "OyunOncesi.exe", StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
            finally
            {
                if (shortcut != null && Marshal.IsComObject(shortcut))
                    Marshal.FinalReleaseComObject(shortcut);
                if (shell != null && Marshal.IsComObject(shell))
                    Marshal.FinalReleaseComObject(shell);
            }
        }

        private static void RemoveLegacyLanguageShortcuts(string desktop)
        {
            string[] legacyNames = new string[]
            {
                "PrePlay.lnk",
                "PrePlay - Oyun Modu (Tek Tik).lnk",
                "PrePlay — Oyun Modu (Tek Tık).lnk",
                "PrePlay - Game Mode (One Click).lnk",
                "PrePlay — Game Mode (1-Click).lnk",
                "PrePlay - Oyun Modu.lnk"
            };
            foreach (string name in legacyNames)
            {
                try
                {
                    string path = Path.Combine(desktop, name);
                    if (File.Exists(path) && IsPrePlayShortcut(path))
                        File.Delete(path);
                }
                catch { }
            }
        }

        private static void CreateShortcut(string lnkPath, string targetPath, string arguments, string workingDir, string description)
        {
            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null)
                throw new InvalidOperationException(Strings.Get("ErrWScriptUnavailable"));

            object shell = Activator.CreateInstance(shellType);
            object shortcut = null;
            try
            {
                shortcut = shellType.InvokeMember(
                    "CreateShortcut",
                    BindingFlags.InvokeMethod,
                    null,
                    shell,
                    new object[] { lnkPath });

                Type scType = shortcut.GetType();
                scType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, new object[] { targetPath });
                scType.InvokeMember("Arguments", BindingFlags.SetProperty, null, shortcut, new object[] { arguments });
                scType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, shortcut, new object[] { workingDir });
                scType.InvokeMember("Description", BindingFlags.SetProperty, null, shortcut, new object[] { description });
                scType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, shortcut, new object[] { targetPath + ",0" });
                scType.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
            }
            finally
            {
                if (shortcut != null && Marshal.IsComObject(shortcut))
                    Marshal.FinalReleaseComObject(shortcut);
                if (shell != null && Marshal.IsComObject(shell))
                    Marshal.FinalReleaseComObject(shell);
            }
        }
    }
}
