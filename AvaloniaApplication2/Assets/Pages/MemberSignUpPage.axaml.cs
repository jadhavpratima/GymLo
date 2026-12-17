using System;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace AvaloniaApplication2.Assets.Pages
{
    // Wallet login + create wallet screen.
    //   Back           -> BackRequested   (host returns to PaymentModePage)
    //   Login success  -> LoginSucceeded  (host opens WalletPaymentPage with id + token)
    //   No response in 10 sec -> BackRequested (go back to previous page)
    public partial class MemberSignUpPage : UserControl
    {
        public event Action? BackRequested;
        public event Action<string, string>? LoginSucceeded;   // (Customer_ID, token)

        // PASTE your Apps Script Web App URL here (the one ending with /exec)
        private const string ApiUrl = "https://script.google.com/macros/s/AKfycbwXcnsB1IZSHXw3iBlPlgt26h4J26pVdicH_czWp_P7N02mGj02CPQPtnjs2tN2X3AS/exec";

        private const string LogoUri = "avares://AvaloniaApplication2/Assets/Image/GymloLogo.png";

        // One shared client; we handle the 10 sec timeout ourselves.
        private static readonly HttpClient Http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };

        private Bitmap? _logoBitmap;
        private bool _pinVisible;
        private bool _busy;
        private int _activeInputIndex = 0; // 0: PhoneBox, 1: PinBox

        private CancellationTokenSource? _resultCts;
        private Action? _afterClose;

        private Border? _createKeypadBorder;
        private Button? _createKeypadUnhideButton;
        private const int ResetResendSeconds = 60;

        private Grid? _resetOverlay;
        private Button? _resetCloseButton;
        private Button? _resetSubmitButton;
        private TextBox? _resetEmailBox;
        private TextBlock? _resetStatusText;
        private TextBlock? _resetCountdownText;
        private Button? _resetResendButton;
        private CancellationTokenSource? _resetTimerCts;
        private int _resetSecondsRemaining;
        private Border? _resetKeypadBorder;
        private Button? _resetKeypadUnhideButton;
        private Grid? _createNumericGrid;
        private Grid? _createQwertyGrid;
        private Button? _createKeypadModeButton;
        private TextBlock? _createActiveFieldLabel;
        private Button? _createCapsButton;
        private Button? _resetCapsButton;
        private Button? _loginCapsButton;
        private Grid? _loginKeypadGrid;
        private Grid? _loginQwertyGrid;
        private Button? _loginKeypadModeButton;
        private Button? _loginKeypadHeightButton;
        private int _loginKeypadHeightLevel = 0; // 0=Norm(390), 1=Tall(480), 2=Max(560), 3=Min(320)
        private Button? _createKeypadHeightButton;
        private int _createKeypadHeightLevel = 1; // 0=Norm(400), 1=Tall(480), 2=Max(560), 3=Min(320)
        private readonly System.Collections.Generic.List<Button> _createLetterButtons = new();
        private bool _isCaps = false;
        private bool _isNumericMode = false;
        private bool _isLoginNumericMode = true;

        public MemberSignUpPage()
        {
            InitializeComponent();

            BackButton.Click += (_, _) =>
            {
                if (KeypadBorder != null) KeypadBorder.IsVisible = false;
                BackRequested?.Invoke();
            };
            EyeButton.Click += (_, _) => TogglePin();

            LoginButton.Click += async (_, _) =>
            {
                if (KeypadBorder != null) KeypadBorder.IsVisible = false;
                await LoginAsync();
            };

            _createKeypadBorder = this.FindControl<Border>("CreateKeypadBorder");
            _createKeypadUnhideButton = this.FindControl<Button>("CreateKeypadUnhideButton");
            _resetOverlay = this.FindControl<Grid>("ResetOverlay");
            _resetCloseButton = this.FindControl<Button>("ResetCloseButton");
            _resetSubmitButton = this.FindControl<Button>("ResetSubmitButton");
            _resetEmailBox = this.FindControl<TextBox>("ResetEmailBox");
            _resetStatusText = this.FindControl<TextBlock>("ResetStatusText");
            _resetCountdownText = this.FindControl<TextBlock>("ResetCountdownText");
            _resetResendButton = this.FindControl<Button>("ResetResendButton");
            _resetKeypadBorder = this.FindControl<Border>("ResetKeypadBorder");
            _resetKeypadUnhideButton = this.FindControl<Button>("ResetKeypadUnhideButton");
            _createNumericGrid = this.FindControl<Grid>("CreateNumericGrid");
            _createQwertyGrid = this.FindControl<Grid>("CreateQwertyGrid");
            _createKeypadModeButton = this.FindControl<Button>("CreateKeypadModeButton");
            _createActiveFieldLabel = this.FindControl<TextBlock>("CreateActiveFieldLabel");
            _createCapsButton = this.FindControl<Button>("CreateCapsButton");
            _resetCapsButton = this.FindControl<Button>("ResetCapsButton");
            _loginCapsButton = this.FindControl<Button>("LoginCapsButton");
            _loginKeypadGrid = this.FindControl<Grid>("LoginKeypadGrid");
            _loginQwertyGrid = this.FindControl<Grid>("LoginQwertyGrid");
            _loginKeypadModeButton = this.FindControl<Button>("LoginKeypadModeButton");
            _loginKeypadHeightButton = this.FindControl<Button>("LoginKeypadHeightButton");
            if (_loginKeypadHeightButton != null) _loginKeypadHeightButton.Click += LoginKeypadHeight_Click;
            _createKeypadHeightButton = this.FindControl<Button>("CreateKeypadHeightButton");
            if (_createKeypadHeightButton != null) _createKeypadHeightButton.Click += CreateKeypadHeight_Click;

            string[] letters = { "Q", "W", "E", "R", "T", "Y", "U", "I", "O", "P",
                                 "A", "S", "D", "F", "G", "H", "J", "K", "L",
                                 "Z", "X", "C", "V", "B", "N", "M" };
            foreach (var prefix in new[] { "CreateKey", "ResetKey", "LoginKey" })
            {
                foreach (var letter in letters)
                {
                    var b = this.FindControl<Button>(prefix + letter);
                    if (b != null) _createLetterButtons.Add(b);
                }
            }

            CreateWalletButton.Click += (_, _) => OpenCreatePopup();
            CreateCloseButton.Click += (_, _) =>
            {
                if (_createKeypadBorder != null) _createKeypadBorder.IsVisible = false;
                CreateOverlay.IsVisible = false;
            };
            CreateSubmitButton.Click += async (_, _) =>
            {
                if (_createKeypadBorder != null) _createKeypadBorder.IsVisible = false;
                await SignupAsync();
            };

            ForgotPinButton.Click += (_, _) => OpenResetPopup();
            if (_resetCloseButton != null)
            {
                _resetCloseButton.Click += (_, _) =>
                {
                    StopResetTimer();
                    if (_resetKeypadBorder != null) _resetKeypadBorder.IsVisible = false;
                    if (_resetOverlay != null) _resetOverlay.IsVisible = false;
                };
            }
            if (_resetSubmitButton != null)
            {
                _resetSubmitButton.Click += async (_, _) =>
                {
                    if (_resetKeypadBorder != null) _resetKeypadBorder.IsVisible = false;
                    if (_resetKeypadUnhideButton != null) _resetKeypadUnhideButton.IsVisible = true;
                    await ResetPasswordAsync();
                };
            }
            if (_resetResendButton != null)
            {
                _resetResendButton.Click += async (_, _) =>
                {
                    if (_resetKeypadBorder != null) _resetKeypadBorder.IsVisible = false;
                    if (_resetKeypadUnhideButton != null) _resetKeypadUnhideButton.IsVisible = true;
                    await ResetPasswordAsync();
                };
            }

            ResultCloseButton.Click += (_, _) => CloseResult();

            PhoneBox.AddHandler(InputElement.PointerPressedEvent, (_, _) => SelectActiveField(0, true),
                RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
            PinBox.AddHandler(InputElement.PointerPressedEvent, (_, _) => SelectActiveField(1, true),
                RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
            PhoneBox.GotFocus += (_, _) => SelectActiveField(0, true);
            PinBox.GotFocus += (_, _) => SelectActiveField(1, true);

            NewEmailBox.AddHandler(InputElement.PointerPressedEvent, (_, _) => SelectActiveField(2, true),
                RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
            NewPhoneBox.AddHandler(InputElement.PointerPressedEvent, (_, _) => SelectActiveField(3, true),
                RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
            NewPinBox.AddHandler(InputElement.PointerPressedEvent, (_, _) => SelectActiveField(4, true),
                RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
            NewEmailBox.GotFocus += (_, _) => SelectActiveField(2, true);
            NewPhoneBox.GotFocus += (_, _) => SelectActiveField(3, true);
            NewPinBox.GotFocus += (_, _) => SelectActiveField(4, true);

            if (_resetEmailBox != null)
            {
                _resetEmailBox.AddHandler(InputElement.PointerPressedEvent, (_, _) => SelectActiveField(5, true),
                    RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
                _resetEmailBox.GotFocus += (_, _) => SelectActiveField(5, true);
            }

            LoadLogo();
            SelectActiveField(0, showKeypad: false);
        }

        // ---------------- KEYPAD HELPERS ----------------

        private void SelectActiveField(int index, bool showKeypad = true)
        {
            _activeInputIndex = index;
            if (index <= 1)
            {
                if (_createKeypadBorder != null) _createKeypadBorder.IsVisible = false;
                if (_resetKeypadBorder != null) _resetKeypadBorder.IsVisible = false;

                if (ActiveFieldLabel != null)
                {
                    ActiveFieldLabel.Text = index switch
                    {
                        0 => "PHONE NUMBER",
                        1 => "PASSWORD",
                        _ => "INPUT"
                    };
                }

                if (showKeypad && KeypadBorder != null)
                {
                    KeypadBorder.IsVisible = true;
                    if (KeypadUnhideButton != null) KeypadUnhideButton.IsVisible = false;
                }

                switch (index)
                {
                    case 0:
                        SetLoginKeypadMode(true);  // Numeric keypad for 10-digit Phone
                        PhoneBox.Focus();
                        break;
                    case 1:
                        SetLoginKeypadMode(false); // Alphabet + numbers QWERTY keypad for Password
                        PinBox.Focus();
                        break;
                }
            }
            else if (index == 5)
            {
                if (KeypadBorder != null) KeypadBorder.IsVisible = false;
                if (_createKeypadBorder != null) _createKeypadBorder.IsVisible = false;

                if (showKeypad && _resetKeypadBorder != null)
                {
                    _resetKeypadBorder.IsVisible = true;
                    if (_resetKeypadUnhideButton != null) _resetKeypadUnhideButton.IsVisible = false;
                }

                _resetEmailBox?.Focus();
            }
            else
            {
                if (KeypadBorder != null) KeypadBorder.IsVisible = false;
                if (_resetKeypadBorder != null) _resetKeypadBorder.IsVisible = false;

                if (_createActiveFieldLabel != null)
                {
                    _createActiveFieldLabel.Text = index switch
                    {
                        2 => "EMAIL",
                        3 => "PHONE",
                        4 => "PASSWORD",
                        _ => "INPUT"
                    };
                }

                if (index == 2)
                {
                    SetCreateKeypadMode(false); // QWERTY for Email
                }
                else if (index == 3)
                {
                    SetCreateKeypadMode(true);  // Numeric for Phone
                }
                else if (index == 4)
                {
                    SetCreateKeypadMode(false); // QWERTY (letters + numbers) for Create Password
                }

                if (showKeypad && _createKeypadBorder != null)
                {
                    _createKeypadBorder.IsVisible = true;
                    if (_createKeypadUnhideButton != null) _createKeypadUnhideButton.IsVisible = false;
                }

                switch (index)
                {
                    case 2: NewEmailBox.Focus(); break;
                    case 3: NewPhoneBox.Focus(); break;
                    case 4: NewPinBox.Focus(); break;
                }
            }
        }

        private void KeypadHide_Click(object? sender, RoutedEventArgs e)
        {
            if (KeypadBorder != null)
            {
                KeypadBorder.IsVisible = false;
            }
            if (KeypadUnhideButton != null)
            {
                KeypadUnhideButton.IsVisible = true;
            }
        }

        private void KeypadUnhide_Click(object? sender, RoutedEventArgs e)
        {
            if (KeypadBorder != null)
            {
                KeypadBorder.IsVisible = true;
            }
            if (KeypadUnhideButton != null)
            {
                KeypadUnhideButton.IsVisible = false;
            }
        }

        private void CreateKeypadHide_Click(object? sender, RoutedEventArgs e)
        {
            if (_createKeypadBorder != null)
            {
                _createKeypadBorder.IsVisible = false;
            }
            if (_createKeypadUnhideButton != null)
            {
                _createKeypadUnhideButton.IsVisible = true;
            }
        }

        private void CreateKeypadUnhide_Click(object? sender, RoutedEventArgs e)
        {
            if (_createKeypadBorder != null)
            {
                _createKeypadBorder.IsVisible = true;
            }
            if (_createKeypadUnhideButton != null)
            {
                _createKeypadUnhideButton.IsVisible = false;
            }
        }

        private void ResetKeypadHide_Click(object? sender, RoutedEventArgs e)
        {
            if (_resetKeypadBorder != null) _resetKeypadBorder.IsVisible = false;
            if (_resetKeypadUnhideButton != null) _resetKeypadUnhideButton.IsVisible = true;
        }

        private void ResetKeypadUnhide_Click(object? sender, RoutedEventArgs e)
        {
            if (_resetKeypadBorder != null) _resetKeypadBorder.IsVisible = true;
            if (_resetKeypadUnhideButton != null) _resetKeypadUnhideButton.IsVisible = false;
        }

        private void LoginKeypadMode_Click(object? sender, RoutedEventArgs e)
        {
            SetLoginKeypadMode(!_isLoginNumericMode);
        }

        private void SetLoginKeypadMode(bool numeric)
        {
            _isLoginNumericMode = numeric;
            if (_loginKeypadGrid != null) _loginKeypadGrid.IsVisible = numeric;
            if (_loginQwertyGrid != null) _loginQwertyGrid.IsVisible = !numeric;
            if (_loginKeypadModeButton != null) _loginKeypadModeButton.Content = numeric ? "ABC" : "123";
        }

        private void CreateKeypadMode_Click(object? sender, RoutedEventArgs e)
        {
            SetCreateKeypadMode(!_isNumericMode);
        }

        private void SetCreateKeypadMode(bool numeric)
        {
            _isNumericMode = numeric;
            if (_createNumericGrid != null) _createNumericGrid.IsVisible = numeric;
            if (_createQwertyGrid != null) _createQwertyGrid.IsVisible = !numeric;
            if (_createKeypadModeButton != null) _createKeypadModeButton.Content = numeric ? "ABC" : "123";
        }

        private void CreateKeypadCaps_Click(object? sender, RoutedEventArgs e)
        {
            _isCaps = !_isCaps;
            string label = _isCaps ? "CAPS" : "caps";
            var fg = new SolidColorBrush(Color.Parse(_isCaps ? "#A3FF00" : "#FFFFFF"));
            foreach (var capsBtn in new[] { _createCapsButton, _resetCapsButton, _loginCapsButton })
            {
                if (capsBtn == null) continue;
                capsBtn.Content = label;
                capsBtn.Foreground = fg;
            }
            foreach (var btn in _createLetterButtons)
            {
                if (btn.Tag is string s && !string.IsNullOrEmpty(s))
                {
                    btn.Content = _isCaps ? s.ToUpperInvariant() : s.ToLowerInvariant();
                }
            }
        }

        private void CreatePrevField_Click(object? sender, RoutedEventArgs e)
        {
            if (_activeInputIndex == 2) SelectActiveField(4);
            else if (_activeInputIndex == 3) SelectActiveField(2);
            else if (_activeInputIndex == 4) SelectActiveField(3);
        }

        private void CreateNextField_Click(object? sender, RoutedEventArgs e)
        {
            if (_activeInputIndex == 2) SelectActiveField(3);
            else if (_activeInputIndex == 3) SelectActiveField(4);
            else if (_activeInputIndex == 4) SelectActiveField(2);
        }

        private void ClearInputStatuses()
        {
            StatusText.Text = "";
            CreateStatusText.Text = "";
            if (_resetStatusText != null) _resetStatusText.Text = "";
        }

        private void QwertyKey_Click(object? sender, RoutedEventArgs e)
        {
            if (sender is not Button btn) return;
            string text = btn.Content?.ToString() ?? "";
            if (string.IsNullOrEmpty(text)) return;
            TextBox active = GetActiveTextBox();
            active.Text = (active.Text ?? "") + text;
            active.CaretIndex = active.Text.Length;
            ClearInputStatuses();
        }

        private void KeypadSpace_Click(object? sender, RoutedEventArgs e)
        {
            TextBox active = GetActiveTextBox();
            active.Text = (active.Text ?? "") + " ";
            active.CaretIndex = active.Text.Length;
        }

        private TextBox GetActiveTextBox()
        {
            return _activeInputIndex switch
            {
                0 => PhoneBox,
                1 => PinBox,
                2 => NewEmailBox,
                3 => NewPhoneBox,
                4 => NewPinBox,
                5 => _resetEmailBox ?? PhoneBox,
                _ => PhoneBox
            };
        }

        private void KeypadDigit_Click(object? sender, RoutedEventArgs e)
        {
            if (sender is not Button btn) return;
            string digit = (btn.Tag as string) ?? (btn.Content?.ToString() ?? "");
            if (string.IsNullOrEmpty(digit)) return;

            TextBox active = GetActiveTextBox();
            string current = active.Text ?? "";

            if (_activeInputIndex == 0 || _activeInputIndex == 3)
            {
                // Phone number: max 10 digits
                if (current.Length < 10)
                {
                    active.Text = current + digit;
                    StatusText.Text = "";
                    CreateStatusText.Text = "";
                    if (active.Text.Length == 10)
                    {
                        if (_activeInputIndex == 0) SelectActiveField(1); // Auto-advance to Pin
                        else if (_activeInputIndex == 3) SelectActiveField(4); // Auto-advance to NewPin
                    }
                }
            }
            else
            {
                active.Text = current + digit;
                StatusText.Text = "";
                CreateStatusText.Text = "";
            }
        }

        private void KeypadBackspace_Click(object? sender, RoutedEventArgs e)
        {
            TextBox active = GetActiveTextBox();
            string current = active.Text ?? "";
            if (current.Length > 0)
            {
                active.Text = current.Substring(0, current.Length - 1);
                ClearInputStatuses();
            }
            else if (_activeInputIndex == 1)
            {
                SelectActiveField(0);
            }
            else if (_activeInputIndex == 4)
            {
                SelectActiveField(3);
            }
            else if (_activeInputIndex == 3)
            {
                SelectActiveField(2);
            }
        }

        private void LoginKeypadHeight_Click(object? sender, RoutedEventArgs e)
        {
            _loginKeypadHeightLevel = (_loginKeypadHeightLevel + 1) % 4;
            ApplyLoginKeypadHeight();
        }

        private void ApplyLoginKeypadHeight()
        {
            double h = _loginKeypadHeightLevel switch { 1 => 480, 2 => 560, 3 => 320, _ => 390 };
            string label = _loginKeypadHeightLevel switch { 1 => "SIZE: TALL", 2 => "SIZE: MAX", 3 => "SIZE: MIN", _ => "SIZE: NORM" };
            if (_loginKeypadHeightButton != null) _loginKeypadHeightButton.Content = label;
            if (_loginKeypadGrid != null) _loginKeypadGrid.Height = h;
            if (_loginQwertyGrid != null) _loginQwertyGrid.Height = h;
        }

        private void CreateKeypadHeight_Click(object? sender, RoutedEventArgs e)
        {
            _createKeypadHeightLevel = (_createKeypadHeightLevel + 1) % 4;
            ApplyCreateKeypadHeight();
        }

        private void ApplyCreateKeypadHeight()
        {
            double h = _createKeypadHeightLevel switch { 1 => 480, 2 => 560, 3 => 320, _ => 400 };
            string label = _createKeypadHeightLevel switch { 1 => "SIZE: TALL", 2 => "SIZE: MAX", 3 => "SIZE: MIN", _ => "SIZE: NORM" };
            if (_createKeypadHeightButton != null) _createKeypadHeightButton.Content = label;
            if (_createNumericGrid != null) _createNumericGrid.Height = h;
            if (_createQwertyGrid != null) _createQwertyGrid.Height = h;
        }

        private void KeypadClear_Click(object? sender, RoutedEventArgs e)
        {
            GetActiveTextBox().Text = "";
            ClearInputStatuses();
        }

        private void PrevField_Click(object? sender, RoutedEventArgs e)
        {
            if (_activeInputIndex == 1) SelectActiveField(0);
            else if (_activeInputIndex == 0) SelectActiveField(1);
        }

        private void NextField_Click(object? sender, RoutedEventArgs e)
        {
            PrevField_Click(sender, e);
        }

        // ---------------- UI helpers ----------------

        private void TogglePin()
        {
            _pinVisible = !_pinVisible;
            PinBox.PasswordChar = _pinVisible ? '\0' : '●';
            EyeSlash.IsVisible = !_pinVisible;
        }

        private void SetStatus(string text, bool isError)
        {
            StatusText.Text = text;
            StatusText.Foreground = new SolidColorBrush(Color.Parse(isError ? "#C0392B" : "#B8C2B0"));
        }

        private void SetBusy(bool busy)
        {
            _busy = busy;
            LoginButton.IsEnabled = !busy;
            CreateSubmitButton.IsEnabled = !busy;
            UpdateResetButtonsState();
        }

        private void UpdateResetButtonsState()
        {
            bool enabled = !_busy && _resetSecondsRemaining <= 0;
            if (_resetSubmitButton != null)
            {
                _resetSubmitButton.IsEnabled = enabled;
                _resetSubmitButton.Opacity = enabled ? 1.0 : 0.45;
            }
            if (_resetResendButton != null)
            {
                _resetResendButton.IsEnabled = enabled;
            }
        }

        private void OpenResetPopup()
        {
            StopResetTimer();
            if (KeypadBorder != null) KeypadBorder.IsVisible = false;
            if (_resetEmailBox != null) _resetEmailBox.Text = "";
            SetResetStatus("", isError: false);
            if (_resetOverlay != null) _resetOverlay.IsVisible = true;
            SelectActiveField(5, showKeypad: true);
        }

        private void StopResetTimer()
        {
            _resetTimerCts?.Cancel();
            _resetTimerCts?.Dispose();
            _resetTimerCts = null;
            _resetSecondsRemaining = 0;

            if (_resetCountdownText != null)
            {
                _resetCountdownText.IsVisible = false;
                _resetCountdownText.Text = "";
            }
            if (_resetResendButton != null)
            {
                _resetResendButton.IsVisible = false;
            }
            UpdateResetButtonsState();
        }

        private async void StartResetCooldownTimer()
        {
            _resetTimerCts?.Cancel();
            _resetTimerCts?.Dispose();
            var cts = new CancellationTokenSource();
            _resetTimerCts = cts;

            _resetSecondsRemaining = ResetResendSeconds;
            if (_resetResendButton != null) _resetResendButton.IsVisible = false;
            if (_resetCountdownText != null)
            {
                _resetCountdownText.IsVisible = true;
                _resetCountdownText.Text = FormatResetCountdown(_resetSecondsRemaining);
            }
            UpdateResetButtonsState();

            try
            {
                while (_resetSecondsRemaining > 0)
                {
                    await Task.Delay(1000, cts.Token);
                    _resetSecondsRemaining--;

                    if (_resetSecondsRemaining > 0)
                    {
                        if (_resetCountdownText != null)
                            _resetCountdownText.Text = FormatResetCountdown(_resetSecondsRemaining);
                    }
                    else
                    {
                        if (_resetCountdownText != null)
                            _resetCountdownText.Text = "Didn't receive the link?";
                        if (_resetResendButton != null)
                            _resetResendButton.IsVisible = true;
                        UpdateResetButtonsState();
                    }
                }
            }
            catch (OperationCanceledException) when (cts.IsCancellationRequested)
            {
            }
        }

        private static string FormatResetCountdown(int secondsRemaining)
        {
            TimeSpan t = TimeSpan.FromSeconds(Math.Max(0, secondsRemaining));
            return $"Didn't receive the link? Resend in {t:mm\\:ss}";
        }

        private void SetResetStatus(string text, bool isError, bool isSuccess = false)
        {
            if (_resetStatusText == null) return;
            _resetStatusText.Text = text;
            string hex = isSuccess ? "#A3FF00" : (isError ? "#C0392B" : "#B8C2B0");
            _resetStatusText.Foreground = new SolidColorBrush(Color.Parse(hex));
        }

        private void OpenCreatePopup()
        {
            if (KeypadBorder != null) KeypadBorder.IsVisible = false;
            NewEmailBox.Text = "";
            NewPhoneBox.Text = "";
            NewPinBox.Text = "";
            CreateStatusText.Text = "";
            CreateOverlay.IsVisible = true;
            SelectActiveField(2, showKeypad: true);
        }

        // Shows the success / failed popup. Closes itself after 2 sec,
        // or earlier if the user taps X. Then runs afterClose (if any).
        private async void ShowResult(bool ok, string message, Action? afterClose = null)
        {
            _resultCts?.Cancel();
            var cts = new CancellationTokenSource();
            _resultCts = cts;
            _afterClose = afterClose;

            ResultIcon.Text = ok ? "✓" : "✕";
            ResultIconBox.Background = new SolidColorBrush(Color.Parse(ok ? "#A3FF00" : "#C0392B"));
            ResultTitle.Text = ok ? "SUCCESS" : "FAILED";
            ResultMessage.Text = message;
            ResultOverlay.IsVisible = true;

            try
            {
                await Task.Delay(2000, cts.Token);
            }
            catch (TaskCanceledException)
            {
                return;   // closed by X, CloseResult already handled everything
            }

            CloseResult();
        }

        private void CloseResult()
        {
            _resultCts?.Cancel();
            _resultCts = null;
            ResultOverlay.IsVisible = false;

            var action = _afterClose;
            _afterClose = null;
            action?.Invoke();
        }

        // ---------------- API ----------------

        // Sends the JSON payload to Apps Script and returns the raw response text. Throws on timeout or HTTP failure.
        private static async Task<string> PostApiTextAsync(object body, string mediaType = "application/json")
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            var content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, mediaType);

            using var response = await Http.PostAsync(ApiUrl, content, cts.Token);
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadAsStringAsync(cts.Token);
        }

        // Sends the JSON to Apps Script and parses JSON. Throws if no answer within 10 sec.
        private static async Task<JsonElement> CallApi(object body, string mediaType = "application/json")
        {
            string text = await PostApiTextAsync(body, mediaType);
            using var doc = JsonDocument.Parse(text);
            return doc.RootElement.Clone();
        }

        private static bool IsSuccess(JsonElement r)
        {
            return r.TryGetProperty("success", out var s) && s.ValueKind == JsonValueKind.True;
        }

        private static string GetMessage(JsonElement r)
        {
            if (r.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.String)
                return m.GetString() ?? "Something went wrong";
            return "Something went wrong";
        }

        private void ShowNoResponse()
        {
            ShowResult(false, "No response from server. Going back...", () => BackRequested?.Invoke());
        }

        // ---------------- LOGIN ----------------

        private async Task LoginAsync()
        {
            if (_busy) return;

            var phone = (PhoneBox.Text ?? "").Trim();
            var pin = PinBox.Text ?? "";

            if (!Regex.IsMatch(phone, @"^\d{10}$"))
            {
                SetStatus("Enter a valid 10-digit phone number", true);
                return;
            }
            if (pin.Length == 0)
            {
                SetStatus("Enter your password", true);
                return;
            }

            SetBusy(true);
            SetStatus("Please wait...", false);

            try
            {
                var r = await CallApi(new { action = "login", mobile = phone, password = pin });
                SetStatus("", false);

                if (IsSuccess(r))
                {
                    var id = r.GetProperty("Customer_ID").GetString() ?? "";
                    var token = r.GetProperty("token").GetString() ?? "";
                    PinBox.Text = "";

                    ShowResult(true, "Login successful", () => LoginSucceeded?.Invoke(id, token));
                }
                else
                {
                    ShowResult(false, GetMessage(r));
                }
            }
            catch (Exception ex) when (ex is OperationCanceledException ||
                                       ex is HttpRequestException ||
                                       ex is JsonException)
            {
                SetStatus("", false);
                ShowNoResponse();
            }
            finally
            {
                SetBusy(false);
            }
        }

        // ---------------- CREATE WALLET ----------------

        private async Task SignupAsync()
        {
            if (_busy) return;

            var email = (NewEmailBox.Text ?? "").Trim();
            var phone = (NewPhoneBox.Text ?? "").Trim();
            var pin = NewPinBox.Text ?? "";

            if (!Regex.IsMatch(email, @"^[^\s@]+@[^\s@]+\.[^\s@]+$"))
            {
                CreateStatusText.Text = "Enter a valid email address";
                return;
            }
            if (!Regex.IsMatch(phone, @"^\d{10}$"))
            {
                CreateStatusText.Text = "Enter a valid 10-digit phone number";
                return;
            }
            if (pin.Length == 0)
            {
                CreateStatusText.Text = "Enter a password";
                return;
            }

            CreateStatusText.Text = "Please wait...";
            SetBusy(true);

            try
            {
                var r = await CallApi(new { action = "signup", email = email, mobile = phone, password = pin });
                CreateStatusText.Text = "";

                if (IsSuccess(r))
                {
                    ShowResult(true, "Wallet created! Please login now.", () =>
                    {
                        CreateOverlay.IsVisible = false;
                        PhoneBox.Text = phone;     // fill the login phone for the user
                        PinBox.Text = "";
                    });
                }
                else
                {
                    // e.g. "Mobile number already registered"
                    ShowResult(false, GetMessage(r));
                }
            }
            catch (Exception ex) when (ex is OperationCanceledException ||
                                       ex is HttpRequestException ||
                                       ex is JsonException)
            {
                CreateStatusText.Text = "";
                CreateOverlay.IsVisible = false;
                ShowNoResponse();
            }
            finally
            {
                SetBusy(false);
            }
        }

        // ---------------- RESET PASSWORD ----------------

        private async Task ResetPasswordAsync()
        {
            if (_busy) return;

            var email = (_resetEmailBox?.Text ?? "").Trim();

            if (!Regex.IsMatch(email, @"^[^\s@]+@[^\s@]+\.[^\s@]+$"))
            {
                SetResetStatus("Enter a valid email address", isError: true);
                return;
            }

            SetResetStatus("Please wait...", isError: false);
            SetBusy(true);

            try
            {
                string responseText = await PostApiTextAsync(new { action = "resetPassword", email = email }, "text/plain");

                if (!string.IsNullOrWhiteSpace(responseText))
                {
                    try
                    {
                        using var doc = JsonDocument.Parse(responseText);
                        if (doc.RootElement.TryGetProperty("success", out var s) && s.ValueKind == JsonValueKind.False)
                        {
                            SetResetStatus(GetMessage(doc.RootElement), isError: true);
                            return;
                        }
                    }
                    catch (JsonException)
                    {
                        // Non-JSON HTTP 200 success text from Apps Script is treated as success.
                    }
                }

                // Do not navigate or display any generated password; show the confirmation message only.
                SetResetStatus("Password reset link sent to your email.", isError: false, isSuccess: true);
                StartResetCooldownTimer();
            }
            catch (Exception ex) when (ex is OperationCanceledException ||
                                       ex is HttpRequestException)
            {
                SetResetStatus("Unable to send reset link. Please try again.", isError: true);
            }
            finally
            {
                SetBusy(false);
            }
        }

        // ---------------- Logo ----------------

        private void LoadLogo()
        {
            if (_logoBitmap == null)
            {
                try
                {
                    using var stream = AssetLoader.Open(new Uri(LogoUri));
                    _logoBitmap = new Bitmap(stream);
                }
                catch
                {
                    _logoBitmap = null;
                }
            }

            LogoImage.Source = _logoBitmap;
            LogoImage.IsVisible = _logoBitmap != null;
            LogoText.IsVisible = _logoBitmap == null;
        }

        protected override void OnAttachedToVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
        {
            base.OnAttachedToVisualTree(e);
            LoadLogo();
        }

        protected override void OnDetachedFromVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
        {
            _resultCts?.Cancel();
            _resultCts = null;
            StopResetTimer();

            LogoImage.Source = null;
            _logoBitmap?.Dispose();
            _logoBitmap = null;

            base.OnDetachedFromVisualTree(e);
        }
    }
}