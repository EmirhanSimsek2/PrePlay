using System;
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
                AddOrMerge(session.ClosedApps, record);
                session.TotalFreedBytes += record.FreedMemoryBytes;
                session.TotalFreedCpuPercent =
                    Math.Min(100.0, session.TotalFreedCpuPercent + record.FreedCpuPercent);
                session.TotalProcessesClosed += record.ProcessCount;
            }

            if (systemMemoryGainBytes > 0)
                session.SystemMemoryGainBytes += systemMemoryGainBytes;
        }

        /// <summary>
        /// Keeps one record per app so closing it twice cannot relaunch it twice.
        /// Never mutates either input record.
        /// </summary>
        private static void AddOrMerge(List<ClosedAppRecord> records, ClosedAppRecord record)
        {
            int index = string.IsNullOrEmpty(record.GroupKey)
                ? -1
                : records.FindIndex(r => r != null &&
                    string.Equals(r.GroupKey, record.GroupKey, StringComparison.OrdinalIgnoreCase));
            if (index < 0)
            {
                records.Add(record);
                return;
            }

            ClosedAppRecord existing = records[index];
            if (existing.SkippedForSafety || record.SkippedForSafety)
            {
                records[index] = record;
                return;
            }

            ClosedAppRecord merged = record.Clone();
            merged.ProcessCount += existing.ProcessCount;
            merged.FreedMemoryBytes += existing.FreedMemoryBytes;
            merged.FreedCpuPercent = Math.Min(100.0, merged.FreedCpuPercent + existing.FreedCpuPercent);
            merged.ForceTerminated |= existing.ForceTerminated;
            merged.HadVisibleWindow |= existing.HadVisibleWindow;
            merged.MultipleInstances |= existing.MultipleInstances;
            records[index] = merged;
        }

        /// <summary>
        /// Builds what must be on disk while extra apps are being closed inside an active session.
        /// </summary>
        public static GameModeSession CreateSnapshot(GameModeSession session, IEnumerable<ClosedAppRecord> inProgress)
        {
            GameModeSession copy = session.ShallowCopy();
            if (inProgress != null)
                MergeClosedApps(copy, inProgress, 0);
            return copy;
        }

        public static void AddPending(List<ClosedAppRecord> pending, IEnumerable<ClosedAppRecord> records)
        {
            foreach (ClosedAppRecord record in records)
            {
                RemovePending(pending, record);
                pending.Add(record);
            }
        }

        /// <summary>
        /// Drops pending entries that the active session now tracks itself.
        /// </summary>
        public static void RemovePendingTrackedBy(List<ClosedAppRecord> pending, GameModeSession session)
        {
            foreach (ClosedAppRecord record in session.ClosedApps)
            {
                if (record.IsRestorable())
                    RemovePending(pending, record);
            }
        }

        private static void RemovePending(List<ClosedAppRecord> pending, ClosedAppRecord record)
        {
            pending.RemoveAll(p => ReferenceEquals(p, record) ||
                (!string.IsNullOrEmpty(p.GroupKey) &&
                 string.Equals(p.GroupKey, record.GroupKey, StringComparison.OrdinalIgnoreCase)));
        }
    }
}
