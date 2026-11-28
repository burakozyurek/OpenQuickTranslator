using System;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace QuickTranslateTR
{
    public sealed class AppController : IDisposable
    {
        private const string AppName = "QuickTranslateTR";
        private const string RunRegistryPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";

        private readonly Application _wpfApp;
        private readonly KeyboardHook _keyboardHook;
        private readonly TranslationService _translator;
        private readonly LlmService _llmService;
        private readonly OverlayWindow _overlay;
        private readonly Forms.NotifyIcon _trayIcon;
        private readonly Forms.ToolStripMenuItem _startupMenuItem;

        private LlmSettings _llmSettings;
        private CancellationTokenSource _activeTranslationCts;
        private CancellationTokenSource _activeExplainCts;

        public AppController(Application wpfApp)
        {
            _wpfApp = wpfApp;
            _translator = new TranslationService();
            _llmService = new LlmService();
            _llmSettings = LlmSettings.Load();
            _overlay = new OverlayWindow();
            _overlay.ExplainRequested += OnExplainRequested;
            _overlay.SettingsRequested += (s, e) => OpenLlmSettingsDialog();

            _keyboardHook = new KeyboardHook();
            _keyboardHook.DoubleCtrlCPressed += OnDoubleCtrlCPressed;
            _keyboardHook.Start();

            // System tray icon & menu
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

            var llmSettingsItem = new Forms.ToolStripMenuItem("Settings...");
            llmSettingsItem.Click += (s, e) => OpenLlmSettingsDialog();
            contextMenu.Items.Add(llmSettingsItem);

            _startupMenuItem = new Forms.ToolStripMenuItem("Start with Windows")
            {
                CheckOnClick = true,
                Checked = IsAutoStartEnabled()
            };
            _startupMenuItem.Click += (s, e) => SetAutoStart(_startupMenuItem.Checked);
            contextMenu.Items.Add(_startupMenuItem);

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

            _trayIcon = new Forms.NotifyIcon
            {
                Icon = CreateTrayIcon(),
                Text = "QuickTranslate TR — Hold Ctrl and press C twice",
                ContextMenuStrip = contextMenu,
                Visible = !_llmSettings.HideTrayIcon
            };

            if (_trayIcon.Visible)
            {
                _trayIcon.ShowBalloonTip(
                    2500,
                    "QuickTranslate TR is running",
                    "Select any text, hold Ctrl and press C twice to translate to Turkish.",
                    Forms.ToolTipIcon.Info);
            }
        }

        private static Icon CreateTrayIcon()
        {
            using (var bmp = new Bitmap(32, 32))
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using (var bg = new SolidBrush(Color.FromArgb(30, 30, 46)))
                using (var border = new Pen(Color.FromArgb(137, 180, 250), 2))
                using (var font = new Font("Segoe UI", 12, System.Drawing.FontStyle.Bold, GraphicsUnit.Pixel))
                using (var textBrush = new SolidBrush(Color.White))
                {
                    g.FillEllipse(bg, 1, 1, 29, 29);
                    g.DrawEllipse(border, 1, 1, 29, 29);
                    var sf = new StringFormat
                    {
                        Alignment = StringAlignment.Center,
                        LineAlignment = StringAlignment.Center
                    };
                    g.DrawString("TR", font, textBrush, new RectangleF(0, 1, 32, 30), sf);
                }

                IntPtr hIcon = bmp.GetHicon();
                return Icon.FromHandle(hIcon);
            }
        }

        private void OnDoubleCtrlCPressed(object sender, EventArgs e)
        {
            // Dispatch onto the WPF UI thread and wait briefly so the active app
            // finishes writing the newly copied selection to the clipboard.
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
            var dlg = new SettingsWindow(_llmSettings, IsAutoStartEnabled());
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
                try
                {
                    _llmSettings.Save();
                }
                catch { }

                SetAutoStart(dlg.ResultAutoStart);
                _startupMenuItem.Checked = dlg.ResultAutoStart;
                _trayIcon.Visible = !_llmSettings.HideTrayIcon;
                return true;
            }
            return false;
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
                    _overlay.ShowExplanationResult("Configure an LLM API key via tray menu → LLM API Settings to use Explain.", true);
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

        private static bool IsAutoStartEnabled()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, false))
                {
                    return key != null && key.GetValue(AppName) != null;
                }
            }
            catch
            {
                return false;
            }
        }

        private static void SetAutoStart(bool enable)
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, true))
                {
                    if (key == null) return;
                    if (enable)
                    {
                        string exePath = System.Reflection.Assembly.GetExecutingAssembly().Location;
                        key.SetValue(AppName, "\"" + exePath + "\"");
                    }
                    else
                    {
                        key.DeleteValue(AppName, false);
                    }
                }
            }
            catch { }
        }

        public void Dispose()
        {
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
        }
    }

    public static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            // Optional CLI self-test mode: QuickTranslateTR.exe --test "word or phrase"
            if (args != null && args.Length >= 2 && string.Equals(args[0], "--test", StringComparison.OrdinalIgnoreCase))
            {
                RunSelfTest(args[1]);
                return;
            }

            bool createdNew;
            using (var mutex = new Mutex(true, "QuickTranslateTR_SingleInstance_Mutex", out createdNew))
            {
                if (!createdNew)
                {
                    MessageBox.Show(
                        "QuickTranslate TR is already running in the system tray.\nHold Ctrl and press C twice to translate.",
                        "QuickTranslate TR",
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                    return;
                }

                var app = new Application
                {
                    ShutdownMode = ShutdownMode.OnExplicitShutdown
                };

                using (var controller = new AppController(app))
                {
                    app.Run();
                }
            }
        }

        private static void RunSelfTest(string input)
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
                System.IO.File.WriteAllText("selftest_output.txt", sb.ToString(), System.Text.Encoding.UTF8);
            }
        }
    }
}
