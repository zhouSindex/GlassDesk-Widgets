using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;
using MediaBrush = System.Windows.Media.Brush;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;
using MediaPoint = System.Windows.Point;

[assembly: System.Reflection.AssemblyTitle("GlassDesk Widgets")]
[assembly: System.Reflection.AssemblyProduct("GlassDesk Widgets")]
[assembly: System.Reflection.AssemblyVersion("2.3.2.0")]
[assembly: System.Reflection.AssemblyFileVersion("2.3.2.0")]

namespace GlassDesk
{
    public static class AppInfo
    {
        public const string Version = "2.3.2";
        public const string ShortVersion = "v2.3.2";
        public const string GitHubOwner = "zhouSindex";
        public const string GitHubRepo = "GlassDesk-Widgets";
        public const string UserAgent = "GlassDesk-Widgets/2.3.2";
    }

    public static class AppLog
    {
        private static readonly object LogLock = new object();
        private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);
        private const long MaxLogFileBytes = 2L * 1024L * 1024L;

        public static string LogsDir
        {
            get
            {
                string dir = Path.Combine(AppDataStore.DataDir, "logs");
                if (!Directory.Exists(dir))
                {
                    try { Directory.CreateDirectory(dir); } catch { }
                }
                return dir;
            }
        }

        public static string RedactUserPath(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            try
            {
                string prof = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                if (!string.IsNullOrEmpty(prof) && text.IndexOf(prof, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    text = Regex.Replace(text, Regex.Escape(prof), "%USERPROFILE%", RegexOptions.IgnoreCase);
                }
            }
            catch { }
            return text;
        }

        public static void Info(string area, string message)
        {
            Write("INFO", area, message, null);
        }

        public static void Warn(string area, string message, Exception ex)
        {
            Write("WARN", area, message, ex);
        }

        public static void Error(string area, string message, Exception ex)
        {
            Write("ERROR", area, message, ex);
        }

        private static readonly Dictionary<string, long> _swallowThrottleTicks = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);

        // Category A cosmetic/audio non-fatal exception logger (rate-limited per area so hot paths never thrash disk!)
        public static void Swallow(Exception ex, string area)
        {
            if (ex == null) return;
            string key = area ?? "Swallow";
            long now = DateTime.UtcNow.Ticks;
            lock (LogLock)
            {
                long prev;
                if (_swallowThrottleTicks.TryGetValue(key, out prev) && (now - prev) < TimeSpan.TicksPerSecond * 3)
                {
                    return;
                }
                _swallowThrottleTicks[key] = now;
            }
            Write("DEBUG", key, "Non-fatal exception handled", ex);
        }

