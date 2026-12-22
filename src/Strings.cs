using System;
using System.Collections.Generic;

namespace PrePlay
{
    public static class Strings
    {
        private static string _lang = "en";

        public static string CurrentLanguage
        {
            get { return _lang; }
            set
            {
                _lang = string.Equals(value, "tr", StringComparison.OrdinalIgnoreCase) ? "tr" : "en";
            }
        }

        public static bool IsTurkish
        {
            get { return _lang == "tr"; }
        }

        private static readonly Dictionary<string, string> En = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            // Brand & Header
            { "AppTitle", "PrePlay" },
            { "AppTagline", "Safely clear background apps in one click before gaming" },
            { "SysRamFormat", "System RAM: {0} / {1} ({2}%)" },
            { "SysRamUnknown", "System RAM: --" },
            { "LangSwitchTooltip", "Switch interface language (English / Türkçe)" },
            { "AdminWarning", "Warning: Running as Administrator. Standard user mode is recommended for safety; auto-restore from user folders is restricted." },

            // Hero Card
            { "HeroReady", "Game Mode Ready" },
            { "HeroActive", "Game Mode Active" },
            { "BtnStart", "Start Game Mode" },
            { "BtnStarting", "Closing..." },
            { "BtnStop", "End Game Mode" },
            { "BtnProcessing", "Working..." },
            { "HeroSubReadySelected", "{0} selected running app(s) ready to close • Est. {1} private RAM to free." },
            { "HeroSubReadyRulesOffline", "You have {0} saved rule(s), none currently running. Select apps below to add more." },
            { "HeroSubReadyEmpty", "Check the apps you want closed below, or click 'Select Suggested'." },
            { "HeroSubActiveClosed", "{0} app(s) ({1} proc) closed • {2} private RAM freed{3}{4}." },
            { "HeroSubActiveGain", " (system gain: {0})" },
            { "HeroSubActiveSkippedSuffix", " • {0} app(s) skipped for data safety" },
            { "HeroSubActiveOnlySkipped", "{0} app(s) kept open for data safety because their window did not close." },
            { "HeroSubActiveNone", "Game Mode active. No selected apps were running." },

            // Toggles
            { "ToggleRestore", "Automatically restore closed apps when exiting Game Mode" },
            { "ToggleRestoreHintOn", "On: Closed apps will relaunch automatically when you end Game Mode." },
            { "ToggleRestoreHintOff", "Off: Apps stay closed when you end Game Mode (you can still restore individually)." },
            { "CheckProtectUnsaved", "Data protection" },
            { "CheckProtectUnsavedTip", "Never force-kill an app whose window stays open after WM_CLOSE (e.g. 'Save changes?' prompt)." },
            { "StatusProtectOn", "Data protection enabled: windows that refuse to close won't be force-killed." },
            { "StatusProtectOff", "Data protection disabled: windows that don't close will be terminated after timeout." },
            { "CheckAutoSteam", "Auto Steam mode" },
            { "CheckAutoSteamTip", "Automatically starts Game Mode when a Steam game launches and restores apps when you exit the game (0% CPU via Steam registry watcher)." },
            { "StatusAutoSteamOn", "Steam auto-detection enabled: Game Mode will start automatically when you launch a Steam game." },
            { "StatusAutoSteamOff", "Steam auto-detection disabled." },
            { "CheckStartWithWindows", "Start with Windows (minimized)" },
            { "CheckStartWithWindowsTip", "Adds PrePlay to the current user's Windows startup entry." },
            { "StatusStartupEnabled", "PrePlay will start with Windows minimized to the tray." },
            { "StatusStartupDisabled", "PrePlay will no longer start with Windows." },
            { "StatusStartupUpdateFailed", "Windows startup setting could not be updated." },
            { "CheckGracefulClose", "Graceful close first" },
            { "CheckGracefulCloseTip", "Try WM_CLOSE before force termination." },
            { "CheckMinimizeToTray", "Minimize to tray on close" },
            { "CheckMinimizeToTrayTip", "Keep PrePlay running in the tray instead of exiting when the window closes." },
            { "StatusAdvancedSettingsSaved", "Advanced settings saved." },
            { "HeroActiveSteam", "Game Mode Active (Steam: {0})" },
            { "HeroActiveSteamGeneric", "Game Mode Active (Steam)" },
            { "SteamAutoStartMsg", "Steam game detected{0} • {1}" },
            { "SteamAutoStopMsg", "Steam game exited • {0}" },
            { "SteamSkippedEditor", "{0} was skipped during automatic Steam Game Mode to avoid interrupting document work." },
            { "ClosedForceTerminated", " • Force terminated" },
            { "ClosedMultipleInstances", " • Several instances were running; only one can be restored" },
            { "ClosedInterrupted", "Closing was interrupted — can be restored" },
            { "ClosedGracefully", " • Cleanly closed" },

