using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;

namespace GlassDesk
{
    public sealed partial class AiQuotaMonitorService
    {
        // ==================== ONE-CLICK ISOLATED OFFICIAL CLI LOGIN LAUNCHER ====================

        public static bool HasCredentialsForAccount(AiQuotaAccountConfig acc)
        {
            if (acc == null) return false;
            string pk = AiQuotaAccountConfig.NormalizeProviderKey(acc.ProviderKey);
            if (pk == KeyClaude) return !string.IsNullOrEmpty(ReadClaudeAccessToken(acc.ProfileDir));
            if (pk == KeyGemini)
            {
                if (acc.HasCachedSnapshot || !string.IsNullOrEmpty(acc.BoundEmail)) return true;
                if (string.IsNullOrEmpty(acc.ProfileDir) && !string.IsNullOrEmpty(FindAgyExecutable())) return true;
                return !string.IsNullOrEmpty(ReadGeminiAccessToken(acc.ProfileDir));
            }
            string tok, aid;
            ReadCodexCredentials(acc.ProfileDir, out tok, out aid);
            return !string.IsNullOrEmpty(tok);
        }

        public static string FindAgyExecutable()
        {
            try
            {
                string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) ?? "";
                if (!string.IsNullOrEmpty(localApp))
                {
                    string p1 = Path.Combine(localApp, "agy", "bin", "agy.exe");
                    if (File.Exists(p1)) return p1;
                }
                string home = GetHomeDir();
                if (!string.IsNullOrEmpty(home))
                {
                    string p2 = Path.Combine(home, ".local", "bin", "agy.exe");
                    if (File.Exists(p2)) return p2;
                }
                string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
                string[] dirs = pathEnv.Split(new char[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < dirs.Length; i++)
                {
                    string d = dirs[i].Trim().Trim('"');
                    if (string.IsNullOrEmpty(d)) continue;
                    string candExe = Path.Combine(d, "agy.exe");
                    if (File.Exists(candExe)) return candExe;
                    string candCmd = Path.Combine(d, "agy.cmd");
                    if (File.Exists(candCmd)) return candCmd;
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "AiQuotaMonitorService"); }
            return null;
        }

