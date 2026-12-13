using System;
using System.Runtime.Serialization;

namespace GlassDesk
{
    [DataContract]
    public sealed class FontChoice
    {
        [DataMember] public string Family = "";
        [DataMember] public int Scale = 100;
        [DataMember] public int Weight = 400;
        public FontChoice Copy()
        {
            return new FontChoice { Family = Family ?? "", Scale = Scale == 0 ? 100 : Math.Max(85, Math.Min(130, Scale)),
                Weight = Weight == 500 || Weight == 600 ? Weight : 400 };
        }
        internal bool Same(FontChoice other)
        {
            return other != null && Family == other.Family && Scale == other.Scale && Weight == other.Weight;
        }
    }

    [DataContract]
    public sealed class TypographySettings
    {
        [DataMember] public FontChoice Body = new FontChoice();
        [DataMember] public FontChoice Icons;
        [DataMember] public FontChoice Numbers;

        public TypographySettings Copy()
        {
            return new TypographySettings { Body = (Body ?? new FontChoice()).Copy(),
                Icons = Icons == null ? null : Icons.Copy(), Numbers = Numbers == null ? null : Numbers.Copy() };
        }
        public bool Same(TypographySettings other)
        {
            if (other == null) other = new TypographySettings();
            return Body.Same(other.Body) && (Icons == null ? other.Icons == null : Icons.Same(other.Icons))
                && (Numbers == null ? other.Numbers == null : Numbers.Same(other.Numbers));
        }
        internal FontChoice For(int role) { return (role == 1 ? Icons : role == 2 ? Numbers : null) ?? Body; }
    }
}