            // Failed Restore Panel
            { "FailedRestoreTitle", "Apps That Couldn't Be Restored — You Can Retry" },
            { "BtnDismiss", "Dismiss" },
            { "BtnRetry", "Retry" },
            { "FailedRestoreGeneric", "Failed to relaunch application" },

            // Metrics
            { "MetricRamReady", "Estimated Private RAM" },
            { "MetricRamActive", "Private RAM Freed" },
            { "MetricRamTipReady", "Sum of Private Working Set memory for selected running apps" },
            { "MetricRamTipActive", "Sum of Private Working Set memory for closed processes" },
            { "MetricRamTipSystemGain", "Actual available system RAM gain: {0}" },
            { "MetricCpuReady", "Estimated CPU (Live)" },
            { "MetricCpuActive", "CPU Freed (Est.)" },
            { "MetricAppsReady", "Selected (Running)" },
            { "MetricAppsActive", "Apps Closed" },
            { "MetricAppsValue", "{0} ({1} proc)" },

            // Tabs & Toolbar
            { "TabSummary", "Closed Summary" },
            { "TabRunning", "Still Running" },
            { "SearchPlaceholder", "Search apps or processes..." },
            { "CheckBackground", "Background" },
            { "CheckBackgroundTip", "Also list windowless user background apps (tray utilities, etc.)" },
            { "BtnSuggest", "Select Suggested" },
            { "BtnSuggestTip", "Selects safe heavy background apps like browsers, Spotify, chat, torrents & cloud tools (excludes editors and game launchers)" },
            { "BtnSelectAll", "Select All" },
            { "BtnSelectAllTip", "Selects all currently visible apps (skips Editor apps for safety; use Ctrl+A or Shift+Click for quick selection)" },
            { "BtnClear", "Clear" },
            { "BtnClearTip", "Clears selected apps (when searching, clears only matching visible apps)" },
            { "BtnRefresh", "Refresh" },
            { "OfflineSavedLabel", "Saved (not running):" },
            { "RemoveRuleTip", "Remove from saved list" },
            { "IgnoredStripLabel", "Hidden (always kept):" },
            { "UnhideAppTip", "Show this app in the list again" },
            { "MenuIgnoreApp", "Always keep running (Hide from list)" },
            { "MenuOpenLocation", "Open file location" },

            // List items
            { "EmptySummary", "No apps were closed in this session." },
            { "EmptyRunning", "No user applications found." },
            { "EmptySearch", "No running apps match your search." },
            { "BadgeSuggested", "Suggested" },
            { "BadgeEditor", "Editor" },
            { "BadgeEditorTip", "Editor app: when Data protection is on, unsaved windows won't be force-killed" },
            { "BadgeLauncher", "Game / Launcher" },
            { "BadgeLauncherTip", "Protected during gameplay: skipped by Select All and never closed automatically" },
            { "BadgeProtected", "Protected" },
            { "BadgeProtectedTip", "Skipped to prevent losing unsaved data" },
            { "BadgeRestored", "Restored ✓" },
            { "BtnRestore", "Restore" },
            { "BtnCloseSkippedTip", "Asks the app to close normally; it stays open if it has unsaved work" },
            { "BtnForceClose", "Force Close" },
            { "BtnForceCloseTip", "Use only if you are sure no unsaved work will be lost or the app is frozen" },
            { "BtnCloseNow", "Close" },
            { "ProcCountFormat", "{0} • {1} processes" },
            { "ClosedCountFormat", "{0} • {1} proc closed{2}" },
            { "CpuTip", "Live estimated CPU usage (3-sample moving average)" },
            { "RamTip", "Private Working Set memory" },

