using System;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using GymLo.Services;
using ZXing;
using ZXing.Common;

namespace GymLo.Assets.Pages
{
    // Wallet payment screen.
    //   Back          -> BackRequested   (host returns to PaymentModePage)
    //   Pay success   -> DrinkRequested  (host opens DrinkPage)
    //   Session/network problem on first load -> BackRequested
    //   5 min with no touch -> "TIMED OUT" popup -> BackRequested
    //
    // Host use:
    //   page.SetSession(customerId, token);
    // The order total is read from CurrentOrder.Price.
    public partial class WalletPaymentPage : UserControl
    {
        public event Action? BackRequested;
        public event Action? DrinkRequested;
        public event Action? ChangePasswordRequested;

        // PASTE your Apps Script Web App URL here (the one ending with /exec)
        private const string ApiUrl = "https://script.google.com/macros/s/AKfycbwXcnsB1IZSHXw3iBlPlgt26h4J26pVdicH_czWp_P7N02mGj02CPQPtnjs2tN2X3AS/exec";

        private const string LogoUri = "avares://GymLo/Assets/Image/GymloLogo.png";

        private static readonly TimeSpan IdleLimit = TimeSpan.FromMinutes(5);

        private static readonly HttpClient Http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };

        private static readonly IBrush GreenText = Brush.Parse("#A3FF00");
        private static readonly IBrush RedText = Brush.Parse("#C0392B");

        private readonly PaymentApiClient _paymentApiClient = new PaymentApiClient();

        private Button? _changePasswordButton;
        private Bitmap? _logoBitmap;

        private string _customerId = "";
        private string _token = "";

        private decimal _balance;
        private decimal _total;
        private bool _canPay;
        private bool _busy;

        // idle timeout
        private DispatcherTimer? _idleTimer;
        private bool _timedOut;

        // result popup
        private CancellationTokenSource? _resultCts;
        private Action? _afterClose;

        // add money: amount picked with the +/- buttons (never below 0)
        private decimal _pickedAmount;

        // top-up (add money) state
        private int _topUpSession;          // changes every time a top-up starts or is cancelled
        private bool _topUpFinished;
        private decimal _topUpAmount;
        private string _provider = "";
        private string _accountId = "";
        private string _paymentId = "";
        private int _secondsLeft;
        private DispatcherTimer? _statusTimer;
        private DispatcherTimer? _countdownTimer;

        public WalletPaymentPage()
        {
            InitializeComponent();

            // Any touch / mouse movement on the page counts as activity.
            AddHandler(PointerPressedEvent, OnUserActivity, RoutingStrategies.Tunnel, true);
            AddHandler(PointerMovedEvent, OnUserActivity, RoutingStrategies.Tunnel, true);

            BackButton.Click += (_, _) => BackRequested?.Invoke();

            _changePasswordButton = this.FindControl<Button>("ChangePasswordButton");
            if (_changePasswordButton != null)
                _changePasswordButton.Click += (_, _) => ChangePasswordRequested?.Invoke();

            AddMoneyButton.Click += (_, _) => OpenAddPopup();
            AddCloseButton.Click += async (_, _) => await CancelTopUpAsync();

            Minus500Button.Click += (_, _) => AdjustAmount(-500m);
            Minus1000Button.Click += (_, _) => AdjustAmount(-1000m);
            Plus1000Button.Click += (_, _) => AdjustAmount(1000m);
            Plus500Button.Click += (_, _) => AdjustAmount(500m);
            ProceedButton.Click += async (_, _) =>
            {
                if (_pickedAmount > 0)
                    await StartTopUpAsync(_pickedAmount);
            };

            PayButton.Click += async (_, _) => await PayAsync();

            ResultCloseButton.Click += (_, _) => CloseResult();

            LoadTotal();
            UpdateAmounts();
            UpdatePickedAmount();
            LoadLogo();
        }

