using System;
using System.Windows.Media;

namespace GlassDesk
{
    /// <summary>
    /// Strict user-gated 3-act clock for BTTH Flame Lotus entrance:
    /// - Enter (0..3.20s) -> Wait (t >= 3.20s indefinitely, ZERO timer auto-advance!)
    /// - Only a fresh Left-Button-Down edge in Wait commits ClickSec and begins Transform, Triple Seal Gates &amp; Homing (6.40s).
    /// - v=0..2.82s preserves the exact original Click Burst + Double-Disc Axial Beam timing (never stretched!).
    /// - v=2.82..6.40s traverses Gate 1 (3.24s) -> Gate 2 (3.86s) -> Gate 3 (4.56s) -> continuous Hermite glide -> 100ms seated handoff (6.30..6.40s).
    /// - If the left button was already held down during arrival (e.g. from long-press replay),
    ///   NotifyLeftButtonReleased() must occur before a new press can commit.
    /// - Esc sets Skipped = true, finishing immediately without playing Transform.
    /// </summary>
    public sealed class BtthEntranceGate
    {
        public const double ArrivalSec = 3.20;
        public const double DescentSec = 5.80;
        public const double HandoffStartVSec = 5.70;

        public double ClickSec { get; private set; }
        public bool Skipped { get; private set; }
        public bool RequireReleaseBeforeConfirm { get; private set; }

        public BtthEntranceGate(bool leftButtonAlreadyDown)
        {
            ClickSec = -1.0;
            Skipped = false;
            RequireReleaseBeforeConfirm = leftButtonAlreadyDown;
        }

        public void NotifyLeftButtonReleased()
        {
            RequireReleaseBeforeConfirm = false;
        }

        public bool TryPress(double t)
        {
            if (Skipped || ClickSec >= 0.0) return false;
            if (RequireReleaseBeforeConfirm) return false;
            if (t < ArrivalSec) return false;
            ClickSec = t;
            return true;
        }

        public void Skip()
        {
            Skipped = true;
        }

        public bool IsDone(double t)
        {
            if (Skipped) return true;
            return (ClickSec >= 0.0 && t >= ClickSec + DescentSec);
        }

        public BtthStagePhase GetPhase(double t)
        {
            if (IsDone(t)) return BtthStagePhase.Docked;
            if (t < ArrivalSec) return BtthStagePhase.Enter;
            return (ClickSec < 0.0) ? BtthStagePhase.Wait : BtthStagePhase.Transform;
        }

        /// <summary>
        /// Material curve parameter tau in [0..4.50]:
        /// Enter: 1.05 * t / 3.20; Wait: constant 1.05 forever;
        /// Transform v=0..2.82s: exact legacy 1.05 + 3.45 * v / 4.00 (never stretched!);
        /// Transform v=2.82..3.42s: smooth handoff 3.48225 -> 4.50 as Triple Seal Gates take over.
        /// </summary>
        public double GetMaterialTau(double t)
        {
            if (IsDone(t)) return 4.50;
            if (t < ArrivalSec) return 1.05 * Math.Max(0.0, t) / ArrivalSec;
            if (ClickSec < 0.0) return 1.05;
            double v = Math.Max(0.0, t - ClickSec);
            if (v <= BtthTripleGateFx.EntryVSec)
            {
                return 1.05 + 3.45 * v / 4.00;
            }
            double u = Math.Min(1.0, (v - BtthTripleGateFx.EntryVSec) / 0.60);
            return 3.48225 + (4.50 - 3.48225) * u;
        }

        public double GetDockCrossfadeWeight(double t)
        {
            if (Skipped) return 1.0;
            if (ClickSec < 0.0) return 0.0;
            double v = t - ClickSec;
            if (v <= HandoffStartVSec) return 0.0;
            if (v >= DescentSec) return 1.0;
            double u = (v - HandoffStartVSec) / (DescentSec - HandoffStartVSec);
            return u * u * (3.0 - 2.0 * u);
        }
    }
}
