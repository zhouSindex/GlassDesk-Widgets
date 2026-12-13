using System;
using System.Diagnostics;
using System.Windows.Media.Animation;
using Forms = System.Windows.Forms;

namespace GlassDesk
{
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
}
