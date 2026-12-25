using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using Microsoft.Win32;

namespace QuickTranslateTR
{
    public static class SetupHelper
    {
        public const string AppId = "QuickTranslateTR";
        public const string DisplayName = "QuickTranslate TR";
        public const string AppVersion = "1.2.0";
        public const string Publisher = "OpenQuickTranslator";
        public const string RunRegistryPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
        public const string UninstallRegistryPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\QuickTranslateTR";

        public static string DefaultInstallDir
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Programs",
                    AppId);
            }
        }

        public static string StartMenuShortcutPath
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                    DisplayName + ".lnk");
            }
        }

        public static string DesktopShortcutPath
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                    DisplayName + ".lnk");
            }
        }

        public static bool IsAutoStartEnabled()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, false))
                {
                    return key != null && key.GetValue(AppId) != null;
                }
            }
            catch
            {
                return false;
            }
        }

        public static void SetAutoStart(bool enable, string exePath = null)
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, true))
                {
                    if (key == null) return;
                    if (enable)
                    {
                        string target = string.IsNullOrWhiteSpace(exePath)
                            ? Assembly.GetExecutingAssembly().Location
                            : exePath;
                        key.SetValue(AppId, "\"" + target + "\"");
                    }
                    else
                    {
                        key.DeleteValue(AppId, false);
                    }
                }
            }
            catch { }
        }

        public static void CreateShortcut(string shortcutPath, string targetExePath, string arguments, string description)
        {
            try
            {
                string dir = Path.GetDirectoryName(shortcutPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null) return;

                object shell = Activator.CreateInstance(shellType);
                object shortcut = shellType.InvokeMember(
                    "CreateShortcut",
                    BindingFlags.InvokeMethod,
                    null,
                    shell,
                    new object[] { shortcutPath });

                Type scType = shortcut.GetType();
                scType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, new object[] { targetExePath });
                if (!string.IsNullOrEmpty(arguments))
                {
                    scType.InvokeMember("Arguments", BindingFlags.SetProperty, null, shortcut, new object[] { arguments });
                }
                scType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, shortcut, new object[] { Path.GetDirectoryName(targetExePath) });
                scType.InvokeMember("Description", BindingFlags.SetProperty, null, shortcut, new object[] { description });
                scType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, shortcut, new object[] { targetExePath + ",0" });
                scType.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
            }
            catch { }
        }

        public static void RegisterUninstaller(string installedExePath)
        {
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(UninstallRegistryPath))
                {
                    if (key == null) return;
                    key.SetValue("DisplayName", DisplayName);
                    key.SetValue("DisplayVersion", AppVersion);
                    key.SetValue("Publisher", Publisher);
                    key.SetValue("DisplayIcon", "\"" + installedExePath + "\",0");
                    key.SetValue("InstallLocation", Path.GetDirectoryName(installedExePath) ?? string.Empty);
                    key.SetValue("UninstallString", "\"" + installedExePath + "\" --uninstall");
                    key.SetValue("QuietUninstallString", "\"" + installedExePath + "\" --uninstall-silent");
                    key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                    key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                    key.SetValue("EstimatedSize", 160, RegistryValueKind.DWord);
                }
            }
            catch { }
        }

        public static void StopOtherRunningInstances()
        {
            int currentPid = Process.GetCurrentProcess().Id;
            try
            {
                foreach (var proc in Process.GetProcessesByName("QuickTranslateTR"))
                {
                    try
                    {
                        if (proc.Id != currentPid)
                        {
                            proc.Kill();
                            proc.WaitForExit(2000);
                        }
                    }
                    catch { }
                    finally
                    {
                        proc.Dispose();
                    }
                }
            }
            catch { }
        }

        public static void RunUninstall(bool silent)
        {
            if (!silent)
            {
                var confirm = MessageBox.Show(
                    "Uninstall QuickTranslate TR from your computer?",
                    "Uninstall QuickTranslate TR",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);

                if (confirm != MessageBoxResult.Yes)
                {
                    return;
                }
            }

            StopOtherRunningInstances();
            SetAutoStart(false);

            try { if (File.Exists(StartMenuShortcutPath)) File.Delete(StartMenuShortcutPath); } catch { }
            try { if (File.Exists(DesktopShortcutPath)) File.Delete(DesktopShortcutPath); } catch { }
            try { Registry.CurrentUser.DeleteSubKeyTree(UninstallRegistryPath, false); } catch { }

            if (!silent && Directory.Exists(LlmSettings.SettingsDirectoryPath))
            {
                var removeSettings = MessageBox.Show(
                    "Do you also want to delete your saved settings and LLM API key?",
                    "Uninstall QuickTranslate TR",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);

                if (removeSettings == MessageBoxResult.Yes)
                {
                    try { Directory.Delete(LlmSettings.SettingsDirectoryPath, true); } catch { }
                }
            }

            string installDir = DefaultInstallDir;
            string currentExe = Assembly.GetExecutingAssembly().Location;

            if (!silent)
            {
                MessageBox.Show(
                    "QuickTranslate TR has been uninstalled.",
                    "Uninstall QuickTranslate TR",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }

            if (Directory.Exists(installDir))
            {
                // If running from inside installDir, delete asynchronously via cmd after process exits
                if (currentExe.StartsWith(installDir, StringComparison.OrdinalIgnoreCase))
                {
                    var psi = new ProcessStartInfo
                    {
                        FileName = "cmd.exe",
                        Arguments = "/C ping 127.0.0.1 -n 2 > nul & rmdir /s /q \"" + installDir + "\"",
                        CreateNoWindow = true,
                        UseShellExecute = false,
                        WindowStyle = ProcessWindowStyle.Hidden
                    };
                    try { Process.Start(psi); } catch { }
                }
                else
                {
                    try { Directory.Delete(installDir, true); } catch { }
                }
            }
        }
    }
}
