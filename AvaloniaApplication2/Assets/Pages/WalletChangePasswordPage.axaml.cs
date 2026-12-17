using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace AvaloniaApplication2.Assets.Pages;

/// <summary>
/// UI page for updating a wallet password (Old password, New password, Confirm password).
/// </summary>
public partial class WalletChangePasswordPage : UserControl
{
    public event Action? BackRequested;

    private const string LogoUri = "avares://AvaloniaApplication2/Assets/Image/GymloLogo.png";

    private static readonly string[] FieldTitles = { "OLD PASSWORD", "NEW PASSWORD", "CONFIRM PASSWORD" };
    private static readonly char[] LetterKeys = "QWERTYUIOPASDFGHJKLZXCVBNM".ToCharArray();

    private readonly TextBox[] _fields;
    private readonly List<Button> _letterButtons = new();
    private Func<string, string, string, Task<(bool Ok, string Message)>>? _submitHandler;
    private CancellationTokenSource? _navCts;
    private Bitmap? _logoBitmap;
    private int _activeFieldIndex;
    private bool _isCaps;
    private bool _isNumericMode;
    private bool _saving;

    public WalletChangePasswordPage()
    {
        InitializeComponent();

        _fields = new[] { OldPasswordBox, NewPasswordBox, ConfirmPasswordBox };

        for (int i = 0; i < _fields.Length; i++)
        {
            int idx = i;
            _fields[i].AddHandler(InputElement.PointerPressedEvent, (_, _) => SelectField(idx, true),
                RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
            _fields[i].GotFocus += (_, _) => SelectField(idx, true);
        }

        foreach (char letter in LetterKeys)
        {
            Button? btn = this.FindControl<Button>("Key" + letter);
            if (btn != null)
                _letterButtons.Add(btn);
        }

        OldEyeButton.Click += (_, _) => ToggleVisibility(OldPasswordBox, OldEyeIcon);
        NewEyeButton.Click += (_, _) => ToggleVisibility(NewPasswordBox, NewEyeIcon);

        BackButton.Click += (_, _) => NavigateBack();
        CancelButton.Click += (_, _) => NavigateBack();
        SaveButton.Click += async (_, _) => await SubmitFormAsync();

        LoadLogo();
        SelectField(0, showKeypad: false);
    }

    public void SetSubmitHandler(Func<string, string, string, Task<(bool Ok, string Message)>> submitHandler)
    {
        _submitHandler = submitHandler;
    }

    private void SelectField(int index, bool showKeypad)
    {
        _activeFieldIndex = Math.Clamp(index, 0, _fields.Length - 1);
        ActiveFieldLabel.Text = FieldTitles[_activeFieldIndex];

        if (showKeypad)
        {
            KeypadBorder.IsVisible = true;
            KeypadUnhideButton.IsVisible = false;
        }

        _fields[_activeFieldIndex].Focus();
    }

    private void ToggleVisibility(TextBox box, TextBlock icon)
    {
        bool showPlain = box.PasswordChar != '\0';
        box.PasswordChar = showPlain ? '\0' : '●';
        icon.Foreground = new SolidColorBrush(Color.Parse(showPlain ? "#A3FF00" : "#B8C2B0"));
    }

    private async Task SubmitFormAsync()
    {
        if (_saving) return;

        KeypadBorder.IsVisible = false;
        KeypadUnhideButton.IsVisible = true;

        string oldPass = OldPasswordBox.Text ?? "";
        string newPass = NewPasswordBox.Text ?? "";
        string confirmPass = ConfirmPasswordBox.Text ?? "";

        if (string.IsNullOrEmpty(oldPass))
        {
            SetStatus("Enter your old password.", isError: true);
            return;
        }
        if (string.IsNullOrEmpty(newPass))
        {
            SetStatus("Enter your new password.", isError: true);
            return;
        }
        if (newPass != confirmPass)
        {
            SetStatus("New password and confirm password do not match.", isError: true);
            return;
        }

        _saving = true;
        SaveButton.IsEnabled = false;
        CancelButton.IsEnabled = false;
        SetStatus("Updating password...", isError: false);

        if (_submitHandler == null)
        {
            _saving = false;
            SaveButton.IsEnabled = true;
            CancelButton.IsEnabled = true;
            SetStatus("Password update service is not configured.", isError: true);
            return;
        }

        var (ok, message) = await _submitHandler(oldPass, newPass, confirmPass);
        if (!ok)
        {
            _saving = false;
            SaveButton.IsEnabled = true;
            CancelButton.IsEnabled = true;
            SetStatus(message, isError: true);
            return;
        }

        SetStatus(message, isError: false);

        _navCts?.Cancel();
        _navCts?.Dispose();
        _navCts = new CancellationTokenSource();

        try
        {
            await Task.Delay(1200, _navCts.Token);
            BackRequested?.Invoke();
        }
        catch (OperationCanceledException) when (_navCts.IsCancellationRequested)
        {
        }
    }

    private void NavigateBack()
    {
        _navCts?.Cancel();
        _navCts?.Dispose();
        _navCts = null;
        BackRequested?.Invoke();
    }

    private void SetStatus(string text, bool isError)
    {
        StatusText.Text = text;
        StatusText.Foreground = new SolidColorBrush(Color.Parse(isError ? "#C0392B" : "#A3FF00"));
    }

    private void KeypadKey_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button btn) return;
        string text = btn.Content?.ToString() ?? "";
        if (string.IsNullOrEmpty(text)) return;

