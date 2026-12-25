using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace QuickTranslateTR
{
    public sealed class SettingsWindow : Window
    {
        private readonly CheckBox _autoStartCheck;
        private readonly CheckBox _startupNotificationCheck;
        private readonly CheckBox _hideTrayCheck;

        private readonly ComboBox _providerCombo;
        private readonly PasswordBox _apiKeyPasswordBox;
        private readonly TextBox _apiKeyVisibleBox;
        private readonly CheckBox _showKeyCheck;
        private readonly TextBox _modelBox;
        private readonly TextBlock _endpointLabel;
        private readonly TextBox _endpointBox;
        private readonly ComboBox _inputModeCombo;
        private readonly CheckBox _translateExplanationCheck;

        public LlmSettings ResultSettings { get; private set; }
        public bool ResultAutoStart { get; private set; }
        public bool QuitRequested { get; private set; }

        private static SolidColorBrush BrushFromHex(string hex)
        {
            var color = (Color)ColorConverter.ConvertFromString(hex);
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }

        public SettingsWindow(LlmSettings current, bool isAutoStartEnabled)
        {
            Title = "QuickTranslate TR — Settings";
            Width = 450;
            SizeToContent = SizeToContent.Height;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            Background = BrushFromHex("#1E1E2E");
            Foreground = BrushFromHex("#CDD6F4");

            var panel = new StackPanel
            {
                Margin = new Thickness(18)
            };

            // Section 1: General & Startup
            panel.Children.Add(new TextBlock
            {
                Text = "General & Startup",
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 15,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White,
                Margin = new Thickness(0, 0, 0, 8)
            });

            _autoStartCheck = CreateCheckBox("Start automatically with Windows", new Thickness(0, 2, 0, 6));
            panel.Children.Add(_autoStartCheck);

            _startupNotificationCheck = CreateCheckBox("Show startup notification when launched", new Thickness(0, 2, 0, 6));
            panel.Children.Add(_startupNotificationCheck);

            _hideTrayCheck = CreateCheckBox("Hide system tray icon (use ⚙ in overlay or relaunch app for Settings)", new Thickness(0, 2, 0, 12));
            panel.Children.Add(_hideTrayCheck);

            panel.Children.Add(new Border
            {
                Height = 1,
                Background = BrushFromHex("#313244"),
                Margin = new Thickness(0, 2, 0, 12)
            });

            // Section 2: LLM API Configuration
            panel.Children.Add(new TextBlock
            {
                Text = "AI Explanation (Optional LLM API)",
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 15,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White,
                Margin = new Thickness(0, 0, 0, 3)
            });

            panel.Children.Add(new TextBlock
            {
                Text = "Used when you press the Explain button in the translation overlay.",
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 11.5,
                Foreground = BrushFromHex("#A6ADC8"),
                Margin = new Thickness(0, 0, 0, 12)
            });

            panel.Children.Add(CreateLabel("Provider"));
            _providerCombo = new ComboBox
            {
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 13,
                Padding = new Thickness(6, 5, 6, 5),
                Margin = new Thickness(0, 0, 0, 10)
            };
            _providerCombo.Items.Add("Gemini");
            _providerCombo.Items.Add("OpenAI");
            _providerCombo.Items.Add("Anthropic");
            _providerCombo.Items.Add("OpenAI-Compatible");
            panel.Children.Add(_providerCombo);

            panel.Children.Add(CreateLabel("API Key"));
            _apiKeyPasswordBox = new PasswordBox
            {
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 13,
                Padding = new Thickness(6, 5, 6, 5),
                Background = BrushFromHex("#181825"),
                Foreground = Brushes.White,
                BorderBrush = BrushFromHex("#45475A"),
                Margin = new Thickness(0, 0, 0, 4)
            };
            _apiKeyVisibleBox = new TextBox
            {
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 13,
                Padding = new Thickness(6, 5, 6, 5),
                Background = BrushFromHex("#181825"),
                Foreground = Brushes.White,
                BorderBrush = BrushFromHex("#45475A"),
                Margin = new Thickness(0, 0, 0, 4),
                Visibility = Visibility.Collapsed
            };
            panel.Children.Add(_apiKeyPasswordBox);
            panel.Children.Add(_apiKeyVisibleBox);

            _showKeyCheck = new CheckBox
            {
                Content = "Show API key",
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 11.5,
                Foreground = BrushFromHex("#A6ADC8"),
                Margin = new Thickness(0, 0, 0, 10)
            };
            _showKeyCheck.Checked += (s, e) =>
            {
                _apiKeyVisibleBox.Text = _apiKeyPasswordBox.Password;
                _apiKeyPasswordBox.Visibility = Visibility.Collapsed;
                _apiKeyVisibleBox.Visibility = Visibility.Visible;
            };
            _showKeyCheck.Unchecked += (s, e) =>
            {
                _apiKeyPasswordBox.Password = _apiKeyVisibleBox.Text;
                _apiKeyVisibleBox.Visibility = Visibility.Collapsed;
                _apiKeyPasswordBox.Visibility = Visibility.Visible;
            };
            panel.Children.Add(_showKeyCheck);

            panel.Children.Add(CreateLabel("Model"));
            _modelBox = new TextBox
            {
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 13,
                Padding = new Thickness(6, 5, 6, 5),
                Background = BrushFromHex("#181825"),
                Foreground = Brushes.White,
                BorderBrush = BrushFromHex("#45475A"),
                Margin = new Thickness(0, 0, 0, 10)
            };
            panel.Children.Add(_modelBox);

            _endpointLabel = CreateLabel("Custom Chat Completions URL");
            _endpointBox = new TextBox
            {
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 12.5,
                Padding = new Thickness(6, 5, 6, 5),
                Background = BrushFromHex("#181825"),
                Foreground = Brushes.White,
                BorderBrush = BrushFromHex("#45475A"),
                Margin = new Thickness(0, 0, 0, 10)
            };
            panel.Children.Add(_endpointLabel);
            panel.Children.Add(_endpointBox);

            panel.Children.Add(CreateLabel("Text Sent to LLM"));
            _inputModeCombo = new ComboBox
            {
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 12.5,
                Padding = new Thickness(6, 5, 6, 5),
                Margin = new Thickness(0, 0, 0, 8)
            };
            _inputModeCombo.Items.Add("Original text (Recommended)");
            _inputModeCombo.Items.Add("Translated text (Turkish)");
            panel.Children.Add(_inputModeCombo);

            _translateExplanationCheck = CreateCheckBox("Translate LLM explanation into Turkish", new Thickness(0, 2, 0, 14));
            panel.Children.Add(_translateExplanationCheck);

            // Buttons
            var buttonGrid = new Grid
            {
                Margin = new Thickness(0, 4, 0, 0)
            };
            buttonGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            buttonGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            buttonGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var quitBtn = new Button
            {
                Content = "Quit App",
                Padding = new Thickness(10, 6, 10, 6),
                Background = BrushFromHex("#3B2330"),
                Foreground = BrushFromHex("#F38BA8"),
                BorderThickness = new Thickness(0)
            };
            quitBtn.Click += (s, e) =>
            {
                QuitRequested = true;
                DialogResult = false;
                Close();
            };
            Grid.SetColumn(quitBtn, 0);
            buttonGrid.Children.Add(quitBtn);

            var buttonRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };

            var cancelBtn = new Button
            {
                Content = "Cancel",
                Width = 84,
                Padding = new Thickness(10, 6, 10, 6),
                Margin = new Thickness(0, 0, 8, 0),
                Background = BrushFromHex("#313244"),
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0),
                IsCancel = true
            };

            var saveBtn = new Button
            {
                Content = "Save",
                Width = 92,
                Padding = new Thickness(10, 6, 10, 6),
                Background = BrushFromHex("#89B4FA"),
                Foreground = BrushFromHex("#11111B"),
                FontWeight = FontWeights.Bold,
                BorderThickness = new Thickness(0),
                IsDefault = true
            };
            saveBtn.Click += OnSaveClick;

            buttonRow.Children.Add(cancelBtn);
            buttonRow.Children.Add(saveBtn);
            Grid.SetColumn(buttonRow, 2);
            buttonGrid.Children.Add(buttonRow);
            panel.Children.Add(buttonGrid);

            Content = panel;

            // Populate values
            string initialProvider = current != null && !string.IsNullOrWhiteSpace(current.Provider)
                ? current.Provider
                : "Gemini";
            _providerCombo.SelectedItem = initialProvider;
            if (_providerCombo.SelectedIndex < 0) _providerCombo.SelectedIndex = 0;

            _apiKeyPasswordBox.Password = current != null ? (current.ApiKey ?? string.Empty) : string.Empty;
            _modelBox.Text = current != null && !string.IsNullOrWhiteSpace(current.Model)
                ? current.Model
                : LlmSettings.GetDefaultModel(initialProvider);
            _endpointBox.Text = current != null && !string.IsNullOrWhiteSpace(current.CustomEndpoint)
                ? current.CustomEndpoint
                : "https://openrouter.ai/api/v1/chat/completions";

            bool sendOriginal = current == null || current.SendOriginalText;
            _inputModeCombo.SelectedIndex = sendOriginal ? 0 : 1;
            _translateExplanationCheck.IsChecked = current == null || current.TranslateExplanation;
            _autoStartCheck.IsChecked = isAutoStartEnabled;
            _startupNotificationCheck.IsChecked = current == null || current.ShowStartupNotification;
            _hideTrayCheck.IsChecked = current != null && current.HideTrayIcon;

            UpdateEndpointVisibility();

            _providerCombo.SelectionChanged += (s, e) =>
            {
                string selected = _providerCombo.SelectedItem as string ?? "Gemini";
                _modelBox.Text = LlmSettings.GetDefaultModel(selected);
                UpdateEndpointVisibility();
            };
        }

        private static CheckBox CreateCheckBox(string text, Thickness margin)
        {
            return new CheckBox
            {
                Content = text,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 12,
                Foreground = BrushFromHex("#CDD6F4"),
                Margin = margin
            };
        }

        private static TextBlock CreateLabel(string text)
        {
            return new TextBlock
            {
                Text = text,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrushFromHex("#BAC2DE"),
                Margin = new Thickness(0, 0, 0, 4)
            };
        }

        private void UpdateEndpointVisibility()
        {
            string selected = _providerCombo.SelectedItem as string ?? "Gemini";
            bool isCustom = string.Equals(selected, "OpenAI-Compatible", StringComparison.OrdinalIgnoreCase);
            var vis = isCustom ? Visibility.Visible : Visibility.Collapsed;
            _endpointLabel.Visibility = vis;
            _endpointBox.Visibility = vis;
        }

        private void OnSaveClick(object sender, RoutedEventArgs e)
        {
            string apiKey = (_showKeyCheck.IsChecked == true ? _apiKeyVisibleBox.Text : _apiKeyPasswordBox.Password).Trim();
            string provider = _providerCombo.SelectedItem as string ?? "Gemini";
            string model = string.IsNullOrWhiteSpace(_modelBox.Text)
                ? LlmSettings.GetDefaultModel(provider)
                : _modelBox.Text.Trim();

            ResultSettings = new LlmSettings
            {
                Provider = provider,
                ApiKey = apiKey,
                Model = model,
                CustomEndpoint = _endpointBox.Text.Trim(),
                SendOriginalText = _inputModeCombo.SelectedIndex == 0,
                TranslateExplanation = _translateExplanationCheck.IsChecked == true,
                ShowStartupNotification = _startupNotificationCheck.IsChecked == true,
                HideTrayIcon = _hideTrayCheck.IsChecked == true
            };
            ResultAutoStart = _autoStartCheck.IsChecked == true;

            DialogResult = true;
            Close();
        }
    }
}
