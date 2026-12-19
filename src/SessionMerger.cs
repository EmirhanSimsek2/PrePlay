using System.Collections.Generic;

namespace PrePlay
{
    public static class SessionMerger
    {
        public static void MergeClosedApps(
            GameModeSession session,
            IEnumerable<ClosedAppRecord> closedApps,
            long systemMemoryGainBytes)
        {
            foreach (ClosedAppRecord record in closedApps)
            {
                session.ClosedApps.Add(record);
                session.TotalFreedBytes += record.FreedMemoryBytes;
                session.TotalFreedCpuPercent =
                    System.Math.Min(100.0, session.TotalFreedCpuPercent + record.FreedCpuPercent);
                session.TotalProcessesClosed += record.ProcessCount;
            }

            if (systemMemoryGainBytes > 0)
                session.SystemMemoryGainBytes += systemMemoryGainBytes;
        }
    }
}
