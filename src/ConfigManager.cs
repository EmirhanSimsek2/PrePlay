using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace PrePlay
{
    public class ConfigManager
    {
        private readonly string _dataDir;
        private readonly string _configPath;
        private readonly string _sessionPath;
        private readonly string _logPath;
        private readonly JavaScriptSerializer _serializer;
        private readonly object _ioLock = new object();
        private bool _configRecoveredFromBackup;

        public string LastError { get; private set; }

        /// <summary>
        /// Safe, common heavy background apps suggested by one-click selection.
        /// Deliberately excludes DRM game launchers, active voice-chat (Discord), document editors
        /// (Word/Excel/VS), and container/sync backends that risk data loss or break running games.
        /// </summary>
        public static readonly HashSet<string> SuggestedHeavyApps = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            // Browsers
            "chrome", "msedge", "firefox", "opera", "opera_gx", "brave", "vivaldi", "arc", "zen",
            "waterfox", "librewolf", "floorp", "thorium", "chromium", "yandex",
            // Messaging & Mail (non-game voice)
            "slack", "teams", "ms-teams", "telegram", "whatsapp", "whatsapp.root", "skype", "zoom",
            "signal", "viber", "thunderbird", "ciscocollabhost", "loom",
            // Media & Music
            "spotify", "spotifylauncher", "itunes", "applemusic", "tidal", "deezer",
            "vlc", "potplayermini64", "mpv", "mpc-hc64", "mpc-be64", "stremio", "plex", "jellyfinmediaplayer",
            // Notes, Adobe Helpers & Heavy Desktop Extras
            "notion", "obsidian",
            "creative cloud", "ccxprocess", "coresync", "adobeipcbroker", "cclibrary", "adobe desktop service",
            "lively", "powertoys", "todoist", "ticktick", "evernote", "anytype", "logseq"
        };

        /// <summary>
        /// Document/project editing apps that frequently hold unsaved user work.
        /// </summary>
        public static readonly HashSet<string> DocumentEditorApps = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "winword", "excel", "powerpnt", "outlook", "olk", "onenote",
            "notepad", "notepad++", "mspaint", "wordpad",
            "code", "vscodium", "cursor", "windsurf", "antigravity", "zed", "sublime_text",
            "devenv", "rider64", "idea64", "pycharm64", "webstorm64", "clion64", "goland64",
            "datagrip64", "phpstorm64", "rubymine64", "studio64",
            "figma", "photoshop", "illustrator", "premiere", "afterfx", "blender", "gimp-2.10", "krita",
            "obs64", "davinci resolve"
        };

        public ConfigManager(string customDataDir = null)
        {
            if (!string.IsNullOrEmpty(customDataDir))
            {
                _dataDir = customDataDir;
            }
            else
            {
                string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                _dataDir = Path.Combine(localAppData, "PrePlay");
                MigrateLegacyDataDir(Path.Combine(localAppData, "OyunOncesi"), _dataDir);
            }

            _configPath = Path.Combine(_dataDir, "config.json");
            _sessionPath = Path.Combine(_dataDir, "session.json");
            _logPath = Path.Combine(_dataDir, "error.log");
            _serializer = new JavaScriptSerializer();
        }

        private static void MigrateLegacyDataDir(string legacyDir, string newDir)
        {
            try
            {
                if (!Directory.Exists(legacyDir)) return;
                if (File.Exists(Path.Combine(newDir, "config.json"))) return;
                Directory.CreateDirectory(newDir);
                foreach (string name in new string[] { "config.json", "session.json" })
                {
                    string src = Path.Combine(legacyDir, name);
                    string dst = Path.Combine(newDir, name);
                    if (File.Exists(src) && !File.Exists(dst))
                        File.Copy(src, dst, false);
                }
            }
            catch { }
        }

        public string DataDirectory { get { return _dataDir; } }
        public string LogFilePath { get { return _logPath; } }

        public void LogError(string context, Exception ex)
        {
            string msg = ex != null ? ex.ToString() : "Unknown error";
            LogMessage("ERROR [" + context + "]: " + msg);
        }

        public void LogMessage(string message)
        {
            lock (_ioLock)
            {
                try
                {
                    Directory.CreateDirectory(_dataDir);
                    if (File.Exists(_logPath))
                    {
                        FileInfo logInfo = new FileInfo(_logPath);
                        if (logInfo.Length >= 1024 * 1024)
                        {
                            string rotated = _logPath + ".1";
                            if (File.Exists(rotated))
                                File.Delete(rotated);
                            File.Move(_logPath, rotated);
                        }
                    }
                    string line = string.Format("[{0:yyyy-MM-dd HH:mm:ss}] {1}{2}", DateTime.Now, message, Environment.NewLine);
                    File.AppendAllText(_logPath, line, Encoding.UTF8);
                }
                catch { }
            }
        }

        public AppConfig LoadConfig()
        {
            AppConfig loaded = ReadJsonWithBackup<AppConfig>(_configPath);
            if (loaded != null)
            {
                if (loaded.SelectedProcessNames == null)
                    loaded.SelectedProcessNames = new List<string>();
                if (loaded.SavedRules == null)
                    loaded.SavedRules = new List<SavedAppRule>();
                if (loaded.IgnoredApps == null)
                    loaded.IgnoredApps = new List<SavedAppRule>();
                if (string.IsNullOrWhiteSpace(loaded.Language))
                    loaded.Language = "en";

                // Migrate legacy v1.0 SelectedProcessNames into SavedRules cleanly
                if (loaded.SavedRules.Count == 0 && loaded.SelectedProcessNames.Count > 0)
                {
                    foreach (string name in loaded.SelectedProcessNames)
                    {
                        if (string.IsNullOrWhiteSpace(name)) continue;
                        loaded.SavedRules.Add(new SavedAppRule
                        {
                            RuleKey = name.Trim().ToLowerInvariant(),
                            ProcessName = name.Trim(),
                            ExecutablePath = null,
                            DisplayName = name.Trim()
                        });
                    }
                }
                return loaded;
            }
            return new AppConfig();
        }

        public bool SaveConfig(AppConfig config)
        {
            // Keep legacy field synced for readability
            if (config.SavedRules != null)
            {
                List<string> names = new List<string>();
                HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (SavedAppRule r in config.SavedRules)
                {
                    if (r != null && !string.IsNullOrWhiteSpace(r.ProcessName) && seen.Add(r.ProcessName))
                        names.Add(r.ProcessName);
                }
                config.SelectedProcessNames = names;
            }
            return WriteJsonAtomically(_configPath, config, "SaveConfig");
        }

        public GameModeSession LoadSession()
        {
            GameModeSession session = ReadJsonWithBackup<GameModeSession>(_sessionPath);
            if (session != null)
            {
                if (session.ClosedApps == null) session.ClosedApps = new List<ClosedAppRecord>();
                if (session.Warnings == null) session.Warnings = new List<string>();
                if (session.PendingRestores == null) session.PendingRestores = new List<ClosedAppRecord>();
                session.ClosedApps.RemoveAll(a => a == null);
                session.PendingRestores.RemoveAll(a => a == null);
                return session;
            }
            return new GameModeSession();
        }

        public bool SaveSession(GameModeSession session)
        {
            return WriteJsonAtomically(_sessionPath, session, "SaveSession");
        }

        private T ReadJsonWithBackup<T>(string path) where T : class
        {
            lock (_ioLock)
            {
                string[] candidates = new string[] { path, path + ".bak" };
                foreach (string candidate in candidates)
                {
                    try
                    {
                        if (File.Exists(candidate))
                        {
                            string json = File.ReadAllText(candidate, Encoding.UTF8);
                            if (string.IsNullOrWhiteSpace(json)) continue;
                            T obj = _serializer.Deserialize<T>(json);
                            if (obj != null)
                            {
                                if (typeof(T) == typeof(AppConfig))
                                {
                                    _configRecoveredFromBackup = candidate == path + ".bak";
                                }
                                return obj;
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        LogError("ReadJson(" + Path.GetFileName(candidate) + ")", ex);
                    }
                }
                return null;
            }
        }

        /// <summary>
        /// Atomic write using a flushed temporary file, backup recovery, and transient lock retry.
        /// </summary>
        private bool WriteJsonAtomically(string path, object data, string context)
        {
            lock (_ioLock)
            {
                Exception lastEx = null;
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    try
                    {
                        Directory.CreateDirectory(_dataDir);
                        string json = FormatJson(_serializer.Serialize(data));
                        byte[] bytes = new UTF8Encoding(false).GetBytes(json);
                        string tmpPath = path + ".tmp";
                        string bakPath = path + ".bak";

                        using (FileStream fs = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None))
                        {
                            fs.Write(bytes, 0, bytes.Length);
                            fs.Flush(true);
                        }

                        if (File.Exists(path))
                        {
                            if (context == "SaveConfig" && path == _configPath && _configRecoveredFromBackup)
                            {
                                string corruptPath = _configPath + ".corrupt-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                                File.Move(path, corruptPath);
                                File.Move(tmpPath, path);
                            }
                            else
                            {
                                File.Replace(tmpPath, path, bakPath, true);
                            }
                        }
                        else
                        {
                            File.Move(tmpPath, path);
                        }
                        if (context == "SaveConfig" && path == _configPath)
                            _configRecoveredFromBackup = false;
                        LastError = null;
                        return true;
                    }
                    catch (IOException ex)
                    {
                        lastEx = ex;
                        if (attempt == 0)
                            System.Threading.Thread.Sleep(120);
                    }
                    catch (Exception ex)
                    {
                        lastEx = ex;
                        break;
                    }
                }

                LastError = lastEx != null ? lastEx.Message : "IO error";
                LogError(context, lastEx);
                return false;
            }
        }

        public static string FormatBytes(long bytes)
        {
            if (bytes < 0) bytes = 0;
            const double KB = 1024.0;
            const double MB = KB * 1024.0;
            const double GB = MB * 1024.0;

            if (bytes >= GB)
                return string.Format("{0:0.00} GB", bytes / GB);
            if (bytes >= MB)
                return string.Format("{0:0.0} MB", bytes / MB);
            if (bytes >= KB)
                return string.Format("{0:0} KB", bytes / KB);
            return string.Format("{0} B", bytes);
        }

        public static string FormatBytes(ulong bytes)
        {
            const double GB = 1024.0 * 1024.0 * 1024.0;
            const double MB = 1024.0 * 1024.0;
            if (bytes >= (ulong)GB)
                return string.Format("{0:0.0} GB", bytes / GB);
            return string.Format("{0:0} MB", bytes / MB);
        }

        private static string FormatJson(string json)
        {
            if (string.IsNullOrEmpty(json)) return "{}";
            StringBuilder sb = new StringBuilder();
            bool inQuotes = false;
            bool escaped = false;
            int indent = 0;

            for (int i = 0; i < json.Length; i++)
            {
                char ch = json[i];
                if (escaped)
                {
                    sb.Append(ch);
                    escaped = false;
                    continue;
                }
                if (ch == '\\' && inQuotes)
                {
                    sb.Append(ch);
                    escaped = true;
                    continue;
                }
                if (ch == '"')
                {
                    inQuotes = !inQuotes;
                    sb.Append(ch);
                    continue;
                }
                if (!inQuotes)
                {
                    if (ch == '{' || ch == '[')
                    {
                        sb.Append(ch);
                        sb.AppendLine();
                        indent++;
                        sb.Append(new string(' ', indent * 2));
                        continue;
                    }
                    if (ch == '}' || ch == ']')
                    {
                        sb.AppendLine();
                        indent = Math.Max(0, indent - 1);
                        sb.Append(new string(' ', indent * 2));
                        sb.Append(ch);
                        continue;
                    }
                    if (ch == ',')
                    {
                        sb.Append(ch);
                        sb.AppendLine();
                        sb.Append(new string(' ', indent * 2));
                        continue;
                    }
                    if (ch == ':')
                    {
                        sb.Append(": ");
                        continue;
                    }
                }
                sb.Append(ch);
            }
            return sb.ToString();
        }
    }
}
