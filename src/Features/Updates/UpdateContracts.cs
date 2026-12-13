using System;
using System.Collections.Generic;
using System.Runtime.Serialization;
using System.Windows;

namespace GlassDesk
{
    [DataContract]
    internal class GitHubAssetDto
    {
        [DataMember(Name = "name")]
        public string Name { get; set; }

        [DataMember(Name = "browser_download_url")]
        public string BrowserDownloadUrl { get; set; }

        [DataMember(Name = "size")]
        public long Size { get; set; }
    }

    [DataContract]
    internal class GitHubReleaseDto
    {
        [DataMember(Name = "tag_name")]
        public string TagName { get; set; }

        [DataMember(Name = "name")]
        public string Name { get; set; }

        [DataMember(Name = "body")]
        public string Body { get; set; }

        [DataMember(Name = "draft")]
        public bool Draft { get; set; }

        [DataMember(Name = "prerelease")]
        public bool Prerelease { get; set; }

        [DataMember(Name = "assets")]
        public List<GitHubAssetDto> Assets { get; set; }
    }

    [DataContract]
    public class PendingUpdateHealthRecord
    {
        [DataMember(Name = "token")]
        public string Token { get; set; }

        [DataMember(Name = "targetExe")]
        public string TargetExe { get; set; }

        [DataMember(Name = "backupExe")]
        public string BackupExe { get; set; }

        [DataMember(Name = "fromVersion")]
        public string FromVersion { get; set; }

        [DataMember(Name = "toVersion")]
        public string ToVersion { get; set; }

        [DataMember(Name = "createdUtc")]
        public string CreatedUtc { get; set; }

        [DataMember(Name = "launchAttempts")]
        public int LaunchAttempts { get; set; }
    }

    internal class DiscoveredRelease
    {
        public string TagName;
        public Version ParsedVersion;
        public string DownloadUrl;
        public string AssetName;
        public bool IsZip;
        public string ExpectedSha256;
        public string ChecksumAssetUrl;
        public string ChecksumText;
        public string ReleaseBody;
        public bool MetadataFromDirectGitHub;
        public bool ChecksumFromDirectGitHub;
    }
}
