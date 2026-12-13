using System.Runtime.Serialization;

namespace GlassDesk
{
    [DataContract]
    public class DockItemConfig : IExtensibleDataObject
    {
        private ExtensionDataObject _extData;
        public ExtensionDataObject ExtensionData { get { return _extData; } set { _extData = value; } }

        [DataMember(EmitDefaultValue = false)]
        public string Kind { get; set; }
        public bool IsFileSystem { get { return string.IsNullOrEmpty(Kind) || Kind == "FileSystem"; } }
        public bool CanOperate { get { return IsFileSystem || SystemItems.Known(Kind); } }
        public string DisplayName { get { return IsFileSystem ? Name : SystemItems.Label(Kind); } }
        public string StableKey { get { return IsFileSystem ? Path : "system:" + Kind; } }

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
        public string ImportMode { get; set; } // "keep_on_desktop" | "hide_on_desktop" | "move_to_dock" | "manual"

        // Launch overrides must never change ownership of the original desktop item.
        [DataMember(EmitDefaultValue = false)]
        public DockLaunchOptions LaunchOptions { get; set; }

        internal DockItemConfig CopyForImport() { return (DockItemConfig)MemberwiseClone(); }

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
}
