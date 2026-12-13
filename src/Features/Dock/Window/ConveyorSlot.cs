using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace GlassDesk
{
    internal class ConveyorSlot
    {
        public int SlotIndex { get; set; }
        public DockItemConfig Item { get; set; }
        public Border Root { get; set; }
        public TranslateTransform Translate { get; set; }
        public ScaleTransform IconScale { get; set; }
        public Border HighlightBg { get; set; }
        public TextBlock Label { get; set; }
        public UIElement ReflectionHost { get; set; }
        public TranslateTransform MediumWaveTransform { get; set; }
        public TranslateTransform[] RippleSliceTransforms { get; set; }
        public Border RunningDot { get; set; }
        public BtthHoverRingElement BtthHover { get; set; }
        public double BaseX { get; set; }
    }
}