            // Footer & Shortcuts
            { "FooterDefault", "Selections are saved automatically. Closing (X) minimizes to the system tray." },
            { "BtnShortcuts", "Create Desktop Shortcuts" },
            { "BtnShortcutsTip", "Creates both app and one-click Game Mode toggle shortcuts on your Desktop" },
            { "BtnMinimizeTray", "Minimize to Tray" },
            { "StatusRefreshed", "Refreshing list..." },
            { "StatusShortcutsCreated", "Created 'PrePlay' and 'PrePlay — Game Mode (1-Click)' shortcuts on your Desktop." },
            { "StatusShortcutsFailed", "Could not create shortcuts: {0}" },
            { "StatusSuggestedAdded", "Added {0} safe suggested app(s) to your close list." },
            { "StatusSuggestedNone", "All running suggested apps are already selected (or none are open)." },
            { "StatusSelectAllAdded", "Selected {0} visible app(s)." },
            { "StatusSelectAllAddedSkippedEditors", "Selected {0} visible app(s) ({1} editor/launcher app(s) skipped for safety)." },
            { "StatusSelectAllNone", "All visible safe apps are already selected." },
            { "StatusStaleSessionCleared", "Previous session from before system restart was cleared." },
            { "StatusStaleSessionRetained", "Previous closed-app session was retained. Review it in the retry panel below." },
            { "StatusCleared", "Close list cleared." },
            { "StatusClearedFiltered", "Cleared {0} visible app(s) from selection (other saved rules kept)." },
            { "StatusAppIgnored", "{0} hidden and added to 'Always keep running'." },
            { "StatusAppUnhidden", "{0} restored to the app list." },
            { "StatusRestoringOne", "Relaunching {0}..." },
            { "StatusConfigSaveErr", "Could not save settings: {0}" },
            { "StatusSessionSaveErr", "Could not save session: {0}" },
            { "StatusFileAccessErr", "file access error" },
            { "StatusRestoredOne", "{0} relaunched." },
            { "StatusRestoreOneFail", "Could not relaunch {0}{1}" },
            { "StatusRetryFail", "Could not relaunch {0} again{1}" },
            { "StatusClosedExtra", "{0} closed (+{1} private RAM)." },
            { "StatusForceClosed", "{0} force-closed (+{1} private RAM)." },
            { "StatusClosedOne", "{0} closed (+{1} private RAM)." },
            { "StatusCloseNowNone", "{0} was not closed (it is protected or no longer running)." },
            { "StatusPlanSaveFailed", "Nothing was closed: the restore record could not be saved ({0})." },
            { "StatusForceCloseNone", "Could not close {0} (may already be closed)." },
            { "StatusSelectOneFirst", "Select at least one app to close first." },
            { "StatusGenericError", "Error: {0}" },
            { "StatusUnknownError", "Unknown error" },

            // Game Mode notifications
            { "MsgActivated", "{0} app(s) closed • {1} private RAM freed{2}." },
            { "MsgActivatedSkippedSuffix", " ({0} skipped for data safety)" },
            { "MsgActivatedOnlySkipped", "{0} app(s) kept open for data safety because their window did not close." },
            { "MsgActivatedNone", "Game Mode activated (none of the selected apps were running)." },
            { "MsgDeactivatedRestored", "Game Mode ended • {0} app(s) relaunched." },
            { "MsgDeactivatedAlreadyRunning", "Game Mode ended (apps were already running)." },
            { "MsgDeactivatedNoneToRestore", "Game Mode ended (no closed apps to restore)." },
            { "MsgDeactivatedNoRestore", "Game Mode ended (auto-restore is off, apps stayed closed)." },
            { "MsgDeactivatedPartialFail", "{0} app(s) relaunched, {1} failed: {2}" },

            // Tray & Dialogs
            { "TrayTooltipReady", "PrePlay — Ready" },
            { "TrayTooltipActive", "PrePlay — ACTIVE" },
            { "TraySummaryShort", "{0} RAM freed ({1} apps)" },
            { "TrayToggleStart", "Start Game Mode" },
            { "TrayToggleStop", "End Game Mode" },
            { "TrayRestoreOnExit", "Restore apps when Game Mode ends" },
            { "TrayAutoSteam", "Auto-start with Steam games" },
            { "TrayShowWindow", "Show Window" },
            { "TrayExit", "Exit" },
            { "TrayMinimizedBalloon", "Minimized to the system tray. Right-click the tray icon to toggle Game Mode in one click." },
            { "TrayBusyBalloon", "Operation in progress, please wait..." },
            { "TraySelectFirstBalloon", "Select the apps you want to close first." },
            { "TrayActiveTitle", "Game Mode Active" },
            { "TrayEndedTitle", "Game Mode Ended" },
            { "TrayPartialFailTitle", "Some Apps Could Not Be Restored" },
            { "TrayExitBusyBalloon", "Cannot exit while an operation is in progress, please wait." },

