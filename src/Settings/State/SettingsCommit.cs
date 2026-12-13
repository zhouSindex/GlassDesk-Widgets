using System;

namespace GlassDesk
{
    internal static class SettingsCommit
    {
        internal static bool TryApply(GlassDeskConfig live, AppearanceDraftBasket draft,
            Func<Action> changeStartup, out string error)
        {
            Action undo = null;
            string phase = "commit_disk";
            try
            {
                var candidate = AppDataStore.CopyConfig(live);
                bool sync, restore;
                draft.ApplyToConfigData(candidate, out sync, out restore);
                if (AppDataStore.ConfigRecoveryLockActive || AppDataStore.ConfigReadOnlyBecauseNewerSchema || AppDataStore.IsSavingSuppressed)
                {
                    error = L.T("commit_paused");
                    return false;
                }
                if (changeStartup != null)
                {
                    phase = "commit_startup";
                    undo = changeStartup();
                }
                phase = "commit_disk";
                if (AppDataStore.TrySave(candidate, out error, true)) return true;
                error = L.T(phase) + " " + error;
            }
            catch (Exception ex) { error = L.T(phase) + " " + ex.Message; }
            if (undo != null)
            {
                try { undo(); }
                catch (Exception ex) { error += "\n" + L.T("commit_undo") + " " + ex.Message; }
            }
            return false;
        }
    }
}
