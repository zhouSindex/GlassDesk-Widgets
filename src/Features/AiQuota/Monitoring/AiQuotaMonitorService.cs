using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace GlassDesk
{
    /// <summary>
    /// Zero-dependency, local-first Multi-Account AI Quota Monitor for Claude, Gemini, and ChatGPT (Codex).
    /// Supports:
    /// 1) Strictly isolated multi-account profiles via official CLI environment variables
    ///    (`CODEX_HOME`, `CLAUDE_CONFIG_DIR`, `GEMINI_CLI_HOME`) so multiple accounts coexist without clobbering each other.
    /// 2) One-click official CLI browser OAuth login (auto-installs official npm CLI package if missing, never handles passwords).
    /// 3) Strict 100% honest reporting: ZERO file-count guesswork; unlinked accounts always show --% unless user enables Manual Timer.
    /// </summary>
    public sealed partial class AiQuotaMonitorService
    {
        public const string KeyClaude = "claude";
        public const string KeyGemini = "gemini";
        public const string KeyChatGpt = "chatgpt";

        private readonly object _lock = new object();
        private readonly Dictionary<string, AiProviderSnapshot> _snapshotsByAccountId = new Dictionary<string, AiProviderSnapshot>(StringComparer.OrdinalIgnoreCase);
        private volatile bool _isRefreshing = false;

        public bool IsRefreshing { get { return _isRefreshing; } }

        public static string ProfilesRootDir
        {
            get
            {
                string dir = Path.Combine(AppDataStore.DataDir, "ai_profiles");
                AppDataStore.EnsureDirectory(dir);
                return dir;
            }
        }

        private static AiProviderSnapshot CreateEmpty(string accountId, string accountLabel, string providerKey)
        {
            return new AiProviderSnapshot
            {
                AccountId = accountId ?? ("default-" + providerKey),
                AccountLabel = accountLabel ?? "",
                ProviderKey = providerKey,
                DisplayName = GetDefaultDisplayName(providerKey),
                FiveHourPercent = -1.0,
                SevenDayPercent = -1.0,
                SourceKind = "unlinked",
                PlanLabel = "",
                DetailNote = "",
                LastUpdatedUtc = DateTime.MinValue
            };
        }

        public static string GetDefaultDisplayName(string providerKey)
        {
            if (string.Equals(providerKey, KeyClaude, StringComparison.OrdinalIgnoreCase)) return "Claude";
            if (string.Equals(providerKey, KeyGemini, StringComparison.OrdinalIgnoreCase)) return "Gemini";
            if (string.Equals(providerKey, KeyChatGpt, StringComparison.OrdinalIgnoreCase)) return "ChatGPT";
            return providerKey ?? "AI";
        }

        public AiProviderSnapshot GetCachedSnapshot(string accountId)
        {
            if (string.IsNullOrEmpty(accountId)) return null;
            lock (_lock)
            {
                AiProviderSnapshot s;
                return _snapshotsByAccountId.TryGetValue(accountId, out s) ? s.Clone() : null;
            }
        }

        public List<AiProviderSnapshot> GetEffectiveSnapshots(AiQuotaWidgetSettings cfg, DateTime nowUtc)
        {
            List<AiProviderSnapshot> list = new List<AiProviderSnapshot>();
            if (cfg == null) cfg = AiQuotaWidgetSettings.CreateDefault();
            cfg.EnsureAccountsInitialized();

            lock (_lock)
            {
                for (int i = 0; i < cfg.Accounts.Count; i++)
                {
                    AiQuotaAccountConfig acc = cfg.Accounts[i];
                    if (acc == null) continue;
                    AiProviderSnapshot live;
                    if (!_snapshotsByAccountId.TryGetValue(acc.Id, out live))
                    {
                        live = acc.HasCachedSnapshot
                            ? BuildCachedSnapshot(acc, nowUtc)
                            : CreateEmpty(acc.Id, acc.Label, acc.ProviderKey);
                    }
                    list.Add(ApplyAccountManualAndRollover(live, acc, nowUtc));
                }
            }
            return list;
        }

        /// <summary>
        /// Pure deterministic combiner applying manual web/Antigravity timer overrides ONLY when UseManualOverride is true,
        /// and deriving current availability without overwriting the last provider snapshot.
        /// </summary>

        private static AiQuotaAccountConfig CloneWorkCopy(AiQuotaAccountConfig a)
        {
            return new AiQuotaAccountConfig
            {
                Id = a.Id,
                ProviderKey = a.ProviderKey,
                Label = a.Label,
                ProfileDir = a.ProfileDir,
                Visible = a.Visible,
                UseManualOverride = a.UseManualOverride,
                BoundEmail = a.BoundEmail ?? "",
                HasCachedSnapshot = a.HasCachedSnapshot,
                CachedFiveHourPercent = a.CachedFiveHourPercent,
                CachedFiveHourResetIsoUtc = a.CachedFiveHourResetIsoUtc ?? "",
                CachedSevenDayPercent = a.CachedSevenDayPercent,
                CachedSevenDayResetIsoUtc = a.CachedSevenDayResetIsoUtc ?? "",
                CachedSyncedIsoUtc = a.CachedSyncedIsoUtc ?? "",
                CachedPlanLabel = a.CachedPlanLabel ?? ""
            };
        }

        private static void CopyCacheFieldsBack(AiQuotaAccountConfig src, AiQuotaAccountConfig dst)
        {
            if (src == null || dst == null) return;
            dst.BoundEmail = src.BoundEmail ?? "";
            dst.HasCachedSnapshot = src.HasCachedSnapshot;
            dst.CachedFiveHourPercent = src.CachedFiveHourPercent;
            dst.CachedFiveHourResetIsoUtc = src.CachedFiveHourResetIsoUtc ?? "";
            dst.CachedSevenDayPercent = src.CachedSevenDayPercent;
            dst.CachedSevenDayResetIsoUtc = src.CachedSevenDayResetIsoUtc ?? "";
            dst.CachedSyncedIsoUtc = src.CachedSyncedIsoUtc ?? "";
            dst.CachedPlanLabel = src.CachedPlanLabel ?? "";
        }

        public void RefreshAllAsync(AiQuotaWidgetSettings cfg, Action onCompleted)
        {
            RefreshAllAsync(cfg, onCompleted, null);
        }

        // Requests originate on the widget dispatcher. Never enumerate mutable UI settings on a worker.
        private readonly Queue<Action> _pending = new Queue<Action>();
        private bool _pollQueued;
        private void Schedule(Action action, bool all)
        {
            lock (_lock)
            {
                if (_isRefreshing)
                {
                    if (all && _pollQueued) return;
                    if (all) _pollQueued = true;
                    _pending.Enqueue(delegate { if (all) _pollQueued = false; action(); });
                    return;
                }
                _isRefreshing = true;
            }
            action();
        }

        private void Next()
        {
            Action action;
            lock (_lock)
            {
                if (_pending.Count == 0) { _isRefreshing = false; return; }
                action = _pending.Dequeue();
            }
            action();
        }

        public void RefreshAllAsync(AiQuotaWidgetSettings cfg, Action onCompleted, Action onConfigMutated)
        {
            if (cfg == null) cfg = AiQuotaWidgetSettings.CreateDefault();
            RequestRefresh(cfg,onCompleted,onConfigMutated,false);
        }

        internal void RequestRefresh(AiQuotaWidgetSettings cfg, Action onCompleted, Action onConfigMutated, bool userRequest)
        {
            Schedule(delegate { StartProbe(cfg, null, false, onCompleted, onConfigMutated, userRequest); }, !userRequest);
        }

        public void RefreshSingleAccountAsync(AiQuotaAccountConfig acc, Action onCompleted)
        {
            RefreshSingleAccountAsync(acc, null, false, onCompleted, null);
        }

        public void RefreshSingleAccountAsync(AiQuotaAccountConfig acc, AiQuotaWidgetSettings cfg, bool allowRebind, Action onCompleted, Action onConfigMutated)
        {
            if (acc == null) return;
            Schedule(delegate { StartProbe(cfg, acc, allowRebind, onCompleted, onConfigMutated); }, false);
        }

        private void StartProbe(AiQuotaWidgetSettings cfg, AiQuotaAccountConfig target, bool rebind, Action done, Action changed, bool userRequest = false)
        {
            var dispatcher = System.Windows.Threading.Dispatcher.FromThread(Thread.CurrentThread);
            if (cfg != null) cfg.EnsureAccountsInitialized();
            if (target != null && cfg != null && !cfg.Accounts.Contains(target)) { Next(); return; }
            var originals = cfg == null ? new List<AiQuotaAccountConfig>{ target } : new List<AiQuotaAccountConfig>(cfg.Accounts);
            originals.RemoveAll(delegate(AiQuotaAccountConfig item) { return item == null; });
            var copies = new List<AiQuotaAccountConfig>();
            bool probe = userRequest || target != null || cfg.AutoSyncLocalCli;
            bool needAgy = false;
            foreach (var original in originals)
            {
                copies.Add(CloneWorkCopy(original));
                if ((target == null || original == target) && original.ProviderKey == KeyGemini) needAgy = true;
            }
            string targetId = target == null ? null : target.Id;
            ThreadPool.QueueUserWorkItem(delegate
            {
                var results = new AiProviderSnapshot[copies.Count];
                bool mutated = false;
                try
                {
                    string email = "", path = null;
                    AiProviderSnapshot agy = null;
                    if (probe && needAgy) ProbeActiveAntigravitySession(out email, out agy, out path);
                    for (int i = 0; probe && i < copies.Count; ++i)
                    {
                        var copy = copies[i];
                        if (targetId != null && copy.Id != targetId) continue;
                        try
                        {
                            if (copy.ProviderKey == KeyGemini)
                            {
                                bool dirty;
                                results[i] = ProbeGeminiWithSharedAgy(copy, copies, email, agy, path, rebind, DateTime.UtcNow, out dirty);
                                mutated |= dirty;
                            }
                            else results[i] = ProbeAccount(copy);
                        }
                        catch (Exception ex) { AppLog.Swallow(ex, "Quota.Acquire"); }
                    }
                }
                catch (Exception ex) { AppLog.Swallow(ex, "Quota.Probe"); }
                Action complete = delegate
                {
                    try
                    {
                        bool edited = false;
                        bool valid = cfg == null || (target == null ? (userRequest || cfg.AutoSyncLocalCli) : cfg.Accounts.Contains(target));
                        lock (_lock)
                        {
                            for (int i = 0; valid && i < copies.Count; ++i)
                            {
                                var orig = originals[i];
                                var copy = copies[i];
                                if (cfg != null && !cfg.Accounts.Contains(orig)) { _snapshotsByAccountId.Remove(copy.Id); continue; }
                                if (orig.Id != copy.Id || orig.ProviderKey != copy.ProviderKey || orig.ProfileDir != copy.ProfileDir) continue;
                                if (mutated && copy.ProviderKey == KeyGemini)
                                {
                                    if (orig.BoundEmail != copy.BoundEmail) _snapshotsByAccountId.Remove(copy.Id);
                                    CopyCacheFieldsBack(copy, orig);
                                    edited = true;
                                }
                                if (results[i] != null) _snapshotsByAccountId[copy.Id] = results[i];
                            }
                        }
                        if (edited && changed != null) changed();
                        if (done != null) done();
                    }
                    catch (Exception ex) { AppLog.Swallow(ex, "Quota.Publish"); }
                    finally { Next(); }
                };
                if (dispatcher == null) complete();
                else if (!dispatcher.HasShutdownStarted) dispatcher.BeginInvoke(complete);
            });
        }

        // ==================== STRICT ISOLATED PROVIDER PROBERS ====================

        public static AiProviderSnapshot ProbeAccount(AiQuotaAccountConfig acc)
        {
            if (acc == null) return null;
            string pk = AiQuotaAccountConfig.NormalizeProviderKey(acc.ProviderKey);
            AiProviderSnapshot snap;
            if (pk == KeyChatGpt) snap = ProbeChatGpt(acc.Id, acc.Label, acc.ProfileDir);
            else if (pk == KeyGemini) snap = ProbeGemini(acc.Id, acc.Label, acc.ProfileDir);
            else snap = ProbeClaude(acc.Id, acc.Label, acc.ProfileDir);

            if (snap != null)
            {
                snap.AccountId = acc.Id;
                snap.AccountLabel = acc.Label ?? "";
            }
            return snap;
        }
    }
}