        // Host calls this right after login success.
        public void SetSession(string customerId, string token)
        {
            _customerId = customerId;
            _token = token;
            LoadTotal();
            _ = RefreshBalanceAsync(true);
        }

        // ---------------- idle timeout (5 min) ----------------

        private void OnUserActivity(object? sender, RoutedEventArgs e) => ResetIdle();

        // QR payment waiting and wallet requests count as movement, so no timeout then.
        private bool IdlePaused =>
            _busy || (AddOverlay.IsVisible && QrPanel.IsVisible && !_topUpFinished);

        private void ResetIdle()
        {
            if (_timedOut) return;

            if (_idleTimer == null)
            {
                _idleTimer = new DispatcherTimer { Interval = IdleLimit };
                _idleTimer.Tick += (_, _) => OnIdleTick();
            }

            _idleTimer.Stop();
            _idleTimer.Start();
        }

        private void StopIdle()
        {
            _idleTimer?.Stop();
            _idleTimer = null;
        }

        private void OnIdleTick()
        {
            if (_timedOut) return;

            // Payment in progress or a result popup is showing: not idle, start counting again.
            if (IdlePaused || ResultOverlay.IsVisible)
            {
                ResetIdle();
                return;
            }

            _timedOut = true;
            StopIdle();

            // close the add money popup if it is open
            _topUpSession++;
            StopTopUpTimers();
            AddOverlay.IsVisible = false;

            ShowResult(false, "No activity for 5 minutes. Going back...",
                () => BackRequested?.Invoke(), "TIMED OUT");
        }

        // ---------------- amounts ----------------

        private void LoadTotal()
        {
            if (!decimal.TryParse((CurrentOrder.Price ?? "").Trim(),
                    NumberStyles.Any, CultureInfo.InvariantCulture, out _total))
                _total = 0;
        }

        // Pay is pressable only when balance >= total (and total is valid).
        private void UpdateAmounts()
        {
            decimal after = _balance - _total;

            BalanceText.Text = Money(_balance);
            TotalText.Text = Money(_total);
            AfterText.Text = Money(after);

            _canPay = _total > 0 && after >= 0;
            AfterText.Foreground = after >= 0 ? GreenText : RedText;
            PayButton.Opacity = _canPay ? 1.0 : 0.4;
            PayButton.IsEnabled = !_busy && _canPay;
        }

        private static string Money(decimal value) =>
            (value < 0 ? "-₹" : "₹") +
            Math.Abs(value).ToString("#,##0.##", CultureInfo.InvariantCulture);

        // ---------------- add money amount (+/- buttons) ----------------

        // Changes the picked amount. It can never go below 0.
        private void AdjustAmount(decimal delta)
        {
            _pickedAmount = Math.Max(0m, _pickedAmount + delta);
            UpdatePickedAmount();
        }

        private void UpdatePickedAmount()
        {
            AmountValueText.Text = Money(_pickedAmount);

            bool ok = _pickedAmount > 0;
            ProceedButton.IsEnabled = ok;
            ProceedButton.Opacity = ok ? 1.0 : 0.4;

            // minus buttons make no sense when they would only go to 0 from 0
            Minus1000Button.Opacity = _pickedAmount > 0 ? 1.0 : 0.4;
            Minus500Button.Opacity = _pickedAmount > 0 ? 1.0 : 0.4;

            UpdateOfferTab();
        }

        // ---------------- add money offer ----------------
        // 3000 - 5999 -> 5% extra, 6000 - 8999 -> 6% extra, otherwise no offer.
        // The bonus is added on top: pay 3000, wallet gets 3000 + 5% = 3150.

        private static decimal OfferPercent(decimal amount)
        {
            if (amount >= 3000m && amount < 6000m) return 5m;
            if (amount >= 6000m && amount < 9000m) return 6m;
            return 0m;
        }

        // Whole rupees, rounded down.
        private static decimal BonusFor(decimal amount) =>
            Math.Floor(amount * OfferPercent(amount) / 100m);

        private static readonly IBrush OfferOnBg = Brush.Parse("#1B2815");
        private static readonly IBrush OfferOnText = Brush.Parse("#A3FF00");
        private static readonly IBrush OfferOffBg = Brush.Parse("#141A12");
        private static readonly IBrush OfferOffText = Brush.Parse("#B8C2B0");

        // Small tab under the amount (only inside a range) + the two range tabs
        // below the buttons (always visible, the matching one turns green).
        private void UpdateOfferTab()
        {
            decimal percent = OfferPercent(_pickedAmount);

            if (percent > 0m)
            {
                decimal total = _pickedAmount + BonusFor(_pickedAmount);
                OfferText.Text = percent.ToString("0", CultureInfo.InvariantCulture)
                                 + "% EXTRA  •  GET " + Money(total);
                OfferTab.IsVisible = true;
            }
            else
            {
                OfferTab.IsVisible = false;
            }

            Offer5Tab.Background = percent == 5m ? OfferOnBg : OfferOffBg;
            Offer5Text.Foreground = percent == 5m ? OfferOnText : OfferOffText;

            Offer6Tab.Background = percent == 6m ? OfferOnBg : OfferOffBg;
            Offer6Text.Foreground = percent == 6m ? OfferOnText : OfferOffText;
        }

        // ---------------- result popup ----------------

        // Shows success / failed popup, closes itself after 2 sec or when X is tapped.
        private async void ShowResult(bool ok, string message, Action? afterClose = null, string? title = null)
        {
            _resultCts?.Cancel();
            var cts = new CancellationTokenSource();
            _resultCts = cts;
            _afterClose = afterClose;

            ResultIcon.Text = ok ? "✓" : "✕";
            ResultIconBox.Background = new SolidColorBrush(Color.Parse(ok ? "#A3FF00" : "#C0392B"));
            ResultTitle.Text = title ?? (ok ? "SUCCESS" : "FAILED");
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

            ResetIdle();
        }

        // ---------------- API ----------------

        private static async Task<JsonElement> CallApi(object body, string mediaType = "application/json")
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            var content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, mediaType);

            using var response = await Http.PostAsync(ApiUrl, content, cts.Token);
            var text = await response.Content.ReadAsStringAsync(cts.Token);

            using var doc = JsonDocument.Parse(text);
            return doc.RootElement.Clone();
        }

        private static bool IsSuccess(JsonElement r) =>
            r.TryGetProperty("success", out var s) && s.ValueKind == JsonValueKind.True;

        private static string GetMessage(JsonElement r)
        {
            if (r.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.String)
                return m.GetString() ?? "Something went wrong";
            return "Something went wrong";
        }

        private static bool IsNetworkError(Exception ex) =>
            ex is OperationCanceledException || ex is HttpRequestException || ex is JsonException;

        private bool ReadBalance(JsonElement r)
        {
            if (r.TryGetProperty("Wallet_Amount", out var w) && w.TryGetDecimal(out var value))
            {
                _balance = value;
                UpdateAmounts();
                return true;
            }
            return false;
        }

        public async Task<(bool Ok, string Message)> ChangePasswordAsync(string currentPassword, string newPassword, string confirmPassword)
        {
            try
            {
                var r = await CallApi(new
                {
                    action = "changePassword",
                    Customer_ID = _customerId,
                    token = _token,
                    currentPassword,
                    newPassword,
                    confirmPassword
                }, "text/plain");

                if (IsSuccess(r))
                {
                    string msg = r.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.String
                        ? (m.GetString() ?? "").Trim()
                        : "";
                    return (true, string.IsNullOrWhiteSpace(msg) ? "Password changed successfully" : msg);
                }

                return (false, GetMessage(r));
            }
            catch (Exception ex) when (IsNetworkError(ex))
            {
                return (false, "No response from server. Please try again.");
            }
        }

        // Gets the balance from the API.
        // firstLoad = true: on any problem show the reason and go back.
        // firstLoad = false: quietly keep the old balance if it fails.
        private async Task RefreshBalanceAsync(bool firstLoad)
        {
            try
            {
                var r = await CallApi(new { action = "getMoney", Customer_ID = _customerId, token = _token });

                if (IsSuccess(r) && ReadBalance(r))
                    return;

                if (firstLoad)
                    ShowResult(false, GetMessage(r), () => BackRequested?.Invoke());
            }
            catch (Exception ex) when (IsNetworkError(ex))
            {
                if (firstLoad)
                    ShowResult(false, "No response from server. Going back...", () => BackRequested?.Invoke());
            }
        }

        // ---------------- ADD MONEY (amount, then QR) ----------------

        private void OpenAddPopup()
        {
            if (_busy) return;

            _topUpSession++;
            _pickedAmount = 0m;            // always start from 0
            UpdatePickedAmount();

            AddTitle.Text = "Add money";
            AmountPanel.IsVisible = true;
            QrPanel.IsVisible = false;
            AddOverlay.IsVisible = true;
            ResetIdle();
        }

        // X on the add popup, or any failure: stop everything, close, refresh balance.
        private async Task CancelTopUpAsync()
        {
            int session = ++_topUpSession;
            StopTopUpTimers();

            string? paidReference = await CancelPaymentSessionAsync();
            if (!string.IsNullOrWhiteSpace(paidReference))
            {
                _topUpFinished = false;
                await TopUpPaidAsync(session);
                return;
            }

            AddOverlay.IsVisible = false;
            ResetIdle();
            await RefreshBalanceAsync(false);
        }

        private async Task StartTopUpAsync(decimal amount)
        {
            if (_busy) return;

            int session = ++_topUpSession;
            _topUpFinished = false;
            _topUpAmount = amount;
            _paymentId = "";

            AddTitle.Text = "Pay " + Money(amount);
            AmountPanel.IsVisible = false;
            QrPanel.IsVisible = true;
            QrImage.IsVisible = false;
            QrPlaceholder.IsVisible = true;
            QrPlaceholder.Text = "CREATING QR";
            QrCountdownText.Text = "TIME LEFT 180 SEC";
            QrCountdownText.Foreground = GreenText;

            _provider = Drinks.PaymentProvider;
            _accountId = _provider == "Razorpay"
                ? Drinks.RazorpayKeyId
                : Drinks.MerchantId?.Trim() ?? "";
            if (string.IsNullOrWhiteSpace(_accountId))
            {
                await FailTopUpAsync(session, "Payment account ID is not configured.");
                return;
            }

            try
            {
                var result = await _paymentApiClient.CreatePaymentAsync(
                    _provider,
                    _accountId,
                    "wallet-" + Guid.NewGuid().ToString("N"),
                    amount,
                    _provider == "Razorpay"
                        ? Drinks.RazorpayKeySecret
                        : null);

                if (session != _topUpSession)
                {
                    await CancelPaymentSessionAsync(result.PaymentId);
                    return;
                }

                _paymentId = result.PaymentId;

                bool qrDisplayed =
                    !string.IsNullOrWhiteSpace(result.QrImageBase64)
                        ? ShowQrImage(result.QrImageBase64)
                        : !string.IsNullOrWhiteSpace(result.QrPayload) &&
                          ShowQrCode(result.QrPayload);

                if (!qrDisplayed)
                {
                    await FailTopUpAsync(session, "Unable to display the payment QR code.");
                    return;
                }

                StartTopUpCountdown(session);
                StartTopUpStatusChecking(session);
            }
            catch (Exception ex) when (
                ex is HttpRequestException ||
                ex is TaskCanceledException ||
                ex is InvalidOperationException)
            {
                await FailTopUpAsync(session, ex.Message);
            }
        }

        private bool ShowQrImage(string imageBase64)
        {
            try
            {
                byte[] imageBytes = Convert.FromBase64String(imageBase64);
                using var stream = new MemoryStream(imageBytes);
                QrImage.Source = new Bitmap(stream);
                QrPlaceholder.IsVisible = false;
                QrImage.IsVisible = true;
                return true;
            }
            catch (System.FormatException)
            {
                return false;
            }
        }

        private bool ShowQrCode(string qrString)
        {
            try
            {
                var writer = new BarcodeWriterPixelData
                {
                    Format = BarcodeFormat.QR_CODE,
                    Options = new EncodingOptions { Width = 480, Height = 480, Margin = 0 }
                };

                var pixelData = writer.Write(qrString);

                var bitmap = new WriteableBitmap(
                    new PixelSize(pixelData.Width, pixelData.Height),
                    new Vector(96, 96),
                    Avalonia.Platform.PixelFormat.Bgra8888);

                using (var frame = bitmap.Lock())
                {
                    System.Runtime.InteropServices.Marshal.Copy(
                        pixelData.Pixels, 0, frame.Address, pixelData.Pixels.Length);
                }

                QrImage.Source = bitmap;
                QrPlaceholder.IsVisible = false;
                QrImage.IsVisible = true;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private void StartTopUpCountdown(int session)
        {
            _countdownTimer?.Stop();
            _secondsLeft = 180;
            QrCountdownText.Text = $"TIME LEFT {_secondsLeft} SEC";

            _countdownTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _countdownTimer.Tick += async (_, _) =>
            {
                if (session != _topUpSession || _topUpFinished)
                {
                    _countdownTimer?.Stop();
                    return;
                }

                _secondsLeft--;
                if (_secondsLeft <= 0)
                {
                    await FailTopUpAsync(session, "Payment time expired.");
                    return;
                }

                QrCountdownText.Text = $"TIME LEFT {_secondsLeft} SEC";
                QrCountdownText.Foreground = _secondsLeft <= 30 ? RedText : GreenText;
            };
            _countdownTimer.Start();
        }

        private void StartTopUpStatusChecking(int session)
        {
            _statusTimer?.Stop();

            _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            _statusTimer.Tick += async (_, _) =>
            {
                if (session != _topUpSession || _topUpFinished) return;
                if (string.IsNullOrWhiteSpace(_paymentId)) return;

                try
                {
                    PaymentStatusApiResponse result =
                        await _paymentApiClient.GetStatusAsync(_paymentId);

                    if (session != _topUpSession || _topUpFinished) return;

                    if (result.Status == "Paid")
                    {
                        await TopUpPaidAsync(session);
                        return;
                    }

                    if (result.Status == "Failed" ||
                        result.Status == "Cancelled" ||
                        result.Status == "Expired")
                    {
                        await FailTopUpAsync(
                            session,
                            "Payment " + result.Status.ToLowerInvariant() + ".");
                    }

                    // Pending = keep checking.
                }
                catch (Exception ex) when (
                    ex is HttpRequestException ||
                    ex is TaskCanceledException ||
                    ex is InvalidOperationException)
                {
                    System.Diagnostics.Trace.TraceWarning(
                        "Could not check the wallet top-up payment: {0}",
                        ex.Message);
                }
            };
            _statusTimer.Start();
        }

        private void StopTopUpTimers()
        {
            _statusTimer?.Stop();
            _countdownTimer?.Stop();
            _statusTimer = null;
            _countdownTimer = null;
        }

        private Task<string?> CancelPaymentSessionAsync() =>
            CancelPaymentSessionAsync(_paymentId);

        private async Task<string?> CancelPaymentSessionAsync(string paymentId)
        {
            if (string.IsNullOrWhiteSpace(paymentId))
                return null;

            try
            {
                using var timeout =
                    new CancellationTokenSource(TimeSpan.FromSeconds(5));

                PaymentStatusApiResponse status =
                    await _paymentApiClient.CancelAsync(paymentId, timeout.Token);

                return status.Status.Equals(
                    "Paid",
                    StringComparison.OrdinalIgnoreCase)
                    ? status.ProviderReference ?? status.PaymentId
                    : null;
            }
            catch (Exception ex) when (
                ex is HttpRequestException ||
                ex is TaskCanceledException ||
                ex is InvalidOperationException)
            {
                System.Diagnostics.Trace.TraceError(
                    "Could not close the wallet top-up QR session: {0}",
                    ex.Message);
                return null;
            }
        }

        // Payment failed / expired: show reason, close popup, refresh balance.
        private async Task FailTopUpAsync(int session, string message)
        {
            if (session != _topUpSession || _topUpFinished) return;
            _topUpFinished = true;

            StopTopUpTimers();

            string? paidReference = await CancelPaymentSessionAsync();
            if (!string.IsNullOrWhiteSpace(paidReference))
            {
                _topUpFinished = false;
                await TopUpPaidAsync(session);
                return;
            }

            AddOverlay.IsVisible = false;
            ResetIdle();                    // QR flow ended: fresh 5 minutes

            ShowResult(false, message);
            await RefreshBalanceAsync(false);
        }

        // PhonePe says paid: add the money in the wallet (API), then show result.
        private async Task TopUpPaidAsync(int session)
        {
            if (session != _topUpSession || _topUpFinished) return;
            _topUpFinished = true;

            StopTopUpTimers();
            AddOverlay.IsVisible = false;

            SetBusy(true);
            try
            {
                var r = await CallApi(new
                {
                    action = "addMoney",
                    Customer_ID = _customerId,
                    token = _token,
                    amount = _topUpAmount + BonusFor(_topUpAmount)   // paid amount + offer bonus
                });

                if (IsSuccess(r))
                {
                    ReadBalance(r);
                    decimal bonus = BonusFor(_topUpAmount);
                    ShowResult(true, bonus > 0m
                        ? Money(_topUpAmount + bonus) + " added to your wallet (incl. " + Money(bonus) + " extra)"
                        : Money(_topUpAmount) + " added to your wallet");
                }
                else
                {
                    ShowResult(false, "Payment received but wallet not updated: " + GetMessage(r));
                    await RefreshBalanceAsync(false);
                }
            }
            catch (Exception ex) when (IsNetworkError(ex))
            {
                ShowResult(false, "Payment received but no response from server.");
                await RefreshBalanceAsync(false);
            }
            finally
            {
                SetBusy(false);
            }
        }

        // ---------------- PAY (always deducts from wallet) ----------------

        private async Task PayAsync()
        {
            if (_busy || !_canPay) return;

            SetBusy(true);
            try
            {
                var r = await CallApi(new
                {
                    action = "deductMoney",
                    Customer_ID = _customerId,
                    token = _token,
                    amount = _total
                });

                if (IsSuccess(r))
                {
                    ReadBalance(r);
                    ShowResult(true, "Payment successful", () => DrinkRequested?.Invoke());
                }
                else
                {
                    ShowResult(false, GetMessage(r));
                    await RefreshBalanceAsync(false);
                }
            }
            catch (Exception ex) when (IsNetworkError(ex))
            {
                ShowResult(false, "No response from server. Please try again.");
                await RefreshBalanceAsync(false);
            }
            finally
            {
                SetBusy(false);
            }
        }

        private void SetBusy(bool busy)
        {
            _busy = busy;
            AddMoneyButton.IsEnabled = !busy;
            PayButton.IsEnabled = !busy && _canPay;
            if (_changePasswordButton != null) _changePasswordButton.IsEnabled = !busy;

            ResetIdle();                    // a finished request starts a fresh 5 minutes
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
            _timedOut = false;
            ResetIdle();
        }

        protected override void OnDetachedFromVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
        {
            _topUpSession++;
            StopTopUpTimers();
            _ = CancelPaymentSessionAsync();
            StopIdle();

            _resultCts?.Cancel();
            _resultCts = null;

            LogoImage.Source = null;
            _logoBitmap?.Dispose();
            _logoBitmap = null;

            base.OnDetachedFromVisualTree(e);
        }
    }
}