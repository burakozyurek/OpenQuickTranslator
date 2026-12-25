using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace QuickTranslateTR
{
    public sealed class SetupWindow : Window
    {
        private readonly CheckBox _startMenuCheck;
        private readonly CheckBox _desktopCheck;
        private readonly CheckBox _autoStartCheck;
        private readonly CheckBox _startupNotifyCheck;
        private readonly CheckBox _launchNowCheck;
        private readonly Button _installButton;
        private readonly TextBlock _statusText;

        private static SolidColorBrush BrushFromHex(string hex)
        {
            var color = (Color)ColorConverter.ConvertFromString(hex);
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }

        public SetupWindow()
        {
            Title = "QuickTranslate TR Setup (v" + SetupHelper.AppVersion + ")";
            Width = 460;
            SizeToContent = SizeToContent.Height;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ResizeMode = ResizeMode.NoResize;
            Background = BrushFromHex("#1E1E2E");
            Foreground = BrushFromHex("#CDD6F4");

            var root = new StackPanel
            {
                Margin = new Thickness(22)
            };

            root.Children.Add(new TextBlock
            {
                Text = "Install QuickTranslate TR",
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 19,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White,
                Margin = new Thickness(0, 0, 0, 4)
            });

            root.Children.Add(new TextBlock
            {
                Text = "Instant Turkish overlay translator — select any text, hold Ctrl and press C twice.",
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 12,
                Foreground = BrushFromHex("#A6ADC8"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 14)
            });

            var pathBorder = new Border
            {
                Background = BrushFromHex("#181825"),
                BorderBrush = BrushFromHex("#313244"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 0, 0, 14)
            };
            var pathStack = new StackPanel();
            pathStack.Children.Add(new TextBlock
            {
                Text = "Install Location (Per-User, No Admin Required)",
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrushFromHex("#89B4FA"),
                Margin = new Thickness(0, 0, 0, 2)
            });
            pathStack.Children.Add(new TextBlock
            {
                Text = SetupHelper.DefaultInstallDir,
                FontFamily = new FontFamily("Consolas"),
                FontSize = 11.5,
                Foreground = BrushFromHex("#CDD6F4"),
                TextWrapping = TextWrapping.Wrap
            });
            pathBorder.Child = pathStack;
            root.Children.Add(pathBorder);

            _startMenuCheck = CreateOption("Create Start Menu shortcut", true);
            _desktopCheck = CreateOption("Create Desktop shortcut", true);
            _autoStartCheck = CreateOption("Start automatically with Windows", true);
            _startupNotifyCheck = CreateOption("Show startup notification when launched", true);
            _launchNowCheck = CreateOption("Launch QuickTranslate TR after installation", true);

            root.Children.Add(_startMenuCheck);
            root.Children.Add(_desktopCheck);
            root.Children.Add(_autoStartCheck);
            root.Children.Add(_startupNotifyCheck);
            root.Children.Add(_launchNowCheck);

            _statusText = new TextBlock
            {
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 11.5,
                Foreground = BrushFromHex("#A6E3A1"),
                TextWrapping = TextWrapping.Wrap,
                Visibility = Visibility.Collapsed,
                Margin = new Thickness(0, 10, 0, 4)
            };
            root.Children.Add(_statusText);

            var buttonRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 16, 0, 0)
            };

            var cancelBtn = new Button
            {
                Content = "Cancel",
                Width = 88,
                Padding = new Thickness(10, 7, 10, 7),
                Margin = new Thickness(0, 0, 8, 0),
                Background = BrushFromHex("#313244"),
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0),
                IsCancel = true
            };

            _installButton = new Button
            {
                Content = "Install",
                Width = 110,
                Padding = new Thickness(12, 7, 12, 7),
                Background = BrushFromHex("#89B4FA"),
                Foreground = BrushFromHex("#11111B"),
                FontWeight = FontWeights.Bold,
                BorderThickness = new Thickness(0),
                IsDefault = true
            };
            _installButton.Click += OnInstallClick;

            buttonRow.Children.Add(cancelBtn);
            buttonRow.Children.Add(_installButton);
            root.Children.Add(buttonRow);

            Content = root;
        }

        private static CheckBox CreateOption(string label, bool isChecked)
        {
            return new CheckBox
            {
                Content = label,
                IsChecked = isChecked,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 12.5,
                Foreground = BrushFromHex("#CDD6F4"),
                Margin = new Thickness(0, 3, 0, 4)
            };
        }

        private void OnInstallClick(object sender, RoutedEventArgs e)
        {
            _installButton.IsEnabled = false;
            try
            {
                string installedExe = InstallerProgram.PerformInstall(
                    createStartMenu: _startMenuCheck.IsChecked == true,
                    createDesktop: _desktopCheck.IsChecked == true,
                    enableAutoStart: _autoStartCheck.IsChecked == true,
                    showStartupNotification: _startupNotifyCheck.IsChecked == true,
                    launchNow: _launchNowCheck.IsChecked == true);

                _statusText.Text = "Installed successfully to " + installedExe;
                _statusText.Visibility = Visibility.Visible;

                MessageBox.Show(
                    "QuickTranslate TR has been installed!\n\nSelect any text, hold Ctrl and press C twice to translate into Turkish.",
                    "Installation Complete",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);

                Close();
            }
            catch (Exception ex)
            {
                _installButton.IsEnabled = true;
                MessageBox.Show(
                    "Installation failed: " + ex.Message,
                    "QuickTranslate TR Setup",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }
    }

    public static class InstallerProgram
    {
        private const string EmbeddedExeResourceName = "QuickTranslateTR.exe";

        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        public static int Main(string[] args)
        {
            try { SetProcessDPIAware(); } catch { }

            if (args != null && args.Length > 0)
            {
                if (string.Equals(args[0], "--silent", StringComparison.OrdinalIgnoreCase))
                {
                    try
                    {
                        PerformInstall(
                            createStartMenu: true,
                            createDesktop: false,
                            enableAutoStart: true,
                            showStartupNotification: true,
                            launchNow: false);
                        return 0;
                    }
                    catch
                    {
                        return 1;
                    }
                }

                if (string.Equals(args[0], "--uninstall", StringComparison.OrdinalIgnoreCase))
                {
                    SetupHelper.RunUninstall(silent: false);
                    return 0;
                }

                if (string.Equals(args[0], "--uninstall-silent", StringComparison.OrdinalIgnoreCase))
                {
                    SetupHelper.RunUninstall(silent: true);
                    return 0;
                }
            }

            var app = new Application();
            app.Run(new SetupWindow());
            return 0;
        }

        public static string PerformInstall(
            bool createStartMenu,
            bool createDesktop,
            bool enableAutoStart,
            bool showStartupNotification,
            bool launchNow)
        {
            SetupHelper.StopOtherRunningInstances();

            string installDir = SetupHelper.DefaultInstallDir;
            Directory.CreateDirectory(installDir);

            string targetExe = Path.Combine(installDir, "QuickTranslateTR.exe");

            using (Stream payload = Assembly.GetExecutingAssembly().GetManifestResourceStream(EmbeddedExeResourceName))
            {
                if (payload == null)
                {
                    throw new InvalidOperationException("Embedded QuickTranslateTR.exe payload not found.");
                }

                using (var fs = new FileStream(targetExe, FileMode.Create, FileAccess.Write))
                {
                    payload.CopyTo(fs);
                }
            }

            // Persist initial startup notification preference while preserving any existing LLM API key
            var settings = LlmSettings.Load();
            settings.ShowStartupNotification = showStartupNotification;
            try { settings.Save(); } catch { }

            if (createStartMenu)
            {
                SetupHelper.CreateShortcut(
                    SetupHelper.StartMenuShortcutPath,
                    targetExe,
                    null,
                    "QuickTranslate TR — Hold Ctrl and press C twice to translate");
            }

            if (createDesktop)
            {
                SetupHelper.CreateShortcut(
                    SetupHelper.DesktopShortcutPath,
                    targetExe,
                    null,
                    "QuickTranslate TR — Hold Ctrl and press C twice to translate");
            }

            SetupHelper.SetAutoStart(enableAutoStart, targetExe);
            SetupHelper.RegisterUninstaller(targetExe);

            if (launchNow)
            {
                Process.Start(new ProcessStartInfo(targetExe) { UseShellExecute = true });
            }

            return targetExe;
        }
    }
}
