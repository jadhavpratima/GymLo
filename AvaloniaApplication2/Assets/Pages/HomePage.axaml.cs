using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace AvaloniaApplication2.Assets.Pages;

public partial class HomePage : UserControl
{
    private CancellationTokenSource? _animationCancellation;

    public event Action? OrderRequested;
    public event Action? AdminRequested;

    // ADMIN TAP SETTINGS
    private int _adminTapCount = 0;
    private DateTime _adminFirstTapTime = DateTime.MinValue;
    private bool _isVerifyingAdminPassword = false;

    private const int AdminRequiredTaps = 6;
    private const double AdminTapWindowSeconds = 3.0;

    public HomePage()
    {
        InitializeComponent();

        CurrentOrder.Clear();

        UpdateOrderButtonLabel();

        // ORDER NOW CLICK
        OrderNowButton.Click += OrderNowButton_Click;

        // PAGE ATTACH / DETACH
        AttachedToVisualTree += HomePage_AttachedToVisualTree;
        DetachedFromVisualTree += HomePage_DetachedFromVisualTree;

        // ACCEPT DIGITS ONLY, MAXIMUM FOUR & AUTO-UNLOCK ON 4 DIGITS
        AdminPasswordBox.TextChanged += (_, _) =>
        {
            if (_isVerifyingAdminPassword) return;

            string text = AdminPasswordBox.Text ?? "";
            string digitsOnly = "";

            foreach (char c in text)
            {
                if (c >= '0' && c <= '9' &&
                    digitsOnly.Length < 4)
                {
                    digitsOnly += c;
                }
            }

            if (text != digitsOnly)
            {
                int caret = AdminPasswordBox.CaretIndex;

                AdminPasswordBox.Text = digitsOnly;

                AdminPasswordBox.CaretIndex =
                    Math.Min(caret, digitsOnly.Length);
                return;
            }

            // Immediately open admin page once 4 digits are written
            if (digitsOnly.Length == 4)
            {
                CheckAndUnlockAdmin(digitsOnly);
            }
        };
    }

    // =========================================================
    // UPDATE ORDER BUTTON LABEL BASED ON PAYMENT MODE
    // =========================================================

    private void UpdateOrderButtonLabel()
    {
        OrderNowLabel.Text = Drinks.PaymentEnabled
            ? "ORDER NOW"
            : "FREE MODE";
    }

    // =========================================================
    // ORDER NOW
    // =========================================================

    private void OrderNowButton_Click(
        object? sender,
        RoutedEventArgs e)
    {
        OrderRequested?.Invoke();
    }

    // =========================================================
    // HIDDEN ADMIN: SIX TAPS WITHIN THREE SECONDS
    // =========================================================

    private void AdminTapButton_Click(
        object? sender,
        RoutedEventArgs e)
    {
        DateTime now = DateTime.Now;

        if (_adminTapCount == 0 ||
            (now - _adminFirstTapTime).TotalSeconds >
            AdminTapWindowSeconds)
        {
            _adminTapCount = 1;
            _adminFirstTapTime = now;
            return;
        }

        _adminTapCount++;

        if (_adminTapCount >= AdminRequiredTaps)
        {
            _adminTapCount = 0;
            _adminFirstTapTime = DateTime.MinValue;

            AdminPasswordBox.Text = "";
            AdminPasswordError.Text = "";

            AdminKeypadBorder.IsVisible = true;
            AdminKeypadHideButton.IsVisible = true;
            AdminKeypadUnhideButton.IsVisible = false;

            AdminPasswordOverlay.IsVisible = true;
            AdminPasswordBox.Focus();
        }
    }

    // =========================================================
    // UNLOCK ADMIN
    // =========================================================

    private void CheckAndUnlockAdmin(string enteredPassword)
    {
        if (_isVerifyingAdminPassword) return;
        if (enteredPassword.Length != 4) return;

        try
        {
            _isVerifyingAdminPassword = true;

            if (enteredPassword == Drinks.AdminPassword)
            {
                AdminPasswordOverlay.IsVisible = false;
                AdminPasswordBox.Text = "";
                AdminPasswordError.Text = "";

                AdminRequested?.Invoke();
            }
            else
            {
                AdminPasswordError.Text =
                    "Incorrect password. Try again.";

                AdminPasswordBox.Text = "";
                AdminPasswordBox.Focus();
            }
        }
        finally
        {
            _isVerifyingAdminPassword = false;
        }
    }

    private void UnlockAdminButton_Click(
        object? sender,
        RoutedEventArgs e)
    {
        string enteredPassword =
            AdminPasswordBox.Text ?? "";

        if (enteredPassword.Length != 4)
        {
            AdminPasswordError.Text =
                "Enter all 4 digits.";

            AdminPasswordBox.Focus();
            return;
        }

        CheckAndUnlockAdmin(enteredPassword);
    }