        private static bool TryRunProcessStdout(string fileName, string arguments, int timeoutMs, out string stdout)
        {
            stdout = "";
            if (string.IsNullOrEmpty(fileName)) return false;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = fileName,
                    Arguments = arguments ?? "",
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8
                };
                StringBuilder outSb = new StringBuilder();
                using (Process proc = new Process())
                {
                    proc.StartInfo = psi;
                    proc.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e)
                    {
                        if (e.Data != null) outSb.AppendLine(e.Data);
                    };
                    proc.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e)
                    {
                        // Drain stderr asynchronously to prevent pipe deadlocks
                    };
                    if (!proc.Start()) return false;
                    proc.BeginOutputReadLine();
                    proc.BeginErrorReadLine();
                    if (!proc.WaitForExit(timeoutMs))
                    {
                        try { proc.Kill(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AiQuotaMonitorService"); }
                        return false;
                    }
                    proc.WaitForExit();
                    stdout = outSb.ToString().Trim();
                    return proc.ExitCode == 0 && !string.IsNullOrEmpty(stdout);
                }
            }
            catch (Exception _swEx)
            {
                AppLog.Swallow(_swEx, "AiQuotaMonitorService");
                return false;
            }
        }

        /// <summary>
        /// Builds the safe PowerShell script launching the official CLI login flow inside an isolated profile directory
        /// (`CODEX_HOME`, `CLAUDE_CONFIG_DIR`, or `GEMINI_CLI_HOME`), or official Antigravity CLI (`agy login`) for personal Gemini.
        /// Directly unit-testable!
        /// </summary>
        public static string BuildIsolatedLoginPowerShellScript(string providerKey, string profileDir, string accountLabel)
        {
            string pk = AiQuotaAccountConfig.NormalizeProviderKey(providerKey);
            string safeDir = (profileDir ?? "").Replace("'", "''");
            string safeLbl = (string.IsNullOrWhiteSpace(accountLabel) ? GetDefaultDisplayName(pk) : accountLabel).Replace("'", "''");

            // Personal Gemini accounts now use Google's official Antigravity CLI (`agy login` + `agy usage --json`)
            // because Google retired personal accounts on legacy @google/gemini-cli (UNSUPPORTED_CLIENT).
            // For extra Gemini slots (!empty profileDir), switch Antigravity login cleanly so GlassDesk binds
            // that slot's Google email and caches its exact real 0%/remaining % + reset countdown!
            if (pk == KeyGemini)
            {
                bool isExtraSlot = !string.IsNullOrEmpty(safeDir);
                StringBuilder gsb = new StringBuilder();
                gsb.AppendLine("$Host.UI.RawUI.WindowTitle = 'GlassDesk · " + safeLbl + " 官方登录 (Antigravity CLI)'");
                gsb.AppendLine("Write-Host '======================================================' -ForegroundColor Cyan");
                gsb.AppendLine("Write-Host '  GlassDesk · Gemini / Antigravity 官方登录 · " + safeLbl + "' -ForegroundColor White");
                if (isExtraSlot)
                {
                    gsb.AppendLine("Write-Host '  提示：Antigravity 本机共用同一登录态，将先切换登录此副号以抓取精确余量与恢复时间。' -ForegroundColor Yellow");
                    gsb.AppendLine("Write-Host '  同步完成后 GlassDesk 会永久记住该副号的倒计时，之后您可随时切回主号！' -ForegroundColor Yellow");
                }
                else
                {
                    gsb.AppendLine("Write-Host '  谷歌个人账号现由官方 Antigravity CLI (agy) 提供实时 5h/7d 额度。' -ForegroundColor Yellow");
                    gsb.AppendLine("Write-Host '  登录完成后将自动检测实时余量并同步回桌面组件。' -ForegroundColor Yellow");
                }
                gsb.AppendLine("Write-Host '======================================================' -ForegroundColor Cyan");
                gsb.AppendLine("$agyExe = Join-Path $env:LOCALAPPDATA 'agy\\bin\\agy.exe'");
                gsb.AppendLine("if (-not (Test-Path $agyExe)) {");
                gsb.AppendLine("  $cmd = Get-Command agy -ErrorAction SilentlyContinue");
                gsb.AppendLine("  if ($cmd) { $agyExe = $cmd.Source }");
                gsb.AppendLine("}");
                gsb.AppendLine("if (-not (Test-Path $agyExe)) {");
                gsb.AppendLine("  Write-Host '未检测到 Antigravity CLI (agy)，正在通过谷歌官方脚本自动安装...' -ForegroundColor Green");
                gsb.AppendLine("  irm https://antigravity.google/cli/install.ps1 | iex");
                gsb.AppendLine("  $agyExe = Join-Path $env:LOCALAPPDATA 'agy\\bin\\agy.exe'");
                gsb.AppendLine("}");
                gsb.AppendLine("if (-not (Test-Path $agyExe)) {");
                gsb.AppendLine("  Write-Host '安装 agy 失败，请检查网络或代理后重试 (https://antigravity.google)。' -ForegroundColor Red");
                gsb.AppendLine("  Read-Host '按回车键关闭'");
                gsb.AppendLine("  exit 1");
                gsb.AppendLine("}");
                if (isExtraSlot)
                {
                    gsb.AppendLine("Write-Host '正在清除当前会话以便登录副号: agy logout ...' -ForegroundColor DarkYellow");
                    gsb.AppendLine("& $agyExe logout 2>$null | Out-Null");
                }
                gsb.AppendLine("Write-Host '正在启动官方浏览器授权登录: agy login ...' -ForegroundColor Cyan");
                gsb.AppendLine("& $agyExe login");
                gsb.AppendLine("Write-Host ''");
                gsb.AppendLine("& $agyExe login --status");
                gsb.AppendLine("Write-Host '正在读取当前实时余量 (agy usage):' -ForegroundColor Green");
                gsb.AppendLine("& $agyExe usage");
                gsb.AppendLine("Write-Host ''");
                gsb.AppendLine("Write-Host '完成！GlassDesk 桌面组件将立即记录此账号余量与恢复倒计时。' -ForegroundColor Green");
                gsb.AppendLine("Start-Sleep -Seconds 2");
                return gsb.ToString();
            }

            string envVar, cliCmd, npmPkg, loginCmd, hint;
            if (pk == KeyChatGpt)
            {
                envVar = "CODEX_HOME";
                cliCmd = "codex";
                npmPkg = "@openai/codex";
                loginCmd = "codex login";
                hint = "请在弹出的浏览器中登录您的 ChatGPT 账号，授权成功后关闭此窗口即可。";
            }
            else
            {
                envVar = "CLAUDE_CONFIG_DIR";
                cliCmd = "claude";
                npmPkg = "@anthropic-ai/claude-code";
                loginCmd = "claude";
                hint = "请在启动后按提示完成 Claude 登录（或输入 /login），成功后按 Ctrl+C 或关闭此窗口即可。";
            }

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("$Host.UI.RawUI.WindowTitle = 'GlassDesk · " + safeLbl + " 官方登录'");
            sb.AppendLine("Write-Host '======================================================' -ForegroundColor Cyan");
            sb.AppendLine("Write-Host '  GlassDesk 多账号隔离官方登录 · " + safeLbl + "' -ForegroundColor White");
            sb.AppendLine("Write-Host '  " + hint + "' -ForegroundColor Yellow");
            if (!string.IsNullOrEmpty(safeDir))
            {
                sb.AppendLine("New-Item -ItemType Directory -Force -Path '" + safeDir + "' | Out-Null");
                sb.AppendLine("$env:" + envVar + " = '" + safeDir + "'");
                sb.AppendLine("Write-Host ('  隔离凭据目录 (' + '" + envVar + "' + '): " + safeDir + "') -ForegroundColor DarkGray");
            }
            sb.AppendLine("Write-Host '======================================================' -ForegroundColor Cyan");
            sb.AppendLine("if (-not (Get-Command " + cliCmd + " -ErrorAction SilentlyContinue)) {");
            sb.AppendLine("  if (Get-Command npm -ErrorAction SilentlyContinue) {");
            sb.AppendLine("    Write-Host '未检测到 " + cliCmd + " CLI，正在通过官方 npm 自动安装 " + npmPkg + " ...' -ForegroundColor Green");
            sb.AppendLine("    npm install -g " + npmPkg);
            sb.AppendLine("  } else {");
            sb.AppendLine("    Write-Host '未检测到 Node.js / npm，请先安装 Node.js (https://nodejs.org) 后重试。' -ForegroundColor Red");
            sb.AppendLine("    Read-Host '按回车键关闭'");
            sb.AppendLine("    exit 1");
            sb.AppendLine("  }");
            sb.AppendLine("}");
            sb.AppendLine("Write-Host '正在启动官方登录流程: " + loginCmd + " ...' -ForegroundColor Cyan");
            sb.AppendLine(loginCmd);
            sb.AppendLine("Write-Host ''");
            sb.AppendLine("Write-Host '登录流程已结束，GlassDesk 将自动刷新您的余量！' -ForegroundColor Green");
            sb.AppendLine("Start-Sleep -Seconds 2");
            return sb.ToString();
        }

        public static bool LaunchOfficialAccountLogin(AiQuotaAccountConfig acc, Action onProcessExited, out string errorMsg)
        {
            errorMsg = "";
            if (acc == null) { errorMsg = "Account is null"; return false; }
            try
            {
                if (!string.IsNullOrEmpty(acc.ProfileDir))
                {
                    AppDataStore.EnsureDirectory(acc.ProfileDir);
                }
                string scriptText = BuildIsolatedLoginPowerShellScript(acc.ProviderKey, acc.ProfileDir, acc.Label);
                string scriptPath = Path.Combine(Path.GetTempPath(), "glassdesk_login_" + acc.Id + ".ps1");
                File.WriteAllText(scriptPath, scriptText, new UTF8Encoding(true)); // UTF-8 BOM for Windows PowerShell 5.1 CJK safety!

                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = "-NoLogo -ExecutionPolicy Bypass -File \"" + scriptPath + "\"",
                    UseShellExecute = true
                };
                Process proc = Process.Start(psi);
                if (proc != null)
                {
                    ThreadPool.QueueUserWorkItem(delegate
                    {
                        try
                        {
                            proc.WaitForExit();
                            try { File.Delete(scriptPath); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AiQuotaMonitorService"); }
                        }
                        catch (Exception _swEx) { AppLog.Swallow(_swEx, "AiQuotaMonitorService"); }
                        finally
                        {
                            if (onProcessExited != null)
                            {
                                try { onProcessExited(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AiQuotaMonitorService"); }
                            }
                        }
                    });
                }
                return true;
            }
            catch (Exception ex)
            {
                AppLog.Swallow(ex, "AiQuotaMonitorService");
                errorMsg = ex.Message;
                return false;
            }
        }
    }
}
