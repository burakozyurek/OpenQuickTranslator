using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Forms = System.Windows.Forms;

namespace QuickTranslateTR
{
    /// <summary>
    /// Modern dark-themed, always-on-top translucent overlay window that displays
    /// the Turkish translation, emphasizes Biology/Medical/Physiology terms,
    /// supports AI explanation, resizing via drag handles and -/+ buttons,
    /// and closes on outside click once shown for at least 5 seconds.
    /// </summary>
    public sealed class OverlayWindow : Window, IDisposable
    {
        private const int WH_MOUSE_LL = 14;
        private const int WM_LBUTTONDOWN = 0x0201;
        private const int WM_RBUTTONDOWN = 0x0204;
        private const int WM_MBUTTONDOWN = 0x0207;
        private const double MinDisplaySecondsBeforeOutsideClose = 5.0;

        private const double MinOverlayWidth = 340;
        private const double MaxOverlayWidth = 1000;
        private const double MinOverlayHeight = 190;
        private const double MaxOverlayHeight = 900;
        private const double MinZoomScale = 0.75;
        private const double MaxZoomScale = 1.60;
        private const double ZoomStep = 0.10;

        private delegate IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int x;
            public int y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MSLLHOOKSTRUCT
        {
            public POINT pt;
            public uint mouseData;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelMouseProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr GetModuleHandle(string lpModuleName);

        private readonly Border _outerBorder;
        private readonly ScaleTransform _contentScaleTransform;
        private readonly TextBlock _sourceBadgeText;
        private readonly Border _sourceBadgeBorder;
        private readonly TextBlock _langText;
        private readonly TextBlock _originalText;
        private readonly Border _emphasizedBanner;
        private readonly TextBlock _emphasizedBannerText;
        private readonly Border _primaryTranslationContainer;
        private readonly TextBox _primaryTranslationBox;
        private readonly TextBlock _noticeText;
        private readonly StackPanel _meaningsContainer;
        private readonly Border _meaningsDivider;
        private readonly TextBlock _meaningsHeader;
        private readonly Border _explanationDivider;
        private readonly TextBlock _explanationHeader;
        private readonly Border _explanationContainer;
        private readonly TextBox _explanationBox;
        private readonly ScrollViewer _bodyScrollViewer;
        private readonly Button _turengLinkButton;
        private readonly Button _smallerButton;
        private readonly Button _biggerButton;
        private readonly Button _explainButton;
        private readonly Button _copyButton;
        private readonly Button _pinButton;
        private readonly Button _settingsButton;

        private readonly LowLevelMouseProc _mouseProc;
        private IntPtr _mouseHookId = IntPtr.Zero;
        private DateTime _shownUtc = DateTime.MinValue;

        private TranslationResult _currentResult;
        private string _currentTurengUrl;
        private string _currentTranslation;
        private bool _isPinned;
        private double _zoomScale = 1.0;

        public event EventHandler<TranslationResult> ExplainRequested;
        public event EventHandler SettingsRequested;

        private static SolidColorBrush BrushFromHex(string hex)
        {
            var color = (Color)ColorConverter.ConvertFromString(hex);
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }

        public OverlayWindow()
        {
            _mouseProc = MouseHookCallback;

            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.Height;
            Width = 460;
            MinWidth = MinOverlayWidth;
            MaxWidth = MaxOverlayWidth;
            MinHeight = MinOverlayHeight;
            MaxHeight = 620;

            var cardBg = BrushFromHex("#F21E1E2E");
            var borderBrush = BrushFromHex("#313244");
            var headerBg = BrushFromHex("#181825");
            var textMuted = BrushFromHex("#A6ADC8");
            var textSubtle = BrushFromHex("#6C7086");
            var accentBlue = BrushFromHex("#89B4FA");
            var dividerBrush = BrushFromHex("#313244");

            _outerBorder = new Border
            {
                Margin = new Thickness(12),
                CornerRadius = new CornerRadius(12),
                Background = cardBg,
                BorderBrush = borderBrush,
                BorderThickness = new Thickness(1),
                Effect = new DropShadowEffect
                {
                    Color = Colors.Black,
                    BlurRadius = 18,
                    ShadowDepth = 4,
                    Opacity = 0.55
                }
            };

            _contentScaleTransform = new ScaleTransform(1.0, 1.0);

            // Main container grid (Header, Scrollable Body, Footer) + Resize Thumbs overlay
            var shellGrid = new Grid();

            var rootGrid = new Grid
            {
                LayoutTransform = _contentScaleTransform
            };
            rootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            rootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            rootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Header bar (draggable)
            var headerBorder = new Border
            {
                Background = headerBg,
                CornerRadius = new CornerRadius(11, 11, 0, 0),
                Padding = new Thickness(12, 9, 10, 9)
            };
            headerBorder.MouseLeftButtonDown += (s, e) =>
            {
                if (e.ButtonState == MouseButtonState.Pressed)
                {
                    try { DragMove(); } catch { }
                }
            };

            var headerGrid = new Grid();
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _sourceBadgeText = new TextBlock
            {
                Text = "TRANSLATING",
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 10.5,
                FontWeight = FontWeights.Bold,
                Foreground = BrushFromHex("#11111B")
            };
            _sourceBadgeBorder = new Border
            {
                Background = accentBlue,
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(7, 2, 7, 2),
                VerticalAlignment = VerticalAlignment.Center,
                Child = _sourceBadgeText
            };
            Grid.SetColumn(_sourceBadgeBorder, 0);
            headerGrid.Children.Add(_sourceBadgeBorder);

            _langText = new TextBlock
            {
                Text = "",
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 11,
                Foreground = textMuted,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(8, 0, 6, 0)
            };
            Grid.SetColumn(_langText, 1);
            headerGrid.Children.Add(_langText);

            var buttonRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };

            _smallerButton = CreateHeaderButton("−", "Make popup smaller");
            _smallerButton.FontWeight = FontWeights.Bold;
            _smallerButton.Padding = new Thickness(6, 2, 6, 2);
            _smallerButton.Click += (s, e) => AdjustPopupSize(-1);

            _biggerButton = CreateHeaderButton("+", "Make popup bigger");
            _biggerButton.FontWeight = FontWeights.Bold;
            _biggerButton.Padding = new Thickness(6, 2, 6, 2);
            _biggerButton.Click += (s, e) => AdjustPopupSize(1);

            _explainButton = CreateHeaderButton("Explain", "Generate an AI explanation using your LLM API key");
            _explainButton.Foreground = BrushFromHex("#CBA6F7");
            _explainButton.BorderBrush = BrushFromHex("#6C5B9E");
            _explainButton.FontWeight = FontWeights.SemiBold;
            _explainButton.IsEnabled = false;
            _explainButton.Click += (s, e) => RequestExplanation();

            _copyButton = CreateHeaderButton("Copy", "Copy translation to clipboard");
            _copyButton.Click += (s, e) => CopyCurrentTranslation();

            _pinButton = CreateHeaderButton("Pin", "Keep overlay open when clicking outside");
            _pinButton.Click += (s, e) => TogglePin();

            _settingsButton = CreateHeaderButton("⚙", "Settings (API key, Auto-start, Tray icon)");
            _settingsButton.Click += (s, e) =>
            {
                _shownUtc = DateTime.UtcNow;
                var handler = SettingsRequested;
                if (handler != null) handler(this, EventArgs.Empty);
            };

            var closeButton = CreateHeaderButton("✕", "Close (Esc)");
            closeButton.Click += (s, e) => HideOverlay();

            buttonRow.Children.Add(_smallerButton);
            buttonRow.Children.Add(_biggerButton);
            buttonRow.Children.Add(_explainButton);
            buttonRow.Children.Add(_copyButton);
            buttonRow.Children.Add(_pinButton);
            buttonRow.Children.Add(_settingsButton);
            buttonRow.Children.Add(closeButton);
            Grid.SetColumn(buttonRow, 2);
            headerGrid.Children.Add(buttonRow);

            headerBorder.Child = headerGrid;
            Grid.SetRow(headerBorder, 0);
            rootGrid.Children.Add(headerBorder);

            // Scrollable Body
            var bodyPanel = new StackPanel
            {
                Margin = new Thickness(16, 12, 16, 6)
            };

            _originalText = new TextBlock
            {
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 12,
                Foreground = textMuted,
                TextWrapping = TextWrapping.Wrap,
                MaxHeight = 48,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 0, 0, 6)
            };
            bodyPanel.Children.Add(_originalText);

            // Emphasized category banner (Biology / Medical / Physiology)
            _emphasizedBannerText = new TextBlock
            {
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 11,
                FontWeight = FontWeights.Bold,
                Foreground = BrushFromHex("#A6E3A1")
            };
            _emphasizedBanner = new Border
            {
                Background = BrushFromHex("#1B332A"),
                BorderBrush = BrushFromHex("#A6E3A1"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(8, 3, 8, 3),
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 0, 0, 8),
                Visibility = Visibility.Collapsed,
                Child = _emphasizedBannerText
            };
            bodyPanel.Children.Add(_emphasizedBanner);

            _primaryTranslationBox = new TextBox
            {
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 17,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                IsReadOnly = true,
                TextWrapping = TextWrapping.Wrap,
                Padding = new Thickness(0)
            };

            _primaryTranslationContainer = new Border
            {
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(0),
                Margin = new Thickness(0, 0, 0, 4),
                Child = _primaryTranslationBox
            };
            bodyPanel.Children.Add(_primaryTranslationContainer);

            _noticeText = new TextBlock
            {
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 11,
                Foreground = BrushFromHex("#F9E2AF"),
                TextWrapping = TextWrapping.Wrap,
                Visibility = Visibility.Collapsed,
                Margin = new Thickness(0, 4, 0, 4)
            };
            bodyPanel.Children.Add(_noticeText);

            _meaningsDivider = new Border
            {
                Height = 1,
                Background = dividerBrush,
                Margin = new Thickness(0, 8, 0, 8),
                Visibility = Visibility.Collapsed
            };
            bodyPanel.Children.Add(_meaningsDivider);

            _meaningsHeader = new TextBlock
            {
                Text = "OTHER POSSIBLE MEANINGS",
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 10.5,
                FontWeight = FontWeights.Bold,
                Foreground = textSubtle,
                Margin = new Thickness(0, 0, 0, 6),
                Visibility = Visibility.Collapsed
            };
            bodyPanel.Children.Add(_meaningsHeader);

            _meaningsContainer = new StackPanel();
            bodyPanel.Children.Add(_meaningsContainer);

            // AI Explanation section
            _explanationDivider = new Border
            {
                Height = 1,
                Background = dividerBrush,
                Margin = new Thickness(0, 8, 0, 8),
                Visibility = Visibility.Collapsed
            };
            bodyPanel.Children.Add(_explanationDivider);

            _explanationHeader = new TextBlock
            {
                Text = "AI EXPLANATION",
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 10.5,
                FontWeight = FontWeights.Bold,
                Foreground = BrushFromHex("#CBA6F7"),
                Margin = new Thickness(0, 0, 0, 5),
                Visibility = Visibility.Collapsed
            };
            bodyPanel.Children.Add(_explanationHeader);

            _explanationBox = new TextBox
            {
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 12.5,
                Foreground = BrushFromHex("#CDD6F4"),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                IsReadOnly = true,
                TextWrapping = TextWrapping.Wrap,
                Padding = new Thickness(0)
            };

            _explanationContainer = new Border
            {
                Background = BrushFromHex("#242238"),
                BorderBrush = BrushFromHex("#6C5B9E"),
                BorderThickness = new Thickness(2.5, 0, 0, 0),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(9, 7, 9, 7),
                Visibility = Visibility.Collapsed,
                Child = _explanationBox
            };
            bodyPanel.Children.Add(_explanationContainer);

            _bodyScrollViewer = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = bodyPanel
            };
            Grid.SetRow(_bodyScrollViewer, 1);
            rootGrid.Children.Add(_bodyScrollViewer);

            // Footer
            var footerGrid = new Grid
            {
                Margin = new Thickness(16, 6, 18, 10)
            };
            footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var hintText = new TextBlock
            {
                Text = "Esc to close • Click outside after 5s • Drag corner to resize",
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 10,
                Foreground = textSubtle,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(hintText, 0);
            footerGrid.Children.Add(hintText);

            _turengLinkButton = new Button
            {
                Content = "Open on Tureng ↗",
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Foreground = accentBlue,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                Padding = new Thickness(6, 2, 4, 2),
                Visibility = Visibility.Collapsed
            };
            _turengLinkButton.Click += (s, e) => OpenTurengInBrowser();
            Grid.SetColumn(_turengLinkButton, 1);
            footerGrid.Children.Add(_turengLinkButton);

            Grid.SetRow(footerGrid, 2);
            rootGrid.Children.Add(footerGrid);

            shellGrid.Children.Add(rootGrid);

            // Subtle visual corner resize indicator
            var gripVisual = new TextBlock
            {
                Text = "◢",
                FontSize = 10,
                Foreground = BrushFromHex("#585B70"),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 4, 2),
                IsHitTestVisible = false
            };
            shellGrid.Children.Add(gripVisual);