        TextBox active = _fields[_activeFieldIndex];
        active.Text = (active.Text ?? "") + text;
        active.CaretIndex = active.Text.Length;
        StatusText.Text = "";
    }

    private void KeypadBackspace_Click(object? sender, RoutedEventArgs e)
    {
        TextBox active = _fields[_activeFieldIndex];
        string current = active.Text ?? "";
        if (current.Length > 0)
        {
            active.Text = current.Substring(0, current.Length - 1);
            StatusText.Text = "";
        }
        else if (_activeFieldIndex > 0)
        {
            SelectField(_activeFieldIndex - 1, true);
        }
    }

    private void KeypadClear_Click(object? sender, RoutedEventArgs e)
    {
        _fields[_activeFieldIndex].Text = "";
        StatusText.Text = "";
    }

    private void PrevField_Click(object? sender, RoutedEventArgs e) =>
        SelectField((_activeFieldIndex + _fields.Length - 1) % _fields.Length, true);

    private void NextField_Click(object? sender, RoutedEventArgs e) =>
        SelectField((_activeFieldIndex + 1) % _fields.Length, true);

    private void KeypadHide_Click(object? sender, RoutedEventArgs e)
    {
        KeypadBorder.IsVisible = false;
        KeypadUnhideButton.IsVisible = true;
    }

    private void KeypadUnhide_Click(object? sender, RoutedEventArgs e)
    {
        KeypadBorder.IsVisible = true;
        KeypadUnhideButton.IsVisible = false;
    }

    private void KeypadMode_Click(object? sender, RoutedEventArgs e)
    {
        _isNumericMode = !_isNumericMode;
        NumericGrid.IsVisible = _isNumericMode;
        QwertyGrid.IsVisible = !_isNumericMode;
        KeypadModeButton.Content = _isNumericMode ? "ABC" : "123";
    }

    private void KeypadCaps_Click(object? sender, RoutedEventArgs e)
    {
        _isCaps = !_isCaps;
        CapsButton.Content = _isCaps ? "CAPS" : "caps";
        CapsButton.Foreground = new SolidColorBrush(Color.Parse(_isCaps ? "#A3FF00" : "#B8C2B0"));

        foreach (Button btn in _letterButtons)
        {
            if (btn.Tag is string s && !string.IsNullOrEmpty(s))
                btn.Content = _isCaps ? s.ToUpperInvariant() : s.ToLowerInvariant();
        }
    }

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

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        LoadLogo();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _navCts?.Cancel();
        _navCts?.Dispose();
        _navCts = null;

        LogoImage.Source = null;
        _logoBitmap?.Dispose();
        _logoBitmap = null;
        base.OnDetachedFromVisualTree(e);
    }
}
