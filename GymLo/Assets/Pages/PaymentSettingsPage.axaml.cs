using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using System;
using System.Threading.Tasks;

namespace GymLo.Assets.Pages
{
    public partial class PaymentSettingsPage : UserControl
    {
        public event Action? BackRequested;

        private bool _isSaving = false;
        private bool _isNumericMode = false;
        private bool _isCaps = true;
        private TextBox? _activeTextBox;
        private readonly Button[] _letterButtons;

        private static readonly IBrush LimeBrush = Brush.Parse("#A3FF00");
        private static readonly IBrush WhiteBrush = Brush.Parse("#FFFFFF");

        public PaymentSettingsPage()
        {
            InitializeComponent();

            _letterButtons = new[]
            {
                KeyQ, KeyW, KeyE, KeyR, KeyT, KeyY, KeyU, KeyI, KeyO, KeyP,
                KeyA, KeyS, KeyD, KeyF, KeyG, KeyH, KeyJ, KeyK, KeyL,
                KeyZ, KeyX, KeyC, KeyV, KeyB, KeyN, KeyM
            };

            MidTextBox.AddHandler(InputElement.PointerPressedEvent, (_, _) => ShowKeypad(),
                RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
            MidTextBox.GotFocus += (_, _) =>
            {
                _activeTextBox = MidTextBox;
                ShowKeypad();
            };
            RazorpaySecretTextBox.AddHandler(InputElement.PointerPressedEvent, (_, _) =>
            {
                _activeTextBox = RazorpaySecretTextBox;
                ShowKeypad();
            }, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
            RazorpaySecretTextBox.GotFocus += (_, _) =>
            {
                _activeTextBox = RazorpaySecretTextBox;
                ShowKeypad();
            };

            LoadSettings();

            ProviderComboBox.SelectionChanged +=
                ProviderComboBox_SelectionChanged;

            PaymentToggleButton.Click +=
                PaymentToggleButton_Click;

            SaveButton.Click +=
                SaveButton_Click;

            CancelButton.Click +=
                CancelButton_Click;
        }

        private void ShowKeypad()
        {
            if (KeypadBorder != null)
            {
                KeypadBorder.IsVisible = true;
            }
            if (KeypadUnhideButton != null)
            {
                KeypadUnhideButton.IsVisible = false;
            }
            (_activeTextBox ?? MidTextBox).Focus();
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
            ShowKeypad();
        }

        private void SetKeypadMode(bool numeric)
        {
            _isNumericMode = numeric;
            if (NumericKeypadGrid != null) NumericKeypadGrid.IsVisible = numeric;
            if (QwertyKeypadGrid != null) QwertyKeypadGrid.IsVisible = !numeric;
            if (KeypadModeButton != null) KeypadModeButton.Content = numeric ? "ABC" : "123";
        }

        private void KeypadMode_Click(object? sender, RoutedEventArgs e)
        {
            SetKeypadMode(!_isNumericMode);
        }

        private void KeypadCaps_Click(object? sender, RoutedEventArgs e)
        {
            _isCaps = !_isCaps;
            UpdateCapsState();
        }

        private void UpdateCapsState()
        {
            if (CapsButton != null)
            {
                CapsButton.Content = _isCaps ? "CAPS" : "caps";
                CapsButton.Foreground = _isCaps ? LimeBrush : WhiteBrush;
            }

            foreach (Button btn in _letterButtons)
            {
                if (btn.Tag is string s && !string.IsNullOrEmpty(s))
                {
                    btn.Content = _isCaps ? s.ToUpperInvariant() : s.ToLowerInvariant();
                }
            }
        }

        private void InsertText(string text)
        {
            TextBox field = _activeTextBox ?? MidTextBox;
            string current = field.Text ?? "";
            int start = Math.Clamp(field.SelectionStart, 0, current.Length);
            int end = Math.Clamp(field.SelectionEnd, 0, current.Length);
            if (start > end) { int t = start; start = end; end = t; }

            int len = end - start;
            if (len > 0)
            {
                field.Text = current.Remove(start, len).Insert(start, text);
                field.CaretIndex = start + text.Length;
                field.SelectionStart = field.CaretIndex;
                field.SelectionEnd = field.CaretIndex;
            }
            else
            {
                int caret = Math.Clamp(field.CaretIndex, 0, current.Length);
                field.Text = current.Insert(caret, text);
                field.CaretIndex = caret + text.Length;
            }
        }

        private void DeleteText()
        {
            TextBox field = _activeTextBox ?? MidTextBox;
            string current = field.Text ?? "";
            if (current.Length == 0) return;

            int start = Math.Clamp(field.SelectionStart, 0, current.Length);
            int end = Math.Clamp(field.SelectionEnd, 0, current.Length);
            if (start > end) { int t = start; start = end; end = t; }

            int len = end - start;
            if (len > 0)
            {
                field.Text = current.Remove(start, len);
                field.CaretIndex = start;
                field.SelectionStart = start;
                field.SelectionEnd = start;
            }
            else
            {
                int caret = Math.Clamp(field.CaretIndex, 0, current.Length);
                if (caret > 0)
                {
                    field.Text = current.Remove(caret - 1, 1);
                    field.CaretIndex = caret - 1;
                }
            }
        }

        private void ClearText()
        {
            TextBox field = _activeTextBox ?? MidTextBox;
            field.Text = "";
            field.CaretIndex = 0;
        }

        private void KeypadDigit_Click(object? sender, RoutedEventArgs e)
        {
            if (sender is not Button btn) return;
            string digit = (btn.Tag as string) ?? (btn.Content?.ToString() ?? "");
            if (string.IsNullOrEmpty(digit)) return;
            InsertText(digit);
        }

        private void KeypadBackspace_Click(object? sender, RoutedEventArgs e)
        {
            DeleteText();
        }

        private void KeypadClear_Click(object? sender, RoutedEventArgs e)
        {
            ClearText();
        }

        private void QwertyKey_Click(object? sender, RoutedEventArgs e)
        {
            if (sender is not Button btn) return;
            string text = btn.Content?.ToString() ?? "";
            if (string.IsNullOrEmpty(text)) return;
            InsertText(text);
        }

        private void KeypadSpace_Click(object? sender, RoutedEventArgs e)
        {
            InsertText(" ");
        }


        // =========================================================
        // LOAD SETTINGS
        // =========================================================

        private void LoadSettings()
        {
            UpdatePaymentUI(
                Drinks.PaymentEnabled);

            ProviderComboBox.SelectedIndex =
                Drinks.PaymentProvider == "Razorpay"
                    ? 1
                    : 0;

            MidTextBox.Text =
                Drinks.PaymentProvider == "Razorpay"
                    ? Drinks.RazorpayKeyId
                    : Drinks.MerchantId ?? "";

            RazorpaySecretTextBox.Text =
                Drinks.RazorpayKeySecret;

            UpdateProviderLabel();

            StatusText.Text = "";
        }

        private void ProviderComboBox_SelectionChanged(
            object? sender,
            SelectionChangedEventArgs e)
        {
            UpdateProviderLabel();
        }

        private void UpdateProviderLabel()
        {
            bool razorpay =
                ProviderComboBox.SelectedIndex == 1;

            PaymentAccountLabel.Text =
                razorpay ? "RAZORPAY KEY ID" : "PHONEPE MID";

            MidTextBox.PlaceholderText =
                razorpay
                    ? "Enter Razorpay Key ID"
                    : "Enter PhonePe MID";

            RazorpaySecretLabel.IsVisible = razorpay;
            RazorpaySecretTextBox.IsVisible = razorpay;

            if (razorpay)
            {
                MidTextBox.Text =
                    Drinks.RazorpayKeyId;
                RazorpaySecretTextBox.Text =
                    Drinks.RazorpayKeySecret;
            }
            else
            {
                MidTextBox.Text =
                    Drinks.MerchantId;
            }
        }


        // =========================================================
        // UPDATE PAYMENT UI
        // (colors only changed: ON = lime, OFF = dark green)
        // =========================================================

        private void UpdatePaymentUI(
            bool enabled)
        {
            PaymentToggleButton.Content =
                enabled ? "ON" : "OFF";

            if (enabled)
            {
                PaymentToggleButton.Background =
                    new SolidColorBrush(
                        Color.Parse("#A3FF00"));

                PaymentToggleButton.BorderBrush =
                    new SolidColorBrush(
                        Color.Parse("#A3FF00"));

                PaymentToggleButton.Foreground =
                    new SolidColorBrush(
                        Color.Parse("#080A08"));
            }
            else
            {
                PaymentToggleButton.Background =
                    new SolidColorBrush(
                        Color.Parse("#080A08"));

                PaymentToggleButton.BorderBrush =
                    new SolidColorBrush(
                        Color.Parse("#080A08"));

                PaymentToggleButton.Foreground =
                    new SolidColorBrush(
                        Color.Parse("#FFFFFF"));
            }
        }


        // =========================================================
        // PAYMENT ON / OFF
        // =========================================================

        private void PaymentToggleButton_Click(
            object? sender,
            RoutedEventArgs e)
        {
            bool newState =
                !Drinks.PaymentEnabled;

            bool saved =
                Drinks.SetPaymentEnabled(
                    newState);

            if (saved)
            {
                UpdatePaymentUI(
                    newState);

                StatusText.Text =
                    "PAYMENT SETTING SAVED";

                StatusText.Foreground =
                    new SolidColorBrush(
                        Color.Parse("#A3FF00"));
            }
            else
            {
                UpdatePaymentUI(
                    Drinks.PaymentEnabled);

                StatusText.Text =
                    "SAVE FAILED";

                StatusText.Foreground =
                    new SolidColorBrush(
                        Color.Parse("#C62828"));
            }
        }


        // =========================================================
        // SAVE
        // =========================================================

        private async void SaveButton_Click(
            object? sender,
            RoutedEventArgs e)
        {
            if (KeypadBorder != null) KeypadBorder.IsVisible = false;
            if (_isSaving)
                return;

            _isSaving = true;

            string mid =
                MidTextBox.Text?.Trim() ?? "";

            string provider =
                ProviderComboBox.SelectedIndex == 1
                    ? "Razorpay"
                    : "PhonePe";

            string razorpayKeyId =
                RazorpaySecretTextBox.IsVisible
                    ? MidTextBox.Text?.Trim() ?? ""
                    : "";

            string razorpayKeySecret =
                RazorpaySecretTextBox.IsVisible
                    ? RazorpaySecretTextBox.Text?.Trim() ?? ""
                    : "";

            if (provider == "Razorpay" &&
                (string.IsNullOrWhiteSpace(razorpayKeyId) ||
                 string.IsNullOrWhiteSpace(razorpayKeySecret)))
            {
                StatusText.Text =
                    "RAZORPAY KEY ID AND KEY SECRET ARE REQUIRED";
                StatusText.Foreground =
                    new SolidColorBrush(
                        Color.Parse("#C62828"));
                _isSaving = false;
                return;
            }

            bool saved =
                Drinks.SetPaymentSettings(
                    provider,
                    provider == "Razorpay" ? razorpayKeyId : mid,
                    razorpayKeyId,
                    razorpayKeySecret);

            if (saved)
            {
                MidTextBox.Text =
                    provider == "Razorpay"
                        ? Drinks.RazorpayKeyId
                        : Drinks.MerchantId;
                RazorpaySecretTextBox.Text =
                    Drinks.RazorpayKeySecret;

                StatusText.Text =
                    "SAVED";

                StatusText.Foreground =
                    new SolidColorBrush(
                        Color.Parse("#A3FF00"));

                // -------------------------------------------------
                // WAIT 2 SECONDS
                // -------------------------------------------------

                await Task.Delay(1000);

                // -------------------------------------------------
                // RETURN TO ADMIN
                // -------------------------------------------------

                BackRequested?.Invoke();
            }
            else
            {
                StatusText.Text =
                    "SAVE FAILED";

                StatusText.Foreground =
                    new SolidColorBrush(
                        Color.Parse("#C62828"));
            }

            _isSaving = false;
        }


        // =========================================================
        // CANCEL
        // =========================================================

        private void CancelButton_Click(
            object? sender,
            RoutedEventArgs e)
        {
            if (KeypadBorder != null) KeypadBorder.IsVisible = false;
            if (_isSaving)
                return;

            BackRequested?.Invoke();
        }
    }
}
