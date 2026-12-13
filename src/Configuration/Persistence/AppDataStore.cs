using System;
using System.IO;
using System.Text;
using System.Windows.Threading;

namespace GlassDesk
{
    public static partial class AppDataStore
    {
        public const int CurrentConfigSchemaVersion = 3;

        // Test/sandbox override (null in normal production execution -> uses %AppData%\GlassDesk)
        public static string DataDirOverride { get; set; }

        public static bool ConfigRecoveredFromBackup { get; private set; }
        public static bool ConfigReadOnlyBecauseNewerSchema { get; private set; }
        public static bool ConfigRecoveryLockActive { get; private set; }
        public static string ConfigCorruptQuarantinePath { get; private set; }
        public static string LastLoadWarning { get; private set; }
        public static string LastSaveError { get; private set; }

        public static void ResetDiagnosticFlags()
        {
            ConfigRecoveredFromBackup = false;
            ConfigReadOnlyBecauseNewerSchema = false;
            ConfigRecoveryLockActive = false;
            ConfigCorruptQuarantinePath = "";
            LastLoadWarning = "";
            LastSaveError = "";
        }

        public static void ClearRecoveryLockForExplicitSave()
        {
            ConfigRecoveryLockActive = false;
        }

        public static string DataDir
        {
            get
            {
                string dir = !string.IsNullOrWhiteSpace(DataDirOverride)
                    ? DataDirOverride
                    : Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                        "GlassDesk");
                if (!Directory.Exists(dir))
                {
                    try { Directory.CreateDirectory(dir); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
                }
                return dir;
            }
        }

        public static string ConfigPath
        {
            get { return Path.Combine(DataDir, "config.json"); }
        }

        public static string ConfigBackupPath
        {
            get { return Path.Combine(DataDir, "config.json.bak"); }
        }

        public static string ManagedShortcutsDir
        {
            get
            {
                string dir = Path.Combine(DataDir, "shortcuts");
                if (!Directory.Exists(dir))
                {
                    try { Directory.CreateDirectory(dir); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
                }
                return dir;
            }
        }

        public static string ThemesDir
        {
            get
            {
                string dir = Path.Combine(DataDir, "themes");
                if (!Directory.Exists(dir))
                {
                    try { Directory.CreateDirectory(dir); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
                }
                return dir;
            }
        }

        public static string StorePreviewCacheDir
        {
            get
            {
                string dir = Path.Combine(Path.Combine(DataDir, "cache"), "store_preview");
                if (!Directory.Exists(dir))
                {
                    try { Directory.CreateDirectory(dir); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
                }
                return dir;
            }
        }

        public static string RecoveryIndexPath
        {
            get { return Path.Combine(DataDir, "recovery_index.json"); }
        }

        public static string InstanceLockPath
        {
            get { return Path.Combine(DataDir, "instance.lock.json"); }
        }

        private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);

        public static void EnsureDirectory(string path)
        {
            try
            {
                if (!string.IsNullOrEmpty(path) && !Directory.Exists(path))
                {
                    Directory.CreateDirectory(path);
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
        }

        private static readonly object SaveIoLock = new object();
        private static DispatcherTimer _deferredSaveTimer;
        private static GlassDeskConfig _pendingSaveCfg;
        private static int _suppressSaveDepth = 0;
        private static long _saveSequence = 0;
        private static long _lastCommittedSaveSeq = 0;

        internal static bool HasSystemPreview;
        internal static GlassDeskConfig EditingConfig;
        internal static IConfigurationPreviewBaseline EditingBaseline;
    }
}