            // Resize Thumbs: Right edge, Bottom edge, and Bottom-Right corner
            var rightThumb = CreateResizeThumb(Cursors.SizeWE, HorizontalAlignment.Right, VerticalAlignment.Stretch, 6, double.NaN);
            rightThumb.DragDelta += (s, e) => ResizeByDelta(e.HorizontalChange, 0);
            shellGrid.Children.Add(rightThumb);

            var bottomThumb = CreateResizeThumb(Cursors.SizeNS, HorizontalAlignment.Stretch, VerticalAlignment.Bottom, double.NaN, 6);
            bottomThumb.DragDelta += (s, e) => ResizeByDelta(0, e.VerticalChange);
            shellGrid.Children.Add(bottomThumb);

            var cornerThumb = CreateResizeThumb(Cursors.SizeNWSE, HorizontalAlignment.Right, VerticalAlignment.Bottom, 16, 16);
            cornerThumb.DragDelta += (s, e) => ResizeByDelta(e.HorizontalChange, e.VerticalChange);
            shellGrid.Children.Add(cornerThumb);

            _outerBorder.Child = shellGrid;
            Content = _outerBorder;

            KeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape)
                {
                    HideOverlay();
                }
            };

            Closing += (s, e) =>
            {
                e.Cancel = true;
                HideOverlay();
            };
        }

        private static Thumb CreateResizeThumb(Cursor cursor, HorizontalAlignment hAlign, VerticalAlignment vAlign, double width, double height)
        {
            var thumb = new Thumb
            {
                Cursor = cursor,
                HorizontalAlignment = hAlign,
                VerticalAlignment = vAlign,
                Opacity = 0.01,
                Background = Brushes.Transparent
            };
            if (!double.IsNaN(width)) thumb.Width = width;
            if (!double.IsNaN(height)) thumb.Height = height;
            return thumb;
        }

        private void ResizeByDelta(double dx, double dy)
        {
            _shownUtc = DateTime.UtcNow;

            if (Math.Abs(dy) > 0.1 && SizeToContent != SizeToContent.Manual)
            {
                double currentHeight = ActualHeight > MinOverlayHeight ? ActualHeight : 320;
                SizeToContent = SizeToContent.Manual;
                MaxHeight = MaxOverlayHeight;
                Height = currentHeight;
            }

            if (Math.Abs(dx) > 0.1)
            {
                double newWidth = Math.Max(MinOverlayWidth, Math.Min(MaxOverlayWidth, ActualWidth + dx));
                Width = newWidth;
            }

            if (Math.Abs(dy) > 0.1)
            {
                double newHeight = Math.Max(MinOverlayHeight, Math.Min(MaxOverlayHeight, Height + dy));
                Height = newHeight;
            }
        }

        private void AdjustPopupSize(int direction)
        {
            _shownUtc = DateTime.UtcNow;

            double nextScale = Math.Round(_zoomScale + (direction * ZoomStep), 2);
            nextScale = Math.Max(MinZoomScale, Math.Min(MaxZoomScale, nextScale));
            if (Math.Abs(nextScale - _zoomScale) < 0.001) return;

            _zoomScale = nextScale;
            _contentScaleTransform.ScaleX = _zoomScale;
            _contentScaleTransform.ScaleY = _zoomScale;

            double newWidth = Math.Max(MinOverlayWidth, Math.Min(MaxOverlayWidth, ActualWidth + (direction * 45)));
            Width = newWidth;

            if (SizeToContent == SizeToContent.Manual)
            {
                double newHeight = Math.Max(MinOverlayHeight, Math.Min(MaxOverlayHeight, Height + (direction * 40)));
                Height = newHeight;
            }
            else
            {
                MaxHeight = Math.Max(460, Math.Min(MaxOverlayHeight, 620 * _zoomScale));
            }

            Dispatcher.BeginInvoke(new Action(ClampToScreen), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        private static Button CreateHeaderButton(string text, string tooltip)
        {
            return new Button
            {
                Content = text,
                ToolTip = tooltip,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 11,
                Foreground = BrushFromHex("#BAC2DE"),
                Background = BrushFromHex("#242438"),
                BorderBrush = BrushFromHex("#313244"),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(7, 2, 7, 2),
                Margin = new Thickness(4, 0, 0, 0),
                Cursor = Cursors.Hand
            };
        }

        private void ApplyEmphasisStyling(bool emphasized)
        {
            if (emphasized)
            {
                _outerBorder.BorderBrush = BrushFromHex("#A6E3A1");
                _outerBorder.BorderThickness = new Thickness(2);

                _primaryTranslationContainer.Background = BrushFromHex("#1D332B");
                _primaryTranslationContainer.BorderBrush = BrushFromHex("#A6E3A1");
                _primaryTranslationContainer.BorderThickness = new Thickness(3, 0, 0, 0);
                _primaryTranslationContainer.Padding = new Thickness(10, 7, 10, 7);

                _primaryTranslationBox.FontSize = 19;
                _primaryTranslationBox.FontWeight = FontWeights.Bold;
                _primaryTranslationBox.Foreground = BrushFromHex("#E8FFF0");
            }
            else
            {
                _outerBorder.BorderBrush = BrushFromHex("#313244");
                _outerBorder.BorderThickness = new Thickness(1);

                _primaryTranslationContainer.Background = Brushes.Transparent;
                _primaryTranslationContainer.BorderBrush = Brushes.Transparent;
                _primaryTranslationContainer.BorderThickness = new Thickness(0);
                _primaryTranslationContainer.Padding = new Thickness(0);

                _primaryTranslationBox.FontSize = 17;
                _primaryTranslationBox.FontWeight = FontWeights.SemiBold;
                _primaryTranslationBox.Foreground = Brushes.White;
            }
        }

        public void ShowLoading(string sourceText, bool isSingleWord)
        {
            _currentResult = null;
            _currentTranslation = string.Empty;
            _currentTurengUrl = null;
            _copyButton.Content = "Copy";
            _explainButton.Content = "Explain";
            _explainButton.IsEnabled = false;
            _shownUtc = DateTime.UtcNow;

            ApplyEmphasisStyling(false);
            _emphasizedBanner.Visibility = Visibility.Collapsed;
            HideExplanationPanel();

            _sourceBadgeText.Text = isSingleWord ? "TURENG" : "GOOGLE TRANSLATE";
            _sourceBadgeBorder.Background = isSingleWord
                ? BrushFromHex("#FAB387")
                : BrushFromHex("#89B4FA");

            _langText.Text = "Translating...";
            _originalText.Text = sourceText.Length > 180 ? sourceText.Substring(0, 180) + "..." : sourceText;
            _primaryTranslationBox.Text = "Translating to Turkish...";
            _primaryTranslationBox.Foreground = BrushFromHex("#A6ADC8");

            _noticeText.Visibility = Visibility.Collapsed;
            _meaningsDivider.Visibility = Visibility.Collapsed;
            _meaningsHeader.Visibility = Visibility.Collapsed;
            _meaningsContainer.Children.Clear();
            _turengLinkButton.Visibility = Visibility.Collapsed;

            _bodyScrollViewer.ScrollToTop();
            PositionNearCursor();

            if (!IsVisible)
            {
                Show();
            }
            Activate();
            InstallMouseHook();
        }

        public void ShowResult(TranslationResult result)
        {
            _copyButton.Content = "Copy";

            if (!string.IsNullOrWhiteSpace(result.ErrorMessage))
            {
                _currentResult = null;
                _explainButton.IsEnabled = false;
                ApplyEmphasisStyling(false);
                _emphasizedBanner.Visibility = Visibility.Collapsed;
                HideExplanationPanel();
                _sourceBadgeText.Text = "ERROR";
                _sourceBadgeBorder.Background = BrushFromHex("#F38BA8");
                _langText.Text = "";
                _originalText.Text = result.OriginalText ?? "";
                _primaryTranslationBox.Text = result.ErrorMessage;
                _primaryTranslationBox.Foreground = BrushFromHex("#F38BA8");
                _noticeText.Visibility = Visibility.Collapsed;
                _meaningsDivider.Visibility = Visibility.Collapsed;
                _meaningsHeader.Visibility = Visibility.Collapsed;
                _meaningsContainer.Children.Clear();
                _turengLinkButton.Visibility = Visibility.Collapsed;
                return;
            }

            _currentResult = result;
            _currentTranslation = result.PrimaryTranslation ?? string.Empty;
            _currentTurengUrl = result.TurengUrl;
            _explainButton.Content = "Explain";
            _explainButton.IsEnabled = true;

            bool isEmphasized = result.HasEmphasizedCategory;
            ApplyEmphasisStyling(isEmphasized);

            if (isEmphasized)
            {
                _emphasizedBannerText.Text = "★  " + string.Join("  •  ", result.EmphasizedCategories).ToUpperInvariant();
                _emphasizedBanner.Visibility = Visibility.Visible;
            }
            else
            {
                _emphasizedBanner.Visibility = Visibility.Collapsed;
            }

            _sourceBadgeText.Text = string.IsNullOrWhiteSpace(result.SourceLabel) ? "TRANSLATION" : result.SourceLabel;
            if (isEmphasized)
            {
                _sourceBadgeBorder.Background = BrushFromHex("#A6E3A1");
            }
            else if (string.Equals(result.SourceLabel, "TURENG", StringComparison.OrdinalIgnoreCase))
            {
                _sourceBadgeBorder.Background = BrushFromHex("#FAB387");
            }
            else if (result.IsSingleWord)
            {
                _sourceBadgeBorder.Background = BrushFromHex("#94E2D5");
            }
            else
            {
                _sourceBadgeBorder.Background = BrushFromHex("#89B4FA");
            }

            _langText.Text = result.DetectedLanguage ?? "";
            string orig = result.OriginalText ?? "";
            _originalText.Text = orig.Length > 200 ? orig.Substring(0, 200) + "..." : orig;

            _primaryTranslationBox.Text = _currentTranslation;

            if (!string.IsNullOrWhiteSpace(result.Notice))
            {
                _noticeText.Text = result.Notice;
                _noticeText.Visibility = Visibility.Visible;
            }
            else
            {
                _noticeText.Visibility = Visibility.Collapsed;
            }

            _meaningsContainer.Children.Clear();

            if (result.IsSingleWord && result.OtherMeanings != null && result.OtherMeanings.Count > 0)
            {
                var catBrush = BrushFromHex("#CBA6F7");
                var emphCatBrush = BrushFromHex("#A6E3A1");
                var meaningBrush = BrushFromHex("#CDD6F4");
                var emphMeaningBrush = BrushFromHex("#E8FFF0");
                var detailBrush = BrushFromHex("#7F849C");

                foreach (var group in result.OtherMeanings)
                {
                    var groupStack = new StackPanel();

                    var catBlock = new TextBlock
                    {
                        Text = group.IsEmphasized ? ("★ " + group.Category) : group.Category,
                        FontFamily = new FontFamily("Segoe UI"),
                        FontSize = group.IsEmphasized ? 12 : 11.5,
                        FontWeight = FontWeights.Bold,
                        Foreground = group.IsEmphasized ? emphCatBrush : catBrush,
                        Margin = new Thickness(0, group.IsEmphasized ? 0 : 6, 0, 3)
                    };
                    groupStack.Children.Add(catBlock);

                    foreach (var entry in group.Entries)
                    {
                        // Use a 2-column Grid so meanings wrap dynamically at any window width
                        var rowGrid = new Grid
                        {
                            Margin = new Thickness(6, 1.5, 0, 1.5)
                        };
                        rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                        rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                        var bullet = new TextBlock
                        {
                            Text = "• ",
                            FontFamily = new FontFamily("Segoe UI"),
                            FontSize = 12.5,
                            Foreground = group.IsEmphasized ? emphCatBrush : detailBrush
                        };
                        Grid.SetColumn(bullet, 0);
                        rowGrid.Children.Add(bullet);

                        var textStack = new StackPanel();
                        var meaningBlock = new TextBlock
                        {
                            Text = entry.Meaning,
                            FontFamily = new FontFamily("Segoe UI"),
                            FontSize = group.IsEmphasized ? 13 : 12.5,
                            FontWeight = group.IsEmphasized ? FontWeights.SemiBold : FontWeights.Normal,
                            Foreground = group.IsEmphasized ? emphMeaningBrush : meaningBrush,
                            TextWrapping = TextWrapping.Wrap
                        };
                        textStack.Children.Add(meaningBlock);

                        if (!string.IsNullOrWhiteSpace(entry.Detail))
                        {
                            var detailBlock = new TextBlock
                            {
                                Text = entry.Detail,
                                FontFamily = new FontFamily("Segoe UI"),
                                FontSize = 11,
                                Foreground = detailBrush,
                                TextWrapping = TextWrapping.Wrap
                            };
                            textStack.Children.Add(detailBlock);
                        }

                        Grid.SetColumn(textStack, 1);
                        rowGrid.Children.Add(textStack);
                        groupStack.Children.Add(rowGrid);
                    }

                    if (group.IsEmphasized)
                    {
                        var emphCard = new Border
                        {
                            Background = BrushFromHex("#1D332B"),
                            BorderBrush = BrushFromHex("#A6E3A1"),
                            BorderThickness = new Thickness(3, 0, 0, 0),
                            CornerRadius = new CornerRadius(5),
                            Padding = new Thickness(8, 6, 8, 6),
                            Margin = new Thickness(0, 4, 0, 6),
                            Child = groupStack
                        };
                        _meaningsContainer.Children.Add(emphCard);
                    }
                    else
                    {
                        _meaningsContainer.Children.Add(groupStack);
                    }
                }

                _meaningsDivider.Visibility = Visibility.Visible;
                _meaningsHeader.Visibility = Visibility.Visible;
                _bodyScrollViewer.ScrollToTop();
            }
            else
            {
                _meaningsDivider.Visibility = Visibility.Collapsed;
                _meaningsHeader.Visibility = Visibility.Collapsed;
            }

            _turengLinkButton.Visibility = !string.IsNullOrWhiteSpace(_currentTurengUrl)
                ? Visibility.Visible
                : Visibility.Collapsed;

            Dispatcher.BeginInvoke(new Action(ClampToScreen), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        private void InstallMouseHook()
        {
            if (_mouseHookId != IntPtr.Zero) return;
            using (var curProcess = Process.GetCurrentProcess())
            using (var curModule = curProcess.MainModule)
            {
                IntPtr moduleHandle = curModule != null ? GetModuleHandle(curModule.ModuleName) : IntPtr.Zero;
                _mouseHookId = SetWindowsHookEx(WH_MOUSE_LL, _mouseProc, moduleHandle, 0);
            }
        }

        private void UninstallMouseHook()
        {
            if (_mouseHookId != IntPtr.Zero)
            {
                UnhookWindowsHookEx(_mouseHookId);
                _mouseHookId = IntPtr.Zero;
            }
        }

        private IntPtr MouseHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && IsVisible && !_isPinned)
            {
                int msg = wParam.ToInt32();
                if (msg == WM_LBUTTONDOWN || msg == WM_RBUTTONDOWN || msg == WM_MBUTTONDOWN)
                {
                    if ((DateTime.UtcNow - _shownUtc).TotalSeconds >= MinDisplaySecondsBeforeOutsideClose)
                    {
                        var info = (MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(MSLLHOOKSTRUCT));
                        if (!IsScreenPointInsideOverlay(info.pt.x, info.pt.y))
                        {
                            Dispatcher.BeginInvoke(new Action(HideOverlay));
                        }
                    }
                }
            }

            return CallNextHookEx(_mouseHookId, nCode, wParam, lParam);
        }

        private bool IsScreenPointInsideOverlay(int screenX, int screenY)
        {
            double dpiX = 1.0, dpiY = 1.0;
            var source = PresentationSource.FromVisual(this);
            if (source != null && source.CompositionTarget != null)
            {
                dpiX = source.CompositionTarget.TransformToDevice.M11;
                dpiY = source.CompositionTarget.TransformToDevice.M22;
            }

            double dipX = screenX / dpiX;
            double dipY = screenY / dpiY;

            return dipX >= Left && dipX <= (Left + ActualWidth) &&
                   dipY >= Top && dipY <= (Top + ActualHeight);
        }

        private void PositionNearCursor()
        {
            var cursor = Forms.Control.MousePosition;
            var screen = Forms.Screen.FromPoint(cursor);
            var workArea = screen.WorkingArea;

            double dpiX = 1.0, dpiY = 1.0;
            var source = PresentationSource.FromVisual(this);
            if (source != null && source.CompositionTarget != null)
            {
                dpiX = source.CompositionTarget.TransformToDevice.M11;
                dpiY = source.CompositionTarget.TransformToDevice.M22;
            }

            double cursorX = cursor.X / dpiX;
            double cursorY = cursor.Y / dpiY;
            double areaLeft = workArea.Left / dpiX;
            double areaTop = workArea.Top / dpiY;
            double areaRight = workArea.Right / dpiX;
            double areaBottom = workArea.Bottom / dpiY;

            double targetLeft = cursorX + 14;
            double targetTop = cursorY + 18;

            double estimatedHeight = ActualHeight > 40 ? ActualHeight : 220;

            if (targetLeft + Width > areaRight - 8)
                targetLeft = areaRight - Width - 8;
            if (targetLeft < areaLeft + 8)
                targetLeft = areaLeft + 8;

            if (targetTop + estimatedHeight > areaBottom - 8)
                targetTop = cursorY - estimatedHeight - 14;
            if (targetTop < areaTop + 8)
                targetTop = areaTop + 8;

            Left = targetLeft;
            Top = targetTop;
        }

        private void ClampToScreen()
        {
            var cursor = Forms.Control.MousePosition;
            var workArea = Forms.Screen.FromPoint(cursor).WorkingArea;

            double dpiX = 1.0, dpiY = 1.0;
            var source = PresentationSource.FromVisual(this);
            if (source != null && source.CompositionTarget != null)
            {
                dpiX = source.CompositionTarget.TransformToDevice.M11;
                dpiY = source.CompositionTarget.TransformToDevice.M22;
            }

            double areaLeft = workArea.Left / dpiX;
            double areaTop = workArea.Top / dpiY;
            double areaRight = workArea.Right / dpiX;
            double areaBottom = workArea.Bottom / dpiY;

            if (Left + ActualWidth > areaRight - 8)
                Left = areaRight - ActualWidth - 8;
            if (Left < areaLeft + 8)
                Left = areaLeft + 8;

            if (Top + ActualHeight > areaBottom - 8)
                Top = areaBottom - ActualHeight - 8;
            if (Top < areaTop + 8)
                Top = areaTop + 8;
        }

        private void RequestExplanation()
        {
            if (_currentResult == null) return;
            _shownUtc = DateTime.UtcNow;
            var handler = ExplainRequested;
            if (handler != null)
            {
                handler(this, _currentResult);
            }
        }

        public void ShowExplanationLoading(string providerLabel)
        {
            _shownUtc = DateTime.UtcNow;
            _explainButton.IsEnabled = false;
            _explainButton.Content = "...";

            _explanationHeader.Text = "AI EXPLANATION" + (string.IsNullOrWhiteSpace(providerLabel) ? "" : (" • " + providerLabel.ToUpperInvariant()));
            _explanationBox.Text = "Generating explanation...";
            _explanationBox.Foreground = BrushFromHex("#A6ADC8");

            _explanationDivider.Visibility = Visibility.Visible;
            _explanationHeader.Visibility = Visibility.Visible;
            _explanationContainer.Visibility = Visibility.Visible;

            Dispatcher.BeginInvoke(new Action(() =>
            {
                ClampToScreen();
                _bodyScrollViewer.ScrollToEnd();
            }), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        public void ShowExplanationResult(string text, bool isError)
        {
            _shownUtc = DateTime.UtcNow;
            _explainButton.IsEnabled = _currentResult != null;
            _explainButton.Content = "Explain";

            _explanationBox.Text = text ?? string.Empty;
            _explanationBox.Foreground = isError ? BrushFromHex("#F38BA8") : BrushFromHex("#CDD6F4");

            _explanationDivider.Visibility = Visibility.Visible;
            _explanationHeader.Visibility = Visibility.Visible;
            _explanationContainer.Visibility = Visibility.Visible;

            Dispatcher.BeginInvoke(new Action(() =>
            {
                ClampToScreen();
                _bodyScrollViewer.ScrollToEnd();
            }), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        private void HideExplanationPanel()
        {
            _explanationDivider.Visibility = Visibility.Collapsed;
            _explanationHeader.Visibility = Visibility.Collapsed;
            _explanationContainer.Visibility = Visibility.Collapsed;
            _explanationBox.Text = string.Empty;
        }

        public void ResetDisplayTimer()
        {
            _shownUtc = DateTime.UtcNow;
        }

        private void CopyCurrentTranslation()
        {
            if (string.IsNullOrWhiteSpace(_currentTranslation)) return;
            try
            {
                Clipboard.SetText(_currentTranslation);
                _copyButton.Content = "Copied!";
            }
            catch { }
        }

        private void TogglePin()
        {
            _isPinned = !_isPinned;
            _pinButton.Content = _isPinned ? "Pinned" : "Pin";
            _pinButton.Background = _isPinned ? BrushFromHex("#45475A") : BrushFromHex("#242438");
        }

        private void OpenTurengInBrowser()
        {
            if (string.IsNullOrWhiteSpace(_currentTurengUrl)) return;
            try
            {
                Process.Start(new ProcessStartInfo(_currentTurengUrl) { UseShellExecute = true });
            }
            catch { }
        }

        public void HideOverlay()
        {
            UninstallMouseHook();
            _isPinned = false;
            _pinButton.Content = "Pin";
            _pinButton.Background = BrushFromHex("#242438");
            Hide();
        }

        public void Dispose()
        {
            UninstallMouseHook();
        }
    }
}
