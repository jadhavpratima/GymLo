using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using AvaloniaApplication2.Services;
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace AvaloniaApplication2.Assets.Pages;

public partial class PickUpDrinkPage : UserControl
{
    public event Action? CompletedRequested;


    // =========================================================
    // ASSETS
    // =========================================================

    private const string LogoUri = "avares://AvaloniaApplication2/Assets/Image/GymloLogo.png";

    private const string ImageFolderUri = "avares://AvaloniaApplication2/Assets/Image/";

    private Bitmap? _logoBitmap;

    private Bitmap? _drinkBitmap;


    // =========================================================
    // ANIMATION
    // =========================================================

    private CancellationTokenSource? _animationCancellation;


    // =========================================================
    // CONDITIONS
    // =========================================================

    private bool _animationFinished = false;

    private bool _pickupBitReceived = false;

    private bool _completedTriggered = false;


    // =========================================================
    // CUP / DRINK ANIMATION
    // =========================================================

    private const double CupNormalScale = 1.0;

    private const double CupBreathScale = 1.03;

    private const int CupBreathDurationMilliseconds = 700;

    private const int CupAnimationTotalMilliseconds = 1200;


    // =========================================================
    // CONSTRUCTOR
    // =========================================================

    public PickUpDrinkPage()
    {
        InitializeComponent();

        // Ignore all screen touches while showing pickup screen so nothing jumps pages.
        TouchGuard.BlockTouchInput(this);

        AttachedToVisualTree +=
            PickUpDrinkPage_AttachedToVisualTree;

        DetachedFromVisualTree +=
            PickUpDrinkPage_DetachedFromVisualTree;
    }


    // =========================================================
    // PAGE ATTACHED
    // =========================================================

    private async void PickUpDrinkPage_AttachedToVisualTree(
        object? sender,
        Avalonia.VisualTreeAttachmentEventArgs e)
    {
        _animationCancellation?.Cancel();

        _animationCancellation?.Dispose();

        _animationCancellation =
            new CancellationTokenSource();

        CancellationToken token =
            _animationCancellation.Token;


        _animationFinished = false;

        _pickupBitReceived = false;

        _completedTriggered = false;

        _ = WaitForPickupBitAsync(token);


        try
        {
            ResetPage();


            // =================================================
            // LOGO + SELECTED DRINK
            // =================================================

            LoadLogo();

            LoadDrinkImage();


            // =================================================
            // READY LABEL
            // =================================================

            await FadeIn(
                ReadyLabel,
                300,
                token);


            // =================================================
            // PICKUP TEXT
            // =================================================

            await Task.Delay(
                50,
                token);


            await FadeIn(
                PickUpText,
                400,
                token);


            // =================================================
            // SUB TEXT
            // =================================================

            await Task.Delay(
                50,
                token);


            await FadeIn(
                PickUpSubText,
                300,
                token);


            // =================================================
            // DRINK CARD
            // =================================================

            await Task.Delay(
                50,
                token);


            await FadeIn(
                CupAnimation,
                350,
                token);


            // =================================================
            // DRINK CARD BREATHING
            // =================================================

            await AnimateCupForFourSeconds(
                token);


            // =================================================
            // PICKUP STATUS
            // =================================================

            await FadeIn(
                PickupStatusText,
                300,
                token);


            // =================================================
            // INFORMATION PANEL (bottom bar)
            // =================================================

            await Task.Delay(
                50,
                token);


            await FadeIn(
                InfoPanel,
                300,
                token);


            // =================================================
            // ANIMATION FINISHED
            // =================================================

            _animationFinished = true;

            CheckCompletion();
        }
        catch (OperationCanceledException)
        {
        }
    }


    // =========================================================
    // LOGO
    // =========================================================

    private void LoadLogo()
    {
        if (_logoBitmap == null)
            _logoBitmap = LoadBitmap(LogoUri);

        LogoImage.Source = _logoBitmap;

        LogoImage.IsVisible = _logoBitmap != null;

        LogoText.IsVisible = _logoBitmap == null;
    }


    // =========================================================
    // LOAD DRINK IMAGE + NAME
    // =========================================================

    private void LoadDrinkImage()
    {
        DrinkData? selectedDrink =
            CurrentOrder.Drink
            ?? GetDrinkById(CurrentOrder.DrinkId);


        if (selectedDrink == null)
        {
            Console.WriteLine(
                "Drink image error: invalid DrinkId.");

            DrinkNameText.IsVisible = false;

            return;
        }


        // ----- name: "Product • Flavour" (Creatine shows only the product name) -----

        string productName =
            selectedDrink.Product?.Name ?? "";

        string name =
            selectedDrink.Category == DrinkCategories.Creatine || productName.Length == 0
                ? (productName.Length > 0 ? productName : selectedDrink.Name)
                : $"{productName} • {selectedDrink.Name}";

        DrinkNameText.Text = name;

        DrinkNameText.IsVisible = !string.IsNullOrWhiteSpace(name);


        // ----- picture -----

        if (string.IsNullOrWhiteSpace(
            selectedDrink.Image))
        {
            Console.WriteLine(
                "Drink image error: image path is empty.");

            return;
        }


        // 1) the path exactly as stored (e.g. avares://.../Drink1.png)
        // 2) the same file name inside Assets/Image/
        Bitmap? bitmap =
            LoadBitmap(selectedDrink.Image);

        if (bitmap == null)
        {
            string fileName =
                Path.GetFileName(
                    selectedDrink.Image);

            if (!string.IsNullOrWhiteSpace(fileName))
                bitmap = LoadBitmap(ImageFolderUri + fileName);
        }


        if (bitmap == null)
        {
            Console.WriteLine(
                $"Drink image error: could not load {selectedDrink.Image}");

            return;
        }


        // Load the new picture first, then release the old one.
        Bitmap? old = _drinkBitmap;

        _drinkBitmap = bitmap;

        DrinkImage.Source = _drinkBitmap;

        old?.Dispose();


        Console.WriteLine(
            $"Pickup drink image loaded: {selectedDrink.Image}");
    }


    private static Bitmap? LoadBitmap(
        string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return null;

        try
        {
            if (File.Exists(path))
                return new Bitmap(path);

            using var stream =
                Avalonia.Platform.AssetLoader.Open(
                    new Uri(path));

            return new Bitmap(stream);
        }
        catch
        {
            return null;
        }
    }


    // =========================================================
    // GET DRINK BY ID (fallback when CurrentOrder.Drink is empty)
    // =========================================================

    private static DrinkData? GetDrinkById(
        int drinkId)
    {
        return drinkId switch
        {
            1 => Drink.First,
            2 => Drink.Second,
            3 => Drink.Third,
            4 => Drink.Fourth,
            5 => Drink.Fifth,
            6 => Drink.Sixth,
            7 => Drink.Seventh,
            8 => Drink.Eighth,
            _ => null
        };
    }


    // =========================================================
    // CHECK COMPLETION
    // =========================================================

    private async Task WaitForPickupBitAsync(CancellationToken token)
    {
        try
        {
            string bit = await MachineBits.WaitForBitWithRescanAsync(
                isTargetBit: code =>
                    string.Equals(code, MachineBits.StatusPickedUp, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(code, MachineBits.StatusIdle, StringComparison.OrdinalIgnoreCase),
                onBitObserved: code => Console.WriteLine($"[PICKUP PAGE] Observed bit: {code}"),
                drainImmediately: code =>
                    string.Equals(code, MachineBits.StatusBusy, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(code, MachineBits.StatusPickupWait, StringComparison.OrdinalIgnoreCase),
                cancellationToken: token);

            if (!token.IsCancellationRequested && !string.IsNullOrWhiteSpace(bit))
            {
                Console.WriteLine($"[PICKUP PAGE] Pickup confirmed bit received: {bit}");
                Dispatcher.UIThread.Post(() =>
                {
                    _pickupBitReceived = true;
                    CheckCompletion();
                });
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[PICKUP PAGE] Bit listener error: {ex.Message}");
        }
    }

    private void CheckCompletion()
    {
        if (_completedTriggered)
            return;


        if (!_animationFinished || !_pickupBitReceived)
            return;


        // =====================================================
        // TRIGGER ONLY ONCE
        // =====================================================

        _completedTriggered = true;


        // =====================================================
        // GO TO COMPLETED PAGE
        // =====================================================

        CompletedRequested?.Invoke();
    }


    // =========================================================
    // RESET
    // =========================================================

    private void ResetPage()
    {
        ReadyLabel.Opacity = 0;

        PickUpText.Opacity = 0;

        PickUpSubText.Opacity = 0;

        CupAnimation.Opacity = 0;

        PickupStatusText.Opacity = 0;

        InfoPanel.Opacity = 0;


        SetCupScale(
            CupNormalScale);
    }


    // =========================================================
    // FADE IN
    // =========================================================

    private static async Task FadeIn(
        Control control,
        int durationMilliseconds,
        CancellationToken token)
    {
        const int steps = 30;


        int delay =
            Math.Max(
                1,
                durationMilliseconds / steps);


        for (int i = 0; i <= steps; i++)
        {
            token.ThrowIfCancellationRequested();


            double opacity =
                (double)i / steps;


            control.Opacity =
                opacity;


            await Task.Delay(
                delay,
                token);
        }


        control.Opacity = 1;
    }


    // =========================================================
    // DRINK CARD BREATHING
    // =========================================================

    private async Task AnimateCupForFourSeconds(
        CancellationToken token)
    {
        DateTime startTime =
            DateTime.UtcNow;


        bool growing = true;


        while (
            (DateTime.UtcNow - startTime).TotalMilliseconds
            < CupAnimationTotalMilliseconds)
        {
            token.ThrowIfCancellationRequested();


            double from =
                growing
                    ? CupNormalScale
                    : CupBreathScale;


            double to =
                growing
                    ? CupBreathScale
                    : CupNormalScale;


            await AnimateCupScale(
                from,
                to,
                CupBreathDurationMilliseconds,
                token);


            growing = !growing;
        }


        // =====================================================
        // FINAL STATE
        // =====================================================

        SetCupScale(
            CupNormalScale);
    }


    // =========================================================
    // CUP SCALE
    // =========================================================

    private async Task AnimateCupScale(
        double from,
        double to,
        int durationMilliseconds,
        CancellationToken token)
    {
        const int steps = 20;


        int delay =
            Math.Max(
                1,
                durationMilliseconds / steps);


        for (int i = 0; i <= steps; i++)
        {
            token.ThrowIfCancellationRequested();


            double progress =
                (double)i / steps;


            double scale =
                from +
                ((to - from) * progress);


            SetCupScale(
                scale);


            await Task.Delay(
                delay,
                token);
        }
    }


    // =========================================================
    // SET CUP SCALE
    // =========================================================

    private void SetCupScale(
        double scaleValue)
    {
        if (CupAnimation.RenderTransform
            is not ScaleTransform scale)
        {
            return;
        }


        scale.ScaleX =
            scaleValue;


        scale.ScaleY =
            scaleValue;
    }


    // =========================================================
    // DETACHED: stop animation, release pictures
    // =========================================================

    private void PickUpDrinkPage_DetachedFromVisualTree(
        object? sender,
        Avalonia.VisualTreeAttachmentEventArgs e)
    {
        _animationCancellation?.Cancel();

        _animationCancellation?.Dispose();

        _animationCancellation = null;


        DrinkImage.Source = null;

        _drinkBitmap?.Dispose();

        _drinkBitmap = null;


        LogoImage.Source = null;

        _logoBitmap?.Dispose();

        _logoBitmap = null;
    }
}
