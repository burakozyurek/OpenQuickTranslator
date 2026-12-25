using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Forms = System.Windows.Forms;

namespace QuickTranslateTR
{
    public sealed class AppController : IDisposable
    {
        private readonly Application _wpfApp;
        private readonly KeyboardHook _keyboardHook;
        private readonly TranslationService _translator;
        private readonly LlmService _llmService;
        private readonly OverlayWindow _overlay;
        private readonly Icon _managedTrayIcon;
        private readonly Forms.NotifyIcon _trayIcon;
        private readonly Forms.ToolStripMenuItem _startupMenuItem;
        private readonly Forms.ToolStripMenuItem _startupNotifyMenuItem;
        private readonly EventWaitHandle _showSettingsEvent;
        private readonly RegisteredWaitHandle _showSettingsWaitHandle;

        private LlmSettings _llmSettings;
        private bool _isSettingsOpen;
        private CancellationTokenSource _activeTranslationCts;
        private CancellationTokenSource _activeExplainCts;

        public AppController(Application wpfApp, EventWaitHandle showSettingsEvent, bool openSettingsOnStart)
        {
            _wpfApp = wpfApp;
            _showSettingsEvent = showSettingsEvent;
            _translator = new TranslationService();
            _llmService = new LlmService();
            _llmSettings = LlmSettings.Load();
            _overlay = new OverlayWindow();
            _overlay.ExplainRequested += OnExplainRequested;
            _overlay.SettingsRequested += (s, e) => OpenLlmSettingsDialog();

            _keyboardHook = new KeyboardHook();
            _keyboardHook.DoubleCtrlCPressed += OnDoubleCtrlCPressed;
            _keyboardHook.Start();

            var contextMenu = new Forms.ContextMenuStrip();

            var headerItem = new Forms.ToolStripMenuItem("QuickTranslate TR (Hold Ctrl + press C twice)")
            {
                Enabled = false
            };
            contextMenu.Items.Add(headerItem);
            contextMenu.Items.Add(new Forms.ToolStripSeparator());

            var translateNowItem = new Forms.ToolStripMenuItem("Translate Clipboard Now");
            translateNowItem.Click += (s, e) => TriggerTranslation();
            contextMenu.Items.Add(translateNowItem);

            var settingsItem = new Forms.ToolStripMenuItem("Settings...");
            settingsItem.Click += (s, e) => OpenLlmSettingsDialog();
            contextMenu.Items.Add(settingsItem);

            _startupMenuItem = new Forms.ToolStripMenuItem("Start with Windows")
            {
                CheckOnClick = true,
                Checked = SetupHelper.IsAutoStartEnabled()
            };
            _startupMenuItem.Click += (s, e) => SetupHelper.SetAutoStart(_startupMenuItem.Checked);
            contextMenu.Items.Add(_startupMenuItem);

            _startupNotifyMenuItem = new Forms.ToolStripMenuItem("Show Startup Notification")
            {
                CheckOnClick = true,
                Checked = _llmSettings.ShowStartupNotification
            };
            _startupNotifyMenuItem.Click += (s, e) =>
            {
                _llmSettings.ShowStartupNotification = _startupNotifyMenuItem.Checked;
                try { _llmSettings.Save(); } catch { }
            };
            contextMenu.Items.Add(_startupNotifyMenuItem);

            var hideTrayItem = new Forms.ToolStripMenuItem("Hide System Tray Icon");
            hideTrayItem.Click += (s, e) =>
            {
                _llmSettings.HideTrayIcon = true;
                try { _llmSettings.Save(); } catch { }
                _trayIcon.Visible = false;
            };
            contextMenu.Items.Add(hideTrayItem);

            contextMenu.Items.Add(new Forms.ToolStripSeparator());

            var exitItem = new Forms.ToolStripMenuItem("Exit");
            exitItem.Click += (s, e) => _wpfApp.Shutdown();
            contextMenu.Items.Add(exitItem);

            _managedTrayIcon = AppIconBuilder.CreateManagedIcon(32);
            _trayIcon = new Forms.NotifyIcon
            {
                Icon = _managedTrayIcon,
                Text = "QuickTranslate TR — Hold Ctrl and press C twice",
                ContextMenuStrip = contextMenu,
                Visible = !_llmSettings.HideTrayIcon
            };
            _trayIcon.DoubleClick += (s, e) => OpenLlmSettingsDialog();

            if (_showSettingsEvent != null)
            {
                _showSettingsWaitHandle = ThreadPool.RegisterWaitForSingleObject(
                    _showSettingsEvent,
                    (state, timedOut) =>
                    {
                        if (!timedOut)
                        {
                            _wpfApp.Dispatcher.BeginInvoke(new Action(() => OpenLlmSettingsDialog()));
                        }
                    },
                    null,
                    -1,
                    false);
            }

            if (_trayIcon.Visible && _llmSettings.ShowStartupNotification)
            {
                _trayIcon.ShowBalloonTip(
                    2500,
                    "QuickTranslate TR is running",
                    "Select any text, hold Ctrl and press C twice to translate to Turkish.",
                    Forms.ToolTipIcon.Info);
            }

            if (openSettingsOnStart)
            {
                _wpfApp.Dispatcher.BeginInvoke(new Action(() => OpenLlmSettingsDialog()));
            }
        }