        private static void Write(string level, string area, string message, Exception ex)
        {
            try
            {
                string line = string.Format(
                    "{0:yyyy-MM-dd HH:mm:ss.fff} [{1}] [{2}] {3}{4}",
                    DateTime.Now,
                    level,
                    area ?? "App",
                    RedactUserPath(message ?? ""),
                    ex != null ? (" | " + ex.GetType().Name + ": " + RedactUserPath(ex.Message)) : "");
                lock (LogLock)
                {
                    string file = Path.Combine(LogsDir, "glassdesk-" + DateTime.Now.ToString("yyyy-MM-dd") + ".log");
                    if (File.Exists(file))
                    {
                        try
                        {
                            FileInfo fi = new FileInfo(file);
                            if (fi.Length > MaxLogFileBytes)
                            {
                                string old = file + ".old";
                                if (File.Exists(old)) File.Delete(old);
                                File.Move(file, old);
                            }
                        }
                        catch { }
                    }
                    File.AppendAllText(file, line + Environment.NewLine, Utf8NoBom);
                }
            }
            catch { }
        }
    }

    public static class RenderPerformance
    {
        public const string TierLow = "low";
        public const string TierBalanced = "balanced";
        public const string TierHigh = "high";
        public const string TierUltra = "ultra";
        public const string TierCustom = "custom";

        private static readonly Stopwatch SharedClock = Stopwatch.StartNew();
        private static int _configuredFps = 60;
        private static bool _configuredSmooth = false;
        private static string _configuredPreset = TierBalanced;
        private static string _customBasePreset = TierBalanced;
        private static bool _pauseOnLockScreen = true;
        private static bool _avoidFullscreenFocus = true;
        private static bool _batteryAutoLowPower = true;
        private static int _audioVolumePercent = 100;
        private static bool _soundMuted = false;

        // Non-destructive temporary runtime flags (NEVER persisted to config.json)
        private static bool _isSessionLocked = false;
        private static bool _isOnBattery = false;
        private static bool _batteryLowPowerBypassed = false;

        // Resolved effective runtime parameters
        private static string _effectiveTier = TierBalanced;
        private static int _targetFps = 60;
        private static bool _smoothMode = false;
        private static double _minFrameInterval = 1.0 / 60.0;

        public static event Action SettingsChanged;

        public static string ConfiguredPreset
        {
            get { return _configuredPreset; }
        }

        public static string CustomBasePreset
        {
            get { return _customBasePreset; }
        }

        public static string EffectiveTier
        {
            get { return _effectiveTier; }
        }

        public static int ConfiguredFps
        {
            get { return _configuredFps; }
        }

        public static int TargetFps
        {
            get { return _targetFps; }
        }

        public static bool SmoothMode
        {
            get { return _smoothMode; }
        }

        public static bool IsUnlimited
        {
            get { return _targetFps <= 0; }
        }

        public static bool IsSessionLocked
        {
            get { return _isSessionLocked; }
        }

        public static bool IsPausedForLock
        {
            get { return _isSessionLocked && _pauseOnLockScreen; }
        }

        public static bool PauseOnLockScreen
        {
            get { return _pauseOnLockScreen; }
        }

        public static bool AvoidFullscreenFocus
        {
            get { return _avoidFullscreenFocus; }
        }

        public static bool BatteryAutoLowPower
        {
            get { return _batteryAutoLowPower; }
        }

        public static bool IsOnBatteryPower
        {
            get { return _isOnBattery; }
        }

        public static bool IsTemporaryBatteryLowPowerActive
        {
            get
            {
                return _batteryAutoLowPower && _isOnBattery && !_batteryLowPowerBypassed
                    && !string.Equals(_configuredPreset, TierLow, StringComparison.OrdinalIgnoreCase);
            }
        }

        public static bool IsBatteryLowPowerBypassedForSession
        {
            get
            {
                return _batteryAutoLowPower && _isOnBattery && _batteryLowPowerBypassed
                    && !string.Equals(_configuredPreset, TierLow, StringComparison.OrdinalIgnoreCase);
            }
        }

        // Non-destructive capability gates derived from effective runtime tier
        public static bool AllowStaticGlassOnly
        {
            get { return _smoothMode || string.Equals(_effectiveTier, TierLow, StringComparison.OrdinalIgnoreCase); }
        }

        public static bool AllowStaticReflection
        {
            get { return !AllowStaticGlassOnly; }
        }

        public static bool AllowDynamicReflection
        {
            get
            {
                if (AllowStaticGlassOnly || IsPausedForLock) return false;
                return string.Equals(_effectiveTier, TierHigh, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(_effectiveTier, TierUltra, StringComparison.OrdinalIgnoreCase);
            }
        }

        public static bool AllowHighQualityReflection
        {
            get
            {
                return AllowDynamicReflection && string.Equals(_effectiveTier, TierUltra, StringComparison.OrdinalIgnoreCase);
            }
        }

        public static bool AllowAmbientParticles
        {
            get
            {
                if (AllowStaticGlassOnly || IsPausedForLock) return false;
                return string.Equals(_effectiveTier, TierHigh, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(_effectiveTier, TierUltra, StringComparison.OrdinalIgnoreCase);
            }
        }

        public static bool AllowInteractiveThemeAnim
        {
            get { return !AllowStaticGlassOnly && !IsPausedForLock; }
        }

        public static bool AllowLiquidGlint
        {
            get { return !AllowStaticGlassOnly && !IsPausedForLock; }
        }

        public static bool AllowGrainAndRefraction
        {
            get
            {
                if (AllowStaticGlassOnly) return false;
                return string.Equals(_effectiveTier, TierHigh, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(_effectiveTier, TierUltra, StringComparison.OrdinalIgnoreCase);
            }
        }

        public static double ParticleBudgetFactor
        {
            get
            {
                if (AllowStaticGlassOnly) return 0.0;
                if (string.Equals(_effectiveTier, TierBalanced, StringComparison.OrdinalIgnoreCase)) return 0.35;
                if (string.Equals(_effectiveTier, TierHigh, StringComparison.OrdinalIgnoreCase)) return 0.65;
                return 1.0;
            }
        }

        public static int AudioVolumePercent
        {
            get { return _audioVolumePercent; }
        }

        public static bool SoundMuted
        {
            get { return _soundMuted; }
        }

        public static double EffectiveAudioVolume
        {
            get
            {
                if (_soundMuted || _audioVolumePercent <= 0) return 0.0;
                if (_audioVolumePercent >= 100) return 1.0;
                return _audioVolumePercent / 100.0;
            }
        }

        public static double NowSeconds
        {
            get { return SharedClock.Elapsed.TotalSeconds; }
        }

        public static string NormalizePreset(string preset)
        {
            if (string.IsNullOrEmpty(preset)) return "";
            string p = preset.Trim().ToLowerInvariant();
            if (p == TierLow || p == TierBalanced || p == TierHigh || p == TierUltra || p == TierCustom)
            {
                return p;
            }
            return "";
        }

        public static string NormalizeBaseTier(string tier)
        {
            string p = NormalizePreset(tier);
            if (p == TierLow || p == TierBalanced || p == TierHigh || p == TierUltra) return p;
            return TierBalanced;
        }

        public static int GetCanonicalFpsForPreset(string preset)
        {
            string p = NormalizeBaseTier(preset);
            if (p == TierLow) return 30;
            if (p == TierBalanced) return 60;
            if (p == TierHigh) return 120;
            return 0; // TierUltra = follow screen refresh rate
        }

        public static string InferPresetFromLegacy(int fps, bool smoothMode)
        {
            int nf = NormalizeTargetFps(fps);
            if (smoothMode) return (nf <= 30) ? TierLow : TierCustom;
            if (nf == 30) return TierLow;
            if (nf == 60) return TierBalanced;
            if (nf == 120) return TierHigh;
            if (nf == 0) return TierUltra;
            return TierCustom;
        }

        public static bool DetectOnBatteryPower()
        {
            try
            {
                Forms.PowerStatus ps = Forms.SystemInformation.PowerStatus;
                if (ps == null) return false;
                // Desktops without a battery report NoSystemBattery (128); never trigger false battery-saver
                if ((ps.BatteryChargeStatus & Forms.BatteryChargeStatus.NoSystemBattery) != 0)
                {
                    return false;
                }
                if ((ps.BatteryChargeStatus & Forms.BatteryChargeStatus.Unknown) != 0 &&
                    ps.PowerLineStatus == Forms.PowerLineStatus.Unknown)
                {
                    return false;
                }
                return ps.PowerLineStatus == Forms.PowerLineStatus.Offline;
            }
            catch
            {
                return false;
            }
        }

        public static void RefreshBatteryStatus()
        {
            SetRuntimePowerState(DetectOnBatteryPower());
        }

        public static void SetRuntimePowerState(bool onBattery)
        {
            if (_isOnBattery == onBattery) return;
            _isOnBattery = onBattery;
            if (!onBattery)
            {
                // Re-arm automatic battery low-power for the next unplug cycle
                _batteryLowPowerBypassed = false;
            }
            RecomputeEffectiveAndNotify(true);
        }

        public static void SetBatteryLowPowerBypassedForSession(bool bypassed)
        {
            if (_batteryLowPowerBypassed == bypassed) return;
            _batteryLowPowerBypassed = bypassed;
            RecomputeEffectiveAndNotify(true);
        }

        public static void SetSessionLocked(bool locked)
        {
            if (_isSessionLocked == locked) return;
            _isSessionLocked = locked;
            RecomputeEffectiveAndNotify(false);
        }

        public static void ApplyPresetToSettings(PerformanceSettings perf, string preset)
        {
            if (perf == null) return;
            string tier = NormalizeBaseTier(preset);
            perf.Preset = tier;
            perf.CustomBasePreset = tier;
            perf.TargetFps = GetCanonicalFpsForPreset(tier);
            perf.SmoothMode = (tier == TierLow);
        }

        public static void ApplyManualFpsToSettings(PerformanceSettings perf, int fps)
        {
            if (perf == null) return;
            int nf = NormalizeTargetFps(fps);
            perf.TargetFps = nf;
            string baseTier = NormalizeBaseTier(string.IsNullOrEmpty(perf.CustomBasePreset) ? perf.Preset : perf.CustomBasePreset);
            perf.CustomBasePreset = baseTier;
            if (nf == GetCanonicalFpsForPreset(baseTier) && perf.SmoothMode == (baseTier == TierLow))
            {
                perf.Preset = baseTier;
            }
            else
            {
                perf.Preset = TierCustom;
            }
        }

        public static void ApplySettings(PerformanceSettings perf)
        {
            if (perf != null)
            {
                string normP = NormalizePreset(perf.Preset);
                if (string.IsNullOrEmpty(normP))
                {
                    normP = InferPresetFromLegacy(perf.TargetFps, perf.SmoothMode);
                    perf.Preset = normP;
                }
                string baseTier = NormalizeBaseTier(string.IsNullOrEmpty(perf.CustomBasePreset) ? normP : perf.CustomBasePreset);
                if (normP != TierCustom) baseTier = normP;
                perf.CustomBasePreset = baseTier;

                _configuredPreset = normP;
                _customBasePreset = baseTier;
                _configuredFps = NormalizeTargetFps(perf.TargetFps);
                _configuredSmooth = (normP == TierLow) || (normP == TierCustom && perf.SmoothMode);
                _pauseOnLockScreen = perf.PauseOnLockScreen;
                _avoidFullscreenFocus = perf.AvoidFullscreenFocus;
                _batteryAutoLowPower = perf.BatteryAutoLowPower;
                _audioVolumePercent = Math.Max(0, Math.Min(100, perf.AudioVolumePercent));
                _soundMuted = perf.SoundMuted;
            }
            else
            {
                _configuredPreset = TierBalanced;
                _customBasePreset = TierBalanced;
                _configuredFps = 60;
                _configuredSmooth = false;
                _pauseOnLockScreen = true;
                _avoidFullscreenFocus = true;
                _batteryAutoLowPower = true;
                _audioVolumePercent = 100;
                _soundMuted = false;
            }
            RecomputeEffectiveAndNotify(true);
        }

        private static void RecomputeEffectiveAndNotify(bool clearStyleCacheOnChange)
        {
            bool tempBatteryLow = _batteryAutoLowPower && _isOnBattery && !_batteryLowPowerBypassed;
            string nextTier = tempBatteryLow
                ? TierLow
                : ((_configuredPreset == TierCustom) ? _customBasePreset : NormalizeBaseTier(_configuredPreset));
            int nextFps = tempBatteryLow ? 30 : _configuredFps;
            bool nextSmooth = tempBatteryLow || (nextTier == TierLow) || (_configuredPreset == TierCustom && _configuredSmooth);

            bool visualChanged = (nextFps != _targetFps) || (nextSmooth != _smoothMode) ||
                !string.Equals(nextTier, _effectiveTier, StringComparison.OrdinalIgnoreCase);

            _effectiveTier = nextTier;
            _targetFps = nextFps;
            _smoothMode = nextSmooth;
            _minFrameInterval = (nextFps <= 0) ? 0.0 : (1.0 / nextFps);

            if (visualChanged && clearStyleCacheOnChange)
            {
                ThemeEngine.ClearStyleCache();
            }
            Action handler = SettingsChanged;
            if (handler != null)
            {
                try { handler(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
            }
        }

        public static int NormalizeTargetFps(int fps)
        {
            if (fps <= 0) return 0; // 0 = Unlimited (monitor VSync / WPF max)
            if (fps < 30) return 30;
            if (fps > 240) return 240;
            return fps;
        }

        public static void ApplyAnimationFrameRate(Timeline anim)
        {
            if (anim == null) return;
            try
            {
                // WPF defaults Storyboards to 60fps when null; use 240/360 for uncapped so high-refresh screens shine!
                int desired = (_targetFps <= 0) ? 360 : _targetFps;
                Timeline.SetDesiredFrameRate(anim, desired);
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
        }

        public static bool ShouldRenderFrame(double nowSeconds, ref double lastRenderTime, out double dt)
        {
            if (IsPausedForLock)
            {
                dt = 0.0;
                return false;
            }
            if (lastRenderTime <= 0.0)
            {
                lastRenderTime = nowSeconds;
                dt = 0.016;
                return true;
            }
            double elapsed = nowSeconds - lastRenderTime;
            if (elapsed <= 0.0)
            {
                dt = 0.0;
                return false;
            }
            // Slight 8% jitter tolerance prevents 60fps target from half-stepping to 30fps on 60Hz VSync!
            if (_minFrameInterval > 0.0 && elapsed < _minFrameInterval * 0.92)
            {
                dt = 0.0;
                return false;
            }
            lastRenderTime = nowSeconds;
            dt = (elapsed > 0.05) ? 0.05 : elapsed;
            return true;
        }

        public static bool IsDynamicReflectionEnabledForDock(DockSettings dockCfg)
        {
            if (dockCfg == null || !dockCfg.WaterReflection) return false;
            if (!AllowDynamicReflection) return false;
            string q = dockCfg.ReflectionQuality ?? "medium";
            return !string.Equals(q, "low", StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsReflectionVisibleForDock(DockSettings dockCfg)
        {
            if (dockCfg == null || !dockCfg.WaterReflection) return false;
            return AllowStaticReflection;
        }

        public static string GetEffectiveReflectionQuality(DockSettings dockCfg)
        {
            string q = (dockCfg != null && !string.IsNullOrEmpty(dockCfg.ReflectionQuality))
                ? dockCfg.ReflectionQuality.ToLowerInvariant()
                : "medium";
            if (!AllowDynamicReflection) return "low";
            if (!AllowHighQualityReflection && q == "high") return "medium";
            return q;
        }
    }

    #region Unified Configuration

    [DataContract]
    public class DockItemConfig : IExtensibleDataObject
    {
        private ExtensionDataObject _extData;
        public ExtensionDataObject ExtensionData { get { return _extData; } set { _extData = value; } }

        [DataMember]
        public string Name { get; set; }

        [DataMember]
        public string Path { get; set; }

        [DataMember]
        public string OriginalDesktopPath { get; set; }

        [DataMember]
        public bool RemovedFromDesktop { get; set; }

        [DataMember]
        public int OrigDesktopX { get; set; }

        [DataMember]
        public int OrigDesktopY { get; set; }

        [DataMember]
        public bool HasOrigPos { get; set; }

        // Phase 1 Data Safety provenance & recovery fields (backward-compatible with v1.7.0 JSON)
        [DataMember]
        public string SourceFullPath { get; set; }

        [DataMember]
        public string SourceOriginKind { get; set; } // "user_desktop" | "public_desktop" | "other"

        [DataMember]
        public string CopyId { get; set; } // SHA-256 hex digest prefix/full for copy verification

        [DataMember]
        public string ImportMode { get; set; } // "keep_on_desktop" | "move_to_dock" | "manual"

        [DataMember]
        public string RestoreStatus { get; set; } // "" | "managed" | "kept" | "restored" | "failed"

        [DataMember]
        public string LastRestoreError { get; set; }

        [DataMember]
        public string LastRestoredPath { get; set; }

        // Phase 2: Pinned favorite application stays anchored on left during paging / loop scroll
        [DataMember]
        public bool IsPinned { get; set; }

        // Group A8: distinguishes files newly created on restore vs pre-existing byte-identical files
        [DataMember]
        public bool CreatedOnLastRestore { get; set; }
    }

    public class DesktopShortcutCandidate
    {
        public string Name { get; set; }
        public string SourcePath { get; set; }
        public bool IsPublicDesktop { get; set; }
        public bool IsSelected { get; set; }
    }

    [DataContract]
    public class ThemeSettings : IExtensibleDataObject
    {
        private ExtensionDataObject _extData;
        public ExtensionDataObject ExtensionData { get { return _extData; } set { _extData = value; } }

        [DataMember]
        public string ColorPreset { get; set; }

        [DataMember]
        public string CustomHex { get; set; }

        [DataMember]
        public string FrostLevel { get; set; }

        [DataMember]
        public int CustomOpacity { get; set; }

        [DataMember]
        public bool SyncAll { get; set; }

        [DataMember]
        public bool SyncTaskbar { get; set; }

        [DataMember]
        public string BorderMode { get; set; }

        [DataMember]
        public string BorderCustomHex { get; set; }

        [DataMember]
        public int FeatherBlend { get; set; }

        [DataMember]
        public string GlassMaterial { get; set; } // "frosted" (default) or "liquid"

        [DataMember]
        public string BorderLaceStyle { get; set; } // "scallop" | "vine" | "cloud" | "starlight" | "petal" | "cyber"

        [DataMember]
        public bool FollowSystemTheme { get; set; }

        [DataMember]
        public string ActiveStorePackId { get; set; }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext ctx)
        {
            CustomOpacity = 43;
            FeatherBlend = 9;
            GlassMaterial = "frosted";
            BorderLaceStyle = "vine";
            FollowSystemTheme = false;
            ActiveStorePackId = "";
        }

        public static ThemeSettings CreateDefault()
        {
            // Minimalist default style: lavender Liquid Glass · 27% opacity · clean thin rim (no everyday lace)
            ThemeSettings t = new ThemeSettings();
            t.ColorPreset = "lavender";
            t.CustomHex = "#F4A261";
            t.FrostLevel = "custom";
            t.CustomOpacity = 27;
            t.SyncAll = true;
            t.SyncTaskbar = true;
            t.BorderMode = "normal";
            t.BorderCustomHex = "#FFFFFF";
            t.FeatherBlend = 9;
            t.GlassMaterial = "liquid";
            t.BorderLaceStyle = "vine";
            t.FollowSystemTheme = false;
            t.ActiveStorePackId = "";
            return t;
        }

        public ThemeSettings Clone()
        {
            ThemeSettings c = new ThemeSettings();
            c.ColorPreset = this.ColorPreset;
            c.CustomHex = this.CustomHex;
            c.FrostLevel = this.FrostLevel;
            c.CustomOpacity = this.CustomOpacity;
            c.SyncAll = this.SyncAll;
            c.SyncTaskbar = this.SyncTaskbar;
            c.BorderMode = this.BorderMode;
            c.BorderCustomHex = this.BorderCustomHex;
            c.FeatherBlend = this.FeatherBlend;
            c.GlassMaterial = string.IsNullOrEmpty(this.GlassMaterial) ? "frosted" : this.GlassMaterial;
            c.BorderLaceStyle = string.IsNullOrEmpty(this.BorderLaceStyle) ? "vine" : this.BorderLaceStyle;
            c.FollowSystemTheme = this.FollowSystemTheme;
            c.ActiveStorePackId = this.ActiveStorePackId ?? "";
            return c;
        }

        public bool VisualEquals(ThemeSettings other)
        {
            if (other == null) return false;
            return string.Equals(this.ColorPreset ?? "", other.ColorPreset ?? "", StringComparison.OrdinalIgnoreCase)
                && string.Equals(this.CustomHex ?? "", other.CustomHex ?? "", StringComparison.OrdinalIgnoreCase)
                && string.Equals(this.FrostLevel ?? "", other.FrostLevel ?? "", StringComparison.OrdinalIgnoreCase)
                && ThemeEngine.GetEffectiveOpacityPercent(this) == ThemeEngine.GetEffectiveOpacityPercent(other)
                && string.Equals(this.BorderMode ?? "normal", other.BorderMode ?? "normal", StringComparison.OrdinalIgnoreCase)
                && string.Equals(this.BorderCustomHex ?? "#FFFFFF", other.BorderCustomHex ?? "#FFFFFF", StringComparison.OrdinalIgnoreCase)
                && this.FeatherBlend == other.FeatherBlend
                && string.Equals(string.IsNullOrEmpty(this.GlassMaterial) ? "frosted" : this.GlassMaterial,
                                 string.IsNullOrEmpty(other.GlassMaterial) ? "frosted" : other.GlassMaterial,
                                 StringComparison.OrdinalIgnoreCase)
                && string.Equals(string.IsNullOrEmpty(this.BorderLaceStyle) ? "vine" : this.BorderLaceStyle,
                                 string.IsNullOrEmpty(other.BorderLaceStyle) ? "vine" : other.BorderLaceStyle,
                                 StringComparison.OrdinalIgnoreCase)
                && this.FollowSystemTheme == other.FollowSystemTheme
                && string.Equals(this.ActiveStorePackId ?? "", other.ActiveStorePackId ?? "", StringComparison.OrdinalIgnoreCase);
        }
    }

    [DataContract]
    public class DockSettings : IExtensibleDataObject
    {
        private ExtensionDataObject _extData;
        public ExtensionDataObject ExtensionData { get { return _extData; } set { _extData = value; } }

        [DataMember]
        public string Id { get; set; }

        [DataMember]
        public string Name { get; set; }

        [DataMember]
        public bool ShowNameBadge { get; set; }

        [DataMember]
        public bool HideAppNames { get; set; }

        [DataMember]
        public bool UseCustomStyle { get; set; }

        [DataMember]
        public bool Visible { get; set; }

        [DataMember]
        public List<DockItemConfig> Items { get; set; }

        [DataMember]
        public double Left { get; set; }

        [DataMember]
        public double Top { get; set; }

        [DataMember]
        public double Width { get; set; }

        [DataMember]
        public double Speed { get; set; }

        [DataMember]
        public int Direction { get; set; }

        [DataMember]
        public bool PinToDesktop { get; set; }

        [DataMember]
        public bool Locked { get; set; }

        [DataMember]
        public bool Paused { get; set; }

        [DataMember]
        public bool WaterReflection { get; set; }

        [DataMember]
        public string ReflectionQuality { get; set; }

        [DataMember]
        public double CornerRadius { get; set; }

        [DataMember]
        public bool AutoCollectAndRestoreDesktop { get; set; }

        [DataMember]
        public bool WatchdogRestoreOnKill { get; set; }

        [DataMember]
        public bool LoopScrolling { get; set; }

        [DataMember]
        public bool StaticPagedMode { get; set; }

        [DataMember]
        public bool DrawerMode { get; set; }

        [DataMember]
        public List<string> ExcludedShortcutNames { get; set; }

        [DataMember]
        public ThemeSettings LocalTheme { get; set; }

        // Group E4: Per-monitor relative position memory (backward-compatible with Left/Top)
        [DataMember]
        public string MonitorDeviceName { get; set; }

        [DataMember]
        public double RelWorkX { get; set; }

        [DataMember]
        public double RelWorkY { get; set; }

        // Adaptive screen-proportional Conveyor scaling (60%..150% + AutoScaleToScreen)
        [DataMember]
        public bool AutoScaleToScreen { get; set; }

        [DataMember]
        public int ScalePercent { get; set; }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext ctx)
        {
            ShowNameBadge = false;
            HideAppNames = false;
            UseCustomStyle = false;
            CornerRadius = 20.0;
            ReflectionQuality = "high";
            AutoCollectAndRestoreDesktop = true;
            WatchdogRestoreOnKill = true;
            LoopScrolling = false;
            StaticPagedMode = false;
            DrawerMode = false;
            ExcludedShortcutNames = new List<string>();
            MonitorDeviceName = "";
            RelWorkX = -1.0;
            RelWorkY = -1.0;
            AutoScaleToScreen = false; // Preserve exact 100% size on existing upgraded configs
            ScalePercent = 100;
        }

        public static DockSettings CreateDefault()
        {
            DockSettings d = new DockSettings();
            d.Id = "dock-default";
            d.Name = "默认传送带";
            d.ShowNameBadge = false;
            d.HideAppNames = true;
            d.UseCustomStyle = false;
            d.Visible = true;
            d.Items = new List<DockItemConfig>();
            d.Left = -99999;
            d.Top = -99999;
            d.Width = 879;
            d.Speed = 48.0;
            d.Direction = 1;
            d.PinToDesktop = true;
            d.Locked = true;
            d.Paused = false;
            d.WaterReflection = false;
            d.ReflectionQuality = "high";
            d.CornerRadius = 24.0;
            d.AutoCollectAndRestoreDesktop = false; // Safe default: never remove newly added desktop shortcuts unless explicitly opted in
            d.WatchdogRestoreOnKill = true;
            d.LoopScrolling = false;
            d.StaticPagedMode = false;
            d.DrawerMode = false;
            d.ExcludedShortcutNames = new List<string>();
            d.LocalTheme = ThemeSettings.CreateDefault();
            d.MonitorDeviceName = "";
            d.RelWorkX = -1.0;
            d.RelWorkY = -1.0;
            d.AutoScaleToScreen = true; // New conveyors adapt automatically to screen resolution!
            d.ScalePercent = 100;
            return d;
        }
    }

    [DataContract]
    public class FileBoxSettings : IExtensibleDataObject
    {
        private ExtensionDataObject _extData;
        public ExtensionDataObject ExtensionData { get { return _extData; } set { _extData = value; } }

        [DataMember]
        public bool Visible { get; set; }

        [DataMember]
        public string StoragePath { get; set; }

        [DataMember]
        public double Left { get; set; }

        [DataMember]
        public double Top { get; set; }

        [DataMember]
        public bool PinToDesktop { get; set; }

        [DataMember]
        public bool Locked { get; set; }

        [DataMember]
        public string SortMode { get; set; }

        [DataMember]
        public bool SidebarMode { get; set; }

        [DataMember]
        public string SidebarSide { get; set; }

        [DataMember]
        public string DropActionDefault { get; set; } // "ask" | "move" | "copy" | "shortcut"

        [DataMember]
        public ThemeSettings LocalTheme { get; set; }

        // Group E4: Per-monitor relative position memory
        [DataMember]
        public string MonitorDeviceName { get; set; }

        [DataMember]
        public double RelWorkX { get; set; }

        [DataMember]
        public double RelWorkY { get; set; }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext ctx)
        {
            SidebarMode = true;
            SidebarSide = "right";
            DropActionDefault = "ask";
            MonitorDeviceName = "";
            RelWorkX = -1.0;
            RelWorkY = -1.0;
        }

        public static FileBoxSettings CreateDefault()
        {
            FileBoxSettings f = new FileBoxSettings();
            f.Visible = true;
            f.StoragePath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "桌面文件收纳箱");
            f.Left = -99999;
            f.Top = -99999;
            f.PinToDesktop = true;
            f.Locked = false;
            f.SortMode = "folders_recent";
            f.SidebarMode = true;
            f.SidebarSide = "right";
            f.DropActionDefault = "ask";
            f.LocalTheme = ThemeSettings.CreateDefault();
            f.MonitorDeviceName = "";
            f.RelWorkX = -1.0;
            f.RelWorkY = -1.0;
            return f;
        }
    }

    [DataContract]
    public class MusicWidgetSettings : IExtensibleDataObject
    {
        private ExtensionDataObject _extData;
        public ExtensionDataObject ExtensionData { get { return _extData; } set { _extData = value; } }

        [DataMember]
        public bool Enabled { get; set; }

        [DataMember]
        public string VisualMode { get; set; } // "bars" | "wave" | "ring"

        [DataMember]
        public string ColorScheme { get; set; } // "auto" | "cyber" | "btth" | "aurora"

        [DataMember]
        public int ScalePercent { get; set; } // 75..140

        [DataMember]
        public double Left { get; set; }

        [DataMember]
        public double Top { get; set; }

        [DataMember]
        public bool PinToDesktop { get; set; }

        [DataMember]
        public bool Locked { get; set; }

        [DataMember]
        public string MonitorDeviceName { get; set; }

        [DataMember]
        public double RelWorkX { get; set; }

        [DataMember]
        public double RelWorkY { get; set; }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext ctx)
        {
            Enabled = true;
            VisualMode = "bars";
            ColorScheme = "auto";
            ScalePercent = 100;
            Left = -99999;
            Top = -99999;
            PinToDesktop = true;
            Locked = false;
            MonitorDeviceName = "";
            RelWorkX = -1.0;
            RelWorkY = -1.0;
        }

        public static string NormalizeVisualMode(string mode)
        {
            string m = (mode ?? "bars").Trim().ToLowerInvariant();
            if (m != "bars" && m != "wave" && m != "ring") return "bars";
            return m;
        }

        public static string NormalizeColorScheme(string scheme)
        {
            string s = (scheme ?? "auto").Trim().ToLowerInvariant();
            if (s != "auto" && s != "cyber" && s != "btth" && s != "aurora") return "auto";
            return s;
        }

        public static MusicWidgetSettings CreateDefault()
        {
            MusicWidgetSettings m = new MusicWidgetSettings();
            m.Enabled = true;
            m.VisualMode = "bars";
            m.ColorScheme = "auto";
            m.ScalePercent = 100;
            m.Left = -99999;
            m.Top = -99999;
            m.PinToDesktop = true;
            m.Locked = false;
            m.MonitorDeviceName = "";
            m.RelWorkX = -1.0;
            m.RelWorkY = -1.0;
            return m;
        }
    }

    [DataContract]
    public class ClockWidgetSettings : IExtensibleDataObject
    {
        private ExtensionDataObject _extData;
        public ExtensionDataObject ExtensionData { get { return _extData; } set { _extData = value; } }

        [DataMember]
        public bool Enabled { get; set; }

        [DataMember]
        public string Style { get; set; } // "glass" | "neon" | "minimal"

        [DataMember]
        public bool Use24Hour { get; set; }

        [DataMember]
        public bool ShowSeconds { get; set; }

        [DataMember]
        public bool ShowLunar { get; set; }

        [DataMember]
        public int ScalePercent { get; set; } // 75..150

        [DataMember]
        public double Left { get; set; }

        [DataMember]
        public double Top { get; set; }

        [DataMember]
        public bool PinToDesktop { get; set; }

        [DataMember]
        public bool Locked { get; set; }

        [DataMember]
        public string MonitorDeviceName { get; set; }

        [DataMember]
        public double RelWorkX { get; set; }

        [DataMember]
        public double RelWorkY { get; set; }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext ctx)
        {
            Enabled = true;
            Style = "glass";
            Use24Hour = true;
            ShowSeconds = true;
            ShowLunar = true;
            ScalePercent = 100;
            Left = -99999;
            Top = -99999;
            PinToDesktop = true;
            Locked = false;
            MonitorDeviceName = "";
            RelWorkX = -1.0;
            RelWorkY = -1.0;
        }

        public static string NormalizeStyle(string style)
        {
            string s = (style ?? "glass").Trim().ToLowerInvariant();
            if (s != "glass" && s != "neon" && s != "minimal") return "glass";
            return s;
        }

        public static ClockWidgetSettings CreateDefault()
        {
            ClockWidgetSettings c = new ClockWidgetSettings();
            c.Enabled = true;
            c.Style = "glass";
            c.Use24Hour = true;
            c.ShowSeconds = true;
            c.ShowLunar = true;
            c.ScalePercent = 100;
            c.Left = -99999;
            c.Top = -99999;
            c.PinToDesktop = true;
            c.Locked = false;
            c.MonitorDeviceName = "";
            c.RelWorkX = -1.0;
            c.RelWorkY = -1.0;
            return c;
        }
    }

    [DataContract]
    public class AiProviderCalibration : IExtensibleDataObject
    {
        private ExtensionDataObject _extData;
        public ExtensionDataObject ExtensionData { get { return _extData; } set { _extData = value; } }

        [DataMember]
        public string ProviderKey { get; set; } // "claude" | "gemini" | "chatgpt"

        [DataMember]
        public bool UseManualOverride { get; set; }

        [DataMember]
        public double FiveHourPercent { get; set; }

        [DataMember]
        public string FiveHourResetIsoUtc { get; set; }

        [DataMember]
        public double SevenDayPercent { get; set; }

        [DataMember]
        public string SevenDayResetIsoUtc { get; set; }

        [DataMember]
        public string PlanLabel { get; set; }

        public static AiProviderCalibration CreateDefault(string key)
        {
            return new AiProviderCalibration
            {
                ProviderKey = key ?? "claude",
                UseManualOverride = false,
                FiveHourPercent = 0.0,
                FiveHourResetIsoUtc = "",
                SevenDayPercent = 0.0,
                SevenDayResetIsoUtc = "",
                PlanLabel = ""
            };
        }
    }

    [DataContract]
    public class AiQuotaAccountConfig : IExtensibleDataObject
    {
        private ExtensionDataObject _extData;
        public ExtensionDataObject ExtensionData { get { return _extData; } set { _extData = value; } }

        [DataMember]
        public string Id { get; set; }

        [DataMember]
        public string ProviderKey { get; set; } // "claude" | "gemini" | "chatgpt"

        [DataMember]
        public string Label { get; set; }

        [DataMember]
        public string ProfileDir { get; set; } // "" = default system home dir; non-empty = isolated profile dir!

        [DataMember]
        public bool Visible { get; set; }

        [DataMember]
        public bool UseManualOverride { get; set; }

        [DataMember]
        public double FiveHourPercent { get; set; } // internal consumed% 0..100

        [DataMember]
        public string FiveHourResetIsoUtc { get; set; }

        [DataMember]
        public double SevenDayPercent { get; set; } // internal consumed% 0..100

        [DataMember]
        public string SevenDayResetIsoUtc { get; set; }

        // Email-matched official snapshot persistence (essential for single-session CLIs like Antigravity `agy`
        // so inactive accounts retain their exact real 0%/remaining % and reset countdown after switching!)
        [DataMember(EmitDefaultValue = false)]
        public string BoundEmail { get; set; }

        [DataMember(EmitDefaultValue = false)]
        public bool HasCachedSnapshot { get; set; }

        [DataMember(EmitDefaultValue = false)]
        public double CachedFiveHourPercent { get; set; }

        [DataMember(EmitDefaultValue = false)]
        public string CachedFiveHourResetIsoUtc { get; set; }

        [DataMember(EmitDefaultValue = false)]
        public double CachedSevenDayPercent { get; set; }

        [DataMember(EmitDefaultValue = false)]
        public string CachedSevenDayResetIsoUtc { get; set; }

        [DataMember(EmitDefaultValue = false)]
        public string CachedSyncedIsoUtc { get; set; }

        [DataMember(EmitDefaultValue = false)]
        public string CachedPlanLabel { get; set; }

        public bool IsDefaultProfile
        {
            get { return string.IsNullOrEmpty(ProfileDir); }
        }

        public static string NormalizeProviderKey(string key)
        {
            string k = (key ?? "").Trim().ToLowerInvariant();
            if (k == "gemini") return "gemini";
            if (k == "chatgpt" || k == "codex" || k == "openai") return "chatgpt";
            return "claude";
        }

        public static AiQuotaAccountConfig CreateDefaultForProvider(string providerKey, string label, bool visible)
        {
            string pk = NormalizeProviderKey(providerKey);
            return new AiQuotaAccountConfig
            {
                Id = "default-" + pk,
                ProviderKey = pk,
                Label = label ?? "",
                ProfileDir = "",
                Visible = visible,
                UseManualOverride = false,
                FiveHourPercent = 0.0,
                FiveHourResetIsoUtc = "",
                SevenDayPercent = 0.0,
                SevenDayResetIsoUtc = ""
            };
        }

        public static AiQuotaAccountConfig CreateIsolatedAccount(string providerKey, string label, string baseProfilesDir)
        {
            string pk = NormalizeProviderKey(providerKey);
            string id = "acc-" + pk + "-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            string dir = !string.IsNullOrEmpty(baseProfilesDir) ? Path.Combine(baseProfilesDir, id) : "";
            return new AiQuotaAccountConfig
            {
                Id = id,
                ProviderKey = pk,
                Label = string.IsNullOrWhiteSpace(label) ? pk : label.Trim(),
                ProfileDir = dir,
                Visible = true,
                UseManualOverride = false,
                FiveHourPercent = 0.0,
                FiveHourResetIsoUtc = "",
                SevenDayPercent = 0.0,
                SevenDayResetIsoUtc = ""
            };
        }
    }

    [DataContract]
    public class AiQuotaWidgetSettings : IExtensibleDataObject
    {
        private ExtensionDataObject _extData;
        public ExtensionDataObject ExtensionData { get { return _extData; } set { _extData = value; } }

        [DataMember]
        public bool Enabled { get; set; }

        [DataMember]
        public bool ShowClaude { get; set; }

        [DataMember]
        public bool ShowGemini { get; set; }

        [DataMember]
        public bool ShowChatGpt { get; set; }

        [DataMember]
        public bool AutoSyncLocalCli { get; set; }

        [DataMember]
        public int RefreshIntervalMinutes { get; set; } // 1..30

        [DataMember]
        public bool CompactMode { get; set; }

        [DataMember]
        public double CornerRadius { get; set; } // -1 = follow Dock, or 0..24

        [DataMember]
        public int ScalePercent { get; set; } // 75..140

        [DataMember]
        public double Left { get; set; }

        [DataMember]
        public double Top { get; set; }

        [DataMember]
        public bool PinToDesktop { get; set; }

        [DataMember]
        public bool Locked { get; set; }

        [DataMember]
        public string MonitorDeviceName { get; set; }

        [DataMember]
        public double RelWorkX { get; set; }

        [DataMember]
        public double RelWorkY { get; set; }

        [DataMember]
        public List<AiProviderCalibration> Calibrations { get; set; }

        [DataMember]
        public string DisplayMode { get; set; } // "all" (tile all accounts) | "tabs" (per-provider account switcher)

        [DataMember]
        public List<AiQuotaAccountConfig> Accounts { get; set; }

        [DataMember]
        public string SelectedClaudeAccountId { get; set; }

        [DataMember]
        public string SelectedGeminiAccountId { get; set; }

        [DataMember]
        public string SelectedChatGptAccountId { get; set; }

        public static string NormalizeDisplayMode(string mode)
        {
            string m = (mode ?? "").Trim().ToLowerInvariant();
            return (m == "tabs") ? "tabs" : "all";
        }

        public string GetSelectedAccountId(string providerKey)
        {
            string pk = AiQuotaAccountConfig.NormalizeProviderKey(providerKey);
            if (pk == "gemini") return SelectedGeminiAccountId ?? "";
            if (pk == "chatgpt") return SelectedChatGptAccountId ?? "";
            return SelectedClaudeAccountId ?? "";
        }

        public void SetSelectedAccountId(string providerKey, string accountId)
        {
            string pk = AiQuotaAccountConfig.NormalizeProviderKey(providerKey);
            if (pk == "gemini") SelectedGeminiAccountId = accountId ?? "";
            else if (pk == "chatgpt") SelectedChatGptAccountId = accountId ?? "";
            else SelectedClaudeAccountId = accountId ?? "";
        }

        public AiQuotaAccountConfig FindAccountById(string id)
        {
            if (Accounts == null || string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < Accounts.Count; i++)
            {
                if (Accounts[i] != null && string.Equals(Accounts[i].Id, id, StringComparison.OrdinalIgnoreCase))
                    return Accounts[i];
            }
            return null;
        }

        /// <summary>
        /// Ensures at least the 3 default provider slots exist, migrating legacy v2.2.x Show*/Calibrations seamlessly.
        /// </summary>
        public void EnsureAccountsInitialized()
        {
            DisplayMode = NormalizeDisplayMode(DisplayMode);
            if (Accounts == null) Accounts = new List<AiQuotaAccountConfig>();
            if (Accounts.Count == 0)
            {
                AiQuotaAccountConfig cl = AiQuotaAccountConfig.CreateDefaultForProvider("claude", "", ShowClaude);
                AiQuotaAccountConfig gm = AiQuotaAccountConfig.CreateDefaultForProvider("gemini", "", ShowGemini);
                AiQuotaAccountConfig cg = AiQuotaAccountConfig.CreateDefaultForProvider("chatgpt", "", ShowChatGpt);
                MigrateLegacyCalibration(cl, FindCalibration("claude"));
                MigrateLegacyCalibration(gm, FindCalibration("gemini"));
                MigrateLegacyCalibration(cg, FindCalibration("chatgpt"));
                Accounts.Add(cl);
                Accounts.Add(gm);
                Accounts.Add(cg);
            }
            for (int i = 0; i < Accounts.Count; i++)
            {
                AiQuotaAccountConfig a = Accounts[i];
                if (a == null) continue;
                a.ProviderKey = AiQuotaAccountConfig.NormalizeProviderKey(a.ProviderKey);
                if (string.IsNullOrEmpty(a.Id)) a.Id = "acc-" + a.ProviderKey + "-" + i;
                if (a.Label == null) a.Label = "";
                if (a.ProfileDir == null) a.ProfileDir = "";
                if (a.BoundEmail == null) a.BoundEmail = "";
                if (a.CachedFiveHourResetIsoUtc == null) a.CachedFiveHourResetIsoUtc = "";
                if (a.CachedSevenDayResetIsoUtc == null) a.CachedSevenDayResetIsoUtc = "";
                if (a.CachedSyncedIsoUtc == null) a.CachedSyncedIsoUtc = "";
                if (a.CachedPlanLabel == null) a.CachedPlanLabel = "";
            }
        }

        private static void MigrateLegacyCalibration(AiQuotaAccountConfig target, AiProviderCalibration legacy)
        {
            if (target == null || legacy == null || !legacy.UseManualOverride) return;
            target.UseManualOverride = true;
            target.FiveHourPercent = legacy.FiveHourPercent;
            target.FiveHourResetIsoUtc = legacy.FiveHourResetIsoUtc ?? "";
            target.SevenDayPercent = legacy.SevenDayPercent;
            target.SevenDayResetIsoUtc = legacy.SevenDayResetIsoUtc ?? "";
        }

        public AiProviderCalibration FindCalibration(string providerKey)
        {
            if (Calibrations == null || string.IsNullOrEmpty(providerKey)) return null;
            for (int i = 0; i < Calibrations.Count; i++)
            {
                if (Calibrations[i] != null && string.Equals(Calibrations[i].ProviderKey, providerKey, StringComparison.OrdinalIgnoreCase))
                    return Calibrations[i];
            }
            return null;
        }

        public AiProviderCalibration GetOrCreateCalibration(string providerKey)
        {
            if (Calibrations == null) Calibrations = new List<AiProviderCalibration>();
            AiProviderCalibration c = FindCalibration(providerKey);
            if (c == null)
            {
                c = AiProviderCalibration.CreateDefault(providerKey);
                Calibrations.Add(c);
            }
            return c;
        }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext ctx)
        {
            Enabled = true;
            ShowClaude = true;
            ShowGemini = true;
            ShowChatGpt = true;
            AutoSyncLocalCli = true;
            RefreshIntervalMinutes = 3;
            CompactMode = false;
            CornerRadius = -1.0;
            ScalePercent = 100;
            Left = -99999;
            Top = -99999;
            PinToDesktop = true;
            Locked = false;
            MonitorDeviceName = "";
            RelWorkX = -1.0;
            RelWorkY = -1.0;
            Calibrations = new List<AiProviderCalibration>();
            DisplayMode = "all";
            Accounts = new List<AiQuotaAccountConfig>();
            SelectedClaudeAccountId = "";
            SelectedGeminiAccountId = "";
            SelectedChatGptAccountId = "";
        }

        public static AiQuotaWidgetSettings CreateDefault()
        {
            AiQuotaWidgetSettings a = new AiQuotaWidgetSettings();
            a.Enabled = true;
            a.ShowClaude = true;
            a.ShowGemini = true;
            a.ShowChatGpt = true;
            a.AutoSyncLocalCli = true;
            a.RefreshIntervalMinutes = 3;
            a.CompactMode = false;
            a.CornerRadius = -1.0;
            a.ScalePercent = 100;
            a.Left = -99999;
            a.Top = -99999;
            a.PinToDesktop = true;
            a.Locked = false;
            a.MonitorDeviceName = "";
            a.RelWorkX = -1.0;
            a.RelWorkY = -1.0;
            a.Calibrations = new List<AiProviderCalibration>();
            a.DisplayMode = "all";
            a.Accounts = new List<AiQuotaAccountConfig>();
            a.EnsureAccountsInitialized();
            return a;
        }
    }

    [DataContract]
    public class FestivalSettings : IExtensibleDataObject
    {
        private ExtensionDataObject _extData;
        public ExtensionDataObject ExtensionData { get { return _extData; } set { _extData = value; } }

        [DataMember]
        public bool Enabled { get; set; }

        [DataMember]
        public string Mode { get; set; }

        [DataMember]
        public string RegionOverride { get; set; }

        [DataMember]
        public string StarryPhaseOverride { get; set; }

        [DataMember]
        public int DecorScalePercent { get; set; }

        // Group C8: Easter egg master switch & photosensitivity-safe reduced flash mode
        [DataMember]
        public bool EasterEggsEnabled { get; set; }

        [DataMember]
        public bool ReducedFlashMode { get; set; }

        // Group E3: Remember first Creeper blast confirmation so accidental single-click never hijacks desktop
        [DataMember]
        public bool CreeperClickConfirmed { get; set; }

        // BTTH Flame Lotus: Remember first-time completed/skipped full-screen entrance
        [DataMember]
        public bool BtthIntroSeen { get; set; }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext ctx)
        {
            Enabled = true;
            Mode = "auto";
            RegionOverride = "auto";
            StarryPhaseOverride = "auto";
            DecorScalePercent = 60;
            EasterEggsEnabled = true;
            ReducedFlashMode = false;
            CreeperClickConfirmed = false;
            BtthIntroSeen = false;
        }

        public static FestivalSettings CreateDefault()
        {
            // Keep everyday desktop clean & minimal; festival decorations turn on when enabled by user
            FestivalSettings f = new FestivalSettings();
            f.Enabled = false;
            f.Mode = "auto";
            f.StarryPhaseOverride = "auto";
            f.DecorScalePercent = 60;
            f.RegionOverride = "auto";
            f.EasterEggsEnabled = true;
            f.ReducedFlashMode = false;
            f.CreeperClickConfirmed = false;
            f.BtthIntroSeen = false;
            return f;
        }

        public FestivalSettings Clone()
        {
            FestivalSettings c = new FestivalSettings();
            c.Enabled = this.Enabled;
            c.Mode = string.IsNullOrEmpty(this.Mode) ? "auto" : this.Mode;
            c.RegionOverride = string.IsNullOrEmpty(this.RegionOverride) ? "auto" : this.RegionOverride;
            c.StarryPhaseOverride = string.IsNullOrEmpty(this.StarryPhaseOverride) ? "auto" : this.StarryPhaseOverride;
            c.DecorScalePercent = this.DecorScalePercent;
            c.EasterEggsEnabled = this.EasterEggsEnabled;
            c.ReducedFlashMode = this.ReducedFlashMode;
            c.CreeperClickConfirmed = this.CreeperClickConfirmed;
            c.BtthIntroSeen = this.BtthIntroSeen;
            return c;
        }

        public bool ContentEquals(FestivalSettings other)
        {
            if (other == null) return false;
            return this.Enabled == other.Enabled
                && string.Equals(this.Mode ?? "auto", other.Mode ?? "auto", StringComparison.OrdinalIgnoreCase)
                && string.Equals(this.RegionOverride ?? "auto", other.RegionOverride ?? "auto", StringComparison.OrdinalIgnoreCase)
                && string.Equals(this.StarryPhaseOverride ?? "auto", other.StarryPhaseOverride ?? "auto", StringComparison.OrdinalIgnoreCase)
                && this.DecorScalePercent == other.DecorScalePercent
                && this.EasterEggsEnabled == other.EasterEggsEnabled
                && this.ReducedFlashMode == other.ReducedFlashMode;
        }
    }

    [DataContract]
    public class UpdateSettings : IExtensibleDataObject
    {
        private ExtensionDataObject _extData;
        public ExtensionDataObject ExtensionData { get { return _extData; } set { _extData = value; } }

        [DataMember]
        public bool AutoUpdateEnabled { get; set; }

        [DataMember]
        public int CheckIntervalHours { get; set; }

        [DataMember]
        public bool UseMirrorFallback { get; set; }

        [DataMember]
        public string LastCheckUtc { get; set; }

        [DataMember]
        public string LastKnownVersion { get; set; }

        [DataMember]
        public string HighestInstalledVersion { get; set; }

        [DataMember]
        public string LastSeenWhatsNewVersion { get; set; }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext ctx)
        {
            AutoUpdateEnabled = true;
            CheckIntervalHours = 24;
            UseMirrorFallback = true;
            LastCheckUtc = "";
            LastKnownVersion = "";
            HighestInstalledVersion = "";
            LastSeenWhatsNewVersion = "";
        }

        public static UpdateSettings CreateDefault()
        {
            UpdateSettings u = new UpdateSettings();
            u.AutoUpdateEnabled = true;
            u.CheckIntervalHours = 24;
            u.UseMirrorFallback = true;
            u.LastCheckUtc = "";
            u.LastKnownVersion = "";
            u.HighestInstalledVersion = AppInfo.Version;
            u.LastSeenWhatsNewVersion = AppInfo.Version;
            return u;
        }
    }

    [DataContract]
    public class PerformanceSettings : IExtensibleDataObject
    {
        private ExtensionDataObject _extData;
        public ExtensionDataObject ExtensionData { get { return _extData; } set { _extData = value; } }

        [DataMember]
        public int TargetFps { get; set; } // 0 = Unlimited, 30..240 = FPS cap

        [DataMember]
        public bool SmoothMode { get; set; }

        // Phase 2: 4-tier performance presets & non-destructive power/audio controls
        [DataMember]
        public string Preset { get; set; } // "low" | "balanced" | "high" | "ultra" | "custom"

        [DataMember]
        public string CustomBasePreset { get; set; } // underlying tier when Preset == "custom"

        [DataMember]
        public bool PauseOnLockScreen { get; set; }

        [DataMember]
        public bool AvoidFullscreenFocus { get; set; }

        [DataMember]
        public bool BatteryAutoLowPower { get; set; }

        [DataMember]
        public int AudioVolumePercent { get; set; } // 0..100

        [DataMember]
        public bool SoundMuted { get; set; }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext ctx)
        {
            TargetFps = 60;
            SmoothMode = false;
            Preset = "";
            CustomBasePreset = RenderPerformance.TierBalanced;
            PauseOnLockScreen = true;
            AvoidFullscreenFocus = true;
            BatteryAutoLowPower = true;
            AudioVolumePercent = 100;
            SoundMuted = false;
        }

        public static PerformanceSettings CreateDefault()
        {
            PerformanceSettings p = new PerformanceSettings();
            p.TargetFps = 60;
            p.SmoothMode = false;
            p.Preset = RenderPerformance.TierBalanced;
            p.CustomBasePreset = RenderPerformance.TierBalanced;
            p.PauseOnLockScreen = true;
            p.AvoidFullscreenFocus = true;
            p.BatteryAutoLowPower = true;
            p.AudioVolumePercent = 100;
            p.SoundMuted = false;
            return p;
        }
    }

    [DataContract]
    public class GlassDeskConfig : IExtensibleDataObject
    {
        private ExtensionDataObject _extData;
        public ExtensionDataObject ExtensionData { get { return _extData; } set { _extData = value; } }

        [DataMember]
        public string Language { get; set; }

        [DataMember]
        public ThemeSettings GlobalTheme { get; set; }

        [DataMember]
        public DockSettings Dock { get; set; }

        [DataMember]
        public List<DockSettings> Docks { get; set; }

        [DataMember]
        public FileBoxSettings FileBox { get; set; }

        [DataMember]
        public MusicWidgetSettings MusicWidget { get; set; }

        [DataMember]
        public ClockWidgetSettings ClockWidget { get; set; }

        [DataMember]
        public AiQuotaWidgetSettings AiQuotaWidget { get; set; }

        [DataMember]
        public FestivalSettings Festival { get; set; }

        [DataMember]
        public UpdateSettings Update { get; set; }

        [DataMember]
        public PerformanceSettings Performance { get; set; }

        [DataMember]
        public bool Initialized { get; set; }

        [DataMember]
        public int ConfigSchemaVersion { get; set; }

        [DataMember]
        public bool InstalledMode { get; set; }

        [DataMember]
        public string InstallDir { get; set; }

        [DataMember]
        public bool CreatedStartMenuShortcut { get; set; }

        [DataMember]
        public string StartMenuShortcutPath { get; set; }

        [DataMember]
        public bool CreatedDesktopEntry { get; set; }

        [DataMember]
        public string DesktopEntryPath { get; set; }

        // Forward-compatible fields reserved for Phase 2/3 (Star reminder & 4-tier performance presets)
        [DataMember]
        public string PerformancePreset { get; set; }

        [DataMember]
        public string SupportPromptState { get; set; } // "" | "later" | "supported" | "dismissed"

        [DataMember]
        public int SessionLaunchCount { get; set; }

        [DataMember]
        public bool PendingSupportPrompt { get; set; }

        [DataMember]
        public bool FirstInstallPromptShown { get; set; }

        [DataMember]
        public int LastPromptedMilestone { get; set; }

        [DataMember]
        public bool StartExpandedOnBoot { get; set; }

        // System Taskbar visibility mode: "keep" | "autohide" | "hide"
        [DataMember]
        public string SystemTaskbarMode { get; set; }

        [DataMember]
        public bool TaskbarHideNoticeShown { get; set; }

        // Running-app window Genie suction/pop-out animation toggle
        [DataMember]
        public bool WindowGenieAnimationEnabled { get; set; }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext ctx)
        {
            Language = "zh-CN";
            MusicWidget = MusicWidgetSettings.CreateDefault();
            ClockWidget = ClockWidgetSettings.CreateDefault();
            AiQuotaWidget = AiQuotaWidgetSettings.CreateDefault();
            Festival = FestivalSettings.CreateDefault();
            Update = UpdateSettings.CreateDefault();
            Performance = PerformanceSettings.CreateDefault();
            ConfigSchemaVersion = 1; // Legacy v1.7.0 and older configs lack this field -> triggers one-time backup migration
            PerformancePreset = "";
            SupportPromptState = "";
            FirstInstallPromptShown = false;
            LastPromptedMilestone = 0;
            StartExpandedOnBoot = true;
            SystemTaskbarMode = "keep";
            TaskbarHideNoticeShown = false;
            WindowGenieAnimationEnabled = true;
        }

        public static GlassDeskConfig CreateDefault()
        {
            GlassDeskConfig cfg = new GlassDeskConfig();
            cfg.Language = "zh-CN";
            cfg.GlobalTheme = ThemeSettings.CreateDefault();
            cfg.Dock = DockSettings.CreateDefault();
            cfg.Docks = new List<DockSettings> { cfg.Dock };
            cfg.FileBox = FileBoxSettings.CreateDefault();
            cfg.MusicWidget = MusicWidgetSettings.CreateDefault();
            cfg.ClockWidget = ClockWidgetSettings.CreateDefault();
            cfg.AiQuotaWidget = AiQuotaWidgetSettings.CreateDefault();
            cfg.Festival = FestivalSettings.CreateDefault();
            cfg.Update = UpdateSettings.CreateDefault();
            cfg.Performance = PerformanceSettings.CreateDefault();
            cfg.Initialized = false;
            cfg.ConfigSchemaVersion = 2;
            cfg.PerformancePreset = "balanced";
            cfg.SupportPromptState = "";
            cfg.FirstInstallPromptShown = false;
            cfg.LastPromptedMilestone = 0;
            cfg.StartExpandedOnBoot = true;
            cfg.SystemTaskbarMode = "keep";
            cfg.TaskbarHideNoticeShown = false;
            cfg.WindowGenieAnimationEnabled = true;
            return cfg;
        }
    }

    public static class AppDataStore
    {
        public const int CurrentConfigSchemaVersion = 2;

        // Test/sandbox override (null in normal production execution -> uses %AppData%\GlassDesk)
        public static string DataDirOverride { get; set; }

        public static bool ConfigRecoveredFromBackup { get; private set; }
        public static bool ConfigReadOnlyBecauseNewerSchema { get; private set; }
        public static bool ConfigRecoveryLockActive { get; private set; }
        public static string ConfigCorruptQuarantinePath { get; private set; }
        public static string LastLoadWarning { get; private set; }
        public static string LastSaveError { get; private set; }

        public static void ResetDiagnosticFlags()
        {
            ConfigRecoveredFromBackup = false;
            ConfigReadOnlyBecauseNewerSchema = false;
            ConfigRecoveryLockActive = false;
            ConfigCorruptQuarantinePath = "";
            LastLoadWarning = "";
            LastSaveError = "";
        }

        public static void ClearRecoveryLockForExplicitSave()
        {
            ConfigRecoveryLockActive = false;
        }

        public static string DataDir
        {
            get
            {
                string dir = !string.IsNullOrWhiteSpace(DataDirOverride)
                    ? DataDirOverride
                    : Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                        "GlassDesk");
                if (!Directory.Exists(dir))
                {
                    try { Directory.CreateDirectory(dir); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
                }
                return dir;
            }
        }

        public static string ConfigPath
        {
            get { return Path.Combine(DataDir, "config.json"); }
        }

        public static string ConfigBackupPath
        {
            get { return Path.Combine(DataDir, "config.json.bak"); }
        }

        public static string ManagedShortcutsDir
        {
            get
            {
                string dir = Path.Combine(DataDir, "shortcuts");
                if (!Directory.Exists(dir))
                {
                    try { Directory.CreateDirectory(dir); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
                }
                return dir;
            }
        }

        public static string ThemesDir
        {
            get
            {
                string dir = Path.Combine(DataDir, "themes");
                if (!Directory.Exists(dir))
                {
                    try { Directory.CreateDirectory(dir); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
                }
                return dir;
            }
        }

        public static string StorePreviewCacheDir
        {
            get
            {
                string dir = Path.Combine(Path.Combine(DataDir, "cache"), "store_preview");
                if (!Directory.Exists(dir))
                {
                    try { Directory.CreateDirectory(dir); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
                }
                return dir;
            }
        }

        public static string RecoveryIndexPath
        {
            get { return Path.Combine(DataDir, "recovery_index.json"); }
        }

        public static string InstanceLockPath
        {
            get { return Path.Combine(DataDir, "instance.lock.json"); }
        }

        private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);

        private static bool TryDeserializeConfigBytes(byte[] bytes, out GlassDeskConfig cfg, out string error)
        {
            cfg = null;
            error = "";
            if (bytes == null || bytes.Length == 0)
            {
                error = "Config file is empty";
                return false;
            }
            try
            {
                int offset = (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF) ? 3 : 0;
                using (MemoryStream ms = new MemoryStream(bytes, offset, bytes.Length - offset))
                {
                    DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(GlassDeskConfig));
                    GlassDeskConfig parsed = ser.ReadObject(ms) as GlassDeskConfig;
                    if (parsed == null)
                    {
                        error = "Deserialized config was null";
                        return false;
                    }
                    cfg = parsed;
                    return true;
                }
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private static bool TryReadAllBytesWithRetry(string path, out byte[] bytes, out string error)
        {
            bytes = null;
            error = "";
            for (int attempt = 0; attempt < 3; attempt++)
            {
                try
                {
                    bytes = File.ReadAllBytes(path);
                    return true;
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                    if (attempt < 2) Thread.Sleep(80);
                }
            }
            return false;
        }

        private static string QuarantineCorruptFile(string sourcePath)
        {
            if (string.IsNullOrEmpty(sourcePath) || !File.Exists(sourcePath)) return "";
            try
            {
                string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
                string dst = Path.Combine(DataDir, "config.corrupt." + stamp + ".json");
                for (int n = 1; n <= 99 && File.Exists(dst); n++)
                {
                    dst = Path.Combine(DataDir, string.Format("config.corrupt.{0}.{1}.json", stamp, n));
                }
                try
                {
                    File.Move(sourcePath, dst);
                    return dst;
                }
                catch
                {
                    File.Copy(sourcePath, dst, false);
                    return dst;
                }
            }
            catch (Exception ex)
            {
                AppLog.Error("Config.Quarantine", "Failed to quarantine corrupt config", ex);
                return "";
            }
        }

        public static GlassDeskConfig Load()
        {
            ResetDiagnosticFlags();

            string cfgPath = ConfigPath;
            if (!File.Exists(cfgPath))
            {
                // If main config is missing (e.g. crashed mid-rename) but a healthy .bak exists, recover it!
                string bakPath = ConfigBackupPath;
                if (File.Exists(bakPath))
                {
                    byte[] bakBytes;
                    string bakReadErr;
                    GlassDeskConfig bakCfg;
                    string bakParseErr;
                    if (TryReadAllBytesWithRetry(bakPath, out bakBytes, out bakReadErr) &&
                        TryDeserializeConfigBytes(bakBytes, out bakCfg, out bakParseErr))
                    {
                        ConfigRecoveredFromBackup = true;
                        LastLoadWarning = "Recovered config from backup (.bak) because config.json was missing.";
                        AppLog.Warn("Config.Load", LastLoadWarning, null);
                        bool mig = MigrateLegacyConfigIfNeeded(bakCfg, bakBytes);
                        Normalize(bakCfg);
                        if (!ConfigReadOnlyBecauseNewerSchema)
                        {
                            string saveErr;
                            TrySave(bakCfg, out saveErr);
                        }
                        else if (mig)
                        {
                            AppLog.Warn("Config.Load", "Skipped save due to newer schema read-only guard", null);
                        }
                        return bakCfg;
                    }
                }

                // Genuine first-time launch (neither config.json nor valid .bak exists)
                GlassDeskConfig fresh = GlassDeskConfig.CreateDefault();
                fresh.Initialized = false;
                EnsureDirectory(fresh.FileBox.StoragePath);
                return fresh;
            }

            // config.json exists -> NEVER silently treat a read/parse error as first-run!
            byte[] bytes;
            string readErr;
            if (TryReadAllBytesWithRetry(cfgPath, out bytes, out readErr))
            {
                GlassDeskConfig cfg;
                string parseErr;
                if (TryDeserializeConfigBytes(bytes, out cfg, out parseErr))
                {
                    bool migrated = MigrateLegacyConfigIfNeeded(cfg, bytes);
                    Normalize(cfg);
                    if (migrated && !ConfigReadOnlyBecauseNewerSchema)
                    {
                        string saveErr;
                        if (!TrySave(cfg, out saveErr))
                        {
                            AppLog.Error("Config.Load", "Failed to save migrated config: " + saveErr, null);
                        }
                    }
                    return cfg;
                }
                readErr = parseErr;
            }

            // Read or parse failed on an EXISTING config.json -> quarantine it & attempt backup recovery!
            AppLog.Error("Config.Load", "Existing config.json failed to load (" + readErr + "); quarantining.", null);
            ConfigCorruptQuarantinePath = QuarantineCorruptFile(cfgPath);

            string[] backupCandidates = new string[]
            {
                ConfigBackupPath,
                Path.Combine(DataDir, "config.v170.bak")
            };
            for (int i = 0; i < backupCandidates.Length; i++)
            {
                string cand = backupCandidates[i];
                if (!File.Exists(cand)) continue;
                byte[] bBytes;
                string bReadErr;
                GlassDeskConfig bCfg;
                string bParseErr;
                if (TryReadAllBytesWithRetry(cand, out bBytes, out bReadErr) &&
                    TryDeserializeConfigBytes(bBytes, out bCfg, out bParseErr))
                {
                    ConfigRecoveredFromBackup = true;
                    LastLoadWarning = "Corrupt config quarantined; recovered from " + Path.GetFileName(cand);
                    AppLog.Warn("Config.Load", LastLoadWarning, null);
                    MigrateLegacyConfigIfNeeded(bCfg, bBytes);
                    Normalize(bCfg);
                    if (!ConfigReadOnlyBecauseNewerSchema)
                    {
                        string saveErr;
                        TrySave(bCfg, out saveErr);
                    }
                    return bCfg;
                }
            }

            // No usable backup available: return safe in-memory defaults with recovery write-lock active so
            // background Saves CANNOT overwrite user's quarantined state or non-empty recovery_index.json!
            ConfigRecoveryLockActive = true;
            LastLoadWarning = "Config corrupted and no valid backup found (" + readErr + "); auto-save paused to protect remaining data.";
            AppLog.Error("Config.Load", LastLoadWarning, null);

            GlassDeskConfig safeDef = GlassDeskConfig.CreateDefault();
            safeDef.Initialized = true; // Do NOT re-trigger destructive first-run desktop collection on corrupt load!
            EnsureDirectory(safeDef.FileBox.StoragePath);
            return safeDef;
        }

        private static string ComputeBytesSha256(byte[] data)
        {
            if (data == null || data.Length == 0) return "";
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
            {
                byte[] h = sha.ComputeHash(data);
                StringBuilder sb = new StringBuilder(64);
                for (int i = 0; i < h.Length; i++) sb.Append(h[i].ToString("X2"));
                return sb.ToString();
            }
        }

        private static bool WriteVerifiedAtomicBackup(string targetPath, byte[] rawBytes, out string error)
        {
            error = "";
            if (string.IsNullOrEmpty(targetPath) || rawBytes == null || rawBytes.Length == 0)
            {
                error = "Empty backup payload";
                return false;
            }
            string expectedSha = ComputeBytesSha256(rawBytes);
            string tmp = targetPath + ".tmp." + Process.GetCurrentProcess().Id + "." + Thread.CurrentThread.ManagedThreadId;
            try
            {
                using (FileStream fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    fs.Write(rawBytes, 0, rawBytes.Length);
                    fs.Flush(true);
                }
                FileInfo fi = new FileInfo(tmp);
                if (fi.Length != rawBytes.Length)
                {
                    error = "Backup length mismatch";
                    return false;
                }
                string actualSha = ComputeFileSha256(tmp);
                if (!string.Equals(actualSha, expectedSha, StringComparison.OrdinalIgnoreCase))
                {
                    error = "Backup SHA-256 verification mismatch";
                    return false;
                }
                if (File.Exists(targetPath))
                {
                    File.Replace(tmp, targetPath, null, true);
                }
                else
                {
                    File.Move(tmp, targetPath);
                }
                return File.Exists(targetPath) && string.Equals(ComputeFileSha256(targetPath), expectedSha, StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
            finally
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
            }
        }

        public static bool MigrateLegacyConfigIfNeeded(GlassDeskConfig cfg, byte[] rawBackupBytes)
        {
            if (cfg == null) return false;

            // Group A3: Future schema version guard (prevent older app from silently downgrading newer config!)
            if (cfg.ConfigSchemaVersion > CurrentConfigSchemaVersion)
            {
                ConfigReadOnlyBecauseNewerSchema = true;
                LastLoadWarning = string.Format("Config schema v{0} is newer than supported v{1}; running in read-only config protection mode.",
                    cfg.ConfigSchemaVersion, CurrentConfigSchemaVersion);
                AppLog.Warn("Config.Migrate", LastLoadWarning, null);
                if (rawBackupBytes != null && rawBackupBytes.Length > 0)
                {
                    string newerBak = Path.Combine(DataDir, string.Format("config.newer-v{0}.{1}.bak",
                        cfg.ConfigSchemaVersion, DateTime.Now.ToString("yyyyMMdd-HHmmss")));
                    string bakErr;
                    WriteVerifiedAtomicBackup(newerBak, rawBackupBytes, out bakErr);
                }
                return false;
            }

            if (cfg.ConfigSchemaVersion >= CurrentConfigSchemaVersion) return false;

            // Mandatory verified atomic backup of v1.7.0 (or older) raw config BEFORE bumping schema to v2!
            if (rawBackupBytes == null || rawBackupBytes.Length == 0)
            {
                AppLog.Error("Config.Migrate", "Aborting migration: raw v1 config bytes unavailable for backup.", null);
                return false;
            }

            string bakPath = Path.Combine(DataDir, "config.v170.bak");
            string expectedSha = ComputeBytesSha256(rawBackupBytes);
            bool needWriteBackup = true;
            if (File.Exists(bakPath))
            {
                string existingSha = ComputeFileSha256(bakPath);
                if (string.Equals(existingSha, expectedSha, StringComparison.OrdinalIgnoreCase))
                {
                    needWriteBackup = false; // Exact backup already verified on disk
                }
                else
                {
                    // Different v1 config after downgrade+re-upgrade -> preserve previous backup and save timestamped copy!
                    bakPath = Path.Combine(DataDir, "config.v170." + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".bak");
                }
            }

            if (needWriteBackup)
            {
                string bakErr;
                if (!WriteVerifiedAtomicBackup(bakPath, rawBackupBytes, out bakErr))
                {
                    AppLog.Error("Config.Migrate", "Aborting schema migration because backup failed: " + bakErr, null);
                    return false;
                }
            }

            // Idempotent per-item provenance backfill with reference deduplication (never crashes Load!)
            HashSet<DockItemConfig> visited = new HashSet<DockItemConfig>();
            if (cfg.Docks != null)
            {
                for (int d = 0; d < cfg.Docks.Count; d++)
                {
                    DockSettings ds = cfg.Docks[d];
                    if (ds == null || ds.Items == null) continue;
                    for (int i = 0; i < ds.Items.Count; i++)
                    {
                        DockItemConfig it = ds.Items[i];
                        if (it == null || !visited.Add(it)) continue;
                        try { BackfillItemProvenance(it); }
                        catch (Exception ex) { AppLog.Warn("Config.Backfill", "Failed backfilling dock item", ex); }
                    }
                }
            }
            if (cfg.Dock != null && cfg.Dock.Items != null)
            {
                for (int i = 0; i < cfg.Dock.Items.Count; i++)
                {
                    DockItemConfig it = cfg.Dock.Items[i];
                    if (it == null || !visited.Add(it)) continue;
                    try { BackfillItemProvenance(it); }
                    catch (Exception ex) { AppLog.Warn("Config.Backfill", "Failed backfilling legacy dock item", ex); }
                }
            }
            cfg.ConfigSchemaVersion = CurrentConfigSchemaVersion;
            return true;
        }

        public static string ClassifySourceOrigin(string fullPath)
        {
            if (string.IsNullOrEmpty(fullPath)) return "other";
            try
            {
                string norm = Path.GetFullPath(fullPath);
                string uDesk = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                string pDesk = Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory);
                if (!string.IsNullOrEmpty(uDesk) && norm.StartsWith(Path.GetFullPath(uDesk).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
                    return "user_desktop";
                if (!string.IsNullOrEmpty(pDesk) && norm.StartsWith(Path.GetFullPath(pDesk).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
                    return "public_desktop";
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
            return "other";
        }

        public static string ComputeFileSha256(string filePath)
        {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return "";
            try
            {
                using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
                using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    byte[] h = sha.ComputeHash(fs);
                    StringBuilder sb = new StringBuilder(64);
                    for (int i = 0; i < h.Length; i++) sb.Append(h[i].ToString("X2"));
                    return sb.ToString();
                }
            }
            catch
            {
                return "";
            }
        }

        public static bool VerifyManagedCopyIntegrity(string sourcePath, string managedPath, out string copyId)
        {
            copyId = "";
            if (string.IsNullOrEmpty(sourcePath) || string.IsNullOrEmpty(managedPath)) return false;
            if (!File.Exists(sourcePath) || !File.Exists(managedPath)) return false;
            try
            {
                string fullSrc = Path.GetFullPath(sourcePath);
                string fullDst = Path.GetFullPath(managedPath);
                if (string.Equals(fullSrc, fullDst, StringComparison.OrdinalIgnoreCase)) return false;
                FileInfo fiDst = new FileInfo(fullDst);
                if (fiDst.Length <= 0) return false;
                if (!DesktopLayoutManager.FilesAreByteIdentical(fullSrc, fullDst)) return false;
                string sha = ComputeFileSha256(fullDst);
                if (string.IsNullOrEmpty(sha)) return false;
                copyId = sha;
                return VerifyShortcutUsable(fullDst);
            }
            catch
            {
                return false;
            }
        }

        public static void BackfillItemProvenance(DockItemConfig item)
        {
            if (item == null) return;
            if (string.IsNullOrEmpty(item.SourceFullPath))
            {
                item.SourceFullPath = !string.IsNullOrEmpty(item.OriginalDesktopPath) ? item.OriginalDesktopPath : (item.Path ?? "");
            }
            if (string.IsNullOrEmpty(item.OriginalDesktopPath) && !string.IsNullOrEmpty(item.SourceFullPath))
            {
                string kind = ClassifySourceOrigin(item.SourceFullPath);
                if (kind == "user_desktop" || kind == "public_desktop")
                    item.OriginalDesktopPath = item.SourceFullPath;
            }
            if (string.IsNullOrEmpty(item.SourceOriginKind))
            {
                item.SourceOriginKind = ClassifySourceOrigin(!string.IsNullOrEmpty(item.SourceFullPath) ? item.SourceFullPath : item.OriginalDesktopPath);
            }
            if (string.IsNullOrEmpty(item.CopyId) && !string.IsNullOrEmpty(item.Path) && File.Exists(item.Path))
            {
                item.CopyId = ComputeFileSha256(item.Path);
            }
            if (string.IsNullOrEmpty(item.ImportMode))
            {
                item.ImportMode = item.RemovedFromDesktop ? "move_to_dock" : "keep_on_desktop";
            }
            if (string.IsNullOrEmpty(item.RestoreStatus))
            {
                item.RestoreStatus = item.RemovedFromDesktop ? "managed" : "kept";
            }
        }

        public static bool HasAnyHiddenDesktopShortcut(GlassDeskConfig cfg)
        {
            if (cfg == null || cfg.Docks == null) return false;
            for (int d = 0; d < cfg.Docks.Count; d++)
            {
                List<DockItemConfig> items = cfg.Docks[d] != null ? cfg.Docks[d].Items : null;
                if (items == null) continue;
                for (int i = 0; i < items.Count; i++)
                {
                    if (items[i] != null && items[i].RemovedFromDesktop) return true;
                }
            }
            return false;
        }

        public static bool CreateShortcutLink(string shortcutPath, string targetPath, string description)
        {
            if (string.IsNullOrEmpty(shortcutPath) || string.IsNullOrEmpty(targetPath)) return false;
            try
            {
                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null) return false;
                object shell = Activator.CreateInstance(shellType);
                try
                {
                    object sc = shellType.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod, null, shell, new object[] { shortcutPath });
                    if (sc == null) return false;
                    try
                    {
                        sc.GetType().InvokeMember("TargetPath", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { targetPath });
                        string workDir = File.Exists(targetPath) ? Path.GetDirectoryName(targetPath) : targetPath;
                        if (!string.IsNullOrEmpty(workDir))
                            sc.GetType().InvokeMember("WorkingDirectory", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { workDir });
                        if (!string.IsNullOrEmpty(description))
                            sc.GetType().InvokeMember("Description", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { description });
                        sc.GetType().InvokeMember("Save", System.Reflection.BindingFlags.InvokeMethod, null, sc, null);
                        return File.Exists(shortcutPath);
                    }
                    finally { Marshal.ReleaseComObject(sc); }
                }
                finally { Marshal.ReleaseComObject(shell); }
            }
            catch
            {
                return false;
            }
        }

        private static void NormalizeTheme(ThemeSettings t)
        {
            if (t == null) return;
            if (string.IsNullOrEmpty(t.ColorPreset)) t.ColorPreset = "lavender";
            if (string.IsNullOrEmpty(t.CustomHex)) t.CustomHex = "#F4A261";
            if (string.IsNullOrEmpty(t.FrostLevel)) t.FrostLevel = "clear";
            t.CustomOpacity = Math.Max(0, Math.Min(100, t.CustomOpacity));
            if (string.IsNullOrEmpty(t.BorderMode)) t.BorderMode = "normal";
            if (string.IsNullOrEmpty(t.BorderCustomHex)) t.BorderCustomHex = "#FFFFFF";
            t.FeatherBlend = Math.Max(0, Math.Min(100, t.FeatherBlend));
            if (!string.Equals(t.GlassMaterial, "liquid", StringComparison.OrdinalIgnoreCase))
            {
                t.GlassMaterial = "frosted";
            }
            else
            {
                t.GlassMaterial = "liquid";
            }
        }

        private static void NormalizeDock(DockSettings d, ThemeSettings fallbackGlobal, int index)
        {
            if (d == null) return;
            if (string.IsNullOrEmpty(d.Id))
            {
                d.Id = (index == 0) ? "dock-default" : ("dock-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            }
            if (string.IsNullOrEmpty(d.Name))
            {
                d.Name = (index == 0) ? "默认传送带" : ("传送带 " + (index + 1));
            }
            if (d.Items == null) d.Items = new List<DockItemConfig>();
            if (d.Width < 280 || d.Width > 3840) d.Width = 820;
            if (d.Speed <= 0 || d.Speed > 500) d.Speed = 48.0;
            if (d.Direction != 1 && d.Direction != -1) d.Direction = 1;
            if (string.IsNullOrEmpty(d.ReflectionQuality)) d.ReflectionQuality = "medium";
            if (d.CornerRadius < 0 || d.CornerRadius > 60) d.CornerRadius = 10.0;
            if (d.ScalePercent < 60 || d.ScalePercent > 150) d.ScalePercent = 100;
            if (d.ExcludedShortcutNames == null) d.ExcludedShortcutNames = new List<string>();
            if (d.LocalTheme == null) d.LocalTheme = fallbackGlobal.Clone();
            NormalizeTheme(d.LocalTheme);
        }

        private static void Normalize(GlassDeskConfig cfg)
        {
            if (string.IsNullOrEmpty(cfg.Language)) cfg.Language = "zh-CN";
            L.CurrentLanguage = cfg.Language;
            string tbMode = (cfg.SystemTaskbarMode ?? "keep").ToLowerInvariant();
            if (tbMode != "keep" && tbMode != "autohide" && tbMode != "hide") tbMode = "keep";
            cfg.SystemTaskbarMode = tbMode;

            if (cfg.GlobalTheme == null) cfg.GlobalTheme = ThemeSettings.CreateDefault();
            NormalizeTheme(cfg.GlobalTheme);

            if (cfg.Docks == null || cfg.Docks.Count == 0)
            {
                DockSettings primary = cfg.Dock ?? DockSettings.CreateDefault();
                if (!cfg.GlobalTheme.SyncAll) primary.UseCustomStyle = true;
                cfg.Docks = new List<DockSettings> { primary };
            }
            for (int i = 0; i < cfg.Docks.Count; i++)
            {
                if (cfg.Docks[i] == null) cfg.Docks[i] = DockSettings.CreateDefault();
                NormalizeDock(cfg.Docks[i], cfg.GlobalTheme, i);
            }
            cfg.Dock = cfg.Docks[0];

            if (cfg.FileBox == null) cfg.FileBox = FileBoxSettings.CreateDefault();
            if (string.IsNullOrEmpty(cfg.FileBox.StoragePath))
            {
                cfg.FileBox.StoragePath = FileBoxSettings.CreateDefault().StoragePath;
            }
            if (string.IsNullOrEmpty(cfg.FileBox.SortMode)) cfg.FileBox.SortMode = "folders_recent";
            string dropDef = (cfg.FileBox.DropActionDefault ?? "ask").ToLowerInvariant();
            if (dropDef != "ask" && dropDef != "move" && dropDef != "copy" && dropDef != "shortcut") dropDef = "ask";
            cfg.FileBox.DropActionDefault = dropDef;
            if (cfg.FileBox.LocalTheme == null) cfg.FileBox.LocalTheme = cfg.GlobalTheme.Clone();
            NormalizeTheme(cfg.FileBox.LocalTheme);

            if (cfg.MusicWidget == null) cfg.MusicWidget = MusicWidgetSettings.CreateDefault();
            cfg.MusicWidget.VisualMode = MusicWidgetSettings.NormalizeVisualMode(cfg.MusicWidget.VisualMode);
            cfg.MusicWidget.ColorScheme = MusicWidgetSettings.NormalizeColorScheme(cfg.MusicWidget.ColorScheme);
            cfg.MusicWidget.ScalePercent = Math.Max(75, Math.Min(140, cfg.MusicWidget.ScalePercent <= 0 ? 100 : cfg.MusicWidget.ScalePercent));

            if (cfg.ClockWidget == null) cfg.ClockWidget = ClockWidgetSettings.CreateDefault();
            cfg.ClockWidget.Style = ClockWidgetSettings.NormalizeStyle(cfg.ClockWidget.Style);
            cfg.ClockWidget.ScalePercent = Math.Max(75, Math.Min(150, cfg.ClockWidget.ScalePercent <= 0 ? 100 : cfg.ClockWidget.ScalePercent));

            if (cfg.AiQuotaWidget == null) cfg.AiQuotaWidget = AiQuotaWidgetSettings.CreateDefault();
            cfg.AiQuotaWidget.ScalePercent = Math.Max(75, Math.Min(140, cfg.AiQuotaWidget.ScalePercent <= 0 ? 100 : cfg.AiQuotaWidget.ScalePercent));
            cfg.AiQuotaWidget.RefreshIntervalMinutes = Math.Max(1, Math.Min(30, cfg.AiQuotaWidget.RefreshIntervalMinutes <= 0 ? 3 : cfg.AiQuotaWidget.RefreshIntervalMinutes));
            if (cfg.AiQuotaWidget.Calibrations == null) cfg.AiQuotaWidget.Calibrations = new List<AiProviderCalibration>();
            cfg.AiQuotaWidget.EnsureAccountsInitialized();

            if (cfg.Festival == null) cfg.Festival = FestivalSettings.CreateDefault();
            if (string.IsNullOrEmpty(cfg.Festival.Mode)) cfg.Festival.Mode = "auto";
            if (string.IsNullOrEmpty(cfg.Festival.RegionOverride)) cfg.Festival.RegionOverride = "auto";

            if (cfg.Update == null) cfg.Update = UpdateSettings.CreateDefault();
            if (cfg.Update.CheckIntervalHours <= 0) cfg.Update.CheckIntervalHours = 24;
            if (cfg.Update.CheckIntervalHours > 720) cfg.Update.CheckIntervalHours = 720;
            if (cfg.Update.LastCheckUtc == null) cfg.Update.LastCheckUtc = "";
            if (cfg.Update.LastKnownVersion == null) cfg.Update.LastKnownVersion = "";
            if (cfg.Update.LastSeenWhatsNewVersion == null) cfg.Update.LastSeenWhatsNewVersion = "";

            if (cfg.Performance == null) cfg.Performance = PerformanceSettings.CreateDefault();
            cfg.Performance.TargetFps = RenderPerformance.NormalizeTargetFps(cfg.Performance.TargetFps);
            cfg.Performance.AudioVolumePercent = Math.Max(0, Math.Min(100, cfg.Performance.AudioVolumePercent));
            if (string.IsNullOrEmpty(RenderPerformance.NormalizePreset(cfg.Performance.Preset)))
            {
                string legacyTop = RenderPerformance.NormalizePreset(cfg.PerformancePreset);
                cfg.Performance.Preset = !string.IsNullOrEmpty(legacyTop)
                    ? legacyTop
                    : RenderPerformance.InferPresetFromLegacy(cfg.Performance.TargetFps, cfg.Performance.SmoothMode);
            }
            cfg.PerformancePreset = cfg.Performance.Preset;
            RenderPerformance.ApplySettings(cfg.Performance);

            EnsureDirectory(cfg.FileBox.StoragePath);
        }

        public static void EnsureDirectory(string path)
        {
            try
            {
                if (!string.IsNullOrEmpty(path) && !Directory.Exists(path))
                {
                    Directory.CreateDirectory(path);
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
        }

        private static readonly object SaveIoLock = new object();
        private static DispatcherTimer _deferredSaveTimer;
        private static GlassDeskConfig _pendingSaveCfg;
        private static int _suppressSaveDepth = 0;
        private static long _saveSequence = 0;
        private static long _lastCommittedSaveSeq = 0;

        public static bool IsSavingSuppressed
        {
            get { return Thread.VolatileRead(ref _suppressSaveDepth) > 0; }
        }

        public static void RunWithoutSaving(Action action)
        {
            if (action == null) return;
            Interlocked.Increment(ref _suppressSaveDepth);
            try
            {
                action();
            }
            finally
            {
                int remaining = Interlocked.Decrement(ref _suppressSaveDepth);
                if (remaining < 0)
                {
                    Interlocked.CompareExchange(ref _suppressSaveDepth, 0, remaining);
                }
            }
        }

        private static string SerializeConfig(GlassDeskConfig cfg)
        {
            if (cfg == null) return null;
            if (cfg.Docks != null)
            {
                cfg.Dock = (cfg.Docks.Count > 0) ? cfg.Docks[0] : null;
            }
            using (MemoryStream ms = new MemoryStream())
            {
                DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(GlassDeskConfig));
                ser.WriteObject(ms, cfg);
                return Utf8NoBom.GetString(ms.ToArray());
            }
        }

        public static bool WriteFileAtomicWithReplace(string target, byte[] bytes, string backupPath, out string error)
        {
            error = "";
            if (string.IsNullOrWhiteSpace(target) || bytes == null || bytes.Length == 0)
            {
                error = "Invalid atomic write arguments";
                return false;
            }

            string parent = Path.GetDirectoryName(target);
            if (!string.IsNullOrEmpty(parent) && !Directory.Exists(parent))
            {
                try { Directory.CreateDirectory(parent); }
                catch (Exception ex) { error = ex.Message; return false; }
            }

            string tmp = target + ".tmp." + Process.GetCurrentProcess().Id + "." + Thread.CurrentThread.ManagedThreadId;
            try
            {
                using (FileStream fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    fs.Write(bytes, 0, bytes.Length);
                    fs.Flush(true); // Flush OS file buffers directly to disk before atomic swap
                }

                for (int attempt = 0; attempt < 3; attempt++)
                {
                    try
                    {
                        if (File.Exists(target))
                        {
                            File.Replace(tmp, target, backupPath, true);
                        }
                        else
                        {
                            File.Move(tmp, target);
                        }
                        return true;
                    }
                    catch (IOException ex)
                    {
                        error = ex.Message;
                        if (attempt < 2) Thread.Sleep(45);
                    }
                    catch (UnauthorizedAccessException ex)
                    {
                        error = ex.Message;
                        if (attempt < 2) Thread.Sleep(45);
                    }
                }
                // NEVER fall back to truncating File.WriteAllText(target): keep existing target & tmp intact!
                return false;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private static bool WriteJsonAtomicLocked(string json, long seq, out string error)
        {
            error = "";
            if (string.IsNullOrEmpty(json))
            {
                error = "Serialized config JSON was empty";
                return false;
            }
            if (seq > 0 && seq < _lastCommittedSaveSeq)
            {
                return true; // Stale async snapshot superseded by a newer save
            }

            byte[] bytes = Utf8NoBom.GetBytes(json);
            if (!WriteFileAtomicWithReplace(ConfigPath, bytes, ConfigBackupPath, out error))
            {
                LastSaveError = error;
                AppLog.Error("Config.Save", "Atomic config write failed: " + error, null);
                return false;
            }
            if (seq > _lastCommittedSaveSeq) _lastCommittedSaveSeq = seq;
            LastSaveError = "";
            return true;
        }

        public static void Save(GlassDeskConfig cfg)
        {
            string err;
            TrySave(cfg, out err);
        }

        /// <summary>
        /// Group D3/D5: Persists ONLY support-prompt state to on-disk config.json without flushing
        /// unrelated live-preview draft edits currently open in SettingsWindow.
        /// </summary>
        public static bool SaveSupportStateOnly(string newState)
        {
            if (ConfigReadOnlyBecauseNewerSchema || ConfigRecoveryLockActive) return false;
            try
            {
                lock (SaveIoLock)
                {
                    if (!File.Exists(ConfigPath)) return false;
                    byte[] raw = File.ReadAllBytes(ConfigPath);
                    GlassDeskConfig diskCfg = null;
                    using (MemoryStream ms = new MemoryStream(raw))
                    {
                        DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(GlassDeskConfig));
                        diskCfg = ser.ReadObject(ms) as GlassDeskConfig;
                    }
                    if (diskCfg == null) return false;
                    diskCfg.SupportPromptState = newState ?? "";
                    diskCfg.PendingSupportPrompt = false;
                    string json = SerializeConfig(diskCfg);
                    long seq = Interlocked.Increment(ref _saveSequence);
                    string err;
                    return WriteJsonAtomicLocked(json, seq, out err);
                }
            }
            catch (Exception ex)
            {
                AppLog.Warn("Config.SupportOnly", "Failed to save support state independently", ex);
                return false;
            }
        }

        public static bool TrySave(GlassDeskConfig cfg, out string error)
        {
            error = "";
            if (cfg == null) return false;
            if (IsSavingSuppressed) return true;
            if (ConfigReadOnlyBecauseNewerSchema)
            {
                error = "Config is read-only because schema version is newer than this app.";
                return false;
            }
            if (ConfigRecoveryLockActive)
            {
                error = "Auto-save paused after config corruption until user explicitly confirms recovery.";
                return false;
            }

            try
            {
                if (_deferredSaveTimer != null && _deferredSaveTimer.IsEnabled)
                {
                    _deferredSaveTimer.Stop();
                }

                long seq = Interlocked.Increment(ref _saveSequence);
                bool ok;
                lock (SaveIoLock)
                {
                    string json = SerializeConfig(cfg);
                    ok = WriteJsonAtomicLocked(json, seq, out error);
                    if (ok)
                    {
                        WriteRecoveryIndexAtomicLocked(cfg, false);
                    }
                }
                if (ok)
                {
                    _pendingSaveCfg = null;
                }
                else
                {
                    _pendingSaveCfg = cfg;
                }
                return ok;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                LastSaveError = error;
                _pendingSaveCfg = cfg;
                AppLog.Error("Config.Save", "Unexpected exception while saving config", ex);
                return false;
            }
        }

        public static void WriteRecoveryIndexAtomic(GlassDeskConfig cfg)
        {
            WriteRecoveryIndexAtomic(cfg, false);
        }

        public static bool WriteRecoveryIndexAtomic(GlassDeskConfig cfg, bool allowEmptyOverwrite)
        {
            if (cfg == null) return false;
            lock (SaveIoLock)
            {
                return WriteRecoveryIndexAtomicLocked(cfg, allowEmptyOverwrite);
            }
        }

        private static bool ExistingRecoveryIndexHasEntries(string indexPath)
        {
            try
            {
                if (!File.Exists(indexPath)) return false;
                string existing = File.ReadAllText(indexPath, Encoding.UTF8);
                return existing.IndexOf("\"managedPath\"", StringComparison.OrdinalIgnoreCase) >= 0;
            }
            catch
            {
                return false;
            }
        }

        private static bool WriteRecoveryIndexAtomicLocked(GlassDeskConfig cfg, bool allowEmptyOverwrite)
        {
            if (cfg == null) return false;
            try
            {
                StringBuilder sb = new StringBuilder();
                sb.Append("{\n");
                sb.Append("  \"schema\": 2,\n");
                sb.Append("  \"appVersion\": \"").Append(EscapeJson(AppInfo.Version)).Append("\",\n");
                sb.Append("  \"updatedUtc\": \"").Append(DateTime.UtcNow.ToString("o")).Append("\",\n");
                sb.Append("  \"managedShortcutsDir\": \"").Append(EscapeJson(ManagedShortcutsDir)).Append("\",\n");
                string boxDir = (cfg.FileBox != null && !string.IsNullOrEmpty(cfg.FileBox.StoragePath)) ? cfg.FileBox.StoragePath : "";
                sb.Append("  \"fileBoxStoragePath\": \"").Append(EscapeJson(boxDir)).Append("\",\n");
                sb.Append("  \"entries\": [\n");

                List<DockSettings> allDocks = new List<DockSettings>();
                if (cfg.Docks != null)
                {
                    for (int d = 0; d < cfg.Docks.Count; d++)
                    {
                        if (cfg.Docks[d] != null) allDocks.Add(cfg.Docks[d]);
                    }
                }
                if (cfg.Dock != null && !allDocks.Contains(cfg.Dock))
                {
                    allDocks.Add(cfg.Dock);
                }

                HashSet<DockItemConfig> seenItems = new HashSet<DockItemConfig>();
                int entryCount = 0;
                for (int d = 0; d < allDocks.Count; d++)
                {
                    DockSettings ds = allDocks[d];
                    if (ds == null || ds.Items == null) continue;
                    for (int i = 0; i < ds.Items.Count; i++)
                    {
                        DockItemConfig it = ds.Items[i];
                        if (it == null || !seenItems.Add(it)) continue;
                        if (!DesktopLayoutManager.IsShortcutExtension(it.Path) && !it.RemovedFromDesktop) continue;
                        if (entryCount > 0) sb.Append(",\n");
                        entryCount++;
                        string srcFull = !string.IsNullOrEmpty(it.SourceFullPath) ? it.SourceFullPath : (it.OriginalDesktopPath ?? "");
                        sb.Append("    {");
                        sb.Append("\"dock\": \"").Append(EscapeJson(ds.Name ?? "")).Append("\", ");
                        sb.Append("\"name\": \"").Append(EscapeJson(it.Name ?? "")).Append("\", ");
                        sb.Append("\"managedPath\": \"").Append(EscapeJson(it.Path ?? "")).Append("\", ");
                        sb.Append("\"sourceFullPath\": \"").Append(EscapeJson(srcFull)).Append("\", ");
                        sb.Append("\"originKind\": \"").Append(EscapeJson(it.SourceOriginKind ?? ClassifySourceOrigin(srcFull))).Append("\", ");
                        sb.Append("\"copyId\": \"").Append(EscapeJson(it.CopyId ?? "")).Append("\", ");
                        sb.Append("\"importMode\": \"").Append(EscapeJson(it.ImportMode ?? "")).Append("\", ");
                        sb.Append("\"removedFromDesktop\": ").Append(it.RemovedFromDesktop ? "true" : "false").Append(", ");
                        sb.Append("\"hasOrigPos\": ").Append(it.HasOrigPos ? "true" : "false").Append(", ");
                        sb.Append("\"origX\": ").Append(it.OrigDesktopX).Append(", ");
                        sb.Append("\"origY\": ").Append(it.OrigDesktopY).Append(", ");
                        sb.Append("\"createdOnLastRestore\": ").Append(it.CreatedOnLastRestore ? "true" : "false").Append(", ");
                        sb.Append("\"restoreStatus\": \"").Append(EscapeJson(it.RestoreStatus ?? "")).Append("\", ");
                        sb.Append("\"lastRestoredPath\": \"").Append(EscapeJson(it.LastRestoredPath ?? "")).Append("\", ");
                        sb.Append("\"lastRestoreError\": \"").Append(EscapeJson(it.LastRestoreError ?? "")).Append("\"}");
                    }
                }
                sb.Append("\n  ]\n}\n");

                string target = RecoveryIndexPath;
                if (entryCount == 0 && !allowEmptyOverwrite && ExistingRecoveryIndexHasEntries(target))
                {
                    AppLog.Warn("Config.RecoveryIndex", "Refused to overwrite non-empty recovery_index.json with 0 entries.", null);
                    return false;
                }

                string err;
                if (!WriteFileAtomicWithReplace(target, Utf8NoBom.GetBytes(sb.ToString()), target + ".prev", out err))
                {
                    AppLog.Error("Config.RecoveryIndex", "Atomic recovery_index write failed: " + err, null);
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                AppLog.Error("Config.RecoveryIndex", "Unexpected error writing recovery_index.json", ex);
                return false;
            }
        }

        public static string EscapeJson(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            StringBuilder sb = new StringBuilder(s.Length + 8);
            for (int i = 0; i < s.Length; i++)
            {
                char ch = s[i];
                if (ch == '\\') sb.Append("\\\\");
                else if (ch == '"') sb.Append("\\\"");
                else if (ch == '\r') sb.Append("\\r");
                else if (ch == '\n') sb.Append("\\n");
                else if (ch == '\t') sb.Append("\\t");
                else if (ch == '\b') sb.Append("\\b");
                else if (ch == '\f') sb.Append("\\f");
                else if (ch < 0x20) sb.AppendFormat("\\u{0:X4}", (int)ch);
                else sb.Append(ch);
            }
            return sb.ToString();
        }

        public static void SaveDeferred(GlassDeskConfig cfg)
        {
            SaveDeferred(cfg, 300);
        }

        public static void SaveDeferred(GlassDeskConfig cfg, int delayMs)
        {
            if (cfg == null || IsSavingSuppressed || ConfigReadOnlyBecauseNewerSchema || ConfigRecoveryLockActive) return;
            _pendingSaveCfg = cfg;
            try
            {
                if (Application.Current == null || Application.Current.Dispatcher == null)
                {
                    Save(cfg);
                    return;
                }
                if (_deferredSaveTimer == null)
                {
                    _deferredSaveTimer = new DispatcherTimer(DispatcherPriority.Background, Application.Current.Dispatcher);
                    _deferredSaveTimer.Tick += delegate
                    {
                        _deferredSaveTimer.Stop();
                        GlassDeskConfig toWrite = _pendingSaveCfg;
                        if (toWrite == null || IsSavingSuppressed || ConfigReadOnlyBecauseNewerSchema || ConfigRecoveryLockActive) return;
                        try
                        {
                            long seq = Interlocked.Increment(ref _saveSequence);
                            string json;
                            lock (SaveIoLock)
                            {
                                json = SerializeConfig(toWrite);
                            }
                            ThreadPool.QueueUserWorkItem(delegate
                            {
                                string err;
                                lock (SaveIoLock)
                                {
                                    if (WriteJsonAtomicLocked(json, seq, out err))
                                    {
                                        if (_pendingSaveCfg == toWrite) _pendingSaveCfg = null;
                                    }
                                }
                            });
                        }
                        catch (Exception ex)
                        {
                            AppLog.Error("Config.SaveDeferred", "Deferred save failed; keeping pending config", ex);
                        }
                    };
                }
                _deferredSaveTimer.Stop();
                _deferredSaveTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(80, delayMs));
                _deferredSaveTimer.Start();
            }
            catch (Exception ex)
            {
                AppLog.Warn("Config.SaveDeferred", "Timer setup failed; falling back to synchronous Save", ex);
                Save(cfg);
            }
        }

        public static void FlushSave()
        {
            try
            {
                if (_deferredSaveTimer != null && _deferredSaveTimer.IsEnabled)
                {
                    _deferredSaveTimer.Stop();
                }
                GlassDeskConfig toWrite = _pendingSaveCfg;
                if (toWrite != null)
                {
                    string err;
                    TrySave(toWrite, out err);
                }
            }
            catch (Exception ex)
            {
                AppLog.Error("Config.FlushSave", "FlushSave failed", ex);
            }
        }

        private static string ComputeShortPathHash(string text)
        {
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
            {
                byte[] bytes = Encoding.UTF8.GetBytes((text ?? "").ToLowerInvariant());
                byte[] hash = sha.ComputeHash(bytes);
                StringBuilder sb = new StringBuilder(8);
                for (int i = 0; i < 4; i++) sb.Append(hash[i].ToString("x2"));
                return sb.ToString();
            }
        }

        public static string ImportIfShortcut(string sourcePath)
        {
            if (string.IsNullOrEmpty(sourcePath) || !File.Exists(sourcePath)) return sourcePath;
            try
            {
                string ext = Path.GetExtension(sourcePath);
                if (string.Equals(ext, ".lnk", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(ext, ".url", StringComparison.OrdinalIgnoreCase))
                {
                    string targetDir = ManagedShortcutsDir;
                    string fullSrc = Path.GetFullPath(sourcePath);
                    string fullDir = Path.GetFullPath(targetDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
                    if (fullSrc.StartsWith(fullDir, StringComparison.OrdinalIgnoreCase))
                    {
                        return sourcePath;
                    }

                    string fileName = Path.GetFileName(sourcePath);
                    string destPath = Path.Combine(targetDir, fileName);

                    // Collision-safe managed backup:
                    //   - Reuse existing copy ONLY when byte-identical
                    //   - Otherwise isolate with deterministic 8-hex source-path hash (and counter if needed)
                    //     so same-named shortcuts from different folders NEVER overwrite each other!
                    if (File.Exists(destPath))
                    {
                        if (DesktopLayoutManager.FilesAreByteIdentical(fullSrc, destPath))
                        {
                            return destPath;
                        }
                        string stem = Path.GetFileNameWithoutExtension(fileName);
                        string tag = ComputeShortPathHash(fullSrc);
                        destPath = Path.Combine(targetDir, stem + "_" + tag + ext);
                        if (File.Exists(destPath))
                        {
                            if (DesktopLayoutManager.FilesAreByteIdentical(fullSrc, destPath))
                            {
                                return destPath;
                            }
                            for (int n = 2; n <= 999; n++)
                            {
                                string cand = Path.Combine(targetDir, string.Format("{0}_{1}_{2}{3}", stem, tag, n, ext));
                                if (!File.Exists(cand))
                                {
                                    destPath = cand;
                                    break;
                                }
                                if (DesktopLayoutManager.FilesAreByteIdentical(fullSrc, cand))
                                {
                                    return cand;
                                }
                            }
                        }
                    }

                    File.Copy(fullSrc, destPath, false);
                    return destPath;
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
            return sourcePath;
        }

        public static List<DesktopShortcutCandidate> ScanRawDesktopShortcuts()
        {
            List<DesktopShortcutCandidate> result = new List<DesktopShortcutCandidate>();
            HashSet<string> seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            string userDesktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string pubDesktop = Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory);
            string[] dirs = new string[] { userDesktop, pubDesktop };
            string[] allowedExts = new string[] { ".lnk", ".url" };

            for (int d = 0; d < dirs.Length; d++)
            {
                string dir = dirs[d];
                bool isPublic = (d == 1);
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) continue;

                string[] files;
                try { files = Directory.GetFiles(dir); }
                catch { continue; }

                Array.Sort(files, StringComparer.CurrentCultureIgnoreCase);

                for (int i = 0; i < files.Length; i++)
                {
                    string file = files[i];
                    string ext = Path.GetExtension(file);
                    bool ok = false;
                    for (int e = 0; e < allowedExts.Length; e++)
                    {
                        if (string.Equals(ext, allowedExts[e], StringComparison.OrdinalIgnoreCase))
                        {
                            ok = true;
                            break;
                        }
                    }
                    if (!ok) continue;

                    string cleanName = CleanDisplayName(file);
                    if (string.IsNullOrEmpty(cleanName)) continue;
                    if (IsSelfName(cleanName)) continue;
                    string fullKey = file;
                    try { fullKey = Path.GetFullPath(file); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
                    if (seenPaths.Contains(fullKey)) continue;
                    seenPaths.Add(fullKey);

                    // Skip invalid/empty .url or broken shortcuts right at scan boundary
                    if (!VerifyShortcutUsable(file)) continue;

                    DesktopShortcutCandidate cand = new DesktopShortcutCandidate();
                    cand.Name = cleanName;
                    cand.SourcePath = fullKey;
                    cand.IsPublicDesktop = isPublic;
                    // Default Public Desktop items unchecked so user must explicitly opt in per safety rules!
                    cand.IsSelected = !isPublic;
                    result.Add(cand);
                }
            }
            return result;
        }

        public static bool VerifyShortcutUsable(string managedPath)
        {
            if (string.IsNullOrEmpty(managedPath) || !File.Exists(managedPath)) return false;
            try
            {
                FileInfo fi = new FileInfo(managedPath);
                if (fi.Length == 0) return false;

                string ext = Path.GetExtension(managedPath);
                if (string.Equals(ext, ".url", StringComparison.OrdinalIgnoreCase))
                {
                    string text = File.ReadAllText(managedPath, Encoding.UTF8);
                    return IsValidInternetShortcutContent(text);
                }

                if (string.Equals(ext, ".lnk", StringComparison.OrdinalIgnoreCase))
                {
                    Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                    if (shellType == null) return true;
                    object shell = Activator.CreateInstance(shellType);
                    try
                    {
                        object sc = shellType.InvokeMember(
                            "CreateShortcut",
                            System.Reflection.BindingFlags.InvokeMethod,
                            null,
                            shell,
                            new object[] { managedPath });
                        if (sc == null) return false;
                        try
                        {
                            string target = sc.GetType().InvokeMember(
                                "TargetPath",
                                System.Reflection.BindingFlags.GetProperty,
                                null,
                                sc,
                                null) as string;
                            if (string.IsNullOrEmpty(target))
                            {
                                // Some MSI / UWP advertised shortcuts have empty TargetPath but valid shell link data
                                return fi.Length >= 128;
                            }
                            string expanded = Environment.ExpandEnvironmentVariables(target);
                            return File.Exists(expanded) || Directory.Exists(expanded);
                        }
                        finally
                        {
                            Marshal.ReleaseComObject(sc);
                        }
                    }
                    finally
                    {
                        Marshal.ReleaseComObject(shell);
                    }
                }

                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool IsValidInternetShortcutContent(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;
            string[] lines = text.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim().TrimStart('\uFEFF');
                if (line.Length < 5 || line[0] == ';' || line[0] == '#' || line[0] == '[') continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line.Substring(0, eq).Trim();
                if (!string.Equals(key, "URL", StringComparison.OrdinalIgnoreCase)) continue;

                string val = line.Substring(eq + 1).Trim();
                if (string.IsNullOrWhiteSpace(val)) return false;

                Uri uri;
                if (!Uri.TryCreate(val, UriKind.Absolute, out uri) || uri == null || string.IsNullOrEmpty(uri.Scheme))
                {
                    return false;
                }
                string scheme = uri.Scheme.ToLowerInvariant();
                if (scheme == "http" || scheme == "https" || scheme == "ftp" || scheme == "ws" || scheme == "wss")
                {
                    return !string.IsNullOrWhiteSpace(uri.Host);
                }
                if (scheme == "file")
                {
                    return !string.IsNullOrWhiteSpace(uri.LocalPath);
                }
                // Custom launcher protocols (e.g. steam://rungameid/730, mailto:a@b.com): require payload after scheme:
                int colon = val.IndexOf(':');
                if (colon < 0 || colon >= val.Length - 1) return false;
                string rest = val.Substring(colon + 1).TrimStart('/').Trim();
                return rest.Length > 0;
            }
            return false;
        }

        public static int RemoveDesktopShortcutsSafely(List<string> desktopPaths)
        {
            if (desktopPaths == null || desktopPaths.Count == 0) return 0;

            int removedCount = 0;
            List<string> needElevation = new List<string>();

            for (int i = 0; i < desktopPaths.Count; i++)
            {
                string p = desktopPaths[i];
                if (string.IsNullOrEmpty(p) || !File.Exists(p)) continue;
                try
                {
                    File.Delete(p);
                    if (!File.Exists(p)) removedCount++;
                }
                catch (UnauthorizedAccessException)
                {
                    needElevation.Add(p);
                }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
            }

            if (needElevation.Count > 0)
            {
                try
                {
                    string tempBat = Path.Combine(Path.GetTempPath(), "glassdesk_clean_" + Guid.NewGuid().ToString("N") + ".cmd");
                    StringBuilder sb = new StringBuilder();
                    sb.AppendLine("@echo off");
                    sb.AppendLine("chcp 65001 >nul");
                    for (int i = 0; i < needElevation.Count; i++)
                    {
                        sb.AppendLine("del /f /q \"" + needElevation[i].Replace("\"", "") + "\"");
                    }
                    File.WriteAllText(tempBat, sb.ToString(), new UTF8Encoding(false));

                    ProcessStartInfo psi = new ProcessStartInfo();
                    psi.FileName = "cmd.exe";
                    psi.Arguments = "/c \"" + tempBat + "\"";
                    psi.Verb = "runas";
                    psi.UseShellExecute = true;
                    psi.WindowStyle = ProcessWindowStyle.Hidden;

                    Process proc = Process.Start(psi);
                    if (proc != null)
                    {
                        proc.WaitForExit(10000);
                    }
                    try { File.Delete(tempBat); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }

                    for (int i = 0; i < needElevation.Count; i++)
                    {
                        if (!File.Exists(needElevation[i])) removedCount++;
                    }
                }
                catch
                {
                    // User cancelled UAC prompt; keep Public Desktop icons intact safely
                }
            }

            return removedCount;
        }

        public static bool RestoreShortcutToDesktop(DockItemConfig item)
        {
            string actual;
            return DesktopLayoutManager.RestoreShortcutFileCleanly(item, out actual);
        }

        public static bool RestoreShortcutToDesktop(DockItemConfig item, out string actualTargetPath)
        {
            return DesktopLayoutManager.RestoreShortcutFileCleanly(item, out actualTargetPath);
        }

        public static List<DockItemConfig> ScanDesktopShortcuts()
        {
            List<DockItemConfig> result = new List<DockItemConfig>();
            HashSet<string> seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            string[] dirs = new string[]
            {
                ManagedShortcutsDir,
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)
            };

            string[] allowedExts = new string[] { ".lnk", ".url", ".exe" };

            for (int d = 0; d < dirs.Length; d++)
            {
                string dir = dirs[d];
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) continue;

                string[] files;
                try { files = Directory.GetFiles(dir); }
                catch { continue; }

                Array.Sort(files, StringComparer.CurrentCultureIgnoreCase);

                for (int i = 0; i < files.Length; i++)
                {
                    string file = files[i];
                    string ext = Path.GetExtension(file);
                    bool ok = false;
                    for (int e = 0; e < allowedExts.Length; e++)
                    {
                        if (string.Equals(ext, allowedExts[e], StringComparison.OrdinalIgnoreCase))
                        {
                            ok = true;
                            break;
                        }
                    }
                    if (!ok) continue;

                    string cleanName = CleanDisplayName(file);
                    if (string.IsNullOrEmpty(cleanName)) continue;
                    if (IsSelfName(cleanName)) continue;
                    if (seenNames.Contains(cleanName)) continue;
                    seenNames.Add(cleanName);

                    string managedPath = ImportIfShortcut(file);
                    DockItemConfig item = new DockItemConfig();
                    item.Name = cleanName;
                    item.Path = managedPath;
                    result.Add(item);
                }
            }

            return result;
        }

        public static bool IsSelfName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            return name.IndexOf("GlassDesk", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("琉璃桌面", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("淡紫磨砂传送带", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("淡紫文件收纳箱", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("LavenderConveyorDock", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("LavenderFileBox", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static string CleanDisplayName(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            string name = Path.GetFileNameWithoutExtension(path);
            if (string.IsNullOrEmpty(name))
            {
                name = Path.GetFileName(path.TrimEnd('\\', '/'));
            }
            if (!string.IsNullOrEmpty(name) && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                name = name.Substring(0, name.Length - 4);
            }
            return name ?? "";
        }
    }

    #endregion

    #region Theme System (Multi-Color + Instant In-Process Sync + Optional Taskbar Sync)

    public class ColorPresetDef
    {
        public string Key { get; set; }
        public string DisplayName { get; set; }
        public byte R { get; set; }
        public byte G { get; set; }
        public byte B { get; set; }

        public ColorPresetDef(string key, string displayName, byte r, byte g, byte b)
        {
            Key = key;
            DisplayName = displayName;
            R = r;
            G = g;
            B = b;
        }
    }

    public class ResolvedGlassStyle
    {
        public byte R { get; set; }
        public byte G { get; set; }
        public byte B { get; set; }
        public bool IsTransparentMode { get; set; }
        public bool IsDarkBackground { get; set; }
        public bool IsLiquidGlass { get; set; }
        public bool UseDwmRoundCorner { get; set; }
        public uint DwmAbgrColor { get; set; }
        public uint DwmBorderBgr { get; set; }
        public Thickness OuterBorderThickness { get; set; }
        public MediaBrush OuterBackground { get; set; }
        public MediaBrush OuterBorderBrush { get; set; }
        public MediaBrush PrimaryTextBrush { get; set; }
        public MediaBrush SecondaryTextBrush { get; set; }
        public MediaBrush AccentSolidBrush { get; set; }
        public MediaBrush HeaderBgBrush { get; set; }
        public MediaBrush HeaderBorderBrush { get; set; }
        public MediaBrush BadgeBgBrush { get; set; }
        public MediaBrush DropOverlayBgBrush { get; set; }
        public MediaBrush ButtonRestBgBrush { get; set; }
        public MediaBrush ButtonRestBorderBrush { get; set; }
        public System.Windows.Media.Effects.Effect TextShadowEffect { get; set; }
        public string TaskbarRgbaHex { get; set; }
    }

    public static class ThemeEngine
    {
        public static readonly ColorPresetDef[] Presets = new ColorPresetDef[]
        {
            new ColorPresetDef("lavender",      "薰衣草淡紫", 184, 146, 240),
            new ColorPresetDef("sunset_orange", "落日暖橙",   244, 162,  97),
            new ColorPresetDef("cream_white",   "奶油米白",   245, 238, 219),
            new ColorPresetDef("sakura_pink",   "樱花粉桃",   244, 168, 200),
            new ColorPresetDef("ice_blue",      "海盐冰蓝",   138, 198, 242),
            new ColorPresetDef("mint_green",    "薄荷抹茶",   146, 223, 196),
            new ColorPresetDef("mist_gray",     "琉璃浅灰",   210, 214, 224),
            new ColorPresetDef("obsidian_dark", "曜石烟黑",    40,  42,  54)
        };

        public static void ResolveRgb(string presetKey, string customHex, out byte r, out byte g, out byte b)
        {
            if (string.Equals(presetKey, "custom", StringComparison.OrdinalIgnoreCase))
            {
                if (TryParseHexRgb(customHex, out r, out g, out b)) return;
            }
            for (int i = 0; i < Presets.Length; i++)
            {
                if (string.Equals(Presets[i].Key, presetKey, StringComparison.OrdinalIgnoreCase))
                {
                    r = Presets[i].R; g = Presets[i].G; b = Presets[i].B;
                    return;
                }
            }
            r = 184; g = 146; b = 240;
        }

        public static bool TryParseHexRgb(string hex, out byte r, out byte g, out byte b)
        {
            r = 184; g = 146; b = 240;
            if (string.IsNullOrEmpty(hex)) return false;
            string s = hex.Trim();
            if (s.StartsWith("#")) s = s.Substring(1);
            if (s.Length != 6 && s.Length != 8) return false;
            try
            {
                r = Convert.ToByte(s.Substring(0, 2), 16);
                g = Convert.ToByte(s.Substring(2, 2), 16);
                b = Convert.ToByte(s.Substring(4, 2), 16);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static int GetEffectiveOpacityPercent(ThemeSettings state)
        {
            if (state == null) return 32;
            return GetEffectiveOpacityPercent(state.FrostLevel, state.CustomOpacity);
        }

        public static int GetEffectiveOpacityPercent(string frostLevel, int customOpacity)
        {
            string frost = frostLevel ?? "clear";
            if (string.Equals(frost, "custom", StringComparison.OrdinalIgnoreCase))
            {
                return Math.Max(0, Math.Min(100, customOpacity));
            }
            if (string.Equals(frost, "none", StringComparison.OrdinalIgnoreCase)) return 0;
            if (string.Equals(frost, "ice", StringComparison.OrdinalIgnoreCase)) return 18;
            if (string.Equals(frost, "soft", StringComparison.OrdinalIgnoreCase)) return 50;
            if (string.Equals(frost, "rich", StringComparison.OrdinalIgnoreCase)) return 70;
            return 32; // default "clear"
        }

        private static readonly Dictionary<string, ResolvedGlassStyle> _styleCache = new Dictionary<string, ResolvedGlassStyle>(StringComparer.Ordinal);
        private static readonly Dictionary<string, MediaBrush> _featherBrushCache = new Dictionary<string, MediaBrush>(StringComparer.Ordinal);
        private static readonly Queue<string> _featherCacheOrder = new Queue<string>();
        private static readonly Dictionary<string, MediaBrush> _liquidBrushCache = new Dictionary<string, MediaBrush>(StringComparer.Ordinal);
        private static readonly Queue<string> _liquidCacheOrder = new Queue<string>();
        private static readonly RadialGradientBrush SharedLiquidGlintLight = CreateFrozenLiquidGlint(false);
        private static readonly RadialGradientBrush SharedLiquidGlintDark = CreateFrozenLiquidGlint(true);
        private static readonly SolidColorBrush HitTestTransparentBrush = CreateFrozenBrush(1, 128, 128, 128);
        private static readonly System.Windows.Media.Effects.DropShadowEffect SharedDarkTextShadow = CreateFrozenShadow(MediaColor.FromRgb(0, 0, 0), 1.0, 4.5, 0.88);
        private static readonly System.Windows.Media.Effects.DropShadowEffect SharedLightTextShadow = CreateFrozenShadow(MediaColor.FromRgb(255, 255, 255), 0.0, 4.0, 0.85);

        private static RadialGradientBrush CreateFrozenLiquidGlint(bool isDark)
        {
            RadialGradientBrush rg = new RadialGradientBrush
            {
                Center = new MediaPoint(0.5, 0.5),
                GradientOrigin = new MediaPoint(0.5, 0.36),
                RadiusX = 0.52,
                RadiusY = 0.52
            };
            if (isDark)
            {
                rg.GradientStops.Add(new GradientStop(MediaColor.FromArgb(62, 255, 255, 255), 0.0));
                rg.GradientStops.Add(new GradientStop(MediaColor.FromArgb(44, 214, 244, 255), 0.32));
                rg.GradientStops.Add(new GradientStop(MediaColor.FromArgb(18, 236, 216, 255), 0.66));
                rg.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, 255, 255, 255), 1.0));
            }
            else
            {
                rg.GradientStops.Add(new GradientStop(MediaColor.FromArgb(78, 255, 255, 255), 0.0));
                rg.GradientStops.Add(new GradientStop(MediaColor.FromArgb(52, 220, 248, 255), 0.34));
                rg.GradientStops.Add(new GradientStop(MediaColor.FromArgb(20, 244, 224, 255), 0.68));
                rg.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, 255, 255, 255), 1.0));
            }
            rg.Freeze();
            return rg;
        }

        public static RadialGradientBrush GetLiquidGlintBrush(bool isDark)
        {
            return isDark ? SharedLiquidGlintDark : SharedLiquidGlintLight;
        }

        public static bool IsLiquidMaterial(ThemeSettings state)
        {
            return state != null && string.Equals(state.GlassMaterial, "liquid", StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsSidelessBorder(ThemeSettings state)
        {
            return state != null && IsSidelessBorder(state.BorderMode);
        }

        public static bool IsSidelessBorder(string borderMode)
        {
            return string.Equals(borderMode, "sideless", StringComparison.OrdinalIgnoreCase);
        }

        public static readonly string[] AllLaceStyleKeys = new string[]
        {
            "scallop",
            "vine",
            "cloud",
            "starlight",
            "petal",
            "cyber"
        };

        private static readonly Dictionary<string, DrawingImage> _laceDrawingCache =
            new Dictionary<string, DrawingImage>(StringComparer.Ordinal);

        public static bool IsLaceBorder(ThemeSettings state)
        {
            return state != null && IsLaceBorder(state.BorderMode);
        }

        public static bool IsLaceBorder(string borderMode)
        {
            return string.Equals(borderMode, "lace", StringComparison.OrdinalIgnoreCase);
        }

        public static string NormalizeLaceStyle(string key)
        {
            if (string.IsNullOrEmpty(key)) return "vine";
            for (int i = 0; i < AllLaceStyleKeys.Length; i++)
            {
                if (string.Equals(AllLaceStyleKeys[i], key, StringComparison.OrdinalIgnoreCase))
                {
                    return AllLaceStyleKeys[i];
                }
            }
            return "vine";
        }

        public static MediaColor ResolveLaceColor(ThemeSettings state, ResolvedGlassStyle style, bool allowFestival)
        {
            return ResolveLaceColor(state, style, allowFestival, null);
        }

        public static MediaColor ResolveLaceColor(ThemeSettings state, ResolvedGlassStyle style, bool allowFestival, FestivalSettings previewFestivalOverride)
        {
            if (state != null && !string.IsNullOrEmpty(state.BorderCustomHex))
            {
                string trimmed = state.BorderCustomHex.Trim();
                if (!string.Equals(trimmed, "#FFFFFF", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(trimmed, "FFFFFF", StringComparison.OrdinalIgnoreCase))
                {
                    byte cr, cg, cb;
                    if (TryParseHexRgb(trimmed, out cr, out cg, out cb))
                    {
                        return MediaColor.FromRgb(cr, cg, cb);
                    }
                }
            }
            if (allowFestival)
            {
                FestivalPalette fp;
                if (previewFestivalOverride != null)
                {
                    string pk = FestivalEngine.ResolveActiveFestivalKey(previewFestivalOverride);
                    bool pDay = StarryThemeRenderer.ResolveIsDay(previewFestivalOverride, DateTime.Now);
                    fp = FestivalEngine.GetPalette(pk, pDay);
                }
                else
                {
                    fp = FestivalEngine.GetCurrentActivePalette();
                }
                if (fp != null)
                {
                    return MediaColor.FromRgb(
                        (byte)Math.Min(255, fp.BorderR + 28),
                        (byte)Math.Min(255, fp.BorderG + 24),
                        (byte)Math.Min(255, fp.BorderB + 22));
                }
            }
            string lk = NormalizeLaceStyle(state != null ? state.BorderLaceStyle : "vine");
            if (string.Equals(lk, "cloud", StringComparison.OrdinalIgnoreCase))
            {
                return MediaColor.FromRgb(255, 232, 168); // warm champagne antique gold
            }
            if (string.Equals(lk, "petal", StringComparison.OrdinalIgnoreCase))
            {
                return MediaColor.FromRgb(255, 214, 232); // soft pearl sakura blush
            }
            if (string.Equals(lk, "cyber", StringComparison.OrdinalIgnoreCase))
            {
                return (style != null && style.IsDarkBackground)
                    ? MediaColor.FromRgb(126, 238, 255)
                    : MediaColor.FromRgb(220, 248, 255);
            }
            return MediaColor.FromRgb(255, 253, 255); // luminous pearl frost white
        }

        private static System.Windows.Media.Pen CreateFrozenPen(MediaColor col, double thickness, bool dashed)
        {
            SolidColorBrush br = new SolidColorBrush(col);
            br.Freeze();
            System.Windows.Media.Pen pen = new System.Windows.Media.Pen(br, thickness)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
                LineJoin = PenLineJoin.Round
            };
            if (dashed)
            {
                pen.DashStyle = new DashStyle(new double[] { 1.4, 3.2 }, 0.0);
            }
            pen.Freeze();
            return pen;
        }

        private static double GetRoundedRectPerimeter(double w, double h, double r)
        {
            double sw = Math.Max(0.0, w - 2.0 * r);
            double sh = Math.Max(0.0, h - 2.0 * r);
            return 2.0 * (sw + sh) + 2.0 * Math.PI * r;
        }

        // Exact clockwise arc-length evaluation along a rounded rectangle starting at top-left straight start.
        // Outputs point (px,py), unit INWARD normal (nx,ny), and unit clockwise tangent (tx,ty).
        private static void EvalRoundedRectAt(
            double x0, double y0, double w, double h, double r, double s,
            out double px, out double py, out double nx, out double ny, out double tx, out double ty)
        {
            double sw = Math.Max(0.0, w - 2.0 * r);
            double sh = Math.Max(0.0, h - 2.0 * r);
            double arc = 0.5 * Math.PI * r;
            double total = 2.0 * (sw + sh) + 4.0 * arc;
            if (total <= 0.001)
            {
                px = x0; py = y0; nx = 0; ny = 1; tx = 1; ty = 0;
                return;
            }
            s = s % total;
            if (s < 0.0) s += total;

            // 1. Top edge (left -> right)
            if (s <= sw)
            {
                px = x0 + r + s; py = y0;
                tx = 1; ty = 0; nx = 0; ny = 1;
                return;
            }
            s -= sw;
            // 2. Top-right arc (-pi/2 -> 0)
            if (s <= arc && r > 0.001)
            {
                double a = -0.5 * Math.PI + (s / r);
                double ca = Math.Cos(a), sa = Math.Sin(a);
                px = x0 + w - r + ca * r; py = y0 + r + sa * r;
                nx = -ca; ny = -sa; tx = -sa; ty = ca;
                return;
            }
            s -= arc;
            // 3. Right edge (top -> bottom)
            if (s <= sh)
            {
                px = x0 + w; py = y0 + r + s;
                tx = 0; ty = 1; nx = -1; ny = 0;
                return;
            }
            s -= sh;
            // 4. Bottom-right arc (0 -> pi/2)
            if (s <= arc && r > 0.001)
            {
                double a = s / r;
                double ca = Math.Cos(a), sa = Math.Sin(a);
                px = x0 + w - r + ca * r; py = y0 + h - r + sa * r;
                nx = -ca; ny = -sa; tx = -sa; ty = ca;
                return;
            }
            s -= arc;
            // 5. Bottom edge (right -> left)
            if (s <= sw)
            {
                px = x0 + w - r - s; py = y0 + h;
                tx = -1; ty = 0; nx = 0; ny = -1;
                return;
            }
            s -= sw;
            // 6. Bottom-left arc (pi/2 -> pi)
            if (s <= arc && r > 0.001)
            {
                double a = 0.5 * Math.PI + (s / r);
                double ca = Math.Cos(a), sa = Math.Sin(a);
                px = x0 + r + ca * r; py = y0 + h - r + sa * r;
                nx = -ca; ny = -sa; tx = -sa; ty = ca;
                return;
            }
            s -= arc;
            // 7. Left edge (bottom -> top)
            if (s <= sh)
            {
                px = x0; py = y0 + h - r - s;
                tx = 0; ty = -1; nx = 1; ny = 0;
                return;
            }
            s -= sh;
            // 8. Top-left arc (pi -> 3pi/2)
            if (r > 0.001)
            {
                double a = Math.PI + Math.Min(arc, s) / r;
                double ca = Math.Cos(a), sa = Math.Sin(a);
                px = x0 + r + ca * r; py = y0 + r + sa * r;
                nx = -ca; ny = -sa; tx = -sa; ty = ca;
                return;
            }
            px = x0; py = y0; tx = 1; ty = 0; nx = 0; ny = 1;
        }

        private static void DrawFourPointStar(DrawingContext dc, MediaBrush fill, System.Windows.Media.Pen haloPen, double cx, double cy, double outerR, double innerR)
        {
            StreamGeometry sg = new StreamGeometry();
            using (StreamGeometryContext g = sg.Open())
            {
                for (int i = 0; i < 8; i++)
                {
                    double a = i * (Math.PI * 0.25) - Math.PI * 0.5;
                    double rad = (i % 2 == 0) ? outerR : innerR;
                    MediaPoint pt = new MediaPoint(cx + Math.Cos(a) * rad, cy + Math.Sin(a) * rad);
                    if (i == 0) g.BeginFigure(pt, true, true);
                    else g.LineTo(pt, true, true);
                }
            }
            sg.Freeze();
            dc.DrawGeometry(fill, haloPen, sg);
        }

        private static void DrawMiniBlossom(DrawingContext dc, MediaBrush petalFill, MediaBrush coreFill, System.Windows.Media.Pen haloPen, double cx, double cy, double r, double rotRad)
        {
            for (int p = 0; p < 5; p++)
            {
                double a = rotRad + p * (2.0 * Math.PI / 5.0);
                double px = cx + Math.Cos(a) * (r * 0.54);
                double py = cy + Math.Sin(a) * (r * 0.54);
                dc.DrawEllipse(petalFill, haloPen, new MediaPoint(px, py), r * 0.44, r * 0.44);
            }
            dc.DrawEllipse(coreFill, null, new MediaPoint(cx, cy), r * 0.28, r * 0.28);
        }

        private static void DrawMiniCrescent(DrawingContext dc, MediaBrush fill, double cx, double cy, double r, double angleRad)
        {
            EllipseGeometry outer = new EllipseGeometry(new MediaPoint(cx, cy), r, r);
            EllipseGeometry cut = new EllipseGeometry(
                new MediaPoint(cx + Math.Cos(angleRad) * r * 0.48, cy + Math.Sin(angleRad) * r * 0.48),
                r * 0.84, r * 0.84);
            CombinedGeometry moon = new CombinedGeometry(GeometryCombineMode.Exclude, outer, cut);
            moon.Freeze();
            dc.DrawGeometry(fill, null, moon);
        }

        /// <summary>
        /// Builds a razor-sharp DPI-independent frozen vector DrawingImage ornamental lace border
        /// hugging ANY rounded-rectangle / capsule geometry seamlessly across frosted &amp; liquid glass.
        /// </summary>
        public static DrawingImage BuildLaceBorderDrawing(
            double widthDip,
            double heightDip,
            double cornerRadiusDip,
            string laceStyleKey,
            MediaColor baseCol,
            bool isDark,
            int opacityPercent)
        {
            double w = Math.Max(40.0, Math.Round(widthDip));
            double h = Math.Max(24.0, Math.Round(heightDip));
            double r = Math.Max(0.0, Math.Min(Math.Min(w, h) * 0.5, cornerRadiusDip));
            string style = NormalizeLaceStyle(laceStyleKey);
            int opBucket = Math.Max(0, Math.Min(100, (opacityPercent / 5) * 5));

            string key = string.Concat(
                "LACE|", style, "|", ((int)w).ToString(), "x", ((int)h).ToString(), "|",
                ((int)Math.Round(r * 2.0)).ToString(), "|",
                baseCol.R.ToString(), ",", baseCol.G.ToString(), ",", baseCol.B.ToString(), "|",
                isDark ? "D" : "L", "|", opBucket.ToString());

            DrawingImage cached;
            if (_laceDrawingCache.TryGetValue(key, out cached)) return cached;

            byte mainA = (byte)Math.Min(248, (isDark ? 214 : 228) + (int)Math.Round(opBucket * 0.18));
            byte softA = (byte)Math.Min(215, (int)Math.Round(mainA * 0.62));
            byte hiA = 250;
            byte shadowA = isDark ? (byte)64 : (byte)52;

            MediaColor mainCol = MediaColor.FromArgb(mainA, baseCol.R, baseCol.G, baseCol.B);
            MediaColor softCol = MediaColor.FromArgb(softA, baseCol.R, baseCol.G, baseCol.B);
            MediaColor hiCol = MediaColor.FromArgb(hiA,
                (byte)Math.Min(255, baseCol.R + 42),
                (byte)Math.Min(255, baseCol.G + 42),
                (byte)Math.Min(255, baseCol.B + 42));
            MediaColor shadowCol = MediaColor.FromArgb(shadowA,
                isDark ? (byte)8 : (byte)42,
                isDark ? (byte)10 : (byte)32,
                isDark ? (byte)22 : (byte)66);

            System.Windows.Media.Pen mainPen = CreateFrozenPen(mainCol, 1.28, false);
            System.Windows.Media.Pen finePen = CreateFrozenPen(softCol, 0.82, false);
            System.Windows.Media.Pen boldPen = CreateFrozenPen(hiCol, 1.75, false);
            System.Windows.Media.Pen dashPen = CreateFrozenPen(softCol, 0.90, true);
            System.Windows.Media.Pen shadowPen = CreateFrozenPen(shadowCol, 2.35, false);
            System.Windows.Media.Pen microShadowPen = CreateFrozenPen(MediaColor.FromArgb((byte)(shadowA / 2), shadowCol.R, shadowCol.G, shadowCol.B), 0.75, false);

            SolidColorBrush mainFill = CreateFrozenBrush(mainA, baseCol.R, baseCol.G, baseCol.B);
            SolidColorBrush softFill = CreateFrozenBrush(softA, baseCol.R, baseCol.G, baseCol.B);
            SolidColorBrush hiFill = CreateFrozenBrush(hiA, hiCol.R, hiCol.G, hiCol.B);
            SolidColorBrush shadowFill = CreateFrozenBrush(shadowA, shadowCol.R, shadowCol.G, shadowCol.B);

            DrawingGroup group = new DrawingGroup();
            using (DrawingContext dc = group.Open())
            {
                // Lock exact 1:1 DIP coordinate bounds so zero offset drift occurs when drawn with Stretch.None
                dc.DrawRectangle(MediaBrushes.Transparent, null, new Rect(0, 0, w, h));

                double inset = 2.2;
                double rw = Math.Max(8.0, w - inset * 2.0);
                double rh = Math.Max(8.0, h - inset * 2.0);
                double rr = Math.Max(0.0, Math.Min(Math.Min(rw, rh) * 0.5, r - inset * 0.55));
                double perim = GetRoundedRectPerimeter(rw, rh, rr);

                if (string.Equals(style, "scallop", StringComparison.OrdinalIgnoreCase))
                {
                    // 1. French Lace Scallop — repeating pearl arches hugging full perimeter + eyelet pearls + dashed inner thread
                    double archInset = 2.4;
                    double aw = Math.Max(8.0, w - archInset * 2.0);
                    double ah = Math.Max(8.0, h - archInset * 2.0);
                    double ar = Math.Max(0.0, Math.Min(Math.Min(aw, ah) * 0.5, r - archInset * 0.5));
                    double ap = GetRoundedRectPerimeter(aw, ah, ar);
                    int count = Math.Max(12, (int)Math.Round(ap / 12.8));
                    double step = ap / count;

                    StreamGeometry laceSg = new StreamGeometry();
                    using (StreamGeometryContext g = laceSg.Open())
                    {
                        for (int i = 0; i < count; i++)
                        {
                            double s0 = i * step;
                            double sm = (i + 0.5) * step;
                            double s1 = (i + 1) * step;
                            double x0p, y0p, n0x, n0y, t0x, t0y;
                            double xmp, ymp, nmx, nmy, tmx, tmy;
                            double x1p, y1p, n1x, n1y, t1x, t1y;
                            EvalRoundedRectAt(archInset, archInset, aw, ah, ar, s0, out x0p, out y0p, out n0x, out n0y, out t0x, out t0y);
                            EvalRoundedRectAt(archInset, archInset, aw, ah, ar, sm, out xmp, out ymp, out nmx, out nmy, out tmx, out tmy);
                            EvalRoundedRectAt(archInset, archInset, aw, ah, ar, s1, out x1p, out y1p, out n1x, out n1y, out t1x, out t1y);

                            double depth = 4.6;
                            MediaPoint pStart = new MediaPoint(x0p + n0x * depth, y0p + n0y * depth);
                            MediaPoint pCtrl = new MediaPoint(xmp - nmx * 1.85, ymp - nmy * 1.85);
                            MediaPoint pEnd = new MediaPoint(x1p + n1x * depth, y1p + n1y * depth);
                            if (i == 0) g.BeginFigure(pStart, false, true);
                            g.QuadraticBezierTo(pCtrl, pEnd, true, true);
                        }
                    }
                    laceSg.Freeze();
                    dc.DrawGeometry(null, shadowPen, laceSg);
                    dc.DrawGeometry(null, mainPen, laceSg);

                    // Subtle beaded inner thread line
                    double inOff = 7.4;
                    if (w > inOff * 2 + 12 && h > inOff * 2 + 12)
                    {
                        double ir = Math.Max(0.0, rr - 4.8);
                        dc.DrawRoundedRectangle(null, dashPen, new Rect(inOff, inOff, w - inOff * 2, h - inOff * 2), ir, ir);
                    }

                    // Pearl eyelet dot centered inside each scallop arch
                    for (int i = 0; i < count; i++)
                    {
                        double sm = (i + 0.5) * step;
                        double xmp, ymp, nmx, nmy, tmx, tmy;
                        EvalRoundedRectAt(archInset, archInset, aw, ah, ar, sm, out xmp, out ymp, out nmx, out nmy, out tmx, out tmy);
                        double dx = xmp + nmx * 3.1;
                        double dy = ymp + nmy * 3.1;
                        dc.DrawEllipse(shadowFill, null, new MediaPoint(dx, dy + 0.4), 1.45, 1.45);
                        dc.DrawEllipse((i % 2 == 0) ? hiFill : mainFill, null, new MediaPoint(dx, dy), (i % 2 == 0) ? 1.25 : 0.95, (i % 2 == 0) ? 1.25 : 0.95);
                    }
                }
                else if (string.Equals(style, "vine", StringComparison.OrdinalIgnoreCase))
                {
                    // 2. Botanical Filigree Vine — double fine hairline + alternating graceful scrolling leaf tendrils + corner diamonds
                    Rect outerR = new Rect(inset, inset, rw, rh);
                    dc.DrawRoundedRectangle(null, shadowPen, outerR, rr, rr);
                    dc.DrawRoundedRectangle(null, mainPen, outerR, rr, rr);

                    double inOff = 6.0;
                    if (w > inOff * 2 + 14 && h > inOff * 2 + 14)
                    {
                        double ir = Math.Max(0.0, rr - 3.4);
                        dc.DrawRoundedRectangle(null, finePen, new Rect(inOff, inOff, w - inOff * 2, h - inOff * 2), ir, ir);
                    }

                    // Continuous wavy vine filament + alternating botanical leaf curls between outer & inner rails
                    int segs = Math.Max(16, (int)Math.Round(perim / 17.0));
                    double step = perim / segs;
                    StreamGeometry waveSg = new StreamGeometry();
                    using (StreamGeometryContext g = waveSg.Open())
                    {
                        for (int i = 0; i < segs; i++)
                        {
                            double s0 = i * step;
                            double sm = (i + 0.5) * step;
                            double s1 = (i + 1) * step;
                            double x0p, y0p, n0x, n0y, t0x, t0y;
                            double xmp, ymp, nmx, nmy, tmx, tmy;
                            double x1p, y1p, n1x, n1y, t1x, t1y;
                            EvalRoundedRectAt(inset, inset, rw, rh, rr, s0, out x0p, out y0p, out n0x, out n0y, out t0x, out t0y);
                            EvalRoundedRectAt(inset, inset, rw, rh, rr, sm, out xmp, out ymp, out nmx, out nmy, out tmx, out tmy);
                            EvalRoundedRectAt(inset, inset, rw, rh, rr, s1, out x1p, out y1p, out n1x, out n1y, out t1x, out t1y);

                            double dMid = (i % 2 == 0) ? 0.55 : 4.25;
                            MediaPoint p0 = new MediaPoint(x0p + n0x * 2.1, y0p + n0y * 2.1);
                            MediaPoint pc = new MediaPoint(xmp + nmx * dMid, ymp + nmy * dMid);
                            MediaPoint p1 = new MediaPoint(x1p + n1x * 2.1, y1p + n1y * 2.1);
                            if (i == 0) g.BeginFigure(p0, false, true);
                            g.QuadraticBezierTo(pc, p1, true, true);
                        }
                    }
                    waveSg.Freeze();
                    dc.DrawGeometry(null, finePen, waveSg);

                    for (int i = 0; i < segs; i++)
                    {
                        double sm = (i + 0.5) * step;
                        double px, py, nx, ny, tx, ty;
                        EvalRoundedRectAt(inset, inset, rw, rh, rr, sm, out px, out py, out nx, out ny, out tx, out ty);
                        double side = (i % 2 == 0) ? 1.0 : -1.0;
                        double bx = px + nx * 2.2;
                        double by = py + ny * 2.2;
                        double lx = bx + tx * (4.1 * side) + nx * (1.85 * (i % 2 == 0 ? 1.0 : -0.35));
                        double ly = by + ty * (4.1 * side) + ny * (1.85 * (i % 2 == 0 ? 1.0 : -0.35));
                        StreamGeometry leaf = new StreamGeometry();
                        using (StreamGeometryContext g = leaf.Open())
                        {
                            MediaPoint pA = new MediaPoint(bx, by);
                            MediaPoint pB = new MediaPoint(lx, ly);
                            MediaPoint c1 = new MediaPoint((bx + lx) * 0.5 + nx * 1.9, (by + ly) * 0.5 + ny * 1.9);
                            MediaPoint c2 = new MediaPoint((bx + lx) * 0.5 - nx * 1.1, (by + ly) * 0.5 - ny * 1.1);
                            g.BeginFigure(pA, true, true);
                            g.QuadraticBezierTo(c1, pB, true, true);
                            g.QuadraticBezierTo(c2, pA, true, true);
                        }
                        leaf.Freeze();
                        dc.DrawGeometry(softFill, null, leaf);

                        if (i % 4 == 0)
                        {
                            DrawFourPointStar(dc, hiFill, microShadowPen, px + nx * 1.9, py + ny * 1.9, 3.3, 1.15);
                        }
                    }

                    // Corner baroque scroll accent jewels
                    double swL = Math.Max(0.0, rw - 2.0 * rr);
                    double shL = Math.Max(0.0, rh - 2.0 * rr);
                    double arcL = 0.5 * Math.PI * rr;
                    double[] cornerS = new double[]
                    {
                        swL + arcL * 0.5,
                        swL + arcL + shL + arcL * 0.5,
                        2.0 * swL + 2.0 * arcL + shL + arcL * 0.5,
                        2.0 * (swL + shL) + 3.5 * arcL
                    };
                    for (int ci = 0; ci < cornerS.Length; ci++)
                    {
                        double cx, cy, nx, ny, tx, ty;
                        EvalRoundedRectAt(inset, inset, rw, rh, rr, cornerS[ci], out cx, out cy, out nx, out ny, out tx, out ty);
                        DrawFourPointStar(dc, hiFill, microShadowPen, cx + nx * 2.2, cy + ny * 2.2, 4.6, 1.65);
                    }
                }
                else if (string.Equals(style, "cloud", StringComparison.OrdinalIgnoreCase))
                {
                    // 3. Oriental Cloud & Fret (古风回纹祥云) — regal antique double rim + stepped huiwen corners + cloud curls
                    Rect outerR = new Rect(inset, inset, rw, rh);
                    dc.DrawRoundedRectangle(null, shadowPen, outerR, rr, rr);
                    dc.DrawRoundedRectangle(null, boldPen, outerR, rr, rr);

                    double inOff = 6.2;
                    if (w > inOff * 2 + 16 && h > inOff * 2 + 16)
                    {
                        double ir = Math.Max(0.0, rr - 3.6);
                        dc.DrawRoundedRectangle(null, finePen, new Rect(inOff, inOff, w - inOff * 2, h - inOff * 2), ir, ir);
                    }

                    // Repeating key-fret (回纹) & auspicious gold beads between double rails
                    int count = Math.Max(14, (int)Math.Round(perim / 16.0));
                    double step = perim / count;
                    StreamGeometry fretSg = new StreamGeometry();
                    using (StreamGeometryContext g = fretSg.Open())
                    {
                        for (int i = 0; i < count; i++)
                        {
                            double sA = i * step + step * 0.14;
                            double sB = i * step + step * 0.86;
                            double sM = i * step + step * 0.50;
                            double xa, ya, nax, nay, tax, tay;
                            double xb, yb, nbx, nby, tbx, tby;
                            double xm, ym, nmx, nmy, tmx, tmy;
                            EvalRoundedRectAt(inset, inset, rw, rh, rr, sA, out xa, out ya, out nax, out nay, out tax, out tay);
                            EvalRoundedRectAt(inset, inset, rw, rh, rr, sB, out xb, out yb, out nbx, out nby, out tbx, out tby);
                            EvalRoundedRectAt(inset, inset, rw, rh, rr, sM, out xm, out ym, out nmx, out nmy, out tmx, out tmy);

                            if (i % 2 == 0)
                            {
                                // Crisp geometric stepped huiwen arch
                                g.BeginFigure(new MediaPoint(xa + nax * 3.8, ya + nay * 3.8), false, false);
                                g.LineTo(new MediaPoint(xa + nax * 1.1, ya + nay * 1.1), true, false);
                                g.LineTo(new MediaPoint(xb + nbx * 1.1, yb + nby * 1.1), true, false);
                                g.LineTo(new MediaPoint(xb + nbx * 3.8, yb + nby * 3.8), true, false);
                                g.LineTo(new MediaPoint(xm + nmx * 3.8 - tmx * 1.8, ym + nmy * 3.8 - tmy * 1.8), true, false);
                                g.LineTo(new MediaPoint(xm + nmx * 2.2 - tmx * 1.8, ym + nmy * 2.2 - tmy * 1.8), true, false);
                                g.LineTo(new MediaPoint(xm + nmx * 2.2 + tmx * 1.8, ym + nmy * 2.2 + tmy * 1.8), true, false);
                            }
                            else
                            {
                                // Smooth swirling xiangyun cloud S-curve
                                g.BeginFigure(new MediaPoint(xa + nax * 2.6, ya + nay * 2.6), false, false);
                                g.BezierTo(
                                    new MediaPoint(xm + nmx * 0.2 - tmx * 2.4, ym + nmy * 0.2 - tmy * 2.4),
                                    new MediaPoint(xm + nmx * 4.4 + tmx * 2.4, ym + nmy * 4.4 + tmy * 2.4),
                                    new MediaPoint(xb + nbx * 2.6, yb + nby * 2.6),
                                    true, true);
                            }
                        }
                    }
                    fretSg.Freeze();
                    dc.DrawGeometry(null, finePen, fretSg);

                    // Top/bottom & left/right midpoint auspicious cloud medallions
                    double[] midPts = new double[] { Math.Max(0.0, rw - 2.0 * rr) * 0.5, perim * 0.5 + Math.Max(0.0, rw - 2.0 * rr) * 0.5 };
                    for (int m = 0; m < midPts.Length; m++)
                    {
                        double mx, my, nx, ny, tx, ty;
                        EvalRoundedRectAt(inset, inset, rw, rh, rr, midPts[m], out mx, out my, out nx, out ny, out tx, out ty);
                        dc.DrawEllipse(shadowFill, null, new MediaPoint(mx + nx * 2.0, my + ny * 2.0), 3.1, 3.1);
                        dc.DrawEllipse(hiFill, null, new MediaPoint(mx + nx * 2.0, my + ny * 2.0), 2.1, 2.1);
                        dc.DrawEllipse(mainFill, null, new MediaPoint(mx + nx * 2.0 - tx * 5.2, my + ny * 2.0 - ty * 5.2), 1.35, 1.35);
                        dc.DrawEllipse(mainFill, null, new MediaPoint(mx + nx * 2.0 + tx * 5.2, my + ny * 2.0 + ty * 5.2), 1.35, 1.35);
                    }
                }
                else if (string.Equals(style, "starlight", StringComparison.OrdinalIgnoreCase))
                {
                    // 4. Celestial Starlight (星月星尘) — delicate constellation rail + sharp 4-point stars + crescent moons + stardust
                    double starOff = inset + 2.8;
                    Rect outerR = new Rect(starOff, starOff, Math.Max(6.0, w - starOff * 2.0), Math.Max(6.0, h - starOff * 2.0));
                    double sr = Math.Max(0.0, Math.Min(Math.Min(outerR.Width, outerR.Height) * 0.5, r - starOff * 0.65));
                    dc.DrawRoundedRectangle(null, shadowPen, outerR, sr, sr);
                    dc.DrawRoundedRectangle(null, finePen, outerR, sr, sr);

                    double sp = GetRoundedRectPerimeter(outerR.Width, outerR.Height, sr);
                    int dustCount = Math.Max(20, (int)Math.Round(sp / 13.5));
                    double step = sp / dustCount;
                    for (int i = 0; i < dustCount; i++)
                    {
                        double s = i * step;
                        double px, py, nx, ny, tx, ty;
                        EvalRoundedRectAt(outerR.X, outerR.Y, outerR.Width, outerR.Height, sr, s, out px, out py, out nx, out ny, out tx, out ty);
                        if (i % 9 == 0)
                        {
                            DrawMiniCrescent(dc, shadowFill, px + nx * 0.4, py + ny * 0.4 + 0.4, 4.3, -0.55);
                            DrawMiniCrescent(dc, hiFill, px + nx * 0.4, py + ny * 0.4, 4.0, -0.55);
                        }
                        else if (i % 3 == 0)
                        {
                            bool big = (i % 6 == 3);
                            DrawFourPointStar(dc, hiFill, microShadowPen, px, py, big ? 4.8 : 3.1, big ? 1.25 : 0.9);
                        }
                        else
                        {
                            double drift = ((i % 2 == 0) ? 2.2 : -0.6);
                            dc.DrawEllipse(softFill, null, new MediaPoint(px + nx * drift, py + ny * drift), (i % 2 == 0) ? 1.15 : 0.85, (i % 2 == 0) ? 1.15 : 0.85);
                        }
                    }
                }
                else if (string.Equals(style, "petal", StringComparison.OrdinalIgnoreCase))
                {
                    // 5. Sakura Blossom Trim (樱花花瓣花边) — silky twin strand dotted with sculpted 5-petal mini blossoms & petals
                    double petOff = inset + 2.8;
                    Rect outerR = new Rect(petOff, petOff, Math.Max(6.0, w - petOff * 2.0), Math.Max(6.0, h - petOff * 2.0));
                    double sr = Math.Max(0.0, Math.Min(Math.Min(outerR.Width, outerR.Height) * 0.5, r - petOff * 0.65));
                    dc.DrawRoundedRectangle(null, shadowPen, outerR, sr, sr);
                    dc.DrawRoundedRectangle(null, mainPen, outerR, sr, sr);

                    double inOff = petOff + 4.4;
                    if (w > inOff * 2 + 12 && h > inOff * 2 + 12)
                    {
                        double ir = Math.Max(0.0, sr - 4.0);
                        dc.DrawRoundedRectangle(null, dashPen, new Rect(inOff, inOff, w - inOff * 2, h - inOff * 2), ir, ir);
                    }

                    SolidColorBrush coreGold = CreateFrozenBrush(242, 255, 224, 138);
                    double sp = GetRoundedRectPerimeter(outerR.Width, outerR.Height, sr);
                    int count = Math.Max(10, (int)Math.Round(sp / 32.0));
                    double step = sp / count;
                    for (int i = 0; i < count; i++)
                    {
                        double s = (i + 0.5) * step;
                        double px, py, nx, ny, tx, ty;
                        EvalRoundedRectAt(outerR.X, outerR.Y, outerR.Width, outerR.Height, sr, s, out px, out py, out nx, out ny, out tx, out ty);
                        double br = (i % 2 == 0) ? 4.3 : 3.3;
                        DrawMiniBlossom(dc, hiFill, coreGold, microShadowPen, px + nx * 1.1, py + ny * 1.1, br, i * 0.55);

                        // Drifting single petal halfway to next blossom
                        double sm = (i + 1.0) * step;
                        double mx, my, mnx, mny, mtx, mty;
                        EvalRoundedRectAt(outerR.X, outerR.Y, outerR.Width, outerR.Height, sr, sm, out mx, out my, out mnx, out mny, out mtx, out mty);
                        dc.DrawEllipse(softFill, null, new MediaPoint(mx + mnx * 2.1, my + mny * 2.1), 2.1, 1.2);
                    }
                }
                else
                {
                    // 6. Cyber Tech Brackets (赛博切角光纹) — twin precision guide rails + luminous corner brackets + micro ticks
                    Rect outerR = new Rect(inset, inset, rw, rh);
                    dc.DrawRoundedRectangle(null, shadowPen, outerR, rr, rr);
                    dc.DrawRoundedRectangle(null, finePen, outerR, rr, rr);

                    double inOff = 5.4;
                    if (w > inOff * 2 + 16 && h > inOff * 2 + 16)
                    {
                        double ir = Math.Max(0.0, rr - 3.0);
                        dc.DrawRoundedRectangle(null, dashPen, new Rect(inOff, inOff, w - inOff * 2, h - inOff * 2), ir, ir);
                    }

                    // Luminous bold corner arc brackets around all 4 corners
                    double swL = Math.Max(0.0, rw - 2.0 * rr);
                    double shL = Math.Max(0.0, rh - 2.0 * rr);
                    double arcL = 0.5 * Math.PI * rr;
                    double bracketHalf = Math.Min(26.0, Math.Max(14.0, arcL * 0.65 + 11.0));
                    double[] cornerMid = new double[]
                    {
                        swL + arcL * 0.5,
                        swL + arcL + shL + arcL * 0.5,
                        2.0 * swL + 2.0 * arcL + shL + arcL * 0.5,
                        2.0 * (swL + shL) + 3.5 * arcL
                    };
                    System.Windows.Media.Pen glowPen = CreateFrozenPen(MediaColor.FromArgb(95, hiCol.R, hiCol.G, hiCol.B), 4.0, false);
                    System.Windows.Media.Pen cyberBold = CreateFrozenPen(hiCol, 2.2, false);
                    for (int ci = 0; ci < cornerMid.Length; ci++)
                    {
                        StreamGeometry bSg = new StreamGeometry();
                        using (StreamGeometryContext g = bSg.Open())
                        {
                            int steps = 16;
                            for (int k = 0; k <= steps; k++)
                            {
                                double sk = cornerMid[ci] - bracketHalf + (2.0 * bracketHalf) * k / steps;
                                double px, py, nx, ny, tx, ty;
                                EvalRoundedRectAt(inset, inset, rw, rh, rr, sk, out px, out py, out nx, out ny, out tx, out ty);
                                MediaPoint pt = new MediaPoint(px + nx * 0.3, py + ny * 0.3);
                                if (k == 0) g.BeginFigure(pt, false, false);
                                else g.LineTo(pt, true, true);
                            }
                        }
                        bSg.Freeze();
                        dc.DrawGeometry(null, glowPen, bSg);
                        dc.DrawGeometry(null, cyberBold, bSg);
                    }

                    // Laser calibration ticks along straight top & bottom segments
                    int tickCount = Math.Max(8, (int)Math.Round(perim / 22.0));
                    double tStep = perim / tickCount;
                    for (int i = 0; i < tickCount; i++)
                    {
                        double s = i * tStep;
                        double px, py, nx, ny, tx, ty;
                        EvalRoundedRectAt(inset, inset, rw, rh, rr, s, out px, out py, out nx, out ny, out tx, out ty);
                        double tLen = (i % 3 == 0) ? 4.4 : 2.5;
                        dc.DrawLine((i % 3 == 0) ? mainPen : finePen,
                            new MediaPoint(px, py),
                            new MediaPoint(px + nx * tLen, py + ny * tLen));
                    }
                }
            }

            group.Freeze();
            DrawingImage di = new DrawingImage(group);
            di.Freeze();
            if (_laceDrawingCache.Count >= 32) _laceDrawingCache.Clear();
            _laceDrawingCache[key] = di;
            return di;
        }

        public static double GetSidelessFadeFraction(int featherBlend)
        {
            int clamped = Math.Max(0, Math.Min(100, featherBlend));
            // 0% -> sleek 3.5% end taper; 9% -> ~6.2%; 50% -> ~19%; 100% -> dramatic 38% beam fade
            return 0.035 + (clamped / 100.0) * 0.345;
        }

        public static MediaBrush BuildSidelessHorizontalFadeMask(int featherBlend)
        {
            double frac = GetSidelessFadeFraction(featherBlend);
            if (frac > 0.46) frac = 0.46;
            LinearGradientBrush mask = new LinearGradientBrush
            {
                StartPoint = new MediaPoint(0, 0.5),
                EndPoint = new MediaPoint(1, 0.5)
            };
            mask.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, 255, 255, 255), 0.0));
            mask.GradientStops.Add(new GradientStop(MediaColor.FromArgb(145, 255, 255, 255), frac * 0.55));
            mask.GradientStops.Add(new GradientStop(MediaColor.FromArgb(255, 255, 255, 255), frac));
            mask.GradientStops.Add(new GradientStop(MediaColor.FromArgb(255, 255, 255, 255), 1.0 - frac));
            mask.GradientStops.Add(new GradientStop(MediaColor.FromArgb(145, 255, 255, 255), 1.0 - frac * 0.55));
            mask.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, 255, 255, 255), 1.0));
            mask.Freeze();
            return mask;
        }

        private static SolidColorBrush CreateFrozenBrush(byte a, byte r, byte g, byte b)
        {
            SolidColorBrush br = new SolidColorBrush(MediaColor.FromArgb(a, r, g, b));
            br.Freeze();
            return br;
        }

        private static System.Windows.Media.Effects.DropShadowEffect CreateFrozenShadow(MediaColor color, double depth, double blur, double opacity)
        {
            System.Windows.Media.Effects.DropShadowEffect ds = new System.Windows.Media.Effects.DropShadowEffect
            {
                Color = color,
                Direction = 270,
                ShadowDepth = depth,
                BlurRadius = blur,
                Opacity = opacity
            };
            ds.Freeze();
            return ds;
        }

        public static bool IsSystemDarkMode()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", false))
                {
                    if (key != null)
                    {
                        object val = key.GetValue("AppsUseLightTheme");
                        if (val is int) return ((int)val) == 0;
                    }
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
            return false;
        }

        public static void ClearStyleCache()
        {
            _styleCache.Clear();
            _laceDrawingCache.Clear();
        }

        public static void ClearAllBrushCaches()
        {
            _styleCache.Clear();
            _laceDrawingCache.Clear();
            _featherBrushCache.Clear();
            _featherCacheOrder.Clear();
            _liquidBrushCache.Clear();
            _liquidCacheOrder.Clear();
        }

        public static void GetCacheCounts(out int styleCount, out int laceCount, out int featherCount, out int liquidCount)
        {
            styleCount = _styleCache.Count;
            laceCount = _laceDrawingCache.Count;
            featherCount = _featherBrushCache.Count;
            liquidCount = _liquidBrushCache.Count;
        }

        public static ResolvedGlassStyle Resolve(ThemeSettings state)
        {
            return Resolve(state, true, null);
        }

        public static ResolvedGlassStyle Resolve(ThemeSettings state, bool allowFestival)
        {
            return Resolve(state, allowFestival, null);
        }

        public static ResolvedGlassStyle Resolve(ThemeSettings state, bool allowFestival, FestivalSettings previewFestivalOverride)
        {
            if (state == null) state = ThemeSettings.CreateDefault();

            byte r, g, b;
            FestivalPalette festPal = null;
            string festKey = "";
            bool isStarryDay = false;
            if (allowFestival)
            {
                if (previewFestivalOverride != null)
                {
                    string rawKey = FestivalEngine.ResolveActiveFestivalKey(previewFestivalOverride) ?? "";
                    bool pDay = StarryThemeRenderer.ResolveIsDay(previewFestivalOverride, DateTime.Now);
                    festPal = FestivalEngine.GetPalette(rawKey, pDay);
                    if (festPal != null)
                    {
                        festKey = StarryThemeRenderer.IsStarryKey(rawKey)
                            ? (pDay ? "starry_day" : "starry_night")
                            : rawKey;
                        isStarryDay = StarryThemeRenderer.IsStarryKey(rawKey) && pDay;
                    }
                }
                else
                {
                    festPal = FestivalEngine.GetCurrentActivePalette();
                    festKey = (festPal != null) ? (FestivalEngine.GetCurrentActiveKey() ?? "") : "";
                    if (StarryThemeRenderer.IsStarryKey(festKey))
                    {
                        isStarryDay = StarryThemeRenderer.IsCurrentDay();
                        festKey = StarryThemeRenderer.GetEffectivePhaseTag();
                    }
                }
            }
            if (festPal != null)
            {
                r = festPal.BaseR;
                g = festPal.BaseG;
                b = festPal.BaseB;
            }
            else if (state.FollowSystemTheme)
            {
                string sysPreset = IsSystemDarkMode() ? "obsidian_dark" : "lavender";
                ResolveRgb(sysPreset, state.CustomHex, out r, out g, out b);
            }
            else
            {
                ResolveRgb(state.ColorPreset, state.CustomHex, out r, out g, out b);
            }

            int pct = GetEffectiveOpacityPercent(state);
            bool highContrast = false;
            try { highContrast = SystemParameters.HighContrast; } catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
            if (highContrast)
            {
                MediaColor hcBg = System.Windows.SystemColors.WindowColor;
                r = hcBg.R; g = hcBg.G; b = hcBg.B;
                pct = 100;
            }
            string borderMode = state.BorderMode ?? "normal";
            string borderHex = state.BorderCustomHex ?? "#FFFFFF";
            int featherBlend = Math.Max(0, Math.Min(100, state.FeatherBlend));
            bool isLiquid = !highContrast && IsLiquidMaterial(state);
            bool smoothMode = RenderPerformance.AllowStaticGlassOnly;

            string cacheKey = string.Concat(
                r.ToString(), ",", g.ToString(), ",", b.ToString(), "|",
                pct.ToString(), "|", borderMode, "|", borderHex, "|",
                featherBlend.ToString(), "|", festKey, "|", isLiquid ? "L" : "F", "|", smoothMode ? "1" : "0",
                highContrast ? "|HC" : "");

            ResolvedGlassStyle cached;
            if (_styleCache.TryGetValue(cacheKey, out cached))
            {
                return cached;
            }

            bool isNone = (pct <= 0);
            byte wpfAlpha = (byte)Math.Max(0, Math.Min(255, Math.Round(pct * 2.55)));
            byte tbAlpha = wpfAlpha;
            byte borderAlpha = isNone ? (byte)0 : (byte)Math.Min(220, 52 + Math.Round(pct * 1.55));

            bool isFeather = string.Equals(borderMode, "feather", StringComparison.OrdinalIgnoreCase);
            bool isSideless = IsSidelessBorder(borderMode);
            bool isLace = IsLaceBorder(borderMode);
            bool isCustomBorder = string.Equals(borderMode, "custom", StringComparison.OrdinalIgnoreCase);

            // Disable hard rectangular DWM backdrop for 0% opacity, feather, sideless open-ribbon,
            // liquid crystal glass, Low Power static mode, or Starry Day concave astrolabe notched frame so Windows 11 NEVER casts a faint rectangular outer frame!
            bool disableDwmBackdrop = isNone || isFeather || isSideless || isLiquid || smoothMode || isStarryDay;

            double luma = 0.299 * r + 0.587 * g + 0.114 * b;
            bool isDark = (pct <= (isLiquid ? 28 : 22)) || (luma < 118.0);

            ResolvedGlassStyle res = new ResolvedGlassStyle();
            res.R = r; res.G = g; res.B = b;
            res.IsTransparentMode = disableDwmBackdrop;
            res.IsDarkBackground = isDark;
            res.IsLiquidGlass = isLiquid;
            res.UseDwmRoundCorner = !disableDwmBackdrop;

            // Neutral backdrop blur (ACCENT_ENABLE_BLURBEHIND, GradientColor=0) avoids Windows 11's
            // low-alpha acrylic dark/black fallback bug, while WPF OuterBackground drives crisp tint & all 5 opacity tiers!
            res.DwmAbgrColor = 0x00000000u;

            if (isNone)
            {
                res.DwmBorderBgr = 0xFFFFFFFE;
                res.OuterBorderThickness = new Thickness(0);
                // 1/255 alpha is invisible to the human eye while keeping AllowsTransparency=true windows 100% hit-testable!
                res.OuterBackground = HitTestTransparentBrush;
                res.OuterBorderBrush = MediaBrushes.Transparent;
            }
            else if (isFeather || isSideless)
            {
                // Exact per-window SDF feathered / sideless ribbon brush is generated dynamically
                res.DwmBorderBgr = 0xFFFFFFFE;
                res.OuterBorderThickness = new Thickness(0);
                res.OuterBorderBrush = MediaBrushes.Transparent;
                res.OuterBackground = MediaBrushes.Transparent;
            }
            else if (isCustomBorder)
            {
                byte brC, bgC, bbC;
                if (!TryParseHexRgb(borderHex, out brC, out bgC, out bbC))
                {
                    brC = 255; bgC = 255; bbC = 255;
                }
                res.DwmBorderBgr = ((uint)bbC << 16) | ((uint)bgC << 8) | (uint)brC;
                res.OuterBorderThickness = new Thickness(1.5);
                res.OuterBorderBrush = CreateFrozenBrush(225, brC, bgC, bbC);

                byte hiR = (byte)Math.Min(255, r + 28);
                byte hiG = (byte)Math.Min(255, g + 28);
                byte hiB = (byte)Math.Min(255, b + 28);
                byte topA = (byte)Math.Min(225, wpfAlpha + 14);
                byte botA = (byte)Math.Max(10, wpfAlpha - 6);
                LinearGradientBrush lg = new LinearGradientBrush(
                    MediaColor.FromArgb(topA, hiR, hiG, hiB),
                    MediaColor.FromArgb(botA, r, g, b),
                    90);
                lg.Freeze();
                res.OuterBackground = lg;
            }
            else if (isLace)
            {
                // Vector ornamental lace overlay supplies the crisp decorative border; keep outer frame clean & double-line free
                res.DwmBorderBgr = 0xFFFFFFFE;
                res.OuterBorderThickness = new Thickness(0);
                res.OuterBorderBrush = MediaBrushes.Transparent;

                byte hiR = (festPal != null) ? festPal.TopR : (byte)Math.Min(255, r + 28);
                byte hiG = (festPal != null) ? festPal.TopG : (byte)Math.Min(255, g + 28);
                byte hiB = (festPal != null) ? festPal.TopB : (byte)Math.Min(255, b + 28);
                byte topA = (byte)Math.Min(225, wpfAlpha + 14);
                byte botA = (byte)Math.Max(10, wpfAlpha - 6);
                LinearGradientBrush lg = new LinearGradientBrush(
                    MediaColor.FromArgb(topA, hiR, hiG, hiB),
                    MediaColor.FromArgb(botA, r, g, b),
                    90);
                lg.Freeze();
                res.OuterBackground = lg;
            }
            else
            {
                // Normal refined glass hairline border (or festive gold hairline when a festival theme is active)
                byte br = (festPal != null) ? festPal.BorderR : (byte)Math.Min(255, r + 35);
                byte bg = (festPal != null) ? festPal.BorderG : (byte)Math.Min(255, g + 35);
                byte bb = (festPal != null) ? festPal.BorderB : (byte)Math.Min(255, b + 35);
                res.DwmBorderBgr = ((uint)bb << 16) | ((uint)bg << 8) | (uint)br;
                res.OuterBorderThickness = new Thickness(1);

                byte hiR = (festPal != null) ? festPal.TopR : (byte)Math.Min(255, r + 28);
                byte hiG = (festPal != null) ? festPal.TopG : (byte)Math.Min(255, g + 28);
                byte hiB = (festPal != null) ? festPal.TopB : (byte)Math.Min(255, b + 28);
                byte topA = (byte)Math.Min(225, wpfAlpha + 14);
                byte botA = (byte)Math.Max(10, wpfAlpha - 6);
                LinearGradientBrush lg = new LinearGradientBrush(
                    MediaColor.FromArgb(topA, hiR, hiG, hiB),
                    MediaColor.FromArgb(botA, r, g, b),
                    90);
                lg.Freeze();
                res.OuterBackground = lg;
                MediaColor bc = (festPal != null)
                    ? MediaColor.FromArgb((byte)Math.Min(205, (int)borderAlpha + 50), festPal.BorderR, festPal.BorderG, festPal.BorderB)
                    : (isDark
                        ? MediaColor.FromArgb((byte)Math.Min(110, (int)borderAlpha), 255, 255, 255)
                        : MediaColor.FromArgb(borderAlpha, 255, 255, 255));
                res.OuterBorderBrush = CreateFrozenBrush(bc.A, bc.R, bc.G, bc.B);
            }

            bool useLightTextShadow = false;
            if (festPal != null)
            {
                double festLuma = 0.299 * festPal.PrimaryText.R + 0.587 * festPal.PrimaryText.G + 0.114 * festPal.PrimaryText.B;
                useLightTextShadow = (festLuma >= 150.0);
                res.PrimaryTextBrush = CreateFrozenBrush(255, festPal.PrimaryText.R, festPal.PrimaryText.G, festPal.PrimaryText.B);
                res.SecondaryTextBrush = CreateFrozenBrush(240, festPal.SecondaryText.R, festPal.SecondaryText.G, festPal.SecondaryText.B);
                res.HeaderBgBrush = CreateFrozenBrush(36, festPal.BorderR, festPal.BorderG, festPal.BorderB);
                res.HeaderBorderBrush = CreateFrozenBrush(95, festPal.BorderR, festPal.BorderG, festPal.BorderB);
                res.BadgeBgBrush = CreateFrozenBrush(155, festPal.AccentR, festPal.AccentG, festPal.AccentB);
            }
            else if (isDark)
            {
                useLightTextShadow = true;
                res.PrimaryTextBrush = CreateFrozenBrush(255, 255, 255, 255);
                res.SecondaryTextBrush = CreateFrozenBrush(238, 236, 236, 246);
                res.HeaderBgBrush = CreateFrozenBrush(38, 255, 255, 255);
                res.HeaderBorderBrush = CreateFrozenBrush(72, 255, 255, 255);
                res.BadgeBgBrush = CreateFrozenBrush(140, 32, 30, 48);
            }
            else
            {
                useLightTextShadow = false;
                byte tr = (byte)(r * 0.16);
                byte tg = (byte)(g * 0.14);
                byte tb = (byte)(b * 0.18);
                res.PrimaryTextBrush = CreateFrozenBrush(255, tr, tg, tb);
                res.SecondaryTextBrush = CreateFrozenBrush(238, (byte)Math.Min(255, tr + 24), (byte)Math.Min(255, tg + 20), (byte)Math.Min(255, tb + 26));
                res.HeaderBgBrush = CreateFrozenBrush(36, 255, 255, 255);
                res.HeaderBorderBrush = CreateFrozenBrush(88, 255, 255, 255);
                res.BadgeBgBrush = CreateFrozenBrush(165, 255, 255, 255);
            }

            if (useLightTextShadow)
            {
                res.ButtonRestBgBrush = isLiquid
                    ? CreateFrozenBrush(smoothMode ? (byte)138 : (byte)96, 30, 34, 52)
                    : CreateFrozenBrush(smoothMode ? (byte)155 : (byte)120, 22, 20, 34);
                res.ButtonRestBorderBrush = isLiquid
                    ? CreateFrozenBrush(215, 240, 250, 255)
                    : CreateFrozenBrush(165, 255, 255, 255);
                // Keep crisp shared shadow in standard mode (or when very transparent even in smooth mode so 0% stays legible)
                res.TextShadowEffect = (smoothMode && pct > 18) ? null : SharedDarkTextShadow;
            }
            else
            {
                res.ButtonRestBgBrush = isLiquid
                    ? CreateFrozenBrush(smoothMode ? (byte)158 : (byte)118, 255, 255, 255)
                    : CreateFrozenBrush(smoothMode ? (byte)165 : (byte)135, 255, 255, 255);
                res.ButtonRestBorderBrush = isLiquid
                    ? CreateFrozenBrush(225, 255, 255, 255)
                    : CreateFrozenBrush(175, 110, 96, 145);
                res.TextShadowEffect = smoothMode ? null : SharedLightTextShadow;
            }

            res.AccentSolidBrush = CreateFrozenBrush(210, r, g, b);
            res.DropOverlayBgBrush = CreateFrozenBrush(160, r, g, b);
            res.TaskbarRgbaHex = string.Format("#{0:X2}{1:X2}{2:X2}{3:X2}", r, g, b, tbAlpha);

            if (_styleCache.Count >= 24)
            {
                _styleCache.Clear();
            }
            _styleCache[cacheKey] = res;
            return res;
        }

        public sealed class TaskbarStyleSpec
        {
            public byte R;
            public byte G;
            public byte B;
            public int OpacityPercent;
            public byte Alpha;
            public bool IsLiquid;
            public string BorderMode;
            public string RgbaHex;
            public string TtbAccent;
            public string TtbColor;
            public double TtbBlurRadius;
            public bool TtbShowLine;
        }

        [DataContract]
        private sealed class WinTaskbarBackup
        {
            [DataMember] public bool HasSystemUsesLightTheme { get; set; }
            [DataMember] public int SystemUsesLightTheme { get; set; }
            [DataMember] public bool HasColorPrevalence { get; set; }
            [DataMember] public int ColorPrevalence { get; set; }
            [DataMember] public bool HasEnableTransparency { get; set; }
            [DataMember] public int EnableTransparency { get; set; }
            [DataMember] public bool HasAccentColorMenu { get; set; }
            [DataMember] public int AccentColorMenu { get; set; }
            [DataMember] public bool HasStartColorMenu { get; set; }
            [DataMember] public int StartColorMenu { get; set; }
            [DataMember] public string AccentPaletteBase64 { get; set; }
            [DataMember] public bool HasDwmAccentColor { get; set; }
            [DataMember] public int DwmAccentColor { get; set; }
            [DataMember] public bool HasDwmColorizationColor { get; set; }
            [DataMember] public int DwmColorizationColor { get; set; }
            [DataMember] public bool HasDwmColorizationAfterglow { get; set; }
            [DataMember] public int DwmColorizationAfterglow { get; set; }
        }

        private static readonly object _tbSyncLock = new object();
        private static long _tbSyncSeq = 0;
        private static int _cachedWinBuild = -1;
        private static long _lastTtbProcCheckTicks = 0;
        private static bool _cachedTtbRunning = false;
        private static ThemeSettings _lastSyncedTheme = null;
        private static TaskbarStyleSpec _activeSwcaSpec = null;
        private static System.Threading.Timer _swcaKeepAliveTimer = null;
        private static bool _swcaApplied = false;
        private static string _lastWin11AccentKey = null;

        private static string TtbBackupPath
        {
            get { return Path.Combine(AppDataStore.DataDir, "taskbar_ttb_backup.json"); }
        }

        private static string WinTaskbarBackupPath
        {
            get { return Path.Combine(AppDataStore.DataDir, "taskbar_win_backup.json"); }
        }

        public static int GetWindowsBuildNumber()
        {
            if (_cachedWinBuild > 0) return _cachedWinBuild;
            try
            {
                using (RegistryKey rk = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", false))
                {
                    if (rk != null)
                    {
                        object v = rk.GetValue("CurrentBuildNumber") ?? rk.GetValue("CurrentBuild");
                        int parsed;
                        if (v != null && int.TryParse(v.ToString(), out parsed) && parsed > 0)
                        {
                            _cachedWinBuild = parsed;
                            return _cachedWinBuild;
                        }
                    }
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
            _cachedWinBuild = Environment.OSVersion.Version.Build;
            return _cachedWinBuild;
        }

        public static bool IsTranslucentTBRunning()
        {
            long now = Environment.TickCount & 0x7FFFFFFF;
            if (_lastTtbProcCheckTicks != 0 && Math.Abs(now - _lastTtbProcCheckTicks) < 1800)
            {
                return _cachedTtbRunning;
            }
            bool running = false;
            try
            {
                Process[] procs = Process.GetProcessesByName("TranslucentTB");
                if (procs != null)
                {
                    running = procs.Length > 0;
                    for (int i = 0; i < procs.Length; i++)
                    {
                        try { procs[i].Dispose(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
                    }
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
            _cachedTtbRunning = running;
            _lastTtbProcCheckTicks = now;
            return running;
        }

        public static List<string> FindAllTranslucentTBSettingsPaths()
        {
            List<string> results = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Action<string> addIfExists = delegate(string p)
            {
                if (string.IsNullOrEmpty(p)) return;
                try
                {
                    if (File.Exists(p) && seen.Add(p)) results.Add(p);
                }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
            };

            try
            {
                string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

                // 1. Canonical Microsoft Store MSIX package path
                addIfExists(Path.Combine(localApp, @"Packages\28017CharlesMilette.TranslucentTB_v826wp6bftszj\RoamingState\settings.json"));

                // 2. Any other Store/MSIX publisher variant
                string pkgRoot = Path.Combine(localApp, "Packages");
                if (Directory.Exists(pkgRoot))
                {
                    try
                    {
                        string[] dirs = Directory.GetDirectories(pkgRoot, "*TranslucentTB*");
                        for (int i = 0; i < dirs.Length; i++)
                        {
                            addIfExists(Path.Combine(dirs[i], @"RoamingState\settings.json"));
                        }
                    }
                    catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
                }

                // 3. Portable / GitHub ZIP next to running TranslucentTB.exe
                try
                {
                    Process[] procs = Process.GetProcessesByName("TranslucentTB");
                    if (procs != null)
                    {
                        for (int i = 0; i < procs.Length; i++)
                        {
                            try
                            {
                                string exePath = procs[i].MainModule.FileName;
                                if (!string.IsNullOrEmpty(exePath))
                                {
                                    string dir = Path.GetDirectoryName(exePath);
                                    if (!string.IsNullOrEmpty(dir) &&
                                        dir.IndexOf(@"\WindowsApps\", StringComparison.OrdinalIgnoreCase) < 0)
                                    {
                                        addIfExists(Path.Combine(dir, "settings.json"));
                                    }
                                }
                            }
                            catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
                            finally
                            {
                                try { procs[i].Dispose(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
                            }
                        }
                    }
                }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }

                // 4. Conventional Roaming/Local config directories
                addIfExists(Path.Combine(appData, @"TranslucentTB\settings.json"));
                addIfExists(Path.Combine(localApp, @"TranslucentTB\settings.json"));
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
            return results;
        }

        public static bool IsTranslucentTBInstalled()
        {
            try
            {
                return FindAllTranslucentTBSettingsPaths().Count > 0;
            }
            catch
            {
                return false;
            }
        }

        public static string GetTaskbarEngineMode()
        {
            if (IsTranslucentTBRunning()) return "ttb";
            if (GetWindowsBuildNumber() < 22621) return "win10_swca";
            return IsTranslucentTBInstalled() ? "win11_ttb_stopped" : "win11_accent";
        }

        public static TaskbarStyleSpec BuildTaskbarSpec(ThemeSettings state)
        {
            ThemeSettings effective = (state != null) ? state : ThemeSettings.CreateDefault();
            ResolvedGlassStyle resolved = Resolve(effective, true);
            int pct = GetEffectiveOpacityPercent(effective);
            bool isLiquid = IsLiquidMaterial(effective);
            string borderMode = effective.BorderMode ?? "normal";
            byte alpha = (byte)Math.Max(0, Math.Min(255, Math.Round(pct * 2.55)));
            return CreateTaskbarSpecCore(resolved.R, resolved.G, resolved.B, pct, alpha, isLiquid, borderMode);
        }

        private static TaskbarStyleSpec CreateTaskbarSpecCore(
            byte r, byte g, byte b, int pct, byte alpha, bool isLiquid, string borderMode)
        {
            TaskbarStyleSpec spec = new TaskbarStyleSpec();
            spec.R = r;
            spec.G = g;
            spec.B = b;
            spec.OpacityPercent = Math.Max(0, Math.Min(100, pct));
            spec.Alpha = alpha;
            spec.IsLiquid = isLiquid;
            spec.BorderMode = borderMode ?? "normal";
            spec.RgbaHex = string.Format("#{0:X2}{1:X2}{2:X2}{3:X2}", r, g, b, alpha);

            if (spec.OpacityPercent <= 2)
            {
                spec.TtbAccent = "clear";
                spec.TtbColor = "#00000000";
                spec.TtbBlurRadius = 0.0;
            }
            else if (spec.OpacityPercent >= 98)
            {
                spec.TtbAccent = "opaque";
                spec.TtbColor = string.Format("#{0:X2}{1:X2}{2:X2}FF", r, g, b);
                spec.TtbBlurRadius = 9.0;
            }
            else if (isLiquid)
            {
                // Smooth Gaussian blur without acrylic noise matches Liquid Glass aesthetic
                spec.TtbAccent = "blur";
                spec.TtbColor = spec.RgbaHex;
                spec.TtbBlurRadius = (spec.OpacityPercent <= 35) ? 9.0 : 12.0;
            }
            else
            {
                // Fluent Acrylic grain + tint matches Frosted Glass aesthetic
                spec.TtbAccent = "acrylic";
                spec.TtbColor = spec.RgbaHex;
                spec.TtbBlurRadius = 18.0;
            }

            bool hideTopLine = (spec.OpacityPercent <= 2)
                || string.Equals(spec.BorderMode, "feather", StringComparison.OrdinalIgnoreCase)
                || IsSidelessBorder(spec.BorderMode);
            spec.TtbShowLine = !hideTopLine;
            return spec;
        }

        private static bool TryParseRgbaHex(string rgbaHex, out byte r, out byte g, out byte b, out byte a)
        {
            r = 184; g = 146; b = 240; a = 69;
            if (string.IsNullOrEmpty(rgbaHex)) return false;
            string s = rgbaHex.Trim();
            if (s.StartsWith("#")) s = s.Substring(1);
            if (s.Length == 6) s = s + "FF";
            if (s.Length != 8) return false;
            uint v;
            if (!uint.TryParse(s, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out v))
            {
                return false;
            }
            r = (byte)((v >> 24) & 0xFF);
            g = (byte)((v >> 16) & 0xFF);
            b = (byte)((v >> 8) & 0xFF);
            a = (byte)(v & 0xFF);
            return true;
        }

        private static int FindMatchingBrace(string s, int openBraceIdx)
        {
            int depth = 0;
            bool inStr = false;
            bool inLineComment = false;
            bool inBlockComment = false;
            for (int i = openBraceIdx; i < s.Length; i++)
            {
                char ch = s[i];
                char next = (i + 1 < s.Length) ? s[i + 1] : '\0';
                if (inLineComment)
                {
                    if (ch == '\n' || ch == '\r') inLineComment = false;
                    continue;
                }
                if (inBlockComment)
                {
                    if (ch == '*' && next == '/') { inBlockComment = false; i++; }
                    continue;
                }
                if (inStr)
                {
                    if (ch == '\\') { i++; continue; }
                    if (ch == '"') inStr = false;
                    continue;
                }
                if (ch == '/' && next == '/') { inLineComment = true; i++; continue; }
                if (ch == '/' && next == '*') { inBlockComment = true; i++; continue; }
                if (ch == '"') { inStr = true; continue; }
                if (ch == '{') depth++;
                else if (ch == '}')
                {
                    depth--;
                    if (depth == 0) return i;
                }
            }
            return -1;
        }

        private static string ReplaceTopLevelJsonProp(string blockBody, string propName, string valuePattern, string replacementValue)
        {
            // Only replace property at direct brace depth == 0 inside blockBody (never touches nested "rules": { ... })
            int depth = 0;
            bool inStr = false;
            bool inLineComment = false;
            bool inBlockComment = false;
            string token = "\"" + propName + "\"";

            for (int i = 0; i < blockBody.Length; i++)
            {
                char ch = blockBody[i];
                char next = (i + 1 < blockBody.Length) ? blockBody[i + 1] : '\0';
                if (inLineComment)
                {
                    if (ch == '\n' || ch == '\r') inLineComment = false;
                    continue;
                }
                if (inBlockComment)
                {
                    if (ch == '*' && next == '/') { inBlockComment = false; i++; }
                    continue;
                }
                if (inStr)
                {
                    if (ch == '\\') { i++; continue; }
                    if (ch == '"') inStr = false;
                    continue;
                }
                if (ch == '/' && next == '/') { inLineComment = true; i++; continue; }
                if (ch == '/' && next == '*') { inBlockComment = true; i++; continue; }
                if (ch == '{' || ch == '[') { depth++; continue; }
                if (ch == '}' || ch == ']') { depth--; continue; }

                if (ch == '"' && depth == 0 &&
                    i + token.Length <= blockBody.Length &&
                    string.Compare(blockBody, i, token, 0, token.Length, StringComparison.Ordinal) == 0)
                {
                    int colon = i + token.Length;
                    while (colon < blockBody.Length && char.IsWhiteSpace(blockBody[colon])) colon++;
                    if (colon < blockBody.Length && blockBody[colon] == ':')
                    {
                        int valStart = colon + 1;
                        while (valStart < blockBody.Length && char.IsWhiteSpace(blockBody[valStart])) valStart++;
                        Match vm = Regex.Match(blockBody.Substring(valStart), "^(?:" + valuePattern + ")");
                        if (vm.Success)
                        {
                            return blockBody.Substring(0, valStart) + replacementValue + blockBody.Substring(valStart + vm.Length);
                        }
                    }
                }
                if (ch == '"') inStr = true;
            }
            return blockBody;
        }

        private static bool IsBlockTopLevelEnabledTrue(string blockBody)
        {
            string probe = ReplaceTopLevelJsonProp(blockBody, "enabled", @"true", "__ENABLED_TRUE__");
            return !string.Equals(probe, blockBody, StringComparison.Ordinal);
        }

        private static string PatchTtbAppearanceBlock(string content, string blockName, TaskbarStyleSpec spec, bool onlyIfEnabled)
        {
            Match m = Regex.Match(content, "\"" + Regex.Escape(blockName) + "\"\\s*:\\s*\\{");
            if (!m.Success) return content;

            int openIdx = m.Index + m.Length - 1;
            int closeIdx = FindMatchingBrace(content, openIdx);
            if (closeIdx <= openIdx) return content;

            string inner = content.Substring(openIdx + 1, closeIdx - openIdx - 1);
            if (onlyIfEnabled && !IsBlockTopLevelEnabledTrue(inner))
            {
                return content;
            }

            string updated = inner;
            updated = ReplaceTopLevelJsonProp(updated, "accent", @"""[a-zA-Z_]+""", "\"" + spec.TtbAccent + "\"");
            updated = ReplaceTopLevelJsonProp(updated, "color", @"""#[0-9A-Fa-f]{3,8}""", "\"" + spec.TtbColor + "\"");
            updated = ReplaceTopLevelJsonProp(updated, "show_line", @"true|false", spec.TtbShowLine ? "true" : "false");
            updated = ReplaceTopLevelJsonProp(
                updated,
                "blur_radius",
                @"[0-9]+(?:\.[0-9]+)?",
                spec.TtbBlurRadius.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture));

            if (string.Equals(updated, inner, StringComparison.Ordinal)) return content;
            return content.Substring(0, openIdx + 1) + updated + content.Substring(closeIdx);
        }

        public static string PatchTranslucentTBJson(string content, TaskbarStyleSpec spec)
        {
            if (string.IsNullOrEmpty(content) || spec == null) return content;
            string updated = content;
            updated = PatchTtbAppearanceBlock(updated, "desktop_appearance", spec, false);
            updated = PatchTtbAppearanceBlock(updated, "visible_window_appearance", spec, true);
            updated = PatchTtbAppearanceBlock(updated, "maximized_window_appearance", spec, true);
            updated = PatchTtbAppearanceBlock(updated, "start_opened_appearance", spec, true);
            updated = PatchTtbAppearanceBlock(updated, "search_opened_appearance", spec, true);
            return updated;
        }

        private static void WriteTranslucentTBFiles(TaskbarStyleSpec spec)
        {
            List<string> paths = FindAllTranslucentTBSettingsPaths();
            if (paths.Count == 0) return;

            for (int i = 0; i < paths.Count; i++)
            {
                string ttbPath = paths[i];
                try
                {
                    string content = File.ReadAllText(ttbPath, Encoding.UTF8);
                    // One-time clean backup of the primary settings.json before GlassDesk modifies it
                    if (i == 0 && !File.Exists(TtbBackupPath))
                    {
                        try
                        {
                            AppDataStore.EnsureDirectory(AppDataStore.DataDir);
                            File.WriteAllText(TtbBackupPath, content, new UTF8Encoding(false));
                        }
                        catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
                    }

                    string updated = PatchTranslucentTBJson(content, spec);
                    if (!string.Equals(updated, content, StringComparison.Ordinal))
                    {
                        for (int attempt = 0; attempt < 3; attempt++)
                        {
                            try
                            {
                                File.WriteAllText(ttbPath, updated, new UTF8Encoding(false));
                                if (i == 0) SaveTaskbarFingerprint("ttb", ComputeStringSha256(updated));
                                break;
                            }
                            catch (IOException)
                            {
                                if (attempt < 2) Thread.Sleep(35);
                            }
                        }
                    }
                }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
            }
        }

        private static byte ClampByte(double v)
        {
            if (v < 0.0) return 0;
            if (v > 255.0) return 255;
            return (byte)Math.Round(v);
        }

        private static void ScaleRgbForContrast(byte r, byte g, byte b, double factor, double maxLuma, out byte or_, out byte og, out byte ob)
        {
            double sr = r * factor;
            double sg = g * factor;
            double sb = b * factor;
            double luma = 0.299 * sr + 0.587 * sg + 0.114 * sb;
            if (maxLuma > 0.0 && luma > maxLuma && luma > 0.01)
            {
                double k = maxLuma / luma;
                sr *= k;
                sg *= k;
                sb *= k;
            }
            or_ = ClampByte(sr);
            og = ClampByte(sg);
            ob = ClampByte(sb);
        }

        private static void LightenRgb(byte r, byte g, byte b, double amt, out byte or_, out byte og, out byte ob)
        {
            or_ = ClampByte(r + (255.0 - r) * amt);
            og = ClampByte(g + (255.0 - g) * amt);
            ob = ClampByte(b + (255.0 - b) * amt);
        }

        public static byte[] BuildWin11AccentPalette(
            byte r, byte g, byte b, int opacityPct, byte[] origPalette,
            out uint accentMenuAbgr, out uint startMenuAbgr, out uint dwmColorArgb)
        {
            byte[] pal = new byte[32];
            if (origPalette != null && origPalette.Length >= 32)
            {
                Buffer.BlockCopy(origPalette, 0, pal, 0, 32);
            }
            else
            {
                pal[28] = 0xF7; pal[29] = 0x63; pal[30] = 0x0C; pal[31] = 0x00;
            }

            // Slight lightness nuance by opacity so low opacity feels airier and high opacity feels deeper
            double t = Math.Max(0.0, Math.Min(1.0, opacityPct / 100.0));
            double d1Factor = 0.88 - t * 0.06;
            double d2Factor = 0.80 - t * 0.10;
            double d3Factor = 0.58 - t * 0.08;

            byte l3r, l3g, l3b, l2r, l2g, l2b, l1r, l1g, l1b;
            byte d1r, d1g, d1b, d2r, d2g, d2b, d3r, d3g, d3b;
            LightenRgb(r, g, b, 0.55, out l3r, out l3g, out l3b);
            LightenRgb(r, g, b, 0.36, out l2r, out l2g, out l2b);
            LightenRgb(r, g, b, 0.18, out l1r, out l1g, out l1b);
            // Keep white taskbar icons & clock crisp even on very pale presets (cream_white / mist_gray)
            ScaleRgbForContrast(r, g, b, d1Factor, 182.0, out d1r, out d1g, out d1b);
            ScaleRgbForContrast(r, g, b, d2Factor, 168.0, out d2r, out d2g, out d2b);
            ScaleRgbForContrast(r, g, b, d3Factor, 130.0, out d3r, out d3g, out d3b);

            pal[0] = l3r; pal[1] = l3g; pal[2] = l3b; pal[3] = 0;
            pal[4] = l2r; pal[5] = l2g; pal[6] = l2b; pal[7] = 0;
            pal[8] = l1r; pal[9] = l1g; pal[10] = l1b; pal[11] = 0;
            pal[12] = r;  pal[13] = g;  pal[14] = b;  pal[15] = 0;
            pal[16] = d1r; pal[17] = d1g; pal[18] = d1b; pal[19] = 0;
            pal[20] = d2r; pal[21] = d2g; pal[22] = d2b; pal[23] = 0;
            pal[24] = d3r; pal[25] = d3g; pal[26] = d3b; pal[27] = 0;

            accentMenuAbgr = 0xFF000000u | ((uint)b << 16) | ((uint)g << 8) | r;
            startMenuAbgr = 0xFF000000u | ((uint)d1b << 16) | ((uint)d1g << 8) | d1r;
            dwmColorArgb = 0xC4000000u | ((uint)r << 16) | ((uint)g << 8) | b;
            return pal;
        }

        private static List<IntPtr> EnumerateTaskbarWindows()
        {
            List<IntPtr> list = new List<IntPtr>();
            IntPtr main = NativeMethods.FindWindow("Shell_TrayWnd", null);
            if (main != IntPtr.Zero) list.Add(main);

            IntPtr sec = IntPtr.Zero;
            for (int guard = 0; guard < 16; guard++)
            {
                sec = NativeMethods.FindWindowEx(IntPtr.Zero, sec, "Shell_SecondaryTrayWnd", null);
                if (sec == IntPtr.Zero) break;
                list.Add(sec);
            }
            return list;
        }

        private static void ApplySwcaToTaskbars(TaskbarStyleSpec spec)
        {
            // Native SetWindowCompositionAttribute targeting ONLY Explorer's Shell_TrayWnd (Win10 / Win11 21H2 < 22621)
            List<IntPtr> hwnds = EnumerateTaskbarWindows();
            if (hwnds.Count == 0) return;

            NativeMethods.AccentPolicy pol = new NativeMethods.AccentPolicy();
            if (spec == null)
            {
                pol.AccentState = NativeMethods.AccentState.ACCENT_DISABLED;
                pol.AccentFlags = 0;
                pol.GradientColor = 0;
            }
            else if (spec.OpacityPercent <= 2)
            {
                pol.AccentState = (NativeMethods.AccentState)2; // transparent taskbar on Win10 / Win11 21H2
                pol.AccentFlags = 2;
                pol.GradientColor = 0x00000000u;
            }
            else if (spec.OpacityPercent >= 98)
            {
                pol.AccentState = NativeMethods.AccentState.ACCENT_ENABLE_GRADIENT;
                pol.AccentFlags = 2;
                pol.GradientColor = 0xFF000000u | ((uint)spec.B << 16) | ((uint)spec.G << 8) | spec.R;
            }
            else
            {
                // Clamp alpha >= 16 so Windows 10 acrylic never falls back to opaque black
                byte a = spec.IsLiquid
                    ? (byte)Math.Max(16, Math.Min(230, (int)spec.Alpha))
                    : (byte)Math.Max(22, Math.Min(246, (int)spec.Alpha));
                pol.AccentState = NativeMethods.AccentState.ACCENT_ENABLE_ACRYLICBLURBEHIND;
                pol.AccentFlags = 2;
                pol.GradientColor = ((uint)a << 24) | ((uint)spec.B << 16) | ((uint)spec.G << 8) | spec.R;
            }

            int size = Marshal.SizeOf(typeof(NativeMethods.AccentPolicy));
            IntPtr ptr = Marshal.AllocHGlobal(size);
            try
            {
                Marshal.StructureToPtr(pol, ptr, false);
                NativeMethods.WindowCompositionAttributeData data = new NativeMethods.WindowCompositionAttributeData();
                data.Attribute = 19;
                data.Data = ptr;
                data.SizeOfData = size;
                for (int i = 0; i < hwnds.Count; i++)
                {
                    try { NativeMethods.SetWindowCompositionAttribute(hwnds[i], ref data); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
                }
            }
            finally
            {
                Marshal.FreeHGlobal(ptr);
            }
        }

        private static void StartSwcaKeepAlive()
        {
            if (_swcaKeepAliveTimer != null) return;
            _swcaKeepAliveTimer = new System.Threading.Timer(delegate
            {
                TaskbarStyleSpec snap = _activeSwcaSpec;
                if (snap == null) return;
                if (IsTranslucentTBRunning()) return;
                try { ApplySwcaToTaskbars(snap); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
            }, null, 450, 450);
        }

        private static void StopSwcaKeepAlive(bool resetTaskbar)
        {
            _activeSwcaSpec = null;
            if (_swcaKeepAliveTimer != null)
            {
                try { _swcaKeepAliveTimer.Dispose(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
                _swcaKeepAliveTimer = null;
            }
            if (resetTaskbar && _swcaApplied)
            {
                _swcaApplied = false;
                try { ApplySwcaToTaskbars(null); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
            }
        }

        private static void BroadcastImmersiveColorChange()
        {
            try
            {
                IntPtr res;
                NativeMethods.SendMessageTimeout(
                    new IntPtr(0xFFFF),
                    0x001A, // WM_SETTINGCHANGE
                    IntPtr.Zero,
                    "ImmersiveColorSet",
                    0x0002, // SMTO_ABORTIFHUNG
                    800,
                    out res);
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
        }

        private static void EnsureWin11RegistryBackup()
        {
            if (File.Exists(WinTaskbarBackupPath)) return;
            try
            {
                WinTaskbarBackup bk = new WinTaskbarBackup();
                using (RegistryKey p = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", false))
                {
                    if (p != null)
                    {
                        object v1 = p.GetValue("SystemUsesLightTheme");
                        if (v1 is int) { bk.HasSystemUsesLightTheme = true; bk.SystemUsesLightTheme = (int)v1; }
                        object v2 = p.GetValue("ColorPrevalence");
                        if (v2 is int) { bk.HasColorPrevalence = true; bk.ColorPrevalence = (int)v2; }
                        object v3 = p.GetValue("EnableTransparency");
                        if (v3 is int) { bk.HasEnableTransparency = true; bk.EnableTransparency = (int)v3; }
                    }
                }
                using (RegistryKey a = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent", false))
                {
                    if (a != null)
                    {
                        object v1 = a.GetValue("AccentColorMenu");
                        if (v1 is int) { bk.HasAccentColorMenu = true; bk.AccentColorMenu = (int)v1; }
                        object v2 = a.GetValue("StartColorMenu");
                        if (v2 is int) { bk.HasStartColorMenu = true; bk.StartColorMenu = (int)v2; }
                        byte[] pal = a.GetValue("AccentPalette") as byte[];
                        if (pal != null && pal.Length > 0) bk.AccentPaletteBase64 = Convert.ToBase64String(pal);
                    }
                }
                using (RegistryKey d = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM", false))
                {
                    if (d != null)
                    {
                        object v1 = d.GetValue("AccentColor");
                        if (v1 is int) { bk.HasDwmAccentColor = true; bk.DwmAccentColor = (int)v1; }
                        object v2 = d.GetValue("ColorizationColor");
                        if (v2 is int) { bk.HasDwmColorizationColor = true; bk.DwmColorizationColor = (int)v2; }
                        object v3 = d.GetValue("ColorizationAfterglow");
                        if (v3 is int) { bk.HasDwmColorizationAfterglow = true; bk.DwmColorizationAfterglow = (int)v3; }
                    }
                }

                AppDataStore.EnsureDirectory(AppDataStore.DataDir);
                string tmp = WinTaskbarBackupPath + ".tmp";
                DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(WinTaskbarBackup));
                using (FileStream fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    ser.WriteObject(fs, bk);
                }
                if (!File.Exists(WinTaskbarBackupPath))
                {
                    File.Move(tmp, WinTaskbarBackupPath);
                }
                else
                {
                    try { File.Delete(tmp); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
        }

        private static void ApplyWin11NativeTaskbarAccent(TaskbarStyleSpec spec)
        {
            if (spec == null) return;
            string key = string.Format("{0},{1},{2},{3}", spec.R, spec.G, spec.B, spec.OpacityPercent / 5);
            if (string.Equals(_lastWin11AccentKey, key, StringComparison.Ordinal) && File.Exists(WinTaskbarBackupPath))
            {
                return;
            }
            try
            {
                EnsureWin11RegistryBackup();
                byte[] origPal = null;
                using (RegistryKey aRead = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent", false))
                {
                    if (aRead != null) origPal = aRead.GetValue("AccentPalette") as byte[];
                }

                uint accentMenuAbgr, startMenuAbgr, dwmColorArgb;
                byte[] nextPal = BuildWin11AccentPalette(
                    spec.R, spec.G, spec.B, spec.OpacityPercent, origPal,
                    out accentMenuAbgr, out startMenuAbgr, out dwmColorArgb);

                // Keep AppsUseLightTheme untouched; only enable translucent tinted accent on taskbar/Start chrome
                using (RegistryKey p = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    if (p != null)
                    {
                        p.SetValue("EnableTransparency", 1, RegistryValueKind.DWord);
                        p.SetValue("SystemUsesLightTheme", 0, RegistryValueKind.DWord);
                        p.SetValue("ColorPrevalence", 1, RegistryValueKind.DWord);
                    }
                }
                using (RegistryKey a = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent"))
                {
                    if (a != null)
                    {
                        a.SetValue("AccentPalette", nextPal, RegistryValueKind.Binary);
                        a.SetValue("AccentColorMenu", unchecked((int)accentMenuAbgr), RegistryValueKind.DWord);
                        a.SetValue("StartColorMenu", unchecked((int)startMenuAbgr), RegistryValueKind.DWord);
                    }
                }
                using (RegistryKey d = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\DWM"))
                {
                    if (d != null)
                    {
                        d.SetValue("AccentColor", unchecked((int)accentMenuAbgr), RegistryValueKind.DWord);
                        d.SetValue("ColorizationColor", unchecked((int)dwmColorArgb), RegistryValueKind.DWord);
                        d.SetValue("ColorizationAfterglow", unchecked((int)dwmColorArgb), RegistryValueKind.DWord);
                    }
                }

                _lastWin11AccentKey = key;
                SaveTaskbarFingerprint("win11", ReadCurrentWin11TaskbarFingerprint());
                BroadcastImmersiveColorChange();
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
        }

        private static bool RestoreWin11RegistryBackup(bool broadcast)
        {
            if (!File.Exists(WinTaskbarBackupPath)) return false;
            try
            {
                WinTaskbarBackup bk = null;
                DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(WinTaskbarBackup));
                using (FileStream fs = new FileStream(WinTaskbarBackupPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    bk = ser.ReadObject(fs) as WinTaskbarBackup;
                }
                if (bk != null)
                {
                    using (RegistryKey p = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", true))
                    {
                        if (p != null)
                        {
                            if (bk.HasSystemUsesLightTheme) p.SetValue("SystemUsesLightTheme", bk.SystemUsesLightTheme, RegistryValueKind.DWord);
                            if (bk.HasColorPrevalence) p.SetValue("ColorPrevalence", bk.ColorPrevalence, RegistryValueKind.DWord);
                            if (bk.HasEnableTransparency) p.SetValue("EnableTransparency", bk.EnableTransparency, RegistryValueKind.DWord);
                        }
                    }
                    using (RegistryKey a = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent", true))
                    {
                        if (a != null)
                        {
                            if (!string.IsNullOrEmpty(bk.AccentPaletteBase64))
                            {
                                a.SetValue("AccentPalette", Convert.FromBase64String(bk.AccentPaletteBase64), RegistryValueKind.Binary);
                            }
                            if (bk.HasAccentColorMenu) a.SetValue("AccentColorMenu", bk.AccentColorMenu, RegistryValueKind.DWord);
                            if (bk.HasStartColorMenu) a.SetValue("StartColorMenu", bk.StartColorMenu, RegistryValueKind.DWord);
                        }
                    }
                    using (RegistryKey d = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM", true))
                    {
                        if (d != null)
                        {
                            if (bk.HasDwmAccentColor) d.SetValue("AccentColor", bk.DwmAccentColor, RegistryValueKind.DWord);
                            if (bk.HasDwmColorizationColor) d.SetValue("ColorizationColor", bk.DwmColorizationColor, RegistryValueKind.DWord);
                            if (bk.HasDwmColorizationAfterglow) d.SetValue("ColorizationAfterglow", bk.DwmColorizationAfterglow, RegistryValueKind.DWord);
                        }
                    }
                }
                try { File.Delete(WinTaskbarBackupPath); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
                _lastWin11AccentKey = null;
                if (broadcast) BroadcastImmersiveColorChange();
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static void ApplyTaskbarSpecInternal(TaskbarStyleSpec spec, bool isDraft)
        {
            if (spec == null) return;
            lock (_tbSyncLock)
            {
                // Tier 1: Always sync discovered TranslucentTB settings.json (accent + color + blur_radius + show_line + active state blocks)
                WriteTranslucentTBFiles(spec);

                if (IsTranslucentTBRunning())
                {
                    StopSwcaKeepAlive(false);
                    if (File.Exists(WinTaskbarBackupPath))
                    {
                        RestoreWin11RegistryBackup(true);
                    }
                    return;
                }

                // Tier 2: Native Win10 / Win11 21H2 (< 22621) live acrylic / liquid glass taskbar via SWCA
                if (GetWindowsBuildNumber() < 22621)
                {
                    _activeSwcaSpec = spec;
                    _swcaApplied = true;
                    ApplySwcaToTaskbars(spec);
                    StartSwcaKeepAlive();
                    return;
                }

                // Tier 3: Native Win11 22H2/23H2/24H2 (>= 22621) translucent acrylic taskbar tint (skip slider draft spam)
                if (!isDraft)
                {
                    ApplyWin11NativeTaskbarAccent(spec);
                }
            }
        }

        public static void SyncTaskbarTheme(ThemeSettings state, bool isDraft)
        {
            try
            {
                ThemeSettings snap = (state != null) ? state.Clone() : ThemeSettings.CreateDefault();
                _lastSyncedTheme = snap;
                TaskbarStyleSpec spec = BuildTaskbarSpec(snap);
                ApplyTaskbarSpecInternal(spec, isDraft);
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
        }

        public static void SyncTaskbarThemeAsync(ThemeSettings state, bool isDraft)
        {
            ThemeSettings snap = (state != null) ? state.Clone() : ThemeSettings.CreateDefault();
            long seq = Interlocked.Increment(ref _tbSyncSeq);
            ThreadPool.QueueUserWorkItem(delegate
            {
                if (Interlocked.Read(ref _tbSyncSeq) != seq) return;
                SyncTaskbarTheme(snap, isDraft);
            });
        }

        public static void SyncTaskbarFromRgbaAsync(string rgbaHex, ThemeSettings baseTheme, bool isDraft)
        {
            ThemeSettings snap = (baseTheme != null) ? baseTheme.Clone() : (_lastSyncedTheme != null ? _lastSyncedTheme.Clone() : ThemeSettings.CreateDefault());
            long seq = Interlocked.Increment(ref _tbSyncSeq);
            ThreadPool.QueueUserWorkItem(delegate
            {
                if (Interlocked.Read(ref _tbSyncSeq) != seq) return;
                byte r, g, b, a;
                if (!TryParseRgbaHex(rgbaHex, out r, out g, out b, out a)) return;
                int pct = (int)Math.Round(a / 2.55);
                TaskbarStyleSpec spec = CreateTaskbarSpecCore(r, g, b, pct, a, IsLiquidMaterial(snap), snap.BorderMode);
                ApplyTaskbarSpecInternal(spec, isDraft);
            });
        }

        public static void SyncTranslucentTB(string rgbaHex)
        {
            byte r, g, b, a;
            if (!TryParseRgbaHex(rgbaHex, out r, out g, out b, out a)) return;
            ThemeSettings snap = (_lastSyncedTheme != null) ? _lastSyncedTheme : ThemeSettings.CreateDefault();
            int pct = (int)Math.Round(a / 2.55);
            TaskbarStyleSpec spec = CreateTaskbarSpecCore(r, g, b, pct, a, IsLiquidMaterial(snap), snap.BorderMode);
            ApplyTaskbarSpecInternal(spec, false);
        }

        public static void RestoreTaskbar(bool restoreTtbBackup, bool broadcast)
        {
            Interlocked.Increment(ref _tbSyncSeq);
            lock (_tbSyncLock)
            {
                StopSwcaKeepAlive(true);
                RestoreWin11RegistryBackup(broadcast);
                if (restoreTtbBackup && File.Exists(TtbBackupPath))
                {
                    try
                    {
                        string orig = File.ReadAllText(TtbBackupPath, Encoding.UTF8);
                        List<string> paths = FindAllTranslucentTBSettingsPaths();
                        if (paths.Count > 0)
                        {
                            File.WriteAllText(paths[0], orig, new UTF8Encoding(false));
                        }
                        File.Delete(TtbBackupPath);
                    }
                    catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
                }
                ClearTaskbarFingerprint();
            }
        }

        private static string TaskbarFingerprintPath
        {
            get { return Path.Combine(AppDataStore.DataDir, "taskbar_applied.sig"); }
        }

        private static string ComputeStringSha256(string s)
        {
            try
            {
                using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
                {
                    byte[] h = sha.ComputeHash(Encoding.UTF8.GetBytes(s ?? ""));
                    StringBuilder sb = new StringBuilder(64);
                    for (int i = 0; i < h.Length; i++) sb.Append(h[i].ToString("X2"));
                    return sb.ToString();
                }
            }
            catch { return ""; }
        }

        private static string ReadCurrentWin11TaskbarFingerprint()
        {
            try
            {
                StringBuilder sb = new StringBuilder();
                using (RegistryKey p = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", false))
                {
                    if (p != null)
                    {
                        sb.Append(p.GetValue("EnableTransparency") ?? "").Append('|');
                        sb.Append(p.GetValue("SystemUsesLightTheme") ?? "").Append('|');
                        sb.Append(p.GetValue("ColorPrevalence") ?? "").Append('|');
                    }
                }
                using (RegistryKey a = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent", false))
                {
                    if (a != null)
                    {
                        byte[] pal = a.GetValue("AccentPalette") as byte[];
                        if (pal != null) sb.Append(BitConverter.ToString(pal));
                        sb.Append('|').Append(a.GetValue("AccentColorMenu") ?? "");
                    }
                }
                return ComputeStringSha256(sb.ToString());
            }
            catch { return ""; }
        }

        private static void SaveTaskbarFingerprint(string mode, string hash)
        {
            if (string.IsNullOrEmpty(hash)) return;
            try
            {
                AppDataStore.EnsureDirectory(AppDataStore.DataDir);
                File.WriteAllText(TaskbarFingerprintPath, mode + "|" + hash, new UTF8Encoding(false));
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
        }

        private static void ClearTaskbarFingerprint()
        {
            try { if (File.Exists(TaskbarFingerprintPath)) File.Delete(TaskbarFingerprintPath); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
        }

        public static bool HasAnyTaskbarBackup()
        {
            return File.Exists(WinTaskbarBackupPath) || File.Exists(TtbBackupPath);
        }

        public static bool DetectTaskbarManualConflict(out string kind)
        {
            kind = "";
            try
            {
                if (!File.Exists(TaskbarFingerprintPath)) return false;
                string raw = File.ReadAllText(TaskbarFingerprintPath, Encoding.UTF8).Trim();
                int sep = raw.IndexOf('|');
                if (sep <= 0 || sep >= raw.Length - 1) return false;
                string mode = raw.Substring(0, sep);
                string expected = raw.Substring(sep + 1);
                if (mode == "win11" && File.Exists(WinTaskbarBackupPath))
                {
                    string actual = ReadCurrentWin11TaskbarFingerprint();
                    if (!string.IsNullOrEmpty(actual) && !string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
                    {
                        kind = "Windows 11 Taskbar";
                        return true;
                    }
                }
                else if (mode == "ttb" && File.Exists(TtbBackupPath))
                {
                    List<string> paths = FindAllTranslucentTBSettingsPaths();
                    if (paths.Count > 0 && File.Exists(paths[0]))
                    {
                        string cur = ComputeStringSha256(File.ReadAllText(paths[0], Encoding.UTF8));
                        if (!string.IsNullOrEmpty(cur) && !string.Equals(cur, expected, StringComparison.OrdinalIgnoreCase))
                        {
                            kind = "TranslucentTB";
                            return true;
                        }
                    }
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
            return false;
        }

        public static void DiscardTaskbarBackupsKeepingCurrent()
        {
            try { if (File.Exists(WinTaskbarBackupPath)) File.Delete(WinTaskbarBackupPath); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
            try { if (File.Exists(TtbBackupPath)) File.Delete(TtbBackupPath); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
            ClearTaskbarFingerprint();
        }

        public static void RestoreTaskbarAsync(bool restoreTtbBackup)
        {
            ThreadPool.QueueUserWorkItem(delegate { RestoreTaskbar(restoreTtbBackup, true); });
        }

        public static void LaunchTranslucentTBDownload()
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "ms-windows-store://pdp/?productid=9PF4KZ2VN4W9",
                    UseShellExecute = true
                });
            }
            catch
            {
                try
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = "https://github.com/TranslucentTB/TranslucentTB/releases/latest",
                        UseShellExecute = true
                    });
                }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
            }
        }

        public static void PopulateWpfThemeMenus(
            MenuItem colorMenu,
            MenuItem frostMenu,
            ThemeSettings activeTheme,
            bool syncAll,
            bool syncTaskbar,
            Action<ThemeSettings, bool, bool> onApply,
            Action onOpenCustomPicker,
            Action onOpenCustomOpacitySlider)
        {
            colorMenu.Items.Clear();
            frostMenu.Items.Clear();

            for (int i = 0; i < Presets.Length; i++)
            {
                ColorPresetDef preset = Presets[i];
                MenuItem mi = new MenuItem();
                mi.Header = L.T("preset_" + preset.Key);
                mi.IsCheckable = true;
                mi.IsChecked = string.Equals(activeTheme.ColorPreset, preset.Key, StringComparison.OrdinalIgnoreCase);
                mi.Icon = CreateSwatchIcon(preset.R, preset.G, preset.B);
                mi.Click += delegate
                {
                    ThemeSettings next = activeTheme.Clone();
                    next.ColorPreset = preset.Key;
                    onApply(next, syncAll, syncTaskbar);
                };
                colorMenu.Items.Add(mi);
            }

            colorMenu.Items.Add(new Separator());

            byte cr, cg, cb;
            TryParseHexRgb(activeTheme.CustomHex, out cr, out cg, out cb);
            MenuItem customMi = new MenuItem();
            customMi.Header = L.T("custom_color");
            customMi.IsCheckable = true;
            customMi.IsChecked = string.Equals(activeTheme.ColorPreset, "custom", StringComparison.OrdinalIgnoreCase);
            customMi.Icon = CreateSwatchIcon(cr, cg, cb);
            customMi.Click += delegate
            {
                if (onOpenCustomPicker != null)
                {
                    onOpenCustomPicker();
                    return;
                }
            };
            colorMenu.Items.Add(customMi);

            colorMenu.Items.Add(new Separator());

            MenuItem syncAllMi = new MenuItem();
            syncAllMi.Header = L.T("sync_all");
            syncAllMi.IsCheckable = true;
            syncAllMi.IsChecked = syncAll;
            syncAllMi.Click += delegate { onApply(activeTheme.Clone(), !syncAll, syncTaskbar); };
            colorMenu.Items.Add(syncAllMi);

            MenuItem syncTbMi = new MenuItem();
            syncTbMi.Header = L.T("sync_taskbar");
            syncTbMi.IsCheckable = true;
            syncTbMi.IsChecked = syncTaskbar;
            syncTbMi.Click += delegate { onApply(activeTheme.Clone(), syncAll, !syncTaskbar); };
            colorMenu.Items.Add(syncTbMi);

            AddFrostOption(frostMenu, L.T("frost_ice"), "ice", activeTheme, syncAll, syncTaskbar, onApply);
            AddFrostOption(frostMenu, L.T("frost_clear"), "clear", activeTheme, syncAll, syncTaskbar, onApply);
            AddFrostOption(frostMenu, L.T("frost_soft"), "soft", activeTheme, syncAll, syncTaskbar, onApply);
            AddFrostOption(frostMenu, L.T("frost_rich"), "rich", activeTheme, syncAll, syncTaskbar, onApply);
            AddFrostOption(frostMenu, L.T("frost_none"), "none", activeTheme, syncAll, syncTaskbar, onApply);
            if (onOpenCustomOpacitySlider != null)
            {
                frostMenu.Items.Add(new Separator());
                int curPct = GetEffectiveOpacityPercent(activeTheme);
                MenuItem custOpMi = new MenuItem
                {
                    Header = L.F("frost_custom_slider", curPct),
                    IsCheckable = true,
                    IsChecked = string.Equals(activeTheme.FrostLevel, "custom", StringComparison.OrdinalIgnoreCase)
                };
                custOpMi.Click += delegate { onOpenCustomOpacitySlider(); };
                frostMenu.Items.Add(custOpMi);
            }
        }

        public static void PopulateWpfBorderMenu(
            MenuItem borderMenu,
            ThemeSettings activeTheme,
            bool syncAll,
            bool syncTaskbar,
            Action<ThemeSettings, bool, bool> onApply,
            Action onOpenCustomBorderPicker,
            Action onOpenCustomFeatherSlider)
        {
            borderMenu.Items.Clear();
            string curMode = activeTheme.BorderMode ?? "normal";

            MenuItem normalMi = new MenuItem
            {
                Header = L.T("border_normal"),
                IsCheckable = true,
                IsChecked = string.Equals(curMode, "normal", StringComparison.OrdinalIgnoreCase)
            };
            normalMi.Click += delegate
            {
                ThemeSettings next = activeTheme.Clone();
                next.BorderMode = "normal";
                onApply(next, syncAll, syncTaskbar);
            };
            borderMenu.Items.Add(normalMi);

            byte bcr, bcg, bcb;
            if (!TryParseHexRgb(activeTheme.BorderCustomHex, out bcr, out bcg, out bcb))
            {
                bcr = 255; bcg = 255; bcb = 255;
            }
            MenuItem customBorderMi = new MenuItem
            {
                Header = L.T("border_custom"),
                IsCheckable = true,
                IsChecked = string.Equals(curMode, "custom", StringComparison.OrdinalIgnoreCase),
                Icon = CreateSwatchIcon(bcr, bcg, bcb)
            };
            customBorderMi.Click += delegate
            {
                if (onOpenCustomBorderPicker != null) onOpenCustomBorderPicker();
            };
            borderMenu.Items.Add(customBorderMi);

            MenuItem featherMi = new MenuItem
            {
                Header = L.T("border_feather"),
                IsCheckable = true,
                IsChecked = string.Equals(curMode, "feather", StringComparison.OrdinalIgnoreCase)
            };
            featherMi.Click += delegate
            {
                ThemeSettings next = activeTheme.Clone();
                next.BorderMode = "feather";
                onApply(next, syncAll, syncTaskbar);
            };
            borderMenu.Items.Add(featherMi);

            MenuItem sidelessMi = new MenuItem
            {
                Header = L.T("border_sideless"),
                IsCheckable = true,
                IsChecked = IsSidelessBorder(curMode)
            };
            sidelessMi.Click += delegate
            {
                ThemeSettings next = activeTheme.Clone();
                next.BorderMode = "sideless";
                onApply(next, syncAll, syncTaskbar);
            };
            borderMenu.Items.Add(sidelessMi);

            MenuItem laceSub = new MenuItem { Header = L.T("border_lace_menu") };
            bool isLaceActive = IsLaceBorder(curMode);
            string curLace = NormalizeLaceStyle(activeTheme.BorderLaceStyle);
            for (int li = 0; li < AllLaceStyleKeys.Length; li++)
            {
                string lk = AllLaceStyleKeys[li];
                MenuItem lmi = new MenuItem
                {
                    Header = L.T("lace_" + lk),
                    IsCheckable = true,
                    IsChecked = isLaceActive && string.Equals(curLace, lk, StringComparison.OrdinalIgnoreCase)
                };
                lmi.Click += delegate
                {
                    ThemeSettings next = activeTheme.Clone();
                    next.BorderMode = "lace";
                    next.BorderLaceStyle = lk;
                    onApply(next, syncAll, syncTaskbar);
                };
                laceSub.Items.Add(lmi);
            }
            if (onOpenCustomBorderPicker != null)
            {
                laceSub.Items.Add(new Separator());
                MenuItem laceColMi = new MenuItem
                {
                    Header = L.T("border_lace_color"),
                    Icon = CreateSwatchIcon(bcr, bcg, bcb)
                };
                laceColMi.Click += delegate
                {
                    if (!IsLaceBorder(activeTheme.BorderMode))
                    {
                        ThemeSettings next = activeTheme.Clone();
                        next.BorderMode = "lace";
                        onApply(next, syncAll, syncTaskbar);
                    }
                    onOpenCustomBorderPicker();
                };
                laceSub.Items.Add(laceColMi);

                MenuItem laceAutoMi = new MenuItem { Header = L.T("border_lace_auto_color") };
                laceAutoMi.Click += delegate
                {
                    ThemeSettings next = activeTheme.Clone();
                    next.BorderMode = "lace";
                    next.BorderCustomHex = "#FFFFFF";
                    onApply(next, syncAll, syncTaskbar);
                };
                laceSub.Items.Add(laceAutoMi);
            }
            borderMenu.Items.Add(laceSub);

            borderMenu.Items.Add(new Separator());

            MenuItem blendSub = new MenuItem { Header = L.T("border_blend_menu") };
            AddFeatherBlendOption(blendSub, L.T("blend_30"), 30, activeTheme, syncAll, syncTaskbar, onApply);
            AddFeatherBlendOption(blendSub, L.T("blend_55"), 55, activeTheme, syncAll, syncTaskbar, onApply);
            AddFeatherBlendOption(blendSub, L.T("blend_80"), 80, activeTheme, syncAll, syncTaskbar, onApply);
            AddFeatherBlendOption(blendSub, L.T("blend_100"), 100, activeTheme, syncAll, syncTaskbar, onApply);
            if (onOpenCustomFeatherSlider != null)
            {
                blendSub.Items.Add(new Separator());
                MenuItem sliderMi = new MenuItem
                {
                    Header = L.F("blend_custom_slider", Math.Max(0, Math.Min(100, activeTheme.FeatherBlend))),
                    IsCheckable = true,
                    IsChecked = string.Equals(curMode, "feather", StringComparison.OrdinalIgnoreCase) || IsSidelessBorder(curMode)
                };
                sliderMi.Click += delegate { onOpenCustomFeatherSlider(); };
                blendSub.Items.Add(sliderMi);
            }
            borderMenu.Items.Add(blendSub);
        }

        public static void PopulateWpfMaterialMenu(
            MenuItem materialMenu,
            ThemeSettings activeTheme,
            bool syncAll,
            bool syncTaskbar,
            Action<ThemeSettings, bool, bool> onApply)
        {
            materialMenu.Items.Clear();
            bool isLiquid = IsLiquidMaterial(activeTheme);

            MenuItem frostedMi = new MenuItem
            {
                Header = L.T("mat_frosted"),
                IsCheckable = true,
                IsChecked = !isLiquid
            };
            frostedMi.Click += delegate
            {
                ThemeSettings next = activeTheme.Clone();
                next.GlassMaterial = "frosted";
                onApply(next, syncAll, syncTaskbar);
            };
            materialMenu.Items.Add(frostedMi);

            MenuItem liquidMi = new MenuItem
            {
                Header = L.T("mat_liquid"),
                IsCheckable = true,
                IsChecked = isLiquid
            };
            liquidMi.Click += delegate
            {
                ThemeSettings next = activeTheme.Clone();
                next.GlassMaterial = "liquid";
                onApply(next, syncAll, syncTaskbar);
            };
            materialMenu.Items.Add(liquidMi);
        }

        public static void PopulateWpfLanguageMenu(MenuItem langMenu, Action<string> onSelectLang)
        {
            langMenu.Items.Clear();
            for (int i = 0; i < L.Languages.Length; i++)
            {
                LanguageDef lang = L.Languages[i];
                MenuItem mi = new MenuItem
                {
                    Header = lang.NativeName,
                    IsCheckable = true,
                    IsChecked = string.Equals(L.CurrentLanguage, lang.Code, StringComparison.OrdinalIgnoreCase)
                };
                mi.Click += delegate
                {
                    if (onSelectLang != null) onSelectLang(lang.Code);
                };
                langMenu.Items.Add(mi);
            }
        }

        private static void AddFeatherBlendOption(
            MenuItem parent,
            string label,
            int blend,
            ThemeSettings activeTheme,
            bool syncAll,
            bool syncTaskbar,
            Action<ThemeSettings, bool, bool> onApply)
        {
            bool isFeatherOrSideless = string.Equals(activeTheme.BorderMode, "feather", StringComparison.OrdinalIgnoreCase) || IsSidelessBorder(activeTheme.BorderMode);
            MenuItem mi = new MenuItem
            {
                Header = label,
                IsCheckable = true,
                IsChecked = isFeatherOrSideless && activeTheme.FeatherBlend == blend
            };
            mi.Click += delegate
            {
                ThemeSettings next = activeTheme.Clone();
                if (!IsSidelessBorder(next.BorderMode)) next.BorderMode = "feather";
                next.FeatherBlend = blend;
                onApply(next, syncAll, syncTaskbar);
            };
            parent.Items.Add(mi);
        }

        private static void AddFrostOption(
            MenuItem parent,
            string label,
            string key,
            ThemeSettings activeTheme,
            bool syncAll,
            bool syncTaskbar,
            Action<ThemeSettings, bool, bool> onApply)
        {
            MenuItem mi = new MenuItem();
            mi.Header = label;
            mi.IsCheckable = true;
            mi.IsChecked = string.Equals(activeTheme.FrostLevel, key, StringComparison.OrdinalIgnoreCase);
            mi.Click += delegate
            {
                ThemeSettings next = activeTheme.Clone();
                next.FrostLevel = key;
                onApply(next, syncAll, syncTaskbar);
            };
            parent.Items.Add(mi);
        }

        private static ImageBrush _cachedNoiseBrush;

        public static ImageBrush GetFrostedNoiseBrush()
        {
            if (_cachedNoiseBrush != null) return _cachedNoiseBrush;
            try
            {
                int w = 64, h = 64;
                byte[] pixels = new byte[w * h * 4];
                Random rng = new Random(20261206);
                for (int i = 0; i < w * h; i++)
                {
                    byte lum = (byte)rng.Next(215, 256);
                    byte alpha = (byte)rng.Next(4, 15);
                    double p = alpha / 255.0;
                    int idx = i * 4;
                    pixels[idx] = (byte)(lum * p);
                    pixels[idx + 1] = (byte)(lum * p);
                    pixels[idx + 2] = (byte)(lum * p);
                    pixels[idx + 3] = alpha;
                }
                BitmapSource bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, pixels, w * 4);
                bmp.Freeze();
                ImageBrush ib = new ImageBrush(bmp);
                ib.TileMode = TileMode.Tile;
                ib.Viewport = new Rect(0, 0, 64, 64);
                ib.ViewportUnits = BrushMappingMode.Absolute;
                ib.Freeze();
                _cachedNoiseBrush = ib;
                return ib;
            }
            catch
            {
                return null;
            }
        }

        public static MediaBrush BuildFeatheredGlassBrush(
            double widthDip,
            double heightDip,
            double cornerRadiusDip,
            byte r,
            byte g,
            byte b,
            int opacityPercent,
            int featherBlend)
        {
            return BuildFeatheredGlassBrush(widthDip, heightDip, cornerRadiusDip, r, g, b, opacityPercent, featherBlend, false);
        }

        public static MediaBrush BuildFeatheredGlassBrush(
            double widthDip,
            double heightDip,
            double cornerRadiusDip,
            byte r,
            byte g,
            byte b,
            int opacityPercent,
            int featherBlend,
            bool fastDraft)
        {
            int pct = Math.Max(0, Math.Min(100, opacityPercent));
            if (pct <= 0)
            {
                return HitTestTransparentBrush;
            }

            double wDip = Math.Max(40.0, widthDip);
            double hDip = Math.Max(40.0, heightDip);
            int clampedBlend = Math.Max(0, Math.Min(100, featherBlend));
            double resScale = (fastDraft || RenderPerformance.SmoothMode) ? 0.28 : 0.45;
            int bw = Math.Max(28, (int)Math.Round(wDip * resScale));
            int bh = Math.Max(20, (int)Math.Round(hDip * resScale));
            int rKey = (int)Math.Round(cornerRadiusDip * 2.0);

            string cacheKey = string.Concat(
                bw.ToString(), "x", bh.ToString(), "|", rKey.ToString(), "|",
                r.ToString(), ",", g.ToString(), ",", b.ToString(), "|",
                pct.ToString(), "|", clampedBlend.ToString());

            MediaBrush cached;
            if (_featherBrushCache.TryGetValue(cacheKey, out cached))
            {
                return cached;
            }

            // Smooth continuous core opacity spanning 1%..100%
            double maxAlpha = Math.Min(255.0, Math.Round(pct * 2.65));
            double minDim = Math.Min(wDip, hDip);

            // Smooth continuous feather blend spanning 0%..100% proportionally to component size!
            double bFrac = clampedBlend / 100.0;
            double halfMin = minDim * 0.5;
            double featherDip = (clampedBlend <= 0) ? 1.5 : Math.Max(2.0, halfMin * (0.08 + 0.92 * bFrac));
            double falloffPow = 1.0 + 0.56 * bFrac;
            double peakScale = (bFrac > 0.78) ? (1.0 - 0.10 * ((bFrac - 0.78) / 0.22)) : 1.0;
            maxAlpha *= peakScale;

            // Precompute 256-entry smoothstep^falloffPow LUT (~10x faster than per-pixel Math.Pow!)
            double[] alphaLut = new double[257];
            for (int i = 0; i <= 256; i++)
            {
                double tt = i / 256.0;
                double sm = tt * tt * (3.0 - 2.0 * tt);
                alphaLut[i] = Math.Pow(sm, falloffPow);
            }

            double scaleX = bw / wDip;
            double scaleY = bh / hDip;
            double scaleAvg = (scaleX + scaleY) * 0.5;

            double halfW = bw * 0.5;
            double halfH = bh * 0.5;
            double radPx = Math.Max(0.0, Math.Min(Math.Min(halfW, halfH), cornerRadiusDip * scaleAvg));
            double featherPx = Math.Max(2.0, featherDip * scaleAvg);
            double invFeatherPx = 1.0 / featherPx;
            double bx = Math.Max(0.0, halfW - radPx);
            double by = Math.Max(0.0, halfH - radPx);
            bool addGrain = !fastDraft && RenderPerformance.AllowGrainAndRefraction;

            byte[] pixels = new byte[bw * bh * 4];
            int stride = bw * 4;
            for (int y = 0; y < bh; y++)
            {
                double py = Math.Abs((y + 0.5) - halfH);
                double dy = py - by;
                double topFactor = 1.0 - (double)y / bh;
                double vGrad = 1.0 + 0.10 * topFactor; // gentle top glass highlight
                double cr = Math.Min(255.0, r * vGrad + 8.0 * topFactor);
                double cg = Math.Min(255.0, g * vGrad + 8.0 * topFactor);
                double cb = Math.Min(255.0, b * vGrad + 8.0 * topFactor);
                double qy = (dy > 0.0) ? dy : 0.0;
                double qySq = qy * qy;

                int rowBase = y * stride;
                for (int x = 0; x < bw; x++)
                {
                    double px = Math.Abs((x + 0.5) - halfW);
                    double dx = px - bx;

                    double sdf;
                    if (dx > 0.0 && qy > 0.0)
                    {
                        sdf = Math.Sqrt(dx * dx + qySq) - radPx;
                    }
                    else
                    {
                        sdf = (dx > dy ? dx : dy) - radPx;
                    }

                    // Inset by 0.75px so the very outermost pixel ring is strictly 0% alpha (zero seam)
                    double distInside = -sdf - 0.75;
                    if (distInside <= 0.0) continue;

                    double alphaFactor;
                    if (distInside >= featherPx)
                    {
                        alphaFactor = 1.0;
                    }
                    else
                    {
                        int lutIdx = (int)(distInside * invFeatherPx * 256.0);
                        if (lutIdx < 0) lutIdx = 0;
                        else if (lutIdx > 256) lutIdx = 256;
                        alphaFactor = alphaLut[lutIdx];
                    }

                    double grain = 0.0;
                    if (addGrain)
                    {
                        int hash = ((x * 73856093) ^ (y * 19349663)) & 255;
                        grain = ((hash * (1.0 / 255.0)) - 0.5) * 10.0 * alphaFactor;
                    }

                    double aOut = maxAlpha * alphaFactor;
                    double premul = aOut * (1.0 / 255.0);

                    int bv = (int)((cb + grain) * premul + 0.5);
                    int gv = (int)((cg + grain) * premul + 0.5);
                    int rv = (int)((cr + grain) * premul + 0.5);
                    int av = (int)(aOut + 0.5);

                    int idx = rowBase + x * 4;
                    pixels[idx]     = (byte)(bv < 0 ? 0 : (bv > 255 ? 255 : bv));
                    pixels[idx + 1] = (byte)(gv < 0 ? 0 : (gv > 255 ? 255 : gv));
                    pixels[idx + 2] = (byte)(rv < 0 ? 0 : (rv > 255 ? 255 : rv));
                    pixels[idx + 3] = (byte)(av < 0 ? 0 : (av > 255 ? 255 : av));
                }
            }

            BitmapSource bmp = BitmapSource.Create(bw, bh, 96, 96, PixelFormats.Pbgra32, null, pixels, stride);
            bmp.Freeze();
            ImageBrush brush = new ImageBrush(bmp);
            brush.Stretch = Stretch.Fill;
            brush.Freeze();

            if (!fastDraft)
            {
                if (_featherBrushCache.Count >= 24 && _featherCacheOrder.Count > 0)
                {
                    string oldest = _featherCacheOrder.Dequeue();
                    _featherBrushCache.Remove(oldest);
                }
                _featherBrushCache[cacheKey] = brush;
                _featherCacheOrder.Enqueue(cacheKey);
            }
            return brush;
        }

        public static MediaBrush BuildCustomRadiusGlassBackground(byte r, byte g, byte b, int opacityPercent, string borderMode, int featherBlend)
        {
            int pct = Math.Max(0, Math.Min(100, opacityPercent));
            if (pct <= 0)
            {
                return HitTestTransparentBrush;
            }

            byte baseAlpha = (byte)Math.Max(1, Math.Min(255, Math.Round(pct * 2.55)));

            byte hiR = (byte)Math.Min(255, r + 34);
            byte hiG = (byte)Math.Min(255, g + 34);
            byte hiB = (byte)Math.Min(255, b + 34);

            bool isFeather = string.Equals(borderMode, "feather", StringComparison.OrdinalIgnoreCase);
            if (isFeather)
            {
                double edgeScale = (featherBlend == 30) ? 0.55 : ((featherBlend == 55) ? 0.25 : ((featherBlend == 80) ? 0.08 : 0.0));
                byte centerA = (byte)Math.Min(205, Math.Round(baseAlpha * 1.12));
                byte edgeA = (byte)Math.Round(baseAlpha * edgeScale);
                RadialGradientBrush rad = new RadialGradientBrush
                {
                    Center = new MediaPoint(0.5, 0.5),
                    GradientOrigin = new MediaPoint(0.5, 0.45),
                    RadiusX = 0.58,
                    RadiusY = 0.64
                };
                rad.GradientStops.Add(new GradientStop(MediaColor.FromArgb(centerA, hiR, hiG, hiB), 0.0));
                rad.GradientStops.Add(new GradientStop(MediaColor.FromArgb((byte)Math.Round((centerA + edgeA) * 0.55), r, g, b), 0.66));
                rad.GradientStops.Add(new GradientStop(MediaColor.FromArgb(edgeA, r, g, b), 1.0));
                rad.Freeze();
                return rad;
            }

            LinearGradientBrush grad = new LinearGradientBrush
            {
                StartPoint = new MediaPoint(0, 0),
                EndPoint = new MediaPoint(0, 1)
            };
            grad.GradientStops.Add(new GradientStop(MediaColor.FromArgb((byte)Math.Min(230, baseAlpha + 20), hiR, hiG, hiB), 0.0));
            grad.GradientStops.Add(new GradientStop(MediaColor.FromArgb(baseAlpha, r, g, b), 0.55));
            grad.GradientStops.Add(new GradientStop(MediaColor.FromArgb((byte)Math.Min(230, baseAlpha + 10), (byte)(r * 0.92), (byte)(g * 0.92), (byte)(b * 0.95)), 1.0));
            grad.Freeze();
            return grad;
        }

        /// <summary>
        /// Renders a frosted-glass open horizontal ribbon ("sideless" border mode):
        /// two crisp parallel top &amp; bottom glass rims with ZERO left/right vertical walls,
        /// smoothly fading out into the wallpaper at both horizontal ends.
        /// </summary>
        public static MediaBrush BuildSidelessFrostedBrush(
            double widthDip,
            double heightDip,
            byte r,
            byte g,
            byte b,
            int opacityPercent,
            int featherBlend,
            bool isDark,
            bool fastDraft)
        {
            int pct = Math.Max(0, Math.Min(100, opacityPercent));
            if (pct <= 0) return HitTestTransparentBrush;

            double wDip = Math.Max(40.0, widthDip);
            double hDip = Math.Max(24.0, heightDip);
            int clampedBlend = Math.Max(0, Math.Min(100, featherBlend));
            double resScale = (fastDraft || RenderPerformance.SmoothMode) ? 0.34 : 0.70;
            int bw = Math.Max(36, Math.Min(1100, (int)Math.Round(wDip * resScale)));
            int bh = Math.Max(24, Math.Min(680, (int)Math.Round(hDip * resScale)));

            string cacheKey = string.Concat(
                "SF|", bw.ToString(), "x", bh.ToString(), "|",
                r.ToString(), ",", g.ToString(), ",", b.ToString(), "|",
                pct.ToString(), "|", clampedBlend.ToString(), "|", isDark ? "1" : "0");

            MediaBrush cached;
            if (_featherBrushCache.TryGetValue(cacheKey, out cached)) return cached;

            double opFrac = pct / 100.0;
            double baseAlpha = Math.Min(235.0, Math.Round(pct * 2.48));
            double fadeDip = Math.Max(14.0, wDip * GetSidelessFadeFraction(clampedBlend));
            double scaleX = bw / wDip;
            double scaleY = bh / hDip;
            double fadePx = Math.Max(4.0, fadeDip * scaleX);
            double invFadePx = 1.0 / fadePx;
            double rimTopPx = Math.Max(2.35, 2.55 * scaleY);
            double rimBotPx = Math.Max(2.15, 2.30 * scaleY);
            double padY = 1.0; // strict 0-alpha top/bottom outermost pixel ring for silky AA
            bool addGrain = !fastDraft && RenderPerformance.AllowGrainAndRefraction;

            // Precompute horizontal smoothstep fade LUT (x=0 and x=bw-1 strictly 0 alpha!)
            double[] xFade = new double[bw];
            for (int x = 0; x < bw; x++)
            {
                double distEdge = Math.Min(x + 0.5, bw - (x + 0.5)) - 1.0;
                if (distEdge <= 0.0) { xFade[x] = 0.0; continue; }
                if (distEdge >= fadePx) { xFade[x] = 1.0; continue; }
                double t = distEdge * invFadePx;
                double sm = t * t * (3.0 - 2.0 * t);
                xFade[x] = sm * Math.Pow(sm, 0.25);
            }

            double hiR = Math.Min(255.0, r + 30.0);
            double hiG = Math.Min(255.0, g + 30.0);
            double hiB = Math.Min(255.0, b + 32.0);
            double rimBaseA = isDark ? (95.0 + opFrac * 110.0) : (120.0 + opFrac * 115.0);

            byte[] pixels = new byte[bw * bh * 4];
            int stride = bw * 4;
            for (int y = 0; y < bh; y++)
            {
                double yc = y + 0.5;
                double dTop = yc - padY;
                double dBot = (bh - padY) - yc;
                if (dTop <= 0.0 || dBot <= 0.0) continue;

                double vAA = 1.0;
                if (dTop < 1.0) vAA = dTop;
                else if (dBot < 1.0) vAA = dBot;

                double yFrac = dTop / Math.Max(1.0, bh - padY * 2.0);
                double cr = hiR * (1.0 - yFrac * 0.85) + r * (yFrac * 0.85);
                double cg = hiG * (1.0 - yFrac * 0.85) + g * (yFrac * 0.85);
                double cb = hiB * (1.0 - yFrac * 0.85) + b * (yFrac * 0.85);
                double rowAlpha = baseAlpha * (1.06 - 0.10 * yFrac);

                // Crisp parallel top & bottom glass edge hairlines (zero vertical side borders!)
                double rimMix = 0.0;
                double rimAlphaBoost = 0.0;
                if (dTop < rimTopPx)
                {
                    double rt = 1.0 - (dTop / rimTopPx);
                    rimMix = Math.Sqrt(rt) * 0.84;
                    rimAlphaBoost = rimBaseA * Math.Sqrt(rt);
                }
                else if (dBot < rimBotPx)
                {
                    double rb = 1.0 - (dBot / rimBotPx);
                    rimMix = Math.Sqrt(rb) * 0.68;
                    rimAlphaBoost = rimBaseA * 0.82 * Math.Sqrt(rb);
                }
                // Subtle soft inner reflection band just below top line
                else if (dTop < rimTopPx * 6.0)
                {
                    double gt = 1.0 - ((dTop - rimTopPx) / (rimTopPx * 5.0));
                    rimMix = gt * gt * 0.16;
                }

                double rr = cr * (1.0 - rimMix) + 255.0 * rimMix;
                double gg = cg * (1.0 - rimMix) + 255.0 * rimMix;
                double bb = cb * (1.0 - rimMix) + 255.0 * rimMix;
                double ra = Math.Min(250.0, rowAlpha + rimAlphaBoost) * vAA;

                int rowBase = y * stride;
                for (int x = 0; x < bw; x++)
                {
                    double xf = xFade[x];
                    if (xf <= 0.0) continue;

                    double grain = 0.0;
                    if (addGrain && rimMix < 0.25)
                    {
                        int hash = ((x * 73856093) ^ (y * 19349663)) & 255;
                        grain = ((hash * (1.0 / 255.0)) - 0.5) * 9.0 * xf;
                    }

                    double aOut = ra * xf;
                    double premul = aOut * (1.0 / 255.0);
                    int bv = (int)((bb + grain) * premul + 0.5);
                    int gv = (int)((gg + grain) * premul + 0.5);
                    int rv = (int)((rr + grain) * premul + 0.5);
                    int av = (int)(aOut + 0.5);

                    int idx = rowBase + x * 4;
                    pixels[idx]     = (byte)(bv < 0 ? 0 : (bv > 255 ? 255 : bv));
                    pixels[idx + 1] = (byte)(gv < 0 ? 0 : (gv > 255 ? 255 : gv));
                    pixels[idx + 2] = (byte)(rv < 0 ? 0 : (rv > 255 ? 255 : rv));
                    pixels[idx + 3] = (byte)(av < 0 ? 0 : (av > 255 ? 255 : av));
                }
            }

            BitmapSource bmp = BitmapSource.Create(bw, bh, 96, 96, PixelFormats.Pbgra32, null, pixels, stride);
            bmp.Freeze();
            ImageBrush brush = new ImageBrush(bmp);
            brush.Stretch = Stretch.Fill;
            brush.Freeze();

            if (!fastDraft)
            {
                if (_featherBrushCache.Count >= 24 && _featherCacheOrder.Count > 0)
                {
                    _featherBrushCache.Remove(_featherCacheOrder.Dequeue());
                }
                _featherBrushCache[cacheKey] = brush;
                _featherCacheOrder.Enqueue(cacheKey);
            }
            return brush;
        }

        /// <summary>
        /// Synthesizes Apple macOS Tahoe / iOS 26 style "Liquid Glass" (high-clarity crystal lens,
        /// Fresnel edge brightening, curved top convex meniscus highlight, inner depth shadow,
        /// and restrained cyan/violet/white prismatic micro-bevel dispersion) in exact DIP space
        /// with a strict 0-alpha outer pixel ring (zero rectangular corner ghosting!).
        /// Supports normal, custom, feather, and sideless (parallel top/bottom glass planes) modes.
        /// </summary>
        public static MediaBrush BuildLiquidGlassBrush(
            double widthDip,
            double heightDip,
            double cornerRadiusDip,
            byte r,
            byte g,
            byte b,
            int opacityPercent,
            string borderMode,
            int featherBlend,
            string borderCustomHex,
            bool fastDraft)
        {
            int pct = Math.Max(0, Math.Min(100, opacityPercent));
            if (pct <= 0)
            {
                return HitTestTransparentBrush;
            }

            double wDip = Math.Max(40.0, widthDip);
            double hDip = Math.Max(24.0, heightDip);
            string bMode = string.IsNullOrEmpty(borderMode) ? "normal" : borderMode;
            bool isFeather = string.Equals(bMode, "feather", StringComparison.OrdinalIgnoreCase);
            bool isSideless = IsSidelessBorder(bMode);
            bool isCustom = string.Equals(bMode, "custom", StringComparison.OrdinalIgnoreCase);
            int clampedBlend = Math.Max(0, Math.Min(100, featherBlend));
            string customHex = isCustom ? (borderCustomHex ?? "#FFFFFF") : "";

            double resScale = (fastDraft || RenderPerformance.AllowStaticGlassOnly)
                ? 0.32
                : (RenderPerformance.AllowGrainAndRefraction
                    ? ((isFeather || isSideless) ? 0.72 : 0.85)
                    : ((isFeather || isSideless) ? 0.56 : 0.66));
            int bw = Math.Max(36, Math.Min(1100, (int)Math.Round(wDip * resScale)));
            int bh = Math.Max(24, Math.Min(680, (int)Math.Round(hDip * resScale)));
            int rKey = isSideless ? 0 : (int)Math.Round(cornerRadiusDip * 2.0);

            string cacheKey = string.Concat(
                "L3|", bw.ToString(), "x", bh.ToString(), "|", rKey.ToString(), "|",
                r.ToString(), ",", g.ToString(), ",", b.ToString(), "|",
                pct.ToString(), "|", bMode, "|", clampedBlend.ToString(), "|", customHex);

            MediaBrush cached;
            if (_liquidBrushCache.TryGetValue(cacheKey, out cached))
            {
                return cached;
            }

            byte cbr = 255, cbg = 255, cbb = 255;
            if (isCustom) TryParseHexRgb(customHex, out cbr, out cbg, out cbb);

            double dipPerPxX = wDip / bw;
            double dipPerPxY = hDip / bh;
            double dipPerPxAvg = (dipPerPxX + dipPerPxY) * 0.5;
            // Strict >=1.25px empty safety margin around the entire bitmap so bilinear filtering NEVER shows a rectangular box!
            double insetDip = Math.Max(1.25 * dipPerPxAvg, 1.2);
            double innerHalfW = Math.Max(1.0, wDip * 0.5 - insetDip);
            double innerHalfH = Math.Max(1.0, hDip * 0.5 - insetDip);
            double radDip = Math.Max(0.0, Math.Min(Math.Min(innerHalfW, innerHalfH), cornerRadiusDip));
            double bx = Math.Max(0.0, innerHalfW - radDip);
            double by = Math.Max(0.0, innerHalfH - radDip);

            double opFrac = pct / 100.0;
            double coreAlpha = Math.Min(232.0, 8.0 + Math.Pow(opFrac, 1.08) * 168.0);
            double specStrength = Math.Min(1.08, 0.52 + opFrac * 0.65);
            double rimBandDip = Math.Max(11.0, Math.Min(26.0, Math.Min(wDip, hDip) * 0.25));
            double invRimBandDip = 1.0 / rimBandDip;

            double bevelWidthDip = Math.Max(1.4 * dipPerPxAvg, 1.85);
            double innerSpecDip = Math.Max(2.8 * dipPerPxAvg, 4.4);
            double prismWidthDip = Math.Max(3.6 * dipPerPxAvg, 6.4);
            double recessEndDip = Math.Max(6.0 * dipPerPxAvg, 12.0);
            double aaDip = Math.Max(1.1 * dipPerPxAvg, 1.0);

            double baseR = r * 0.84 + 255.0 * 0.16;
            double baseG = g * 0.86 + 255.0 * 0.14;
            double baseB = Math.Min(255.0, b * 0.88 + 255.0 * 0.16);
            double invBw = 1.0 / Math.Max(1, bw);

            byte[] pixels = new byte[bw * bh * 4];
            int stride = bw * 4;

            if (isSideless)
            {
                // Open parallel double-plane Liquid Glass ribbon: razor-sharp top & bottom crystal rims,
                // sculpted vertical Fresnel + curved meniscus + delicate prismatic sheen, ZERO vertical side borders!
                double fadeDip = Math.Max(14.0, wDip * GetSidelessFadeFraction(clampedBlend));
                double invFadeDip = 1.0 / fadeDip;
                double[] xFade = new double[bw];
                for (int x = 0; x < bw; x++)
                {
                    double xDip = (x + 0.5) * dipPerPxX;
                    double distSide = Math.Min(xDip, wDip - xDip) - insetDip;
                    if (distSide <= 0.0) { xFade[x] = 0.0; continue; }
                    if (distSide >= fadeDip) { xFade[x] = 1.0; continue; }
                    double t = distSide * invFadeDip;
                    double sm = t * t * (3.0 - 2.0 * t);
                    xFade[x] = sm * Math.Pow(sm, 0.25);
                }

                double spanH = Math.Max(1.0, hDip - insetDip * 2.0);
                for (int y = 0; y < bh; y++)
                {
                    double yDip = (y + 0.5) * dipPerPxY;
                    double dTop = yDip - insetDip;
                    double dBot = (hDip - insetDip) - yDip;
                    if (dTop <= 0.0 || dBot <= 0.0) continue;

                    double distV = (dTop < dBot) ? dTop : dBot;
                    double vEdge = (distV >= aaDip) ? 1.0 : (distV / aaDip);
                    bool nearTop = (dTop <= dBot);
                    double yFrac = dTop / spanH;

                    double skyLift = (1.0 - yFrac) * (1.0 - yFrac) * 0.24;
                    double botBounce = (yFrac > 0.74) ? ((yFrac - 0.74) / 0.26) : 0.0;
                    botBounce = botBounce * botBounce * 0.30;

                    double meniscusY = 0.0;
                    if (yFrac < 0.36)
                    {
                        double mt = 1.0 - (yFrac / 0.36);
                        meniscusY = mt * mt * mt;
                    }

                    double fresnel = 0.0;
                    if (distV < rimBandDip)
                    {
                        double ft = 1.0 - (distV * invRimBandDip);
                        fresnel = ft * ft * ft;
                    }

                    double rimDir = nearTop ? 1.06 : 0.86;
                    double recess = 0.0;
                    if (distV > bevelWidthDip && distV < recessEndDip)
                    {
                        double rt = (distV - bevelWidthDip) / Math.Max(0.5, recessEndDip - bevelWidthDip);
                        double bell = 4.0 * rt * (1.0 - rt);
                        recess = bell * (nearTop ? 0.09 : 0.21) * specStrength;
                    }

                    double bevel = 0.0;
                    double prismMask = 0.0;
                    if (distV < bevelWidthDip)
                    {
                        double bt = 1.0 - (distV / bevelWidthDip);
                        bevel = Math.Sqrt(bt) * 0.96 * rimDir * specStrength;
                    }
                    else if (distV < innerSpecDip)
                    {
                        double it = 1.0 - ((distV - bevelWidthDip) / Math.Max(0.5, innerSpecDip - bevelWidthDip));
                        bevel = it * it * 0.28 * rimDir * specStrength;
                    }
                    if (distV < prismWidthDip)
                    {
                        double pt = 1.0 - (distV / prismWidthDip);
                        prismMask = pt * pt * 0.42 * specStrength;
                    }

                    int rowBase = y * stride;
                    for (int x = 0; x < bw; x++)
                    {
                        double xf = xFade[x];
                        if (xf <= 0.0) continue;

                        double u = x * invBw;
                        double diagPos = u * 0.85 + yFrac * 0.45;
                        double diagBand = 1.0 - Math.Abs(diagPos - 0.36) * 3.8;
                        double diagSheen = (diagBand > 0.0) ? (diagBand * diagBand * 0.12 * specStrength) : 0.0;
                        double meniscus = meniscusY * 0.42 * specStrength;

                        // Gentle iridescent cyan <-> soft violet sweep along the two parallel horizontal glass planes
                        double prismPhase = (nearTop ? 0.48 : -0.44) + (u - 0.5) * 0.85;
                        double cyanLobe = Math.Max(0.0, Math.Min(1.2, prismPhase));
                        double violetLobe = Math.Max(0.0, Math.Min(1.2, -prismPhase));
                        double dispR = (-24.0 * cyanLobe + 40.0 * violetLobe) * prismMask;
                        double dispG = (26.0 * cyanLobe - 5.0 * violetLobe) * prismMask;
                        double dispB = (54.0 * cyanLobe + 48.0 * violetLobe) * prismMask;

                        double whiteMix = Math.Min(0.92, meniscus + diagSheen + fresnel * (0.34 + 0.24 * rimDir) * specStrength + botBounce * 0.36 + skyLift * 0.24);
                        double cr = baseR * (1.0 - whiteMix) + 255.0 * whiteMix;
                        double cg = baseG * (1.0 - whiteMix) + 255.0 * whiteMix;
                        double cb = baseB * (1.0 - whiteMix) + 255.0 * whiteMix;

                        cr = cr * (1.0 - recess) + dispR;
                        cg = cg * (1.0 - recess) + dispG;
                        cb = cb * (1.0 - recess) + dispB;

                        if (bevel > 0.001)
                        {
                            double bMix = Math.Min(0.97, bevel);
                            cr = cr * (1.0 - bMix) + (255.0 + dispR * 0.45) * bMix;
                            cg = cg * (1.0 - bMix) + (255.0 + dispG * 0.45) * bMix;
                            cb = cb * (1.0 - bMix) + (255.0 + dispB * 0.45) * bMix;
                        }

                        double alphaBoost = fresnel * 78.0 * specStrength + meniscus * 56.0 + diagSheen * 46.0 + bevel * 195.0 + botBounce * 32.0;
                        double aOut = Math.Min(253.0, coreAlpha + alphaBoost) * vEdge * xf;
                        double premul = aOut * (1.0 / 255.0);

                        int bv = (int)(cb * premul + 0.5);
                        int gv = (int)(cg * premul + 0.5);
                        int rv = (int)(cr * premul + 0.5);
                        int av = (int)(aOut + 0.5);

                        int idx = rowBase + x * 4;
                        pixels[idx]     = (byte)(bv < 0 ? 0 : (bv > 255 ? 255 : bv));
                        pixels[idx + 1] = (byte)(gv < 0 ? 0 : (gv > 255 ? 255 : gv));
                        pixels[idx + 2] = (byte)(rv < 0 ? 0 : (rv > 255 ? 255 : rv));
                        pixels[idx + 3] = (byte)(av < 0 ? 0 : (av > 255 ? 255 : av));
                    }
                }
            }
            else
            {
                double featherDip = 1.2;
                double invFeatherDip = 1.0 / featherDip;
                double[] featherLut = null;
                if (isFeather)
                {
                    double bFrac = clampedBlend / 100.0;
                    double halfMin = Math.Min(innerHalfW, innerHalfH);
                    featherDip = (clampedBlend <= 0) ? 2.2 : Math.Max(3.2, halfMin * (0.05 + 0.60 * bFrac));
                    invFeatherDip = 1.0 / featherDip;
                    double falloffPow = 1.0 + 0.42 * bFrac;
                    featherLut = new double[257];
                    for (int i = 0; i <= 256; i++)
                    {
                        double tt = i / 256.0;
                        double sm = tt * tt * (3.0 - 2.0 * tt);
                        featherLut[i] = Math.Pow(sm, falloffPow);
                    }
                }

                double[] meniscusXLut = new double[bw];
                double invInnerHalfW = 1.0 / Math.Max(1.0, innerHalfW);
                for (int x = 0; x < bw; x++)
                {
                    double xNorm = Math.Min(1.0, Math.Abs((x + 0.5) * dipPerPxX - wDip * 0.5) * invInnerHalfW);
                    double x2 = xNorm * xNorm;
                    meniscusXLut[x] = Math.Max(0.0, 1.0 - x2 * x2 * 0.58);
                }

                double halfWDip = wDip * 0.5;
                double halfHDip = hDip * 0.5;
                for (int y = 0; y < bh; y++)
                {
                    double sy = (y + 0.5) * dipPerPxY - halfHDip;
                    double py = Math.Abs(sy);
                    double dy = py - by;
                    double qy = (dy > 0.0) ? dy : 0.0;
                    double qySq = qy * qy;
                    double signY = (sy < 0.0) ? -1.0 : 1.0;

                    double yFrac = Math.Max(0.0, Math.Min(1.0, ((y + 0.5) * dipPerPxY - insetDip) / Math.Max(1.0, hDip - insetDip * 2.0)));
                    double skyLift = (1.0 - yFrac) * (1.0 - yFrac) * 0.24;
                    double botBounce = (yFrac > 0.76) ? ((yFrac - 0.76) / 0.24) : 0.0;
                    botBounce = botBounce * botBounce * 0.28;

                    double meniscusY = 0.0;
                    if (yFrac < 0.34)
                    {
                        double mt = 1.0 - (yFrac / 0.34);
                        meniscusY = mt * mt * mt;
                    }

                    int rowBase = y * stride;
                    for (int x = 0; x < bw; x++)
                    {
                        double sx = (x + 0.5) * dipPerPxX - halfWDip;
                        double px = Math.Abs(sx);
                        double dx = px - bx;
                        double signX = (sx < 0.0) ? -1.0 : 1.0;

                        double sdf;
                        double nx, ny;
                        bool isCorner = (dx > 0.0 && qy > 0.0);
                        if (isCorner)
                        {
                            double len = Math.Sqrt(dx * dx + qySq);
                            sdf = len - radDip;
                            double invLen = (len > 1e-5) ? (1.0 / len) : 0.0;
                            nx = signX * dx * invLen;
                            ny = signY * qy * invLen;
                        }
                        else if (dx > dy)
                        {
                            sdf = dx - radDip;
                            nx = signX;
                            ny = 0.0;
                        }
                        else
                        {
                            sdf = dy - radDip;
                            nx = 0.0;
                            ny = signY;
                        }

                        double distInside = -sdf;
                        if (distInside <= 0.0) continue;

                        double edgeMask;
                        if (isFeather)
                        {
                            if (distInside >= featherDip) edgeMask = 1.0;
                            else
                            {
                                int li = (int)(distInside * invFeatherDip * 256.0);
                                if (li < 0) li = 0; else if (li > 256) li = 256;
                                edgeMask = featherLut[li];
                            }
                        }
                        else
                        {
                            edgeMask = (distInside >= aaDip) ? 1.0 : (distInside / aaDip);
                        }

                        double fresnel = 0.0;
                        if (distInside < rimBandDip)
                        {
                            double ft = 1.0 - (distInside * invRimBandDip);
                            fresnel = ft * ft * ft;
                        }

                        double meniscus = meniscusY * meniscusXLut[x] * 0.44 * specStrength;
                        double diagPos = (x * invBw) * 0.85 + yFrac * 0.45;
                        double diagBand = 1.0 - Math.Abs(diagPos - 0.34) * 3.8;
                        double diagSheen = (diagBand > 0.0) ? (diagBand * diagBand * 0.11 * specStrength) : 0.0;

                        double keyLight = Math.Max(0.0, -nx * 0.52 - ny * 0.85);
                        double exitCaustic = Math.Max(0.0, nx * 0.48 + ny * 0.88);
                        double cornerGlint = isCorner ? (Math.Max(keyLight * keyLight, exitCaustic * exitCaustic) * 0.45) : 0.0;
                        double rimDir = 0.30 + 0.78 * keyLight + 0.56 * exitCaustic + cornerGlint;

                        double recess = 0.0;
                        if (distInside > bevelWidthDip && distInside < recessEndDip)
                        {
                            double rt = (distInside - bevelWidthDip) / Math.Max(0.5, recessEndDip - bevelWidthDip);
                            double bell = 4.0 * rt * (1.0 - rt);
                            recess = bell * (0.10 + 0.14 * Math.Max(0.0, ny * 0.65 + nx * 0.35)) * specStrength;
                        }

                        double bevel = 0.0;
                        double prismMask = 0.0;
                        if (isFeather)
                        {
                            double haloCenter = Math.Min(rimBandDip * 0.62, Math.Max(bevelWidthDip * 1.1, featherDip * 0.52));
                            double haloDist = Math.Abs(distInside - haloCenter) / Math.Max(1.8, rimBandDip * 0.28);
                            if (haloDist < 1.0)
                            {
                                double h = 1.0 - haloDist;
                                bevel = h * h * 0.76 * rimDir * specStrength;
                                prismMask = h * h * 0.44 * specStrength;
                            }
                        }
                        else
                        {
                            if (distInside < bevelWidthDip)
                            {
                                double bt = 1.0 - (distInside / bevelWidthDip);
                                bevel = Math.Sqrt(bt) * 0.96 * rimDir * specStrength;
                            }
                            else if (distInside < innerSpecDip)
                            {
                                double it = 1.0 - ((distInside - bevelWidthDip) / Math.Max(0.5, innerSpecDip - bevelWidthDip));
                                bevel = it * it * 0.26 * rimDir * specStrength;
                            }
                            if (distInside < prismWidthDip)
                            {
                                double pt = 1.0 - (distInside / prismWidthDip);
                                prismMask = pt * pt * (isCorner ? 0.62 : 0.36) * specStrength;
                            }
                        }

                        double prismPhase = nx * 0.78 - ny * 0.48 + ((x * invBw) - 0.5) * 0.35;
                        double cyanLobe = Math.Max(0.0, Math.Min(1.2, prismPhase));
                        double violetLobe = Math.Max(0.0, Math.Min(1.2, -prismPhase));
                        double dispR = (-26.0 * cyanLobe + 42.0 * violetLobe) * prismMask;
                        double dispG = (28.0 * cyanLobe - 6.0 * violetLobe) * prismMask;
                        double dispB = (56.0 * cyanLobe + 50.0 * violetLobe) * prismMask;

                        double whiteMix = Math.Min(0.92, meniscus + diagSheen + fresnel * (0.34 + 0.26 * rimDir) * specStrength + botBounce * 0.36 + skyLift * 0.24);
                        double cr = baseR * (1.0 - whiteMix) + 255.0 * whiteMix;
                        double cg = baseG * (1.0 - whiteMix) + 255.0 * whiteMix;
                        double cb = baseB * (1.0 - whiteMix) + 255.0 * whiteMix;

                        cr = cr * (1.0 - recess) + dispR;
                        cg = cg * (1.0 - recess) + dispG;
                        cb = cb * (1.0 - recess) + dispB;

                        if (bevel > 0.001)
                        {
                            double rimR = isCustom ? (cbr * 0.62 + 255.0 * 0.38) : 255.0;
                            double rimG = isCustom ? (cbg * 0.62 + 255.0 * 0.38) : 255.0;
                            double rimB = isCustom ? (cbb * 0.62 + 255.0 * 0.38) : 255.0;
                            double bMix = Math.Min(0.97, bevel);
                            cr = cr * (1.0 - bMix) + (rimR + dispR * 0.45) * bMix;
                            cg = cg * (1.0 - bMix) + (rimG + dispG * 0.45) * bMix;
                            cb = cb * (1.0 - bMix) + (rimB + dispB * 0.45) * bMix;
                        }

                        double alphaBoost = fresnel * 78.0 * specStrength + meniscus * 58.0 + diagSheen * 48.0 + bevel * 195.0 + botBounce * 32.0;
                        double aOut = Math.Min(253.0, coreAlpha + alphaBoost) * edgeMask;
                        double premul = aOut * (1.0 / 255.0);

                        int bv = (int)(cb * premul + 0.5);
                        int gv = (int)(cg * premul + 0.5);
                        int rv = (int)(cr * premul + 0.5);
                        int av = (int)(aOut + 0.5);

                        int idx = rowBase + x * 4;
                        pixels[idx]     = (byte)(bv < 0 ? 0 : (bv > 255 ? 255 : bv));
                        pixels[idx + 1] = (byte)(gv < 0 ? 0 : (gv > 255 ? 255 : gv));
                        pixels[idx + 2] = (byte)(rv < 0 ? 0 : (rv > 255 ? 255 : rv));
                        pixels[idx + 3] = (byte)(av < 0 ? 0 : (av > 255 ? 255 : av));
                    }
                }
            }

            BitmapSource bmp = BitmapSource.Create(bw, bh, 96, 96, PixelFormats.Pbgra32, null, pixels, stride);
            bmp.Freeze();
            ImageBrush brush = new ImageBrush(bmp);
            brush.Stretch = Stretch.Fill;
            brush.Freeze();

            if (!fastDraft)
            {
                if (_liquidBrushCache.Count >= 24 && _liquidCacheOrder.Count > 0)
                {
                    string oldest = _liquidCacheOrder.Dequeue();
                    _liquidBrushCache.Remove(oldest);
                }
                _liquidBrushCache[cacheKey] = brush;
                _liquidCacheOrder.Enqueue(cacheKey);
            }
            return brush;
        }

        private static UIElement CreateSwatchIcon(byte r, byte g, byte b)
        {
            Border bdr = new Border();
            bdr.Width = 14;
            bdr.Height = 14;
            bdr.CornerRadius = new CornerRadius(4);
            bdr.Background = new SolidColorBrush(MediaColor.FromRgb(r, g, b));
            bdr.BorderBrush = new SolidColorBrush(MediaColor.FromArgb(140, 120, 120, 130));
            bdr.BorderThickness = new Thickness(1);
            return bdr;
        }
    }

    #endregion

    #region Native Win32 & Shell Helpers

    internal static class NativeMethods
    {
        public const int GWL_EXSTYLE = -20;
        public const int WS_EX_TRANSPARENT = 0x00000020;
        public const int WS_EX_TOOLWINDOW = 0x00000080;
        public const int WS_EX_APPWINDOW = 0x00040000;
        public const int WS_EX_NOACTIVATE = 0x08000000;

        public const int WM_MOUSEACTIVATE = 0x0021;
        public const int MA_NOACTIVATE = 3;
        public const int WM_WINDOWPOSCHANGING = 0x0046;
        public const int WM_SYSCOMMAND = 0x0112;
        public const int SC_MINIMIZE = 0xF020;

        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_NOMOVE = 0x0002;
        public const uint SWP_NOZORDER = 0x0004;
        public const uint SWP_NOACTIVATE = 0x0010;
        public const uint SWP_FRAMECHANGED = 0x0020;

        public const uint GW_HWNDPREV = 3;

        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        public static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);

        public const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        public const int DWMWA_BORDER_COLOR = 34;
        public const int DWMWCP_DEFAULT = 0;
        public const int DWMWCP_DONOTROUND = 1;
        public const int DWMWCP_ROUND = 2;
        public const int DWMWCP_ROUNDSMALL = 3;
        public const uint DWMWA_COLOR_NONE = 0xFFFFFFFE;

        [StructLayout(LayoutKind.Sequential)]
        public struct WINDOWPOS
        {
            public IntPtr hwnd;
            public IntPtr hwndInsertAfter;
            public int x;
            public int y;
            public int cx;
            public int cy;
            public uint flags;
        }

        public enum AccentState
        {
            ACCENT_DISABLED = 0,
            ACCENT_ENABLE_GRADIENT = 1,
            ACCENT_ENABLE_TRANSPARENTGRADIENT = 2,
            ACCENT_ENABLE_BLURBEHIND = 3,
            ACCENT_ENABLE_ACRYLICBLURBEHIND = 4,
            ACCENT_INVALID_STATE = 5
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct AccentPolicy
        {
            public AccentState AccentState;
            public int AccentFlags;
            public uint GradientColor;
            public int AnimationId;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct WindowCompositionAttributeData
        {
            public int Attribute;
            public IntPtr Data;
            public int SizeOfData;
        }

        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);

        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr hwnd, int dwAttribute, ref int pvAttribute, int cbAttribute);

        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr hwnd, int dwAttribute, ref uint pvAttribute, int cbAttribute);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindow(string lpszClass, string lpszWindow);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string lpszClass, string lpszWindow);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern IntPtr SendMessageTimeout(
            IntPtr hWnd, uint Msg, IntPtr wParam, string lParam,
            uint fuFlags, uint uTimeout, out IntPtr lpdwResult);

        [DllImport("user32.dll")]
        public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool DestroyIcon(IntPtr hIcon);

        [StructLayout(LayoutKind.Sequential)]
        public struct WIN32_POINT
        {
            public int X;
            public int Y;
        }

        [DllImport("user32.dll")]
        public static extern bool GetCursorPos(out WIN32_POINT lpPoint);

        [DllImport("user32.dll")]
        public static extern IntPtr WindowFromPoint(WIN32_POINT Point);

        [DllImport("user32.dll")]
        public static extern IntPtr GetAncestor(IntPtr hwnd, uint gaFlags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll")]
        public static extern short GetAsyncKeyState(int vKey);

        [StructLayout(LayoutKind.Sequential)]
        public struct WIN32_RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MONITORINFO
        {
            public int cbSize;
            public WIN32_RECT rcMonitor;
            public WIN32_RECT rcWork;
            public uint dwFlags;
        }

        private const uint MONITOR_DEFAULTTONEAREST = 2;

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        public static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr hWnd, out WIN32_RECT lpRect);

        [DllImport("user32.dll")]
        public static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        public static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        private static readonly uint OwnProcessId = (uint)Process.GetCurrentProcess().Id;

        /// <summary>
        /// Returns true when an external fullscreen application (game, video, presentation) occupies the
        /// same monitor as <paramref name="widgetHwnd"/>. Widgets on other monitors return false.
        /// </summary>
        public static bool IsMonitorOccupiedByFullscreenApp(IntPtr widgetHwnd)
        {
            if (widgetHwnd == IntPtr.Zero) return false;
            try
            {
                IntPtr fg = GetForegroundWindow();
                if (fg == IntPtr.Zero || fg == widgetHwnd) return false;
                if (!IsWindowVisible(fg) || IsIconic(fg)) return false;

                uint fgPid;
                GetWindowThreadProcessId(fg, out fgPid);
                if (fgPid == OwnProcessId) return false;

                StringBuilder cls = new StringBuilder(64);
                GetClassName(fg, cls, cls.Capacity);
                string c = cls.ToString();
                if (string.Equals(c, "Progman", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(c, "WorkerW", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(c, "Shell_TrayWnd", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(c, "Shell_SecondaryTrayWnd", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(c, "Windows.UI.Core.CoreWindow", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(c, "XamlExplorerHostIslandWindow", StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
                int exStyle = GetWindowLong(fg, GWL_EXSTYLE);
                if ((exStyle & WS_EX_TOOLWINDOW) != 0) return false;

                IntPtr widgetMon = MonitorFromWindow(widgetHwnd, MONITOR_DEFAULTTONEAREST);
                IntPtr fgMon = MonitorFromWindow(fg, MONITOR_DEFAULTTONEAREST);
                if (widgetMon == IntPtr.Zero || widgetMon != fgMon) return false;

                MONITORINFO mi = new MONITORINFO();
                mi.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
                if (!GetMonitorInfo(fgMon, ref mi)) return false;

                WIN32_RECT wr;
                if (!GetWindowRect(fg, out wr)) return false;

                int monW = mi.rcMonitor.Right - mi.rcMonitor.Left;
                int monH = mi.rcMonitor.Bottom - mi.rcMonitor.Top;
                if (monW <= 0 || monH <= 0) return false;

                const int tol = 4;
                return wr.Left <= mi.rcMonitor.Left + tol
                    && wr.Top <= mi.rcMonitor.Top + tol
                    && wr.Right >= mi.rcMonitor.Right - tol
                    && wr.Bottom >= mi.rcMonitor.Bottom - tol;
            }
            catch
            {
                return false;
            }
        }

        public static bool IsAnyMonitorOccupiedByFullscreenApp()
        {
            try
            {
                IntPtr fg = GetForegroundWindow();
                if (fg == IntPtr.Zero || !IsWindowVisible(fg) || IsIconic(fg)) return false;
                uint fgPid;
                GetWindowThreadProcessId(fg, out fgPid);
                if (fgPid == OwnProcessId) return false;
                StringBuilder cls = new StringBuilder(64);
                GetClassName(fg, cls, cls.Capacity);
                string c = cls.ToString();
                if (string.Equals(c, "Progman", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(c, "WorkerW", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(c, "Shell_TrayWnd", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(c, "Shell_SecondaryTrayWnd", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(c, "Windows.UI.Core.CoreWindow", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(c, "XamlExplorerHostIslandWindow", StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
                if ((GetWindowLong(fg, GWL_EXSTYLE) & WS_EX_TOOLWINDOW) != 0) return false;
                IntPtr fgMon = MonitorFromWindow(fg, MONITOR_DEFAULTTONEAREST);
                if (fgMon == IntPtr.Zero) return false;
                MONITORINFO mi = new MONITORINFO();
                mi.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
                if (!GetMonitorInfo(fgMon, ref mi)) return false;
                WIN32_RECT wr;
                if (!GetWindowRect(fg, out wr)) return false;
                const int tol = 4;
                return wr.Left <= mi.rcMonitor.Left + tol
                    && wr.Top <= mi.rcMonitor.Top + tol
                    && wr.Right >= mi.rcMonitor.Right - tol
                    && wr.Bottom >= mi.rcMonitor.Bottom - tol;
            }
            catch
            {
                return false;
            }
        }

        public static Rect GetPrimaryWorkAreaDip(Visual visual)
        {
            try
            {
                double sx, sy;
                GetVisualDpiScale(visual, out sx, out sy);
                Forms.Screen pri = Forms.Screen.PrimaryScreen;
                if (pri != null && sx > 0.1 && sy > 0.1)
                {
                    System.Drawing.Rectangle wa = pri.WorkingArea;
                    return new Rect(wa.Left / sx, wa.Top / sy, wa.Width / sx, wa.Height / sy);
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
            return SystemParameters.WorkArea;
        }

        public static void GetVisualDpiScale(Visual visual, out double scaleX, out double scaleY)
        {
            scaleX = 1.0;
            scaleY = 1.0;
            try
            {
                PresentationSource ps = (visual != null) ? PresentationSource.FromVisual(visual) : null;
                if (ps != null && ps.CompositionTarget != null)
                {
                    scaleX = ps.CompositionTarget.TransformToDevice.M11;
                    scaleY = ps.CompositionTarget.TransformToDevice.M22;
                    if (scaleX > 0.1 && scaleY > 0.1) return;
                }
                using (System.Drawing.Graphics g = System.Drawing.Graphics.FromHwnd(IntPtr.Zero))
                {
                    scaleX = Math.Max(0.5, g.DpiX / 96.0);
                    scaleY = Math.Max(0.5, g.DpiY / 96.0);
                }
            }
            catch
            {
                scaleX = 1.0;
                scaleY = 1.0;
            }
        }

        public static List<Rect> GetAllScreenWorkAreasDip(Visual visual)
        {
            List<Rect> rects = new List<Rect>();
            try
            {
                double sx, sy;
                GetVisualDpiScale(visual, out sx, out sy);
                Forms.Screen[] screens = Forms.Screen.AllScreens;
                if (screens != null && screens.Length > 0)
                {
                    for (int i = 0; i < screens.Length; i++)
                    {
                        System.Drawing.Rectangle wa = screens[i].WorkingArea;
                        rects.Add(new Rect(wa.Left / sx, wa.Top / sy, wa.Width / sx, wa.Height / sy));
                    }
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
            if (rects.Count == 0)
            {
                rects.Add(SystemParameters.WorkArea);
            }
            return rects;
        }

        /// <summary>
        /// Clamps a window rectangle into the best connected monitor work area (preserving dual-screen placement
        /// while rescuing any window stranded off-screen after disconnecting a monitor or switching 125%/150% DPI).
        /// </summary>
        public static Rect ClampRectToConnectedWorkArea(double left, double top, double width, double height, Visual visual, double minVisiblePx)
        {
            List<Rect> areas = GetAllScreenWorkAreasDip(visual);
            Rect winRect = new Rect(left, top, Math.Max(40.0, width), Math.Max(24.0, height));
            Rect bestArea = GetPrimaryWorkAreaDip(visual);
            double bestOverlap = -1.0;

            for (int i = 0; i < areas.Count; i++)
            {
                Rect a = areas[i];
                double ox = Math.Max(0.0, Math.Min(winRect.Right, a.Right) - Math.Max(winRect.Left, a.Left));
                double oy = Math.Max(0.0, Math.Min(winRect.Bottom, a.Bottom) - Math.Max(winRect.Top, a.Top));
                double area = ox * oy;
                if (area > bestOverlap)
                {
                    bestOverlap = area;
                    bestArea = a;
                }
            }

            if (bestOverlap <= 0.0)
            {
                // Window completely off-screen -> pull back onto primary monitor neatly
                bestArea = GetPrimaryWorkAreaDip(visual);
            }

            double clampedW = Math.Min(winRect.Width, Math.Max(240.0, bestArea.Width - 16.0));
            double clampedH = Math.Min(winRect.Height, Math.Max(40.0, bestArea.Height - 16.0));
            double visX = Math.Min(minVisiblePx, clampedW * 0.5);
            double visY = Math.Min(minVisiblePx, clampedH * 0.5);

            double newLeft = left;
            double newTop = top;
            if (bestOverlap <= 0.0)
            {
                newLeft = Math.Round(bestArea.Left + Math.Max(0.0, (bestArea.Width - clampedW) * 0.5));
                newTop = Math.Max(bestArea.Top + 16.0, Math.Min(bestArea.Bottom - clampedH - 16.0, top));
                if (newTop < bestArea.Top || newTop + clampedH > bestArea.Bottom)
                {
                    newTop = bestArea.Top + 28.0;
                }
            }
            else
            {
                double minL = bestArea.Left - clampedW + visX;
                double maxL = bestArea.Right - visX;
                double minT = bestArea.Top;
                double maxT = bestArea.Bottom - visY;
                if (newLeft < minL) newLeft = bestArea.Left + 8.0;
                if (newLeft > maxL) newLeft = Math.Max(bestArea.Left + 8.0, bestArea.Right - clampedW - 8.0);
                if (newTop < minT) newTop = minT;
                if (newTop > maxT) newTop = Math.Max(bestArea.Top, bestArea.Bottom - clampedH - 8.0);
            }
            return new Rect(Math.Round(newLeft), Math.Round(newTop), clampedW, clampedH);
        }

        public static bool IsMouseButtonDown(int vk)
        {
            return (GetAsyncKeyState(vk) & 0x8000) != 0;
        }

        public static bool IsPointOnDesktopOrWindows(WIN32_POINT pt, IntPtr own1, IntPtr own2)
        {
            try
            {
                IntPtr hit = WindowFromPoint(pt);
                if (hit == IntPtr.Zero) return true;
                if (hit == own1 || hit == own2) return true;

                IntPtr root = GetAncestor(hit, 2); // GA_ROOT
                if (root == own1 || root == own2) return true;

                StringBuilder sb = new StringBuilder(64);
                GetClassName(hit, sb, sb.Capacity);
                string hitCls = sb.ToString();
                if (string.Equals(hitCls, "SysListView32", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(hitCls, "SHELLDLL_DefView", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(hitCls, "Progman", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(hitCls, "WorkerW", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                if (root != IntPtr.Zero)
                {
                    sb.Length = 0;
                    GetClassName(root, sb, sb.Capacity);
                    string rootCls = sb.ToString();
                    if (string.Equals(rootCls, "Progman", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(rootCls, "WorkerW", StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
                return false;
            }
            catch
            {
                return false;
            }
        }

        [DllImport("gdi32.dll")]
        public static extern bool DeleteObject(IntPtr hObject);

        [DllImport("gdi32.dll")]
        public static extern IntPtr CreateRoundRectRgn(int nLeftRect, int nTopRect, int nRightRect, int nBottomRect, int nWidthEllipse, int nHeightEllipse);

        [DllImport("user32.dll")]
        public static extern int SetWindowRgn(IntPtr hWnd, IntPtr hRgn, bool bRedraw);

        private static readonly Dictionary<IntPtr, string> _lastCornerRgnKey = new Dictionary<IntPtr, string>();
        private static readonly Dictionary<IntPtr, ulong> _lastBlurKey = new Dictionary<IntPtr, ulong>();
        private static IntPtr _cachedDefViewHost = IntPtr.Zero;
        private static double _cachedDefViewAt = -100.0;

        public static void InvalidateWindowCache(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            _lastCornerRgnKey.Remove(hwnd);
            _lastBlurKey.Remove(hwnd);
        }

        public static void ApplyWindowCornerRadius(IntPtr hwnd, double radiusDip, double widthDip, double heightDip, double dpiScaleX, double dpiScaleY, bool useDwmBackdrop)
        {
            if (hwnd == IntPtr.Zero) return;
            double maxR = Math.Min(widthDip, heightDip) * 0.5;
            double r = Math.Max(0.0, Math.Min(maxR, radiusDip));
            bool effectiveBackdrop = useDwmBackdrop && !RenderPerformance.SmoothMode && r > 0.5;

            if (!effectiveBackdrop)
            {
                string prev;
                if (_lastCornerRgnKey.TryGetValue(hwnd, out prev) && string.Equals(prev, "none", StringComparison.Ordinal))
                {
                    return;
                }
                _lastCornerRgnKey[hwnd] = "none";
                try { SetWindowRgn(hwnd, IntPtr.Zero, true); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
                return;
            }

            try
            {
                int wPx = Math.Max(1, (int)Math.Round(widthDip * dpiScaleX));
                int hPx = Math.Max(1, (int)Math.Round(heightDip * dpiScaleY));
                int diamX = Math.Max(2, (int)Math.Round(r * 2.0 * dpiScaleX));
                int diamY = Math.Max(2, (int)Math.Round(r * 2.0 * dpiScaleY));
                string key = string.Concat(wPx.ToString(), "x", hPx.ToString(), ":", diamX.ToString(), "x", diamY.ToString());
                string prev;
                if (_lastCornerRgnKey.TryGetValue(hwnd, out prev) && string.Equals(prev, key, StringComparison.Ordinal))
                {
                    return;
                }
                IntPtr rgn = CreateRoundRectRgn(0, 0, wPx + 1, hPx + 1, diamX, diamY);
                if (rgn != IntPtr.Zero)
                {
                    if (SetWindowRgn(hwnd, rgn, true) == 0)
                    {
                        DeleteObject(rgn);
                    }
                    else
                    {
                        _lastCornerRgnKey[hwnd] = key;
                    }
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct SIZE
        {
            public int cx;
            public int cy;
        }

        [Flags]
        public enum SIIGBF
        {
            SIIGBF_RESIZETOFIT = 0x00,
            SIIGBF_BIGGERSIZEOK = 0x01,
            SIIGBF_MEMORYONLY = 0x02,
            SIIGBF_ICONONLY = 0x04,
            SIIGBF_THUMBNAILONLY = 0x08,
            SIIGBF_INCACHEONLY = 0x10
        }

        [ComImport]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        [Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b")]
        public interface IShellItemImageFactory
        {
            [PreserveSig]
            int GetImage(SIZE size, SIIGBF flags, out IntPtr phbm);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        public static extern int SHCreateItemFromParsingName(
            [MarshalAs(UnmanagedType.LPWStr)] string pszPath,
            IntPtr pbc,
            ref Guid riid,
            [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory ppv);

        public static IntPtr GetDesktopDefViewHost()
        {
            double now = RenderPerformance.NowSeconds;
            if (_cachedDefViewHost != IntPtr.Zero && (now - _cachedDefViewAt) < 2.0)
            {
                if (IsWindow(_cachedDefViewHost) &&
                    FindWindowEx(_cachedDefViewHost, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
                {
                    return _cachedDefViewHost;
                }
            }

            IntPtr defViewHost = IntPtr.Zero;
            EnumWindows(delegate(IntPtr topHwnd, IntPtr lParam)
            {
                IntPtr shellView = FindWindowEx(topHwnd, IntPtr.Zero, "SHELLDLL_DefView", null);
                if (shellView != IntPtr.Zero)
                {
                    defViewHost = topHwnd;
                    return false;
                }
                return true;
            }, IntPtr.Zero);
            _cachedDefViewHost = defViewHost;
            _cachedDefViewAt = now;
            return defViewHost;
        }

        public static bool NeedsDesktopZOrderFix(IntPtr myHwnd, out IntPtr targetInsertAfter)
        {
            targetInsertAfter = IntPtr.Zero;
            IntPtr defHost = GetDesktopDefViewHost();
            if (defHost == IntPtr.Zero) return false;

            IntPtr cursor = GetWindow(defHost, GW_HWNDPREV);
            bool seenMyWindow = false;
            bool visibleWindowBelowMe = false;

            int guard = 0;
            while (cursor != IntPtr.Zero && guard < 200)
            {
                guard++;
                if (cursor == myHwnd)
                {
                    seenMyWindow = true;
                    break;
                }
                if (IsWindowVisible(cursor))
                {
                    int ex = GetWindowLong(cursor, GWL_EXSTYLE);
                    bool isTool = (ex & WS_EX_TOOLWINDOW) != 0;
                    if (!isTool) visibleWindowBelowMe = true;
                }
                cursor = GetWindow(cursor, GW_HWNDPREV);
            }

            if (!seenMyWindow || visibleWindowBelowMe)
            {
                IntPtr prev = GetWindow(defHost, GW_HWNDPREV);
                if (prev != IntPtr.Zero && prev != myHwnd)
                {
                    targetInsertAfter = prev;
                    return true;
                }
            }
            return false;
        }

        public static void ApplyBlurEffect(IntPtr hwnd, AccentState state, uint abgrColor, bool showCorner, uint borderColor)
        {
            if (hwnd == IntPtr.Zero) return;

            AccentState effectiveState = (RenderPerformance.SmoothMode && state != AccentState.ACCENT_DISABLED)
                ? AccentState.ACCENT_DISABLED
                : state;
            uint effectiveColor = (effectiveState == AccentState.ACCENT_DISABLED) ? 0x00000000u : abgrColor;
            ulong key = ((ulong)(uint)effectiveState << 32) | effectiveColor;
            ulong prevKey;
            if (_lastBlurKey.TryGetValue(hwnd, out prevKey) && prevKey == key)
            {
                return;
            }
            _lastBlurKey[hwnd] = key;

            int size = Marshal.SizeOf(typeof(AccentPolicy));
            IntPtr ptr = Marshal.AllocHGlobal(size);
            try
            {
                WindowCompositionAttributeData data = new WindowCompositionAttributeData();
                data.Attribute = 19;
                data.SizeOfData = size;
                data.Data = ptr;

                // On layered (AllowsTransparency=true) WPF windows, apply ACCENT_ENABLE_BLURBEHIND or
                // ACCENT_DISABLED directly without ACCENT_ENABLE_TRANSPARENTGRADIENT / SWP_FRAMECHANGED
                // so Windows 11 DWM never drops per-pixel alpha or flashes black.
                AccentPolicy accent = new AccentPolicy();
                accent.AccentState = effectiveState;
                accent.AccentFlags = (effectiveState == AccentState.ACCENT_ENABLE_ACRYLICBLURBEHIND) ? 2 : 0;
                accent.GradientColor = effectiveColor;
                Marshal.StructureToPtr(accent, ptr, false);
                SetWindowCompositionAttribute(hwnd, ref data);

                // Suppress Windows 11 automatic 1px rectangular DWM window border whenever blur-behind is off
                if (effectiveState == AccentState.ACCENT_DISABLED)
                {
                    try
                    {
                        uint noBorder = DWMWA_COLOR_NONE;
                        DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref noBorder, sizeof(uint));
                        int noRound = DWMWCP_DONOTROUND;
                        DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref noRound, sizeof(int));
                    }
                    catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
                }
            }
            finally
            {
                Marshal.FreeHGlobal(ptr);
            }
        }

        public static BitmapSource ExtractVisual(string path, int pixelSize, bool preferIconOnly, bool isDirectoryFallback)
        {
            if (string.IsNullOrEmpty(path)) return CreateFallbackIcon(isDirectoryFallback);

            try
            {
                Guid iid = new Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b");
                IShellItemImageFactory factory;
                int hr = SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out factory);
                if (hr == 0 && factory != null)
                {
                    try
                    {
                        SIZE sz = new SIZE { cx = pixelSize, cy = pixelSize };
                        IntPtr hBitmap = IntPtr.Zero;
                        SIIGBF flags = preferIconOnly
                            ? (SIIGBF.SIIGBF_ICONONLY | SIIGBF.SIIGBF_BIGGERSIZEOK)
                            : SIIGBF.SIIGBF_BIGGERSIZEOK;
                        int hrImg = factory.GetImage(sz, flags, out hBitmap);
                        if (hrImg != 0 || hBitmap == IntPtr.Zero)
                        {
                            hrImg = factory.GetImage(sz, SIIGBF.SIIGBF_ICONONLY | SIIGBF.SIIGBF_BIGGERSIZEOK, out hBitmap);
                        }
                        if (hrImg == 0 && hBitmap != IntPtr.Zero)
                        {
                            try
                            {
                                BitmapSource src = Imaging.CreateBitmapSourceFromHBitmap(
                                    hBitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                                src.Freeze();
                                return src;
                            }
                            finally
                            {
                                DeleteObject(hBitmap);
                            }
                        }
                    }
                    finally
                    {
                        Marshal.ReleaseComObject(factory);
                    }
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }

            try
            {
                if (!isDirectoryFallback && File.Exists(path))
                {
                    using (Icon ico = Icon.ExtractAssociatedIcon(path))
                    {
                        if (ico != null)
                        {
                            BitmapSource src = Imaging.CreateBitmapSourceFromHIcon(
                                ico.Handle, Int32Rect.Empty, BitmapSizeOptions.FromWidthAndHeight(pixelSize, pixelSize));
                            src.Freeze();
                            return src;
                        }
                    }
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }

            return CreateFallbackIcon(isDirectoryFallback);
        }

        private static BitmapSource CreateFallbackIcon(bool isDirectory)
        {
            DrawingVisual dv = new DrawingVisual();
            using (DrawingContext dc = dv.RenderOpen())
            {
                LinearGradientBrush bg = isDirectory
                    ? new LinearGradientBrush(MediaColor.FromRgb(250, 214, 118), MediaColor.FromRgb(234, 178, 66), 90)
                    : new LinearGradientBrush(MediaColor.FromRgb(206, 178, 250), MediaColor.FromRgb(154, 116, 232), 45);
                dc.DrawRoundedRectangle(bg, null, new Rect(10, 14, 76, 68), 14, 14);
            }
            RenderTargetBitmap rtb = new RenderTargetBitmap(96, 96, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            rtb.Freeze();
            return rtb;
        }

        public static BitmapSource BuildWaterReflectionBitmap(BitmapSource source, string quality)
        {
            if (source == null) return null;
            try
            {
                int targetW;
                bool softBlur;
                if (string.Equals(quality, "low", StringComparison.OrdinalIgnoreCase))
                {
                    targetW = 36;
                    softBlur = false;
                }
                else if (string.Equals(quality, "high", StringComparison.OrdinalIgnoreCase))
                {
                    targetW = 80;
                    softBlur = true;
                }
                else
                {
                    targetW = 56;
                    softBlur = true;
                }

                double scaleX = (double)targetW / Math.Max(1, source.PixelWidth);
                double scaleY = (double)targetW / Math.Max(1, source.PixelHeight);
                TransformedBitmap scaled = new TransformedBitmap(source, new ScaleTransform(scaleX, scaleY));
                FormatConvertedBitmap bgra = new FormatConvertedBitmap(scaled, PixelFormats.Bgra32, null, 0);

                int w = bgra.PixelWidth;
                int h = bgra.PixelHeight;
                if (w <= 0 || h <= 0) return null;

                int stride = w * 4;
                byte[] srcPixels = new byte[h * stride];
                bgra.CopyPixels(srcPixels, stride, 0);

                // Find lowest non-transparent row so the reflection sits right beneath the icon's true bottom edge
                int bottomOpaqueRow = h - 1;
                for (int y = h - 1; y >= 0; y--)
                {
                    bool found = false;
                    int rowBase = y * stride;
                    for (int x = 0; x < w; x++)
                    {
                        if (srcPixels[rowBase + x * 4 + 3] > 24)
                        {
                            found = true;
                            break;
                        }
                    }
                    if (found)
                    {
                        bottomOpaqueRow = y;
                        break;
                    }
                }

                // Crisp, clearly visible mirror reflection (~54% of icon height) with gentle glassy fade
                int refH = Math.Max(14, (int)Math.Round(h * 0.54));
                byte[] dstPixels = new byte[refH * stride];

                for (int ry = 0; ry < refH; ry++)
                {
                    int srcY = bottomOpaqueRow - ry;
                    if (srcY < 0) break;

                    double t = (double)ry / Math.Max(1, refH - 1);
                    // Rich glassy fade-out curve: ~0.72 right below waterline gliding smoothly to 0.0
                    double fade = 0.72 * Math.Pow(1.0 - t, 1.15);
                    double sheen = (t < 0.22) ? (1.0 + (1.0 - t / 0.22) * 0.08) : 1.0;

                    int srcRow = srcY * stride;
                    int dstRow = ry * stride;

                    for (int x = 0; x < w; x++)
                    {
                        int idx = srcRow + x * 4;
                        double b = srcPixels[idx];
                        double g = srcPixels[idx + 1];
                        double r = srcPixels[idx + 2];
                        double a = srcPixels[idx + 3];

                        if (softBlur && x > 0 && x < w - 1)
                        {
                            int idxL = srcRow + (x - 1) * 4;
                            int idxR = srcRow + (x + 1) * 4;
                            b = b * 0.58 + srcPixels[idxL] * 0.21 + srcPixels[idxR] * 0.21;
                            g = g * 0.58 + srcPixels[idxL + 1] * 0.21 + srcPixels[idxR + 1] * 0.21;
                            r = r * 0.58 + srcPixels[idxL + 2] * 0.21 + srcPixels[idxR + 2] * 0.21;
                            a = a * 0.58 + srcPixels[idxL + 3] * 0.21 + srcPixels[idxR + 3] * 0.21;
                        }

                        double outAlpha = Math.Min(255.0, a * fade);
                        double premul = outAlpha / 255.0;
                        int dIdx = dstRow + x * 4;
                        dstPixels[dIdx] = (byte)Math.Max(0, Math.Min(255, Math.Round(Math.Min(255.0, b * sheen) * premul)));
                        dstPixels[dIdx + 1] = (byte)Math.Max(0, Math.Min(255, Math.Round(Math.Min(255.0, g * sheen) * premul)));
                        dstPixels[dIdx + 2] = (byte)Math.Max(0, Math.Min(255, Math.Round(Math.Min(255.0, r * sheen) * premul)));
                        dstPixels[dIdx + 3] = (byte)Math.Max(0, Math.Min(255, Math.Round(outAlpha)));
                    }
                }

                BitmapSource result = BitmapSource.Create(w, refH, 96, 96, PixelFormats.Pbgra32, null, dstPixels, stride);
                result.Freeze();
                return result;
            }
            catch
            {
                return null;
            }
        }
    }

    internal static class DesktopIconPositioner
    {
        private const uint PROCESS_VM_OPERATION = 0x0008;
        private const uint PROCESS_VM_READ = 0x0010;
        private const uint PROCESS_VM_WRITE = 0x0020;
        private const uint MEM_COMMIT = 0x1000;
        private const uint MEM_RELEASE = 0x8000;
        private const uint PAGE_READWRITE = 0x04;

        private const int LVM_GETITEMCOUNT = 0x1004;
        private const int LVM_SETITEMPOSITION = 0x100F;
        private const int LVM_GETITEMPOSITION = 0x1010;
        private const int LVM_SETITEMPOSITION32 = 0x1031;
        private const int LVM_GETITEMSPACING = 0x1033;
        private const int LVM_SETEXTENDEDLISTVIEWSTYLE = 0x1036;
        private const int LVM_GETEXTENDEDLISTVIEWSTYLE = 0x1037;
        private const int LVM_GETITEMTEXTW = 0x1073;
        private const int LVIF_TEXT = 0x0001;
        private const int LVS_EX_SNAPTOGRID = 0x00080000;

        [DllImport("user32.dll")]
        private static extern bool InvalidateRect(IntPtr hWnd, IntPtr lpRect, bool bErase);

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct LVITEMW
        {
            public uint mask;
            public int iItem;
            public int iSubItem;
            public uint state;
            public uint stateMask;
            public IntPtr pszText;
            public int cchTextMax;
            public int iImage;
            public IntPtr lParam;
        }

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int Msg, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, uint dwProcessId);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr VirtualAllocEx(IntPtr hProcess, IntPtr lpAddress, IntPtr dwSize, uint flAllocationType, uint flProtect);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool VirtualFreeEx(IntPtr hProcess, IntPtr lpAddress, IntPtr dwSize, uint dwFreeType);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool WriteProcessMemory(IntPtr hProcess, IntPtr lpBaseAddress, byte[] lpBuffer, IntPtr nSize, out IntPtr lpNumberOfBytesWritten);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool ReadProcessMemory(IntPtr hProcess, IntPtr lpBaseAddress, byte[] lpBuffer, IntPtr nSize, out IntPtr lpNumberOfBytesRead);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        [DllImport("shell32.dll")]
        private static extern void SHChangeNotify(int wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);

        public static void NotifyDesktopRefresh()
        {
            try
            {
                // Notify both user Desktop and Common Desktop using SHCNF_PATHW | SHCNF_FLUSH (0x1005)
                // so Explorer registers restored .lnk/.url files into SysListView32 promptly!
                string[] dirs = new string[]
                {
                    Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)
                };
                for (int i = 0; i < dirs.Length; i++)
                {
                    if (string.IsNullOrEmpty(dirs[i]) || !Directory.Exists(dirs[i])) continue;
                    IntPtr pPath = Marshal.StringToHGlobalUni(dirs[i]);
                    try
                    {
                        SHChangeNotify(0x00001000, 0x1005, pPath, IntPtr.Zero); // SHCNE_UPDATEDIR | SHCNF_PATHW | SHCNF_FLUSH
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(pPath);
                    }
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
        }

        private static IntPtr GetDesktopListViewHandle()
        {
            IntPtr defHost = NativeMethods.GetDesktopDefViewHost();
            if (defHost == IntPtr.Zero) return IntPtr.Zero;
            IntPtr shellView = NativeMethods.FindWindowEx(defHost, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (shellView == IntPtr.Zero) return IntPtr.Zero;
            IntPtr lv = NativeMethods.FindWindowEx(shellView, IntPtr.Zero, "SysListView32", "FolderView");
            if (lv == IntPtr.Zero) lv = NativeMethods.FindWindowEx(shellView, IntPtr.Zero, "SysListView32", null);
            return lv;
        }

        public static Dictionary<string, System.Drawing.Point> CaptureAllDesktopIconPositions()
        {
            Dictionary<string, System.Drawing.Point> map = new Dictionary<string, System.Drawing.Point>(StringComparer.OrdinalIgnoreCase);
            IntPtr lv = GetDesktopListViewHandle();
            if (lv == IntPtr.Zero) return map;

            int count = SendMessage(lv, LVM_GETITEMCOUNT, IntPtr.Zero, IntPtr.Zero).ToInt32();
            if (count <= 0) return map;

            uint pid;
            GetWindowThreadProcessId(lv, out pid);
            IntPtr hProc = OpenProcess(PROCESS_VM_OPERATION | PROCESS_VM_READ | PROCESS_VM_WRITE, false, pid);
            if (hProc == IntPtr.Zero) return map;

            IntPtr remoteMem = IntPtr.Zero;
            try
            {
                int lviSize = Marshal.SizeOf(typeof(LVITEMW));
                int textBytes = 520;
                int ptSize = Marshal.SizeOf(typeof(POINT));
                int totalBytes = lviSize + textBytes + ptSize + 16;

                remoteMem = VirtualAllocEx(hProc, IntPtr.Zero, new IntPtr(totalBytes), MEM_COMMIT, PAGE_READWRITE);
                if (remoteMem == IntPtr.Zero) return map;

                IntPtr remoteText = new IntPtr(remoteMem.ToInt64() + lviSize);
                IntPtr remotePt = new IntPtr(remoteText.ToInt64() + textBytes);

                byte[] lviBuf = new byte[lviSize];
                byte[] textBuf = new byte[textBytes];
                byte[] ptBuf = new byte[ptSize];

                for (int i = 0; i < count; i++)
                {
                    LVITEMW lvi = new LVITEMW();
                    lvi.mask = LVIF_TEXT;
                    lvi.iItem = i;
                    lvi.iSubItem = 0;
                    lvi.pszText = remoteText;
                    lvi.cchTextMax = 256;

                    IntPtr localPtr = Marshal.AllocHGlobal(lviSize);
                    try
                    {
                        Marshal.StructureToPtr(lvi, localPtr, false);
                        Marshal.Copy(localPtr, lviBuf, 0, lviSize);
                    }
                    finally { Marshal.FreeHGlobal(localPtr); }

                    IntPtr written;
                    WriteProcessMemory(hProc, remoteMem, lviBuf, new IntPtr(lviSize), out written);
                    int chars = SendMessage(lv, LVM_GETITEMTEXTW, new IntPtr(i), remoteMem).ToInt32();

                    string name = "";
                    if (chars > 0)
                    {
                        IntPtr read;
                        if (ReadProcessMemory(hProc, remoteText, textBuf, new IntPtr(Math.Min(textBytes, chars * 2)), out read))
                        {
                            name = Encoding.Unicode.GetString(textBuf, 0, Math.Min(textBytes, chars * 2)).TrimEnd('\0');
                        }
                    }

                    SendMessage(lv, LVM_GETITEMPOSITION, new IntPtr(i), remotePt);
                    IntPtr readPt;
                    if (!string.IsNullOrEmpty(name) && ReadProcessMemory(hProc, remotePt, ptBuf, new IntPtr(ptSize), out readPt))
                    {
                        int x = BitConverter.ToInt32(ptBuf, 0);
                        int y = BitConverter.ToInt32(ptBuf, 4);
                        if (!map.ContainsKey(name))
                        {
                            map[name] = new System.Drawing.Point(x, y);
                        }
                    }
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
            finally
            {
                if (remoteMem != IntPtr.Zero) VirtualFreeEx(hProc, remoteMem, IntPtr.Zero, MEM_RELEASE);
                CloseHandle(hProc);
            }
            return map;
        }

        private static int FindRestoredListViewIndex(Dictionary<string, int> nameToIdx, DockItemConfig item)
        {
            if (nameToIdx == null || item == null) return -1;
            int idx;
            if (!string.IsNullOrEmpty(item.Name) && nameToIdx.TryGetValue(item.Name, out idx)) return idx;
            if (!string.IsNullOrEmpty(item.Name) && nameToIdx.TryGetValue(item.Name + ".exe", out idx)) return idx;
            if (!string.IsNullOrEmpty(item.OriginalDesktopPath))
            {
                string noExt = Path.GetFileNameWithoutExtension(item.OriginalDesktopPath);
                if (!string.IsNullOrEmpty(noExt) && nameToIdx.TryGetValue(noExt, out idx)) return idx;
                string fn = Path.GetFileName(item.OriginalDesktopPath);
                if (!string.IsNullOrEmpty(fn) && nameToIdx.TryGetValue(fn, out idx)) return idx;
            }
            if (!string.IsNullOrEmpty(item.Path))
            {
                string noExt = Path.GetFileNameWithoutExtension(item.Path);
                if (!string.IsNullOrEmpty(noExt) && nameToIdx.TryGetValue(noExt, out idx)) return idx;
                string fn = Path.GetFileName(item.Path);
                if (!string.IsNullOrEmpty(fn) && nameToIdx.TryGetValue(fn, out idx)) return idx;
            }
            return -1;
        }

        private static void ReadDesktopListViewSnapshot(
            IntPtr lv, IntPtr hProc, IntPtr remoteMem, IntPtr remoteText, IntPtr remotePt,
            int lviSize, int textBytes, int ptSize,
            out Dictionary<string, int> nameToIdx,
            out Dictionary<int, System.Drawing.Point> idxToPos)
        {
            nameToIdx = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            idxToPos = new Dictionary<int, System.Drawing.Point>();

            int count = SendMessage(lv, LVM_GETITEMCOUNT, IntPtr.Zero, IntPtr.Zero).ToInt32();
            byte[] lviBuf = new byte[lviSize];
            byte[] textBuf = new byte[textBytes];
            byte[] ptBuf = new byte[ptSize];

            for (int i = 0; i < count; i++)
            {
                LVITEMW lvi = new LVITEMW { mask = LVIF_TEXT, iItem = i, iSubItem = 0, pszText = remoteText, cchTextMax = 256 };
                IntPtr localPtr = Marshal.AllocHGlobal(lviSize);
                try { Marshal.StructureToPtr(lvi, localPtr, false); Marshal.Copy(localPtr, lviBuf, 0, lviSize); }
                finally { Marshal.FreeHGlobal(localPtr); }

                IntPtr written;
                WriteProcessMemory(hProc, remoteMem, lviBuf, new IntPtr(lviSize), out written);
                int chars = SendMessage(lv, LVM_GETITEMTEXTW, new IntPtr(i), remoteMem).ToInt32();
                string name = "";
                if (chars > 0)
                {
                    IntPtr read;
                    if (ReadProcessMemory(hProc, remoteText, textBuf, new IntPtr(Math.Min(textBytes, chars * 2)), out read))
                    {
                        name = Encoding.Unicode.GetString(textBuf, 0, Math.Min(textBytes, chars * 2)).TrimEnd('\0');
                    }
                }

                SendMessage(lv, LVM_GETITEMPOSITION, new IntPtr(i), remotePt);
                IntPtr readPt;
                int x = 0, y = 0;
                if (ReadProcessMemory(hProc, remotePt, ptBuf, new IntPtr(ptSize), out readPt))
                {
                    x = BitConverter.ToInt32(ptBuf, 0);
                    y = BitConverter.ToInt32(ptBuf, 4);
                }

                idxToPos[i] = new System.Drawing.Point(x, y);
                if (!string.IsNullOrEmpty(name) && !nameToIdx.ContainsKey(name))
                {
                    nameToIdx[name] = i;
                }
            }
        }

        private static void ApplyPosition(IntPtr lv, IntPtr hProc, IntPtr remotePt, int lvIdx, int x, int y)
        {
            byte[] setBuf = new byte[8];
            Array.Copy(BitConverter.GetBytes(x), 0, setBuf, 0, 4);
            Array.Copy(BitConverter.GetBytes(y), 0, setBuf, 4, 4);
            IntPtr wr;
            WriteProcessMemory(hProc, remotePt, setBuf, new IntPtr(8), out wr);
            SendMessage(lv, LVM_SETITEMPOSITION32, new IntPtr(lvIdx), remotePt);
        }

        public static void RestorePositionsOnDesktop(List<DockItemConfig> restoredItems)
        {
            RestorePositionsOnDesktop(restoredItems, null);
        }

        public static void RestorePositionsOnDesktop(List<DockItemConfig> restoredItems, List<string> actualRestoredPaths)
        {
            DesktopLayoutManager.RestoreDesktopLayoutStrict(restoredItems, actualRestoredPaths);
        }
    }

    internal static class StartupHelper
    {
        private const string RegKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "GlassDeskSuite";

        public static bool IsEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RegKey, false))
                {
                    if (key == null) return false;
                    object val = key.GetValue(ValueName);
                    return val != null && !string.IsNullOrEmpty(val.ToString());
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool IsOwnedByGlassDesk()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RegKey, false))
                {
                    if (key == null) return false;
                    object val = key.GetValue(ValueName);
                    if (val == null) return false;
                    string s = val.ToString();
                    return s.IndexOf("GlassDesk", StringComparison.OrdinalIgnoreCase) >= 0;
                }
            }
            catch { return false; }
        }

        public static string GetRegisteredCommand()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RegKey, false))
                {
                    if (key == null) return "";
                    object val = key.GetValue(ValueName);
                    return val != null ? val.ToString() : "";
                }
            }
            catch { return ""; }
        }

        public static bool RemoveIfOwned()
        {
            if (!IsOwnedByGlassDesk()) return false;
            SetEnabled(false);
            return true;
        }

        public static void SetEnabled(bool enable)
        {
            string exePath = "";
            try { exePath = Process.GetCurrentProcess().MainModule.FileName; } catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
            SetEnabledForExe(enable, exePath);
        }

        public static void SetEnabledForExe(bool enable, string exePath)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RegKey, true))
                {
                    if (key == null) return;
                    if (enable && !string.IsNullOrEmpty(exePath))
                    {
                        key.SetValue(ValueName, "\"" + exePath + "\" --autostart");
                    }
                    else
                    {
                        key.DeleteValue(ValueName, false);
                    }
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
        }
    }

    internal class SimpleInputDialog : Window
    {
        private TextBox _textBox;
        public string InputText { get; private set; }

        public SimpleInputDialog(string title, string prompt, string defaultValue)
        {
            Title = title;
            Width = 340;
            Height = 160;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            Background = new SolidColorBrush(MediaColor.FromRgb(248, 245, 255));

            StackPanel sp = new StackPanel { Margin = new Thickness(16) };
            sp.Children.Add(new TextBlock
            {
                Text = prompt,
                FontSize = 13,
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                Foreground = new SolidColorBrush(MediaColor.FromRgb(42, 24, 72)),
                Margin = new Thickness(0, 0, 0, 8)
            });

            _textBox = new TextBox
            {
                Text = defaultValue ?? "",
                FontSize = 13,
                Padding = new Thickness(6, 4, 6, 4),
                Margin = new Thickness(0, 0, 0, 14)
            };
            sp.Children.Add(_textBox);

            StackPanel btnRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };

            Button okBtn = new Button
            {
                Content = L.T("ok"),
                Width = 74,
                Height = 28,
                IsDefault = true,
                Margin = new Thickness(0, 0, 8, 0),
                Background = new SolidColorBrush(MediaColor.FromRgb(148, 108, 224)),
                Foreground = MediaBrushes.White,
                BorderThickness = new Thickness(0)
            };
            okBtn.Click += delegate
            {
                InputText = (_textBox.Text ?? "").Trim();
                DialogResult = true;
                Close();
            };

            Button cancelBtn = new Button { Content = L.T("cancel"), Width = 74, Height = 28, IsCancel = true };
            btnRow.Children.Add(okBtn);
            btnRow.Children.Add(cancelBtn);
            sp.Children.Add(btnRow);

            Content = sp;
            Loaded += delegate { _textBox.Focus(); _textBox.SelectAll(); };
        }
    }

    #endregion
}
