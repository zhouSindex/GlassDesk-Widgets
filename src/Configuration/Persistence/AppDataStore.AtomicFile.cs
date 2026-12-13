using System;
using System.IO;
using System.Threading;

namespace GlassDesk
{
    public static partial class AppDataStore
    {
        public static bool WriteFileAtomicWithReplace(string target, byte[] bytes, string backupPath, out string error)
        {
            error = "";
            if (string.IsNullOrWhiteSpace(target) || bytes == null || bytes.Length == 0)
            {
                error = "Invalid atomic write arguments";
                return false;
            }

            string parent = Path.GetDirectoryName(target);
            if (!string.IsNullOrEmpty(parent) && !Directory.Exists(parent))
            {
                try { Directory.CreateDirectory(parent); }
                catch (Exception ex) { error = ex.Message; return false; }
            }

            string tmp = target + ".tmp." + Guid.NewGuid().ToString("N");
            try
            {
                using (FileStream fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    fs.Write(bytes, 0, bytes.Length);
                    fs.Flush(true); // Flush OS file buffers directly to disk before atomic swap
                }

                for (int attempt = 0; attempt < 3; attempt++)
                {
                    try
                    {
                        if (File.Exists(target))
                        {
                            File.Replace(tmp, target, backupPath, true);
                        }
                        else
                        {
                            File.Move(tmp, target);
                        }
                        return true;
                    }
                    catch (IOException ex)
                    {
                        error = ex.Message;
                        if (attempt < 2) Thread.Sleep(45);
                    }
                    catch (UnauthorizedAccessException ex)
                    {
                        error = ex.Message;
                        if (attempt < 2) Thread.Sleep(45);
                    }
                }
                return false;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
            finally
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); }
                catch (Exception ex) { AppLog.Swallow(ex, "AtomicWrite.Cleanup"); }
            }
        }
    }
}
