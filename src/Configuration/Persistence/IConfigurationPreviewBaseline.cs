namespace GlassDesk
{
    // Restore only fields affected by preview on a private serialization copy.
    // Never write to the live configuration or start UI work here.
    internal interface IConfigurationPreviewBaseline
    {
        void RestoreData(GlassDeskConfig cfg);
    }
}
