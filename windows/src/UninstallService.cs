using System;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace FastAgent
{
    internal static class UninstallService
    {
        private const string ProductName = "Rivo Launcher";

        public static string InstallRoot
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "FastAgent");
            }
        }

        public static string AppDirectory
        {
            get { return Path.Combine(InstallRoot, "app"); }
        }

        public static void Schedule(int launcherProcessId)
        {
            if (launcherProcessId <= 0)
            {
                throw new ArgumentOutOfRangeException("launcherProcessId");
            }

            string desktop = Environment.GetFolderPath(
                Environment.SpecialFolder.DesktopDirectory);
            string programs = Environment.GetFolderPath(
                Environment.SpecialFolder.Programs);
            string applicationData = Environment.GetFolderPath(
                Environment.SpecialFolder.ApplicationData);
            string scriptPath = Path.Combine(
                Path.GetTempPath(),
                "RivoLauncher-uninstall-" +
                Guid.NewGuid().ToString("N") +
                ".ps1");
            string script = BuildCleanupScript(
                launcherProcessId,
                desktop,
                programs,
                applicationData,
                scriptPath);
            File.WriteAllText(scriptPath, script, new UTF8Encoding(true));

            ProcessStartInfo startInfo = new ProcessStartInfo();
            startInfo.FileName = WindowsPowerShell.Path;
            startInfo.Arguments =
                "-NoProfile -NonInteractive -ExecutionPolicy Bypass " +
                "-WindowStyle Hidden -File \"" +
                scriptPath.Replace("\"", "\\\"") +
                "\"";
            startInfo.UseShellExecute = false;
            startInfo.CreateNoWindow = true;
            startInfo.WindowStyle = ProcessWindowStyle.Hidden;
            if (Process.Start(startInfo) == null)
            {
                throw new UserFacingException("无法启动卸载组件，请稍后重试。");
            }
        }

        private static string BuildCleanupScript(
            int launcherProcessId,
            string desktop,
            string programs,
            string applicationData,
            string scriptPath)
        {
            string desktopShortcut = Path.Combine(
                desktop,
                ProductName + ".lnk");
            string previousShortcut = Path.Combine(
                desktop,
                ProductName + ".exe.lnk");
            string legacyShortcut = Path.Combine(desktop, "极速 Agent.lnk");
            string startMenuDirectory = Path.Combine(programs, ProductName);
            string startMenuShortcut = Path.Combine(
                programs,
                ProductName + ".lnk");
            string startMenuLegacyShortcut = Path.Combine(
                programs,
                ProductName + ".exe.lnk");
            string taskbarDirectory = Path.Combine(
                applicationData,
                "Microsoft",
                "Internet Explorer",
                "Quick Launch",
                "User Pinned",
                "TaskBar");
            string chatGptShortcut = Path.Combine(desktop, "ChatGPT.lnk");
            string claudeShortcut = Path.Combine(desktop, "Claude Code.lnk");
            string clientIconDirectory = Path.Combine(
                Environment.GetFolderPath(
                    Environment.SpecialFolder.LocalApplicationData),
                "Erised AI Client Shortcuts");
            string temporaryData = Path.Combine(
                Path.GetTempPath(),
                "FastAgent");
            string codexCliBin = Path.Combine(
                InstallRoot,
                "tools",
                "codex-cli",
                "bin");

            return
                "$ErrorActionPreference = 'SilentlyContinue'\r\n" +
                "$launcherPid = " + launcherProcessId + "\r\n" +
                "$installRoot = '" + Quote(InstallRoot) + "'\r\n" +
                "$desktopShortcut = '" + Quote(desktopShortcut) + "'\r\n" +
                "$previousShortcut = '" + Quote(previousShortcut) + "'\r\n" +
                "$legacyShortcut = '" + Quote(legacyShortcut) + "'\r\n" +
                "$startMenuDirectory = '" + Quote(startMenuDirectory) + "'\r\n" +
                "$startMenuShortcut = '" + Quote(startMenuShortcut) + "'\r\n" +
                "$startMenuLegacyShortcut = '" + Quote(startMenuLegacyShortcut) + "'\r\n" +
                "$taskbarDirectory = '" + Quote(taskbarDirectory) + "'\r\n" +
                "$chatGptShortcut = '" + Quote(chatGptShortcut) + "'\r\n" +
                "$claudeShortcut = '" + Quote(claudeShortcut) + "'\r\n" +
                "$clientIconDirectory = '" + Quote(clientIconDirectory) + "'\r\n" +
                "$temporaryData = '" + Quote(temporaryData) + "'\r\n" +
                "$codexCliBin = '" + Quote(codexCliBin) + "'\r\n" +
                "$scriptPath = '" + Quote(scriptPath) + "'\r\n" +
                "try {\r\n" +
                "  $deadline = [DateTime]::UtcNow.AddSeconds(45)\r\n" +
                "  while ([DateTime]::UtcNow -lt $deadline) {\r\n" +
                "    if (-not (Get-Process -Id $launcherPid -ErrorAction SilentlyContinue)) { break }\r\n" +
                "    Start-Sleep -Milliseconds 250\r\n" +
                "  }\r\n" +
                "  foreach ($shortcut in @($desktopShortcut, $previousShortcut, $legacyShortcut, $startMenuShortcut, $startMenuLegacyShortcut)) {\r\n" +
                "    if (Test-Path -LiteralPath $shortcut) { Remove-Item -LiteralPath $shortcut -Force }\r\n" +
                "  }\r\n" +
                "  foreach ($name in @('Rivo Launcher.lnk', 'Rivo Launcher.exe.lnk', 'Erised AI Launcher.lnk', 'Erised AI Launcher.exe.lnk', '极速 Agent.lnk')) {\r\n" +
                "    $pinnedShortcut = Join-Path $taskbarDirectory $name\r\n" +
                "    if (Test-Path -LiteralPath $pinnedShortcut) { Remove-Item -LiteralPath $pinnedShortcut -Force }\r\n" +
                "  }\r\n" +
                "  if (Test-Path -LiteralPath $startMenuDirectory) {\r\n" +
                "    Remove-Item -LiteralPath $startMenuDirectory -Recurse -Force\r\n" +
                "  }\r\n" +
                "  Remove-Item -LiteralPath 'HKCU:\\Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\RivoLauncher' -Recurse -Force -ErrorAction SilentlyContinue\r\n" +
                "  Remove-Item -LiteralPath 'HKCU:\\Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\ErisedAILauncher' -Recurse -Force -ErrorAction SilentlyContinue\r\n" +
                "  Remove-Item -LiteralPath 'HKCU:\\Software\\Classes\\rivo-launcher' -Recurse -Force -ErrorAction SilentlyContinue\r\n" +
                "  Remove-Item -LiteralPath 'HKCU:\\Software\\Classes\\erised-launcher' -Recurse -Force -ErrorAction SilentlyContinue\r\n" +
                "  $envKey = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Environment', $true)\r\n" +
                "  if ($envKey) {\r\n" +
                "    $userPath = [string]$envKey.GetValue('Path', $null)\r\n" +
                "    if ($userPath) {\r\n" +
                "      $keptPath = @($userPath.Split(';') | Where-Object {\r\n" +
                "        if ([string]::IsNullOrWhiteSpace($_)) { return $false }\r\n" +
                "        $expanded = [Environment]::ExpandEnvironmentVariables($_.Trim().Trim('\"'))\r\n" +
                "        return $expanded.TrimEnd('\\') -ne $codexCliBin.TrimEnd('\\')\r\n" +
                "      })\r\n" +
                "      $updatedPath = $keptPath -join ';'\r\n" +
                "      if ($updatedPath -ne $userPath) {\r\n" +
                "        $envKey.SetValue('Path', $updatedPath, [Microsoft.Win32.RegistryValueKind]::ExpandString)\r\n" +
                "      }\r\n" +
                "    }\r\n" +
                "    $envKey.Close()\r\n" +
                "  }\r\n" +
                "  New-Item -ItemType Directory -Path $clientIconDirectory -Force | Out-Null\r\n" +
                "  $chatGptIcon = Join-Path $clientIconDirectory 'chatgpt.ico'\r\n" +
                "  $claudeIcon = Join-Path $clientIconDirectory 'claude.ico'\r\n" +
                "  $sourceChatGptIcon = Join-Path $installRoot 'icons\\chatgpt.ico'\r\n" +
                "  $sourceClaudeIcon = Join-Path $installRoot 'icons\\claude.ico'\r\n" +
                "  if (Test-Path -LiteralPath $sourceChatGptIcon) { Copy-Item -LiteralPath $sourceChatGptIcon -Destination $chatGptIcon -Force }\r\n" +
                "  if (Test-Path -LiteralPath $sourceClaudeIcon) { Copy-Item -LiteralPath $sourceClaudeIcon -Destination $claudeIcon -Force }\r\n" +
                "  $wsh = New-Object -ComObject WScript.Shell\r\n" +
                "  foreach ($clientShortcut in @($chatGptShortcut, $claudeShortcut)) {\r\n" +
                "    if (Test-Path -LiteralPath $clientShortcut) {\r\n" +
                "      try {\r\n" +
                "        $shortcut = $wsh.CreateShortcut($clientShortcut)\r\n" +
                "        if ($shortcut.IconLocation -like ($installRoot + '\\*')) {\r\n" +
                "          $replacementIcon = if ($clientShortcut -eq $chatGptShortcut) { $chatGptIcon } else { $claudeIcon }\r\n" +
                "          if (Test-Path -LiteralPath $replacementIcon) {\r\n" +
                "            $shortcut.IconLocation = $replacementIcon + ',0'\r\n" +
                "            $shortcut.Save()\r\n" +
                "          }\r\n" +
                "        }\r\n" +
                "      } catch {\r\n" +
                "      }\r\n" +
                "    }\r\n" +
                "  }\r\n" +
                "  for ($attempt = 0; $attempt -lt 40; $attempt++) {\r\n" +
                "    if (-not (Test-Path -LiteralPath $installRoot)) { break }\r\n" +
                "    Remove-Item -LiteralPath $installRoot -Recurse -Force\r\n" +
                "    if (Test-Path -LiteralPath $installRoot) { Start-Sleep -Milliseconds 250 }\r\n" +
                "  }\r\n" +
                "  if (Test-Path -LiteralPath $temporaryData) {\r\n" +
                "    Remove-Item -LiteralPath $temporaryData -Recurse -Force\r\n" +
                "  }\r\n" +
                "} catch {\r\n" +
                "} finally {\r\n" +
                "  Remove-Item -LiteralPath $scriptPath -Force\r\n" +
                "}\r\n";
        }

        private static string Quote(string value)
        {
            return value.Replace("'", "''");
        }
    }
}