            { "DialogExitTitle", "PrePlay — Exit" },
            { "DialogExitBody", "Game Mode is still active. Restore closed apps before exiting?\n\n• Yes: Restore apps and exit\n• No: Exit without restoring (session is saved)\n• Cancel: Stay open" },
            { "DialogExitFailTitle", "PrePlay — Restore Warning" },
            { "DialogExitFailBody", "The following apps could not be restored:\n• {0}\n\nExit anyway?" },
            { "DialogForceTitle", "PrePlay — Confirm Force Close" },
            { "DialogForceBody", "Are you sure you want to force-close '{0}'?\n\nUnsaved work or open documents may be lost." },
            { "DialogClearTitle", "PrePlay — Clear Close List" },
            { "DialogClearBody", "This will also remove {0} saved app rule(s) that are not currently running.\n\nClear all saved rules?" },
            { "DialogCrashTitle", "PrePlay — Error" },
            { "DialogCrashBody", "An unexpected error occurred:\n{0}\n\nDetails: {1}" },

            // Shortcuts
            { "ShortcutAppName", "PrePlay.lnk" },
            { "ShortcutAppDesc", "PrePlay — Lightweight Background App Manager" },
            { "ShortcutToggleName", "PrePlay — Game Mode (1-Click).lnk" },
            { "ShortcutToggleDesc", "Toggle PrePlay Game Mode in one click" },

            // ProcessManager Messages
            { "ErrWindowHung", "App is not responding (may be frozen) — skipped for safety" },
            { "ErrWindowStillOpen", "Window did not close (unsaved work or prompt may be open) — skipped for safety" },
            { "ErrProcsFailed", "{0} process(es) could not be closed (protected or higher privilege)" },
            { "ErrElevatedRestoreBlocked", "Blocked for safety: auto-restore from user folders is disabled while running as Administrator" },
            { "ErrUnsafePath", "Invalid or unsafe executable path" },
            { "ErrExeNotFound", "Executable file not found (may have moved or updated)" },
            { "ErrLaunchNotVerified", "Launch was requested, but the app did not appear" },
            { "ErrRelaunchFailed", "Could not relaunch application" },
            { "ErrWScriptUnavailable", "WScript.Shell is unavailable." }
        };

        private static readonly Dictionary<string, string> Tr = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            // Brand & Header
            { "AppTitle", "PrePlay" },
            { "AppTagline", "Oyun öncesi arka plan uygulamalarını tek tıkla güvenle temizle" },
            { "SysRamFormat", "Sistem RAM: {0} / {1} (%{2})" },
            { "SysRamUnknown", "Sistem RAM: --" },
            { "LangSwitchTooltip", "Arayüz dilini değiştir (English / Türkçe)" },
            { "AdminWarning", "Uyarı: Uygulama yönetici yetkisiyle çalışıyor. Güvenlik için normal kullanıcı olarak çalıştırman önerilir; kullanıcı klasörlerindeki otomatik geri başlatma kısıtlandı." },

            // Hero Card
            { "HeroReady", "Oyun Modu Hazır" },
            { "HeroActive", "Oyun Modu Aktif" },
            { "BtnStart", "Oyun Modunu Başlat" },
            { "BtnStarting", "Kapatılıyor..." },
            { "BtnStop", "Oyun Modunu Bitir" },
            { "BtnProcessing", "İşleniyor..." },
            { "HeroSubReadySelected", "Seçili {0} çalışan uygulama kapatılmaya hazır • Tahmini {1} özel RAM kurtarılacak." },
            { "HeroSubReadyRulesOffline", "{0} kayıtlı kuralın var ama şu an hiçbiri açık değil. Listeden yeni uygulama seçebilirsin." },
            { "HeroSubReadyEmpty", "Kapatmak istediğin uygulamaları aşağıdan işaretle veya 'Önerilenleri Seç' butonunu kullan." },
            { "HeroSubActiveClosed", "{0} uygulama ({1} işlem) kapatıldı • {2} özel RAM{3}{4}." },
            { "HeroSubActiveGain", " (sistem kazancı: {0})" },
            { "HeroSubActiveSkippedSuffix", " • {0} uygulama veri koruması için atlandı" },
            { "HeroSubActiveOnlySkipped", "{0} uygulama açık penceresi kapanmadığı için veri koruması amacıyla atlandı." },
            { "HeroSubActiveNone", "Oyun modu aktif. Kapatılacak seçili çalışan uygulama bulunamadı." },

