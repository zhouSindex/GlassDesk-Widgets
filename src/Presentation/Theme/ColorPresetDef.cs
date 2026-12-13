namespace GlassDesk
{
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
}
