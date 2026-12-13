using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace GlassDesk
{
    public enum EasterEggShowKind
    {
        CreeperBlast,
        ChristmasTree,
        SpringDragon,
        StarryDayArmillary,
        StarryNightGalaxy,
        BtthLotus
    }

    public enum ShowPhase
    {
        Gather,
        Reveal,
        Build,
        PreClimax,
        Climax,
        Burst,
        Settle,
        Morph,
        Hold,
        Scatter
    }

    internal sealed class BlastIconSnapshot
    {
        public BitmapSource Image;
        public double ScreenX;
        public double ScreenY;
        public double Width;
        public double Height;
    }
}