            // Toggles
            { "ToggleRestore", "Oyun modundan çıkınca kapatılan uygulamaları otomatik geri aç" },
            { "ToggleRestoreHintOn", "Açık: Oyun modunu bitirdiğinde kapatılan uygulamalar otomatik yeniden başlatılır." },
            { "ToggleRestoreHintOff", "Kapalı: Oyun modunu bitirdiğinde uygulamalar kapalı kalır (istersen listeden tek tek geri açabilirsin)." },
            { "CheckProtectUnsaved", "Veri koruma" },
            { "CheckProtectUnsavedTip", "Açık pencere WM_CLOSE sonrası kapanmazsa (örn. 'Kaydedilsin mi?' sorusu) zorla kapatmaz; veri kaybını önler." },
            { "StatusProtectOn", "Veri koruma açık: Kapanmayı reddeden pencereler zorla sonlandırılmaz." },
            { "StatusProtectOff", "Veri koruma kapalı: Kapanmayan pencereler süre sonunda zorla sonlandırılır." },
            { "CheckAutoSteam", "Otomatik Steam modu" },
            { "CheckAutoSteamTip", "Steam'den bir oyun açıldığında Oyun Modunu otomatik başlatır, oyundan çıkınca uygulamaları geri açar (%0 CPU)." },
            { "StatusAutoSteamOn", "Steam otomatik algılama açık: Bir Steam oyunu başlattığında Oyun Modu otomatik devreye girecek." },
            { "StatusAutoSteamOff", "Steam otomatik algılama kapatıldı." },
            { "CheckStartWithWindows", "Windows ile başlat (küçültülmüş)" },
            { "CheckStartWithWindowsTip", "PrePlay'i geçerli kullanıcının Windows başlangıç kaydına ekler." },
            { "StatusStartupEnabled", "PrePlay Windows ile başlayıp sistem tepsisine küçülerek açılacak." },
            { "StatusStartupDisabled", "PrePlay artık Windows ile başlamayacak." },
            { "StatusStartupUpdateFailed", "Windows başlangıç ayarı güncellenemedi." },
            { "CheckGracefulClose", "Önce nazik kapat" },
            { "CheckGracefulCloseTip", "Zorla sonlandırmadan önce WM_CLOSE dener." },
            { "CheckMinimizeToTray", "Kapatınca tepsiye küçült" },
            { "CheckMinimizeToTrayTip", "Pencere kapatıldığında PrePlay uygulamadan çıkmak yerine tepside çalışır." },
            { "StatusAdvancedSettingsSaved", "Gelişmiş ayarlar kaydedildi." },
            { "HeroActiveSteam", "Oyun Modu Aktif (Steam: {0})" },
            { "HeroActiveSteamGeneric", "Oyun Modu Aktif (Steam)" },
            { "SteamAutoStartMsg", "Steam oyunu algılandı{0} • {1}" },
            { "SteamAutoStopMsg", "Steam oyunu kapandı • {0}" },
            { "SteamSkippedEditor", "{0} otomatik Steam Oyun Modu sırasında belge çalışmalarına müdahale olmaması için atlandı." },
            { "ClosedForceTerminated", " • Zorla sonlandırıldı" },
            { "ClosedMultipleInstances", " • Birden çok kopya çalışıyordu; yalnızca biri geri açılabilir" },
            { "ClosedInterrupted", "Kapatma yarıda kaldı — geri açılabilir" },
            { "ClosedGracefully", " • Temiz kapatıldı" },

            // Failed Restore Panel
            { "FailedRestoreTitle", "Geri Açılamayan Uygulamalar — Tekrar Deneyebilirsin" },
            { "BtnDismiss", "Kapat" },
            { "BtnRetry", "Tekrar Dene" },
            { "FailedRestoreGeneric", "Uygulama yeniden başlatılamadı" },

            // Metrics
            { "MetricRamReady", "Tahmini Özel RAM" },
            { "MetricRamActive", "Kurtarılan Özel RAM" },
            { "MetricRamTipReady", "Seçili uygulamaların özel çalışma kümesi (Private Working Set) toplamı" },
            { "MetricRamTipActive", "Kapatılan süreçlerin özel çalışma kümesi (Private Working Set) toplamı" },
            { "MetricRamTipSystemGain", "Gerçek kullanılabilir sistem RAM artışı: {0}" },
            { "MetricCpuReady", "Tahmini CPU (Anlık)" },
            { "MetricCpuActive", "Kurtarılan CPU (Tahmini)" },
            { "MetricAppsReady", "Seçili (Çalışan)" },
            { "MetricAppsActive", "Kapatılan Uygulama" },
            { "MetricAppsValue", "{0} ({1} işlem)" },

