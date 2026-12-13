[assembly: System.Reflection.AssemblyTitle("GlassDesk Widgets")]
[assembly: System.Reflection.AssemblyProduct("GlassDesk Widgets")]
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("GlassDesk.Tests")]
[assembly: System.Reflection.AssemblyVersion(GlassDesk.AppInfo.Version + ".0")]
[assembly: System.Reflection.AssemblyFileVersion(GlassDesk.AppInfo.Version + ".0")]

namespace GlassDesk
{
    public static class AppInfo
    {
        public const string Version = "2.10.0";
        public const string ShortVersion = "v" + Version;
        public const string GitHubOwner = "zhouSindex";
        public const string GitHubRepo = "GlassDesk-Widgets";
        public const string UserAgent = "GlassDesk-Widgets/" + Version;
    }
}
