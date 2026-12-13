using System.Runtime.Serialization;

namespace GlassDesk
{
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
}