            // Tabs & Toolbar
            { "TabSummary", "Kapatılanlar Özeti" },
            { "TabRunning", "Hâlâ Çalışanlar" },
            { "SearchPlaceholder", "Uygulama veya işlem ara..." },
            { "CheckBackground", "Arka plan" },
            { "CheckBackgroundTip", "Penceresi olmayan kullanıcı arka plan uygulamalarını (tepsi araçları vb.) da listele" },
            { "BtnSuggest", "Önerilenleri Seç" },
            { "BtnSuggestTip", "Tarayıcı, Spotify, mesajlaşma, torrent ve bulut uygulamaları gibi güvenli ağır uygulamaları seçer (editörleri ve oyun başlatıcılarını etkilemez)" },
            { "BtnSelectAll", "Tümünü Seç" },
            { "BtnSelectAllTip", "Listede görünen tüm uygulamaları seçer (Editör uygulamaları güvenlik için atlanır; Ctrl+A ve Shift+Tık desteklenir)" },
            { "BtnClear", "Temizle" },
            { "BtnClearTip", "Seçili uygulamaları temizler (arama aktifken yalnızca eşleşen görünenleri temizler)" },
            { "BtnRefresh", "Yenile" },
            { "OfflineSavedLabel", "Kayıtlı (şu an kapalı):" },
            { "RemoveRuleTip", "Kayıtlı listeden çıkar" },
            { "IgnoredStripLabel", "Gizlenen (her zaman açık):" },
            { "UnhideAppTip", "Bu uygulamayı listede tekrar göster" },
            { "MenuIgnoreApp", "Her zaman açık tut (Listeden gizle)" },
            { "MenuOpenLocation", "Dosya konumunu aç" },

            // List items
            { "EmptySummary", "Bu oturumda kapatılan uygulama yok." },
            { "EmptyRunning", "Listelenecek kullanıcı uygulaması bulunamadı." },
            { "EmptySearch", "Aramana uyan çalışan uygulama yok." },
            { "BadgeSuggested", "Önerilen" },
            { "BadgeEditor", "Editör" },
            { "BadgeEditorTip", "Editör uygulaması: Veri koruma açıksa kaydedilmemiş pencere zorla kapatılmaz" },
            { "BadgeLauncher", "Oyun / Başlatıcı" },
            { "BadgeLauncherTip", "Oyun için kritik: Tümünü Seç tarafından atlanır ve otomatik kapatılmaz" },
            { "BadgeProtected", "Korundu" },
            { "BadgeProtectedTip", "Kaydedilmemiş veriyi korumak için zorla kapatılmadı" },
            { "BadgeRestored", "Geri Açıldı ✓" },
            { "BtnRestore", "Geri Aç" },
            { "BtnCloseSkippedTip", "Uygulamadan normal şekilde kapanmasını ister; kaydedilmemiş veri varsa açık kalır" },
            { "BtnForceClose", "Zorla Kapat" },
            { "BtnForceCloseTip", "Yalnızca kaydedilmemiş verin olmadığından veya uygulama donduğundan eminsen kullan" },
            { "BtnCloseNow", "Kapat" },
            { "ProcCountFormat", "{0} • {1} işlem" },
            { "ClosedCountFormat", "{0} • {1} işlem kapatıldı{2}" },
            { "CpuTip", "Anlık tahmini CPU kullanımı (son 3 örneğin ortalaması)" },
            { "RamTip", "Özel çalışma kümesi (Private Working Set)" },

