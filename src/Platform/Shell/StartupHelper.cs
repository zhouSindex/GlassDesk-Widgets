using System;
using System.IO;
using Microsoft.Win32;

namespace GlassDesk
{
    internal static class StartupHelper
    {
        private const string RegKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "GlassDeskSuite";

        public static bool IsEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RegKey, false))
                {
                    if (key == null) return false;
                    object val = key.GetValue(ValueName);
                    return val != null && !string.IsNullOrEmpty(val.ToString());
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool IsOwnedByGlassDesk()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RegKey, false))
                {
                    if (key == null) return false;
                    object val = key.GetValue(ValueName);
                    if (val == null) return false;
                    string s = val.ToString();
                    return s.IndexOf("GlassDesk", StringComparison.OrdinalIgnoreCase) >= 0;
                }
            }
            catch { return false; }
        }

        public static string GetRegisteredCommand()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RegKey, false))
                {
                    if (key == null) return "";
                    object val = key.GetValue(ValueName);
                    return val != null ? val.ToString() : "";
                }
            }
            catch { return ""; }
        }

        public static bool RemoveIfOwned()
        {
            if (!IsOwnedByGlassDesk()) return false;
            return SetEnabled(false);
        }

        public static bool SetEnabled(bool enable)
        {
            return SetEnabledForExe(enable, System.Reflection.Assembly.GetEntryAssembly().Location);
        }

        public static bool SetEnabledForExe(bool enable, string exePath)
        {
            try { ChangeVerified(enable, exePath); return true; }
            catch (Exception ex) { AppLog.Warn("Startup", ex.Message, ex); return false; }
        }

        private static string ReadRaw(RegistryKey key)
        {
            object raw = key.GetValue(ValueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            if (raw != null && !(raw is string)) throw new IOException("Unexpected startup entry type.");
            return (string)raw;
        }

        private static void WriteChecked(RegistryKey key, string value, RegistryValueKind kind)
        {
            if (value == null) key.DeleteValue(ValueName, false);
            else key.SetValue(ValueName, value, kind);
            if (ReadRaw(key) != value || (value != null && key.GetValueKind(ValueName) != kind))
                throw new IOException("Startup entry verification failed.");
        }

        internal static Action ChangeVerified(bool enable, string exePath)
        {
            if (enable && string.IsNullOrWhiteSpace(exePath)) throw new IOException("Missing application path.");
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RegKey, true))
            {
                if (key == null) throw new IOException("HKCU Run key unavailable.");
                string old = ReadRaw(key);
                RegistryValueKind kind = old == null ? RegistryValueKind.String : key.GetValueKind(ValueName);
                string desired = enable ? "\"" + exePath + "\" --autostart" : null;
                Action rollback = delegate
                {
                    using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RegKey, true))
                    {
                        if (k == null) throw new IOException("HKCU Run key unavailable.");
                        string current = ReadRaw(k);
                        if (current != desired && current != old) throw new IOException("Startup entry changed externally.");
                        if (current != old || (old != null && k.GetValueKind(ValueName) != kind)) WriteChecked(k, old, kind);
                    }
                };
                try { WriteChecked(key, desired, RegistryValueKind.String); }
                catch (Exception ex)
                {
                    try { rollback(); }
                    catch (Exception undo) { throw new AggregateException(ex, undo); }
                    throw;
                }
                return rollback;
            }
        }
    }
}