        private void OnDoubleCtrlCPressed(object sender, EventArgs e)
        {
            _wpfApp.Dispatcher.BeginInvoke(new Action(async () =>
            {
                await Task.Delay(110);
                TriggerTranslation();
            }));
        }

        private async void TriggerTranslation()
        {
            string clipboardText = ReadClipboardTextWithRetry();
            if (string.IsNullOrWhiteSpace(clipboardText))
            {
                return;
            }

            if (_activeTranslationCts != null)
            {
                _activeTranslationCts.Cancel();
                _activeTranslationCts.Dispose();
            }

            if (_activeExplainCts != null)
            {
                _activeExplainCts.Cancel();
                _activeExplainCts.Dispose();
                _activeExplainCts = null;
            }

            var cts = new CancellationTokenSource();
            _activeTranslationCts = cts;

            string cleanedWord;
            bool isSingleWord = TranslationService.IsSingleWord(clipboardText, out cleanedWord);

            _overlay.ShowLoading(clipboardText.Trim(), isSingleWord);

            try
            {
                var result = await _translator.TranslateAsync(clipboardText, cts.Token);
                if (!cts.IsCancellationRequested)
                {
                    _overlay.ShowResult(result);
                }
            }
            catch (OperationCanceledException)
            {
                // Superseded by a newer Ctrl+C+C request
            }
            catch (Exception ex)
            {
                if (!cts.IsCancellationRequested)
                {
                    _overlay.ShowResult(new TranslationResult
                    {
                        OriginalText = clipboardText.Trim(),
                        ErrorMessage = "Error: " + ex.Message
                    });
                }
            }
        }

        private bool OpenLlmSettingsDialog()
        {
            if (_isSettingsOpen) return false;
            _isSettingsOpen = true;
            try
            {
                var dlg = new SettingsWindow(_llmSettings, SetupHelper.IsAutoStartEnabled());
                bool? saved = dlg.ShowDialog();
                _overlay.ResetDisplayTimer();
                if (dlg.QuitRequested)
                {
                    _wpfApp.Shutdown();
                    return false;
                }
                if (saved == true && dlg.ResultSettings != null)
                {
                    _llmSettings = dlg.ResultSettings;
                    try { _llmSettings.Save(); } catch { }

                    SetupHelper.SetAutoStart(dlg.ResultAutoStart);
                    _startupMenuItem.Checked = dlg.ResultAutoStart;
                    _startupNotifyMenuItem.Checked = _llmSettings.ShowStartupNotification;
                    _trayIcon.Visible = !_llmSettings.HideTrayIcon;
                    return true;
                }
                return false;
            }
            finally
            {
                _isSettingsOpen = false;
            }
        }

        private async void OnExplainRequested(object sender, TranslationResult translation)
        {
            if (translation == null) return;

            if (!_llmSettings.HasApiKey)
            {
                bool saved = OpenLlmSettingsDialog();
                _overlay.ResetDisplayTimer();
                if (!saved || !_llmSettings.HasApiKey)
                {
                    _overlay.ShowExplanationResult("Configure an LLM API key via Settings (⚙) to use Explain.", true);
                    return;
                }
            }

            if (_activeExplainCts != null)
            {
                _activeExplainCts.Cancel();
                _activeExplainCts.Dispose();
            }

            var cts = new CancellationTokenSource();
            _activeExplainCts = cts;

            _overlay.ShowExplanationLoading(_llmSettings.Provider);

            try
            {
                string explanation = await _llmService.ExplainAsync(translation, _llmSettings, cts.Token);
                if (!cts.IsCancellationRequested && _llmSettings.TranslateExplanation && !string.IsNullOrWhiteSpace(explanation))
                {
                    explanation = await _translator.TranslateTextToTurkishAsync(explanation, cts.Token);
                }
                if (!cts.IsCancellationRequested)
                {
                    _overlay.ShowExplanationResult(explanation, false);
                }
            }
            catch (OperationCanceledException)
            {
                // Superseded by a newer request
            }
            catch (Exception ex)
            {
                if (!cts.IsCancellationRequested)
                {
                    _overlay.ShowExplanationResult(ex.Message, true);
                }
            }
        }