            // Footer & Shortcuts
            { "FooterDefault", "Seçimlerin otomatik kaydedilir. Kapatma (X) tuşu uygulamayı tepsiye küçültür." },
            { "BtnShortcuts", "Masaüstü Kısayolu Oluştur" },
            { "BtnShortcutsTip", "Masaüstüne uygulama ve tek-tık Oyun Modu kısayolu ekler" },
            { "BtnMinimizeTray", "Tepsiye Küçült" },
            { "StatusRefreshed", "Liste güncelleniyor..." },
            { "StatusShortcutsCreated", "Masaüstüne 'PrePlay' ve 'PrePlay — Oyun Modu (Tek Tık)' kısayolları eklendi." },
            { "StatusShortcutsFailed", "Kısayol oluşturulamadı: {0}" },
            { "StatusSuggestedAdded", "{0} güvenli önerilen uygulama kapatma listesine eklendi." },
            { "StatusSuggestedNone", "Çalışan tüm güvenli önerilen uygulamalar zaten seçili (veya şu an açık değil)." },
            { "StatusSelectAllAdded", "Görünen {0} uygulama seçildi." },
            { "StatusSelectAllAddedSkippedEditors", "Görünen {0} uygulama seçildi ({1} editör/başlatıcı güvenlik için atlandı)." },
            { "StatusSelectAllNone", "Görünen tüm güvenli uygulamalar zaten seçili." },
            { "StatusStaleSessionCleared", "Sistem yeniden başlatılmadan önceki eski oturum temizlendi." },
            { "StatusStaleSessionRetained", "Önceki kapatılan uygulamalar oturumu korundu. Aşağıdaki tekrar deneme panelinden inceleyebilirsin." },
            { "StatusCleared", "Kapatma listesi temizlendi." },
            { "StatusClearedFiltered", "Görünen {0} uygulamanın seçimi kaldırıldı (diğer kayıtlı kurallar korundu)." },
            { "StatusAppIgnored", "{0} gizlendi ve 'Her zaman açık tut' listesine eklendi." },
            { "StatusAppUnhidden", "{0} uygulama listesine geri eklendi." },
            { "StatusRestoringOne", "{0} yeniden başlatılıyor..." },
            { "StatusConfigSaveErr", "Ayarlar kaydedilemedi: {0}" },
            { "StatusSessionSaveErr", "Oturum dosyası kaydedilemedi: {0}" },
            { "StatusFileAccessErr", "dosya erişim hatası" },
            { "StatusRestoredOne", "{0} geri başlatıldı." },
            { "StatusRestoreOneFail", "{0} başlatılamadı{1}" },
            { "StatusRetryFail", "{0} tekrar açılamadı{1}" },
            { "StatusClosedExtra", "{0} kapatıldı (+{1} özel RAM)." },
            { "StatusForceClosed", "{0} zorla kapatıldı (+{1} özel RAM)." },
            { "StatusClosedOne", "{0} kapatıldı (+{1} özel RAM)." },
            { "StatusCloseNowNone", "{0} kapatılmadı (korunuyor veya artık çalışmıyor)." },
            { "StatusPlanSaveFailed", "Hiçbir uygulama kapatılmadı: geri açma kaydı yazılamadı ({0})." },
            { "StatusForceCloseNone", "{0} kapatılamadı (zaten kapalı olabilir)." },
            { "StatusSelectOneFirst", "Önce kapatmak istediğin en az bir uygulama seç." },
            { "StatusGenericError", "Hata: {0}" },
            { "StatusUnknownError", "Bilinmeyen hata" },

            // Game Mode notifications
            { "MsgActivated", "{0} uygulama kapatıldı • {1} özel RAM kurtarıldı{2}." },
            { "MsgActivatedSkippedSuffix", " ({0} uygulama veri koruması için atlandı)" },
            { "MsgActivatedOnlySkipped", "{0} uygulama açık penceresi kapanmadığı için veri koruması amacıyla atlandı." },
            { "MsgActivatedNone", "Oyun Modu aktif edildi (seçili uygulamalardan açık olan yoktu)." },
            { "MsgDeactivatedRestored", "Oyun Modu kapatıldı • {0} uygulama geri başlatıldı." },
            { "MsgDeactivatedAlreadyRunning", "Oyun Modu kapatıldı (uygulamalar zaten çalışıyordu)." },
            { "MsgDeactivatedNoneToRestore", "Oyun Modu kapatıldı (geri başlatılacak kapalı uygulama yoktu)." },
            { "MsgDeactivatedNoRestore", "Oyun Modu kapatıldı (otomatik geri açma kapalı olduğu için uygulamalar açılmadı)." },
            { "MsgDeactivatedPartialFail", "{0} uygulama geri açıldı, {1} uygulama açılamadı: {2}" },

