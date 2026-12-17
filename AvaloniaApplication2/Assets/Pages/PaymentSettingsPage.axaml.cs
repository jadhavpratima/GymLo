using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using System;
using System.Threading.Tasks;

namespace AvaloniaApplication2.Assets.Pages
{
    public partial class PaymentSettingsPage : UserControl
    {
        public event Action? BackRequested;

        private bool _isSaving = false;
        private bool _isNumericMode = false;
        private bool _isCaps = true;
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
            MidTextBox.GotFocus += (_, _) => ShowKeypad();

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
            MidTextBox.Focus();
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
            string current = MidTextBox.Text ?? "";
            int start = Math.Clamp(MidTextBox.SelectionStart, 0, current.Length);
            int end = Math.Clamp(MidTextBox.SelectionEnd, 0, current.Length);
            if (start > end) { int t = start; start = end; end = t; }

            int len = end - start;
            if (len > 0)
            {
                MidTextBox.Text = current.Remove(start, len).Insert(start, text);
                MidTextBox.CaretIndex = start + text.Length;
                MidTextBox.SelectionStart = MidTextBox.CaretIndex;
                MidTextBox.SelectionEnd = MidTextBox.CaretIndex;
            }
            else
            {
                int caret = Math.Clamp(MidTextBox.CaretIndex, 0, current.Length);
                MidTextBox.Text = current.Insert(caret, text);
                MidTextBox.CaretIndex = caret + text.Length;
            }
        }

        private void DeleteText()
        {
            string current = MidTextBox.Text ?? "";
            if (current.Length == 0) return;

            int start = Math.Clamp(MidTextBox.SelectionStart, 0, current.Length);
            int end = Math.Clamp(MidTextBox.SelectionEnd, 0, current.Length);
            if (start > end) { int t = start; start = end; end = t; }

            int len = end - start;
            if (len > 0)
            {
                MidTextBox.Text = current.Remove(start, len);
                MidTextBox.CaretIndex = start;
                MidTextBox.SelectionStart = start;
                MidTextBox.SelectionEnd = start;
            }
            else
            {
                int caret = Math.Clamp(MidTextBox.CaretIndex, 0, current.Length);
                if (caret > 0)
                {
                    MidTextBox.Text = current.Remove(caret - 1, 1);
                    MidTextBox.CaretIndex = caret - 1;
                }
            }
        }

        private void ClearText()
        {
            MidTextBox.Text = "";
            MidTextBox.CaretIndex = 0;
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
                Drinks.MerchantId ?? "";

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

            bool saved =
                Drinks.SetPaymentSettings(provider, mid);

            if (saved)
            {
                MidTextBox.Text =
                    Drinks.MerchantId;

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