        private static string ReadClipboardTextWithRetry()
        {
            for (int i = 0; i < 6; i++)
            {
                try
                {
                    if (Clipboard.ContainsText())
                    {
                        return Clipboard.GetText();
                    }
                    return string.Empty;
                }
                catch
                {
                    Thread.Sleep(35);
                }
            }
            return string.Empty;
        }

        public void Dispose()
        {
            if (_showSettingsWaitHandle != null)
            {
                _showSettingsWaitHandle.Unregister(null);
            }

            if (_activeTranslationCts != null)
            {
                _activeTranslationCts.Cancel();
                _activeTranslationCts.Dispose();
            }

            if (_activeExplainCts != null)
            {
                _activeExplainCts.Cancel();
                _activeExplainCts.Dispose();
                _activeExplainCts = null;
            }

            _keyboardHook.Dispose();
            _translator.Dispose();
            _llmService.Dispose();
            _overlay.Dispose();

            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _managedTrayIcon.Dispose();
        }
    }

    public static class Program
    {
        private const string SingleInstanceMutexName = "QuickTranslateTR_SingleInstance_Mutex";
        private const string ShowSettingsEventName = "QuickTranslateTR_ShowSettings_Event";

        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        public static void Main(string[] args)
        {
            try { SetProcessDPIAware(); } catch { }

            if (args != null && args.Length > 0)
            {
                if (string.Equals(args[0], "--export-icon", StringComparison.OrdinalIgnoreCase) && args.Length >= 2)
                {
                    AppIconBuilder.WriteIcoFile(args[1]);
                    return;
                }

                if (string.Equals(args[0], "--test", StringComparison.OrdinalIgnoreCase) && args.Length >= 2)
                {
                    string outPath = args.Length >= 3 ? args[2] : null;
                    RunSelfTest(args[1], outPath);
                    return;
                }

                if (string.Equals(args[0], "--uninstall", StringComparison.OrdinalIgnoreCase))
                {
                    SetupHelper.RunUninstall(silent: false);
                    return;
                }

                if (string.Equals(args[0], "--uninstall-silent", StringComparison.OrdinalIgnoreCase))
                {
                    SetupHelper.RunUninstall(silent: true);
                    return;
                }
            }

            bool openSettings = args != null && args.Length > 0 &&
                                string.Equals(args[0], "--settings", StringComparison.OrdinalIgnoreCase);

            bool createdNew;
            using (var mutex = new Mutex(true, SingleInstanceMutexName, out createdNew))
            using (var showSettingsEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowSettingsEventName))
            {
                if (!createdNew)
                {
                    // Signal the running instance to open Settings (especially helpful if tray icon is hidden)
                    showSettingsEvent.Set();
                    return;
                }

                var app = new Application
                {
                    ShutdownMode = ShutdownMode.OnExplicitShutdown
                };

                using (var controller = new AppController(app, showSettingsEvent, openSettings))
                {
                    app.Run();
                }
            }
        }

        private static void RunSelfTest(string input, string outputPath)
        {
            using (var service = new TranslationService())
            {
                var result = service.TranslateAsync(input, CancellationToken.None).GetAwaiter().GetResult();
                var sb = new System.Text.StringBuilder();
                sb.AppendLine("Input: " + result.OriginalText);
                sb.AppendLine("SingleWord: " + result.IsSingleWord);
                sb.AppendLine("Source: " + result.SourceLabel);
                sb.AppendLine("Lang: " + result.DetectedLanguage);
                sb.AppendLine("Primary: " + result.PrimaryTranslation);
                if (result.HasEmphasizedCategory) sb.AppendLine("EmphasizedCategories: " + string.Join(", ", result.EmphasizedCategories));
                if (!string.IsNullOrEmpty(result.Notice)) sb.AppendLine("Notice: " + result.Notice);
                if (!string.IsNullOrEmpty(result.ErrorMessage)) sb.AppendLine("Error: " + result.ErrorMessage);
                if (!string.IsNullOrEmpty(result.TurengUrl)) sb.AppendLine("TurengUrl: " + result.TurengUrl);
                foreach (var g in result.OtherMeanings)
                {
                    sb.AppendLine("[" + g.Category + "]");
                    foreach (var e in g.Entries)
                    {
                        sb.AppendLine("  - " + e.Meaning + (string.IsNullOrEmpty(e.Detail) ? "" : " (" + e.Detail + ")"));
                    }
                }

                if (!string.IsNullOrWhiteSpace(outputPath))
                {
                    System.IO.File.WriteAllText(outputPath, sb.ToString(), System.Text.Encoding.UTF8);
                }
                else
                {
                    Console.OutputEncoding = System.Text.Encoding.UTF8;
                    Console.Write(sb.ToString());
                }
            }
        }
    }
}