            // Tray & Dialogs
            { "TrayTooltipReady", "PrePlay — Hazır" },
            { "TrayTooltipActive", "PrePlay — AKTİF" },
            { "TraySummaryShort", "{0} RAM kurtarıldı ({1} uyg.)" },
            { "TrayToggleStart", "Oyun Modunu Başlat" },
            { "TrayToggleStop", "Oyun Modunu Bitir" },
            { "TrayRestoreOnExit", "Oyun modu bitince geri aç" },
            { "TrayAutoSteam", "Steam oyunu açılınca otomatik başlat" },
            { "TrayShowWindow", "Pencereyi Göster" },
            { "TrayExit", "Çıkış" },
            { "TrayMinimizedBalloon", "Uygulama sistem tepsisine küçültüldü. Sağ tıklayarak tek tıkla Oyun Modunu açıp kapatabilirsin." },
            { "TrayBusyBalloon", "İşlem devam ediyor, lütfen bekleyin..." },
            { "TraySelectFirstBalloon", "Önce kapatılacak uygulamaları seçmelisin." },
            { "TrayActiveTitle", "Oyun Modu Aktif" },
            { "TrayEndedTitle", "Oyun Modu Kapatıldı" },
            { "TrayPartialFailTitle", "Bazı Uygulamalar Açılamadı" },
            { "TrayExitBusyBalloon", "Devam eden işlem bitmeden çıkılamıyor, lütfen bekleyin." },

            { "DialogExitTitle", "PrePlay — Çıkış" },
            { "DialogExitBody", "Oyun Modu hâlâ aktif. Çıkmadan önce kapatılan uygulamalar geri açılsın mı?\n\n• Evet: Uygulamaları geri aç ve çık\n• Hayır: Uygulamaları açmadan çık (oturum kaydedilir)\n• İptal: Çıkmaktan vazgeç" },
            { "DialogExitFailTitle", "PrePlay — Geri Açma Uyarısı" },
            { "DialogExitFailBody", "Şu uygulamalar geri açılamadı:\n• {0}\n\nYine de uygulamadan çıkmak istiyor musun?" },
            { "DialogForceTitle", "PrePlay — Zorla Kapatma Onayı" },
            { "DialogForceBody", "'{0}' uygulamasını zorla kapatmak istediğine emin misin?\n\nKaydedilmemiş veriler veya açık çalışmalar kaybolabilir." },
            { "DialogClearTitle", "PrePlay — Listeyi Temizle" },
            { "DialogClearBody", "Bu işlem şu an çalışmayan {0} kayıtlı kuralı da silecek.\n\nTüm kayıtlı kurallar temizlensin mi?" },
            { "DialogCrashTitle", "PrePlay — Hata" },
            { "DialogCrashBody", "Beklenmeyen bir hata oluştu:\n{0}\n\nDetaylar: {1}" },

            // Shortcuts
            { "ShortcutAppName", "PrePlay.lnk" },
            { "ShortcutAppDesc", "PrePlay — Hafif Arka Plan Uygulama Yöneticisi" },
            { "ShortcutToggleName", "PrePlay — Oyun Modu (Tek Tık).lnk" },
            { "ShortcutToggleDesc", "PrePlay Oyun Modunu tek tıkla aç veya kapat" },

            // ProcessManager Messages
            { "ErrWindowHung", "Uygulama yanıt vermiyor (donmuş olabilir) — güvenli olması için atlandı" },
            { "ErrWindowStillOpen", "Açık pencere kapanmadı (kaydedilmemiş veri veya onay bekliyor olabilir) — veri kaybı olmaması için atlandı" },
            { "ErrProcsFailed", "{0} işlem kapatılamadı (korumalı veya farklı yetki düzeyinde)" },
            { "ErrElevatedRestoreBlocked", "Güvenlik nedeniyle yönetici modunda kullanıcı klasörlerinden otomatik başlatma engellendi" },
            { "ErrUnsafePath", "Geçersiz veya güvenli olmayan dosya yolu" },
            { "ErrExeNotFound", "Uygulama dosyası bulunamadı (güncellenmiş veya taşınmış olabilir)" },
            { "ErrLaunchNotVerified", "Açma isteği gönderildi ama uygulama başlamadı" },
            { "ErrRelaunchFailed", "Uygulama yeniden başlatılamadı" },
            { "ErrWScriptUnavailable", "WScript.Shell kullanılamıyor." }
        };

        public static string Get(string key)
        {
            string val;
            if (_lang == "tr" && Tr.TryGetValue(key, out val))
                return val;
            if (En.TryGetValue(key, out val))
                return val;
            return key;
        }

        public static string Format(string key, params object[] args)
        {
            return string.Format(Get(key), args);
        }
    }
}
