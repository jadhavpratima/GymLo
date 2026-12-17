using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using AvaloniaApplication2.Assets.Pages;
using AvaloniaApplication2.Services;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace AvaloniaApplication2;

public partial class MainWindow : Window
{
    private CancellationTokenSource? _doorMonitorCts;
    private CancellationTokenSource? _closeDoorPulseCts;
    private bool _isWindowOpen;

    public MainWindow()
    {
        InitializeComponent();
        KeyDown += MainWindow_KeyDown;
        Opened += MainWindow_Opened;
        Closed += MainWindow_Closed;
        PageContent.PropertyChanged += PageContent_PropertyChanged;
        ShowHomePage();
    }

    private void MainWindow_Opened(object? sender, EventArgs e)
    {
        _isWindowOpen = true;
        UpdateDoorMonitorForPage();
    }

    private void MainWindow_Closed(object? sender, EventArgs e)
    {
        _isWindowOpen = false;
        StopDoorMonitor();
        SetDoorWarningVisible(false);
    }

    private void PageContent_PropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == ContentControl.ContentProperty)
            UpdateDoorMonitorForPage();
    }

    private void UpdateDoorMonitorForPage()
    {
        if (_isWindowOpen && PageContent.Content is HomePage)
        {
            StartDoorMonitor();
            return;
        }

        StopDoorMonitor();
        SetDoorWarningVisible(false);
    }

    private void StartDoorMonitor()
    {
        StopDoorMonitor();
        _doorMonitorCts = new CancellationTokenSource();
        _ = MonitorDoorLoopAsync(_doorMonitorCts.Token);
    }

    private void StopDoorMonitor()
    {
        StopCloseDoorPulse();
        _doorMonitorCts?.Cancel();
        _doorMonitorCts?.Dispose();
        _doorMonitorCts = null;
    }

    private async Task MonitorDoorLoopAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                string? doorStatus = await MachineBits.GetDoorStatusAsync(cancellationToken);
                if (cancellationToken.IsCancellationRequested)
                    break;

                Dispatcher.UIThread.Post(() => ApplyDoorStatus(doorStatus));

                await Task.Delay(MachineBits.StatusPollIntervalMilliseconds, cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
    }

    private void ApplyDoorStatus(string? doorStatus)
    {
        if (!_isWindowOpen || PageContent.Content is not HomePage)
        {
            SetDoorWarningVisible(false);
            return;
        }

        bool showWarning = MachineBits.ShouldShowDoorWarning(DoorWarningOverlay.IsVisible, doorStatus);
        SetDoorWarningVisible(showWarning);
    }

    private void SetDoorWarningVisible(bool visible)
    {
        DoorWarningOverlay.IsVisible = visible;

        if (visible)
            StartCloseDoorPulse();
        else
            StopCloseDoorPulse();
    }

    private void StartCloseDoorPulse()
    {
        if (_closeDoorPulseCts != null)
            return;

        _closeDoorPulseCts = new CancellationTokenSource();
        _ = AnimateCloseDoorTextAsync(_closeDoorPulseCts.Token);
    }

    private void StopCloseDoorPulse()
    {
        _closeDoorPulseCts?.Cancel();
        _closeDoorPulseCts?.Dispose();
        _closeDoorPulseCts = null;

        if (CloseDoorText.RenderTransform is ScaleTransform scaleTransform)
        {
            scaleTransform.ScaleX = 1.0;
            scaleTransform.ScaleY = 1.0;
        }
    }

    private async Task AnimateCloseDoorTextAsync(CancellationToken token)
    {
        const double minScale = 1.0;
        const double maxScale = 1.12;
        const int steps = 18;
        const int stepDelayMs = 25;

        if (CloseDoorText.RenderTransform is not ScaleTransform scaleTransform)
        {
            scaleTransform = new ScaleTransform(minScale, minScale);
            CloseDoorText.RenderTransform = scaleTransform;
        }

        try
        {
            while (!token.IsCancellationRequested)
            {
                for (int i = 0; i <= steps; i++)
                {
                    token.ThrowIfCancellationRequested();
                    double scale = minScale + (maxScale - minScale) * ((double)i / steps);
                    scaleTransform.ScaleX = scale;
                    scaleTransform.ScaleY = scale;
                    await Task.Delay(stepDelayMs, token);
                }

                for (int i = steps; i >= 0; i--)
                {
                    token.ThrowIfCancellationRequested();
                    double scale = minScale + (maxScale - minScale) * ((double)i / steps);
                    scaleTransform.ScaleX = scale;
                    scaleTransform.ScaleY = scale;
                    await Task.Delay(stepDelayMs, token);
                }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
    }

    private void MainWindow_KeyDown(object? sender, Avalonia.Input.KeyEventArgs e)
    {
        if (e.Key == Avalonia.Input.Key.F11)
        {
            WindowState = WindowState == WindowState.FullScreen
                ? WindowState.Normal
                : WindowState.FullScreen;
            e.Handled = true;
        }
    }

    // =========================================================
    // HOME PAGE
    // =========================================================

    private void ShowHomePage()
    {
        HomePage homePage = new HomePage();

        homePage.OrderRequested += HomePage_OrderRequested;
        homePage.AdminRequested += HomePage_AdminRequested;

        PageContent.Content = homePage;
    }

    private void HomePage_AdminRequested()
    {
        ShowAdminPage();
    }

    // =========================================================
    // ADMIN PAGE
    // =========================================================

    private void ShowAdminPage()
    {
        AdminPage adminPage = new AdminPage();

        adminPage.PaymentSettingsRequested +=
            AdminPage_PaymentSettingsRequested;

        adminPage.MilkSettingsRequested +=
            AdminPage_MilkSettingsRequested;

        adminPage.DrinkSettingsRequested +=
            AdminPage_DrinkSettingsRequested;

        adminPage.CalibrationRequested +=
            AdminPage_CalibrationRequested;

        adminPage.ExitRequested +=
            AdminPage_ExitRequested;

        adminPage.VMMSettingsRequested +=
            AdminPage_VMMSettingsRequested;

        adminPage.AvailableStockRequested +=
            AdminPage_AvailableStockRequested;

        adminPage.ChangePasswordRequested +=
            AdminPage_ChangePasswordRequested;

        PageContent.Content = adminPage;
    }

    // =========================================================
    // AVAILABLE STOCK
    // =========================================================

    private void AdminPage_AvailableStockRequested()
    {
        UpdateStockPage updateStockPage = new UpdateStockPage();

        updateStockPage.BackRequested +=
            UpdateStockPage_BackRequested;

        PageContent.Content = updateStockPage;
    }

    private void UpdateStockPage_BackRequested()
    {
        ShowAdminPage();
    }

    // =========================================================
    // CHANGE PASSWORD
    // =========================================================

    private void AdminPage_ChangePasswordRequested()
    {
        ChangePasswordPage changePasswordPage =
            new ChangePasswordPage();

        // SAVE PASSWORD
        changePasswordPage.SaveRequested += async () =>
        {
            // CHECK CURRENT PASSWORD
            if (changePasswordPage.CurrentPassword !=
                Drinks.AdminPassword)
            {
                changePasswordPage.ShowStatus(
                    "Current password is incorrect.");

                return;
            }

            // GET NEW PASSWORD
            string newPassword =
                changePasswordPage.NewPassword;

            // CHECK LENGTH
            if (newPassword.Length != 4)
            {
                changePasswordPage.ShowStatus(
                    "Password must contain exactly 4 digits.");

                return;
            }

            // CHECK DIGITS ONLY
            foreach (char c in newPassword)
            {
                if (c < '0' || c > '9')
                {
                    changePasswordPage.ShowStatus(
                        "Password must contain digits only.");

                    return;
                }
            }

            // CHECK CONFIRMATION
            if (newPassword !=
                changePasswordPage.ConfirmPassword)
            {
                changePasswordPage.ShowStatus(
                    "New passwords do not match.");

                return;
            }

            // SAVE TO DRINKS.JSON
            bool saved = Drinks.SetAdminPassword(newPassword);

            if (!saved)
            {
                changePasswordPage.ShowStatus(
                    "Failed to save password. Please try again.");

                return;
            }

            // SHOW SUCCESS MESSAGE
            changePasswordPage.ClearFields();

            changePasswordPage.ShowStatus(
                "Password changed successfully.",
                true);

            // WAIT 1 SECOND
            await Task.Delay(1000);

            // RETURN TO ADMIN SETTINGS
            ShowAdminPage();
        };

        // CANCEL -> ADMIN PAGE IMMEDIATELY
        changePasswordPage.CancelRequested +=
            () => ShowAdminPage();

        PageContent.Content = changePasswordPage;
    }

    // =========================================================
    // VMM SETTINGS
    // =========================================================

    private void AdminPage_VMMSettingsRequested()
    {
        VMMPage vmmPage = new VMMPage();

        vmmPage.SetValues(
            Drinks.MachineId ?? "",
            Drinks.MachineName ?? "");

        vmmPage.SaveRequested += VMMPage_SaveRequested;
        vmmPage.CancelRequested += VMMPage_CancelRequested;

        PageContent.Content = vmmPage;
    }

    private void VMMPage_SaveRequested(
        string machineId,
        string machineName)
    {
        bool saved = Drinks.SetVMMSettings(
            machineId ?? "",
            machineName ?? "");

        if (saved)
            ShowAdminPage();
    }

    private void VMMPage_CancelRequested()
    {
        ShowAdminPage();
    }

    // =========================================================
    // PAYMENT SETTINGS
    // =========================================================

    private void AdminPage_PaymentSettingsRequested()
    {
        PaymentSettingsPage paymentSettingsPage =
            new PaymentSettingsPage();

        paymentSettingsPage.BackRequested +=
            PaymentSettingsPage_BackRequested;

        PageContent.Content = paymentSettingsPage;
    }

    private void PaymentSettingsPage_BackRequested()
    {
        ShowAdminPage();
    }

    // =========================================================
    // MILK SETTINGS
    // =========================================================

    private void AdminPage_MilkSettingsRequested()
    {
        MilkSettingsPage milkSettingsPage =
            new MilkSettingsPage();

        milkSettingsPage.BackRequested +=
            MilkSettingsPage_BackRequested;

        PageContent.Content = milkSettingsPage;
    }

    private void MilkSettingsPage_BackRequested()
    {
        ShowAdminPage();
    }

    // =========================================================
    // DRINK SETTINGS
    // =========================================================

    private void AdminPage_DrinkSettingsRequested()
    {
        DrinkSettingsPage drinkSettingsPage =
            new DrinkSettingsPage();

        drinkSettingsPage.BackRequested +=
            DrinkSettingsPage_BackRequested;

        drinkSettingsPage.DrinkSelectedRequested +=
            DrinkSettingsPage_DrinkSelectedRequested;

        PageContent.Content = drinkSettingsPage;
    }

    private void DrinkSettingsPage_DrinkSelectedRequested(
        int drinkId)
    {
        DrinkEditPage drinkEditPage = new DrinkEditPage();

        drinkEditPage.LoadDrink(drinkId);

        // EDIT IMAGE
        drinkEditPage.EditImageRequested +=
            async selectedDrinkId =>
            {
                EditImageWindow imageWindow =
                    new EditImageWindow();

                imageWindow.LoadDrink(selectedDrinkId);

                await imageWindow.ShowDialog(this);
            };

        // EDIT NUTRITION
        drinkEditPage.EditNutritionRequested +=
            async selectedDrinkId =>
            {
                NutritionEditWindow nutritionWindow =
                    new NutritionEditWindow();

                nutritionWindow.LoadDrink(selectedDrinkId);

                await nutritionWindow.ShowDialog(this);
            };

        // SAVE -> DRINK SETTINGS
        drinkEditPage.SaveRequested +=
            AdminPage_DrinkSettingsRequested;

        // CANCEL -> DRINK SETTINGS
        drinkEditPage.CancelRequested +=
            AdminPage_DrinkSettingsRequested;

        PageContent.Content = drinkEditPage;
    }

    private void DrinkSettingsPage_BackRequested()
    {
        ShowAdminPage();
    }

    // =========================================================
    // CALIBRATION
    // =========================================================

    private void AdminPage_CalibrationRequested()
    {
        CalibrationPage calibrationPage =
            new CalibrationPage();

        calibrationPage.BackRequested +=
            CalibrationPage_BackRequested;

        PageContent.Content = calibrationPage;
    }

    private void CalibrationPage_BackRequested()
    {
        ShowAdminPage();
    }

    // =========================================================
    // EXIT ADMIN
    // =========================================================

    private void AdminPage_ExitRequested()
    {
        ShowHomePage();
    }

    // =========================================================
    // MENU PAGE
    // =========================================================

    private string? _selectedCategory;

    private void HomePage_OrderRequested()
    {
        ShowMenuPage();
    }

    private void MenuPage_BackRequested()
    {
        ShowHomePage();
    }

    private void ShowMenuPage()
    {
        MenuPage menuPage = new MenuPage();

        menuPage.BackRequested += MenuPage_BackRequested;
        menuPage.CategoryRequested += MenuPage_CategoryRequested;
        menuPage.ContinueRequested += MenuPage_ContinueRequested;

        PageContent.Content = menuPage;
    }

    private void MenuPage_CategoryRequested(string category)
    {
        _selectedCategory = category;
    }

    // =========================================================
    // ADD-ONS PAGE
    // =========================================================

    private void MenuPage_ContinueRequested()
    {
        ShowAddOnsPage(_selectedCategory);
        _selectedCategory = null;
    }

    private void ShowAddOnsPage(string? category = null)
    {
        AddOnsPage addOnsPage = new AddOnsPage();

        if (!string.IsNullOrWhiteSpace(category))
        {
            addOnsPage.Load(category);
        }

        addOnsPage.BackRequested += AddOnsPage_BackRequested;

        // ADD-ONS -> PAYMENT MODE
        addOnsPage.ContinueRequested +=
            AddOnsPage_ContinueRequested;

        PageContent.Content = addOnsPage;
    }

    private void AddOnsPage_BackRequested()
    {
        ShowMenuPage();
    }

    // =========================================================
    // PAYMENT MODE PAGE (UPI or Wallet)
    // =========================================================

    private void AddOnsPage_ContinueRequested()
    {
        ShowPaymentModePage();
    }

    private void ShowPaymentModePage()
    {
        PaymentModePage paymentModePage = new PaymentModePage();

        // show the order total on the screen
        paymentModePage.SetTotal(CurrentOrder.Price ?? "0");

        // BACK -> ADD-ONS
        paymentModePage.BackRequested +=
            PaymentModePage_BackRequested;

        // UPI -> PAYMENT PAGE (QR)
        paymentModePage.UpiRequested +=
            PaymentModePage_UpiRequested;

        // WALLET -> MEMBER SIGN UP / LOGIN PAGE
        paymentModePage.WalletRequested +=
            PaymentModePage_WalletRequested;

        PageContent.Content = paymentModePage;
    }

    private void PaymentModePage_BackRequested()
    {
        ShowAddOnsPage();
    }

    private void PaymentModePage_UpiRequested()
    {
        ShowPaymentPage();
    }

    private void PaymentModePage_WalletRequested()
    {
        ShowMemberSignUpPage();
    }

    // =========================================================
    // UPI: PAYMENT PAGE (QR)
    // =========================================================

    private void ShowPaymentPage()
    {
        PaymentPage paymentPage = new PaymentPage();

        paymentPage.DrinkRequested += PaymentPage_DrinkRequested;
        paymentPage.HomeRequested += PaymentPage_HomeRequested;

        PageContent.Content = paymentPage;
    }

    private void PaymentPage_DrinkRequested()
    {
        ShowDrinkPage();
    }

    private void PaymentPage_HomeRequested()
    {
        ShowHomePage();
    }

    // =========================================================
    // WALLET: MEMBER SIGN UP / LOGIN PAGE
    // =========================================================

    private void ShowMemberSignUpPage()
    {
        MemberSignUpPage memberSignUpPage = new MemberSignUpPage();

        // BACK (or no response in 10 sec) -> PAYMENT MODE
        memberSignUpPage.BackRequested +=
            MemberSignUpPage_BackRequested;

        // LOGIN SUCCESS -> WALLET PAYMENT PAGE
        memberSignUpPage.LoginSucceeded +=
            MemberSignUpPage_LoginSucceeded;

        PageContent.Content = memberSignUpPage;
    }

    private void MemberSignUpPage_BackRequested()
    {
        ShowPaymentModePage();
    }

    private void MemberSignUpPage_LoginSucceeded(
        string customerId,
        string token)
    {
        ShowWalletPaymentPage(customerId, token);
    }

    // =========================================================
    // WALLET: WALLET PAYMENT PAGE
    // =========================================================

    private void ShowWalletPaymentPage(
        string customerId,
        string token)
    {
        WalletPaymentPage walletPaymentPage = new WalletPaymentPage();

        // BACK (or session problem) -> PAYMENT MODE
        walletPaymentPage.BackRequested +=
            WalletPaymentPage_BackRequested;

        // PAY SUCCESS -> DRINK PAGE (same as UPI)
        walletPaymentPage.DrinkRequested +=
            WalletPaymentPage_DrinkRequested;

        // CHANGE PASSWORD -> WALLET CHANGE PASSWORD PAGE
        walletPaymentPage.ChangePasswordRequested +=
            () => ShowWalletChangePasswordPage(walletPaymentPage);

        // give the page the logged-in customer (loads balance)
        walletPaymentPage.SetSession(customerId, token);

        PageContent.Content = walletPaymentPage;
    }

    private void ShowWalletChangePasswordPage(WalletPaymentPage returnPage)
    {
        WalletChangePasswordPage changePasswordPage = new WalletChangePasswordPage();
        changePasswordPage.SetSubmitHandler(returnPage.ChangePasswordAsync);
        changePasswordPage.BackRequested += () => PageContent.Content = returnPage;
        PageContent.Content = changePasswordPage;
    }

    private void WalletPaymentPage_BackRequested()
    {
        ShowPaymentModePage();
    }

    private void WalletPaymentPage_DrinkRequested()
    {
        ShowDrinkPage();
    }

    // =========================================================
    // DRINK PAGE (UPI and Wallet both come here)
    // =========================================================

    private void ShowDrinkPage()
    {
        DrinkPage drinkPage = new DrinkPage();

        drinkPage.DrinkCompleted += DrinkPage_DrinkCompleted;
        drinkPage.PreparationFailed += DrinkPage_PreparationFailed;
        drinkPage.DrinkFailed += DrinkPage_DrinkFailed;

        PageContent.Content = drinkPage;
    }

    private void DrinkPage_PreparationFailed()
    {
        DrinkPage_DrinkFailed("Cup could not be positioned or ingredients depleted.");
    }

    private void DrinkPage_DrinkFailed(string errorMessage)
    {
        ErrorPage errorPage = new ErrorPage();
        errorPage.SetErrorInfo(errorMessage);
        errorPage.HomeRequested += ShowHomePage;

        PageContent.Content = errorPage;
    }

    private void DrinkPage_DrinkCompleted()
    {
        PickUpDrinkPage pickUpDrinkPage =
            new PickUpDrinkPage();

        pickUpDrinkPage.CompletedRequested +=
            PickUpDrinkPage_CompletedRequested;

        PageContent.Content = pickUpDrinkPage;
    }

    // =========================================================
    // PICK UP DRINK PAGE
    // =========================================================

    private void PickUpDrinkPage_CompletedRequested()
    {
        CompletedPage completedPage = new CompletedPage();

        completedPage.HomeRequested +=
            CompletedPage_HomeRequested;

        PageContent.Content = completedPage;
    }

    private void CompletedPage_HomeRequested()
    {
        ShowHomePage();
    }
}