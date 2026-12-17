using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using System;

namespace AvaloniaApplication2.Assets.Pages;

public partial class ChangePasswordPage : UserControl
{
    // Same events and members as before, so MainWindow needs no change.
    public event Action? SaveRequested;
    public event Action? CancelRequested;

    // Status colors from the DrinkEditPage theme.
    private static readonly IBrush SuccessBrush = Brush.Parse("#A3FF00");
    private static readonly IBrush ErrorBrush = Brush.Parse("#C0392B");

    private readonly TextBox[] _boxes;
    private readonly string[] _labels = { "CURRENT PASSWORD", "NEW PASSWORD", "CONFIRM NEW PASSWORD" };
    private int _activeBoxIndex = 0;
    private Grid? _keypadGrid;
    private Button? _keypadHeightButton;
    private int _keypadHeightLevel = 0; // 0=Norm(390), 1=Tall(480), 2=Max(560), 3=Min(320)

    public ChangePasswordPage()
    {
        InitializeComponent();

        _boxes = new[] { CurrentPasswordBox, NewPasswordBox, ConfirmPasswordBox };
        _keypadGrid = this.FindControl<Grid>("KeypadGrid");
        _keypadHeightButton = this.FindControl<Button>("KeypadHeightButton");
        if (_keypadHeightButton != null) _keypadHeightButton.Click += KeypadHeight_Click;

        // Allow only digits, with a maximum of 4.
        CurrentPasswordBox.TextChanged += (_, _) =>
            KeepDigitsOnly(CurrentPasswordBox);

        NewPasswordBox.TextChanged += (_, _) =>
            KeepDigitsOnly(NewPasswordBox);

        ConfirmPasswordBox.TextChanged += (_, _) =>
            KeepDigitsOnly(ConfirmPasswordBox);

        for (int i = 0; i < _boxes.Length; i++)
        {
            int captured = i;
            _boxes[i].AddHandler(InputElement.PointerPressedEvent, (_, _) => SelectActiveField(captured, true),
                RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
            _boxes[i].GotFocus += (_, _) => SelectActiveField(captured, true);
        }

        SaveButton.Click += (_, _) =>
        {
            if (KeypadBorder != null) KeypadBorder.IsVisible = false;
            if (KeypadUnhideButton != null) KeypadUnhideButton.IsVisible = false;
            SaveRequested?.Invoke();
        };

        CancelButton.Click += (_, _) =>
        {
            if (KeypadBorder != null) KeypadBorder.IsVisible = false;
            if (KeypadUnhideButton != null) KeypadUnhideButton.IsVisible = false;
            CancelRequested?.Invoke();
        };

        SelectActiveField(0, showKeypad: false);
    }

    private void SelectActiveField(int index, bool showKeypad = true)
    {
        _activeBoxIndex = Math.Clamp(index, 0, _boxes.Length - 1);
        if (ActiveFieldLabel != null)
        {
            ActiveFieldLabel.Text = _labels[_activeBoxIndex];
        }
        if (showKeypad && KeypadBorder != null)
        {
            KeypadBorder.IsVisible = true;
            if (KeypadUnhideButton != null) KeypadUnhideButton.IsVisible = false;
        }
        _boxes[_activeBoxIndex].Focus();
    }

    private void KeypadHeight_Click(object? sender, RoutedEventArgs e)
        {
            _keypadHeightLevel = (_keypadHeightLevel + 1) % 4;
            ApplyKeypadHeight();
        }

        private void ApplyKeypadHeight()
        {
            double h = _keypadHeightLevel switch { 1 => 480, 2 => 560, 3 => 320, _ => 390 };
            string label = _keypadHeightLevel switch { 1 => "SIZE: TALL", 2 => "SIZE: MAX", 3 => "SIZE: MIN", _ => "SIZE: NORM" };
            if (_keypadHeightButton != null) _keypadHeightButton.Content = label;
            if (_keypadGrid != null) _keypadGrid.Height = h;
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

    private void KeypadDigit_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button btn) return;
        string digit = (btn.Tag as string) ?? (btn.Content?.ToString() ?? "");
        if (string.IsNullOrEmpty(digit)) return;

        TextBox active = _boxes[_activeBoxIndex];
        string current = active.Text ?? "";
        if (current.Length < 4)
        {
            active.Text = current + digit;
            StatusText.Text = "";

            // Auto-advance to next field if current reached 4 digits
            if (active.Text.Length == 4 && _activeBoxIndex < _boxes.Length - 1)
            {
                SelectActiveField(_activeBoxIndex + 1);
            }
        }
    }

    private void KeypadBackspace_Click(object? sender, RoutedEventArgs e)
    {
        TextBox active = _boxes[_activeBoxIndex];
        string current = active.Text ?? "";
        if (current.Length > 0)
        {
            active.Text = current.Substring(0, current.Length - 1);
            StatusText.Text = "";
        }
        else if (_activeBoxIndex > 0)
        {
            // Backspace on empty field moves to previous field
            SelectActiveField(_activeBoxIndex - 1);
        }
    }

    private void KeypadClear_Click(object? sender, RoutedEventArgs e)
    {
        _boxes[_activeBoxIndex].Text = "";
        StatusText.Text = "";
    }

    private void PrevField_Click(object? sender, RoutedEventArgs e)
    {
        int prev = _activeBoxIndex - 1;
        if (prev < 0) prev = _boxes.Length - 1;
        SelectActiveField(prev);
    }

    private void NextField_Click(object? sender, RoutedEventArgs e)
    {
        int next = (_activeBoxIndex + 1) % _boxes.Length;
        SelectActiveField(next);
    }

    private static void KeepDigitsOnly(TextBox textBox)
    {
        string text = textBox.Text ?? "";
        string digits = "";

        foreach (char c in text)
        {
            if (c >= '0' && c <= '9' && digits.Length < 4)
                digits += c;
        }

        if (text != digits)
        {
            int caret = textBox.CaretIndex;
            textBox.Text = digits;
            textBox.CaretIndex = Math.Min(caret, digits.Length);
        }
    }

    public string CurrentPassword =>
        CurrentPasswordBox.Text ?? "";

    public string NewPassword =>
        NewPasswordBox.Text ?? "";

    public string ConfirmPassword =>
        ConfirmPasswordBox.Text ?? "";

    // Status messages are shown in capitals, like the other admin pages
    // (e.g. "ENTER VALID PRICE"). Errors are red, success is dark green.
    public void ShowStatus(string message, bool success = false)
    {
        StatusText.Text = message.ToUpperInvariant();
        StatusText.Foreground = success ? SuccessBrush : ErrorBrush;
    }

    public void ClearFields()
    {
        CurrentPasswordBox.Text = "";
        NewPasswordBox.Text = "";
        ConfirmPasswordBox.Text = "";
        StatusText.Text = "";
        SelectActiveField(0);
    }
}