    // =========================================================
    // CANCEL PASSWORD PROMPT
    // =========================================================

    private void CancelAdminPasswordButton_Click(
        object? sender,
        RoutedEventArgs e)
    {
        AdminPasswordOverlay.IsVisible = false;

        AdminPasswordBox.Text = "";
        AdminPasswordError.Text = "";
    }

    // =========================================================
    // ADMIN KEYPAD HANDLERS
    // =========================================================

    private void AdminKeypadDigit_Click(object? sender, RoutedEventArgs e)
    {
        if (_isVerifyingAdminPassword) return;
        if (sender is not Button btn) return;
        string digit = (btn.Tag as string) ?? (btn.Content?.ToString() ?? "");
        if (string.IsNullOrEmpty(digit)) return;

        string current = AdminPasswordBox.Text ?? "";
        if (current.Length < 4)
        {
            AdminPasswordError.Text = "";
            AdminPasswordBox.Text = current + digit;
        }
    }

    private void AdminKeypadBackspace_Click(object? sender, RoutedEventArgs e)
    {
        string current = AdminPasswordBox.Text ?? "";
        if (current.Length > 0)
        {
            AdminPasswordBox.Text = current.Substring(0, current.Length - 1);
            AdminPasswordError.Text = "";
        }
    }

    private void AdminKeypadClear_Click(object? sender, RoutedEventArgs e)
    {
        AdminPasswordBox.Text = "";
        AdminPasswordError.Text = "";
    }

    private void AdminKeypadHide_Click(object? sender, RoutedEventArgs e)
    {
        AdminKeypadBorder.IsVisible = false;
        AdminKeypadHideButton.IsVisible = false;
        AdminKeypadUnhideButton.IsVisible = true;
    }

    private void AdminKeypadUnhide_Click(object? sender, RoutedEventArgs e)
    {
        AdminKeypadBorder.IsVisible = true;
        AdminKeypadHideButton.IsVisible = true;
        AdminKeypadUnhideButton.IsVisible = false;
    }

    // =========================================================
    // HOME PAGE ATTACHED
    // =========================================================

    private async void HomePage_AttachedToVisualTree(
        object? sender,
        VisualTreeAttachmentEventArgs e)
    {
        UpdateOrderButtonLabel();

        _animationCancellation?.Cancel();
        _animationCancellation?.Dispose();

        _animationCancellation =
            new CancellationTokenSource();

        CancellationToken token =
            _animationCancellation.Token;

        try
        {
            await AnimateOrderButton(token);
        }
        catch (OperationCanceledException)
        {
            // ANIMATION CANCELLED WHEN PAGE DETACHES
        }
    }

    // =========================================================
    // ORDER BUTTON ANIMATION
    // =========================================================

    private async Task AnimateOrderButton(
        CancellationToken token)
    {
        const double normalScale = 1.0;
        const double maximumScale = 1.035;

        const int animationSteps = 10;
        const int stepDelay = 10;
        const int pauseDelay = 125;

        ScaleTransform scaleTransform =
            new ScaleTransform(normalScale, normalScale);

        OrderNowButton.RenderTransform = scaleTransform;

        OrderNowButton.RenderTransformOrigin =
            new RelativePoint(
                0.5,
                0.5,
                RelativeUnit.Relative);

        while (!token.IsCancellationRequested)
        {
            // SCALE UP
            for (int i = 0; i <= animationSteps; i++)
            {
                token.ThrowIfCancellationRequested();

                double progress =
                    (double)i / animationSteps;

                double scale = normalScale +
                    ((maximumScale - normalScale) * progress);

                scaleTransform.ScaleX = scale;
                scaleTransform.ScaleY = scale;

                await Task.Delay(stepDelay, token);
            }

            await Task.Delay(pauseDelay, token);

            // SCALE DOWN
            for (int i = animationSteps; i >= 0; i--)
            {
                token.ThrowIfCancellationRequested();

                double progress =
                    (double)i / animationSteps;

                double scale = normalScale +
                    ((maximumScale - normalScale) * progress);

                scaleTransform.ScaleX = scale;
                scaleTransform.ScaleY = scale;

                await Task.Delay(stepDelay, token);
            }

            await Task.Delay(pauseDelay, token);
        }
    }

    // =========================================================
    // HOME PAGE DETACHED
    // =========================================================

    private void HomePage_DetachedFromVisualTree(
        object? sender,
        VisualTreeAttachmentEventArgs e)
    {
        _animationCancellation?.Cancel();
        _animationCancellation?.Dispose();

        _animationCancellation = null;

        if (OrderNowButton.RenderTransform
            is ScaleTransform scaleTransform)
        {
            scaleTransform.ScaleX = 1.0;
            scaleTransform.ScaleY = 1.0;
        }
    }
}
