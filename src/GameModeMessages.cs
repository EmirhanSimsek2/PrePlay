using System.Linq;

namespace PrePlay
{
    public static class GameModeMessages
    {
        public static string Activated(GameModeSession session)
        {
            int closedApps = session.ClosedApps.Count(a => !a.SkippedForSafety && a.ProcessCount > 0);
            int skippedApps = session.ClosedApps.Count(a => a.SkippedForSafety);

            if (closedApps > 0)
            {
                return Strings.Format("MsgActivated",
                    closedApps,
                    ConfigManager.FormatBytes(session.TotalFreedBytes),
                    skippedApps > 0 ? Strings.Format("MsgActivatedSkippedSuffix", skippedApps) : "");
            }
            if (skippedApps > 0)
                return Strings.Format("MsgActivatedOnlySkipped", skippedApps);
            return Strings.Get("MsgActivatedNone");
        }

        public static string Deactivated(bool shouldRestore, int restoredCount, int alreadyRunningCount)
        {
            if (!shouldRestore)
                return Strings.Get("MsgDeactivatedNoRestore");
            if (restoredCount > 0)
                return Strings.Format("MsgDeactivatedRestored", restoredCount);
            if (alreadyRunningCount > 0)
                return Strings.Get("MsgDeactivatedAlreadyRunning");
            return Strings.Get("MsgDeactivatedNoneToRestore");
        }

        public static string DeactivatedPartialFail(int restoredCount, int failedCount, string failedNames)
        {
            return Strings.Format("MsgDeactivatedPartialFail", restoredCount, failedCount, failedNames);
        }
    }
}
