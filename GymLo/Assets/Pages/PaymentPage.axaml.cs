using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using GymLo.Services;
using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using ZXing;
using ZXing.Common;

namespace GymLo.Assets.Pages
{
    public partial class PaymentPage : UserControl
    {
        public event Action? DrinkRequested;
        public event Action? HomeRequested;

        private readonly PaymentApiClient _paymentApiClient;

        private string _provider = "";
        private string _merchantId = "";
        private string _transactionId = "";

        private DispatcherTimer? _statusTimer;
        private DispatcherTimer? _drinkTimer;
        private DispatcherTimer? _homeTimer;
        private DispatcherTimer? _countdownTimer;

        private DispatcherTimer? _animationTimer;

        private bool _paymentFinished;
        private int _paymentSecondsLeft;

        private int _animationStep;

        // GymLo palette
        private static readonly IBrush Lime = new SolidColorBrush(Color.Parse("#A3FF00"));
        private static readonly IBrush Coral = new SolidColorBrush(Color.Parse("#FF6B5C"));


        public PaymentPage()
        {
            InitializeComponent();

            _paymentApiClient = new PaymentApiClient();

            // Once payment is completed or free mode starts, ignore screen touches so nothing interrupts drink start.
            TouchGuard.BlockTouchInput(this, () => _paymentFinished);

            CancelButton.Click += CancelButton_Click;

            LoadCurrentOrder();

            StartVisualAnimation();

            if (Drinks.PaymentEnabled)
            {
                StartPaymentMode();
            }
            else
            {
                StartFreeMode();
            }
        }


        // ============================================================
        // CANCEL
        // ============================================================

        private async void CancelButton_Click(object? sender, RoutedEventArgs e)
        {
            if (_paymentFinished)
            {
                return;
            }

            _paymentFinished = true;

            StopAllTimers();

            string? paidReference = await CancelPaymentSessionAsync();

            if (!string.IsNullOrWhiteSpace(paidReference))
            {
                _paymentFinished = false;
                ShowPaymentSuccess(paidReference);
                return;
            }

            HomeRequested?.Invoke();
        }

        private async Task<string?> CancelPaymentSessionAsync()
        {
            if (string.IsNullOrWhiteSpace(_transactionId))
                return null;

            try
            {
                using var timeout =
                    new CancellationTokenSource(TimeSpan.FromSeconds(5));

                PaymentStatusApiResponse status =
                    await _paymentApiClient.CancelAsync(
                    _transactionId,
                    timeout.Token);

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
                    "Could not close the payment QR session: {0}",
                    ex.Message);
                return null;
            }
        }


        // ============================================================
        // LOAD ORDER
        //   name   = drink flavour (Rich Chocolate ...)
        //   kind   = product name  (Biozyme Performance Whey ...)
        //   detail = scoop + water/milk + incl. GST
        //   amount = CurrentOrder.Price
        // ============================================================

        private void LoadCurrentOrder()
        {
            DrinkData? drink =
                CurrentOrder.Drink ?? Drink.GetById(CurrentOrder.DrinkId);

            bool milk =
                string.Equals(
                    CurrentOrder.Base,
                    "Milk",
                    StringComparison.OrdinalIgnoreCase);

            string name = "";

            if (drink != null && !string.IsNullOrWhiteSpace(drink.Flavour))
                name = drink.Flavour.Trim();
            else if (!string.IsNullOrWhiteSpace(CurrentOrder.DrinkName))
                name = CurrentOrder.DrinkName.Trim();

            string kind =
                drink != null
                    ? drink.Product.Name
                    : "";

            string price =
                string.IsNullOrWhiteSpace(CurrentOrder.Price)
                    ? "0"
                    : CurrentOrder.Price.Trim();

            bool normalWater =
                string.Equals(CurrentOrder.WaterType, "Normal Water", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(CurrentOrder.Base, "Normal Water", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(CurrentOrder.WaterType, "NormalWater", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(CurrentOrder.Base, "NormalWater", StringComparison.OrdinalIgnoreCase);

            string baseText = milk ? "With milk" : (normalWater ? "With normal water" : "With child water");

            string scoopText =
                string.IsNullOrWhiteSpace(CurrentOrder.ScoopLabel)
                    ? ""
                    : CurrentOrder.ScoopLabel + " · ";

            // ---- hidden order information ----
            OrderDrinkName.Text = name;

            OrderBase.Text = milk ? "Cold milk" : (normalWater ? "Normal water" : "Child water");

            OrderIdText.Text =
                string.IsNullOrWhiteSpace(CurrentOrder.OrderId)
                    ? "-"
                    : CurrentOrder.OrderId;

            HiddenTotalDueText.Text = "₹" + price;

            // ---- payment mode texts ----
            TotalDueText.Text = "₹" + price;

            PayNameText.Text = name;
            PayKindText.Text = kind;
            PayDetailText.Text = scoopText + baseText + " · incl. GST";

            // ---- free mode texts ----
            FreeNameText.Text = name;
            FreeKindText.Text = kind;
            FreeDetailText.Text = scoopText + baseText;
        }


        // ============================================================
        // FREE MODE
        // ============================================================

        private void StartFreeMode()
        {
            StopAllTimers();

            _paymentFinished = true;

            PaymentView.IsVisible = false;

            FreeModeView.IsVisible = true;

            _drinkTimer =
                new DispatcherTimer
                {
                    Interval =
                        TimeSpan.FromSeconds(2)
                };

            _drinkTimer.Tick +=
                FreeModeTimer_Tick;

            _drinkTimer.Start();
        }


        private void FreeModeTimer_Tick(
            object? sender,
            EventArgs e)
        {
            _drinkTimer?.Stop();

            _drinkTimer = null;

            DrinkRequested?.Invoke();
        }


        // ============================================================
        // PAYMENT MODE
        // ============================================================

        private async void StartPaymentMode()
        {
            StopAllTimers();

            PaymentView.IsVisible = true;
            FreeModeView.IsVisible = false;

            _paymentFinished = false;

            _merchantId = "";
            _transactionId = "";

            PayTextColumn.IsVisible = true;

            WaitingPanel.IsVisible = true;

            ReceivedPanel.IsVisible = false;
            FailedPanel.IsVisible = false;

            PaymentReceivedCircle.IsVisible = false;
            PaymentFailedCircle.IsVisible = false;

            QrCard.IsVisible = true;
            QrContainer.IsVisible = true;

            QrImage.IsVisible = false;
            QrPlaceholder.IsVisible = true;

            QrPlaceholder.Text =
                "CREATING QR";

            PaymentCountdownText.Text =
                "PAYMENT TIME LEFT 180 SEC";

            PaymentCountdownText.IsVisible =
                true;

            CountdownCard.IsVisible = true;

            OrangeAccent.IsVisible = true;


            // --------------------------------------------------------
            // READ MID
            // --------------------------------------------------------

            _provider =
                Drinks.PaymentProvider;

            _merchantId =
                Drinks.PaymentProvider == "Razorpay"
                    ? Drinks.RazorpayKeyId
                    : Drinks.MerchantId?.Trim() ?? "";

            if (string.IsNullOrWhiteSpace(
                    _merchantId))
            {
                ShowPaymentFailed(
                    "PAYMENT ACCOUNT ID IS NOT CONFIGURED.");

                return;
            }


            // --------------------------------------------------------
            // PAYMENT AMOUNT
            // --------------------------------------------------------

            decimal amount;

            try
            {
                amount =
                    Convert.ToDecimal(
                        CurrentOrder.Price);
            }
            catch
            {
                ShowPaymentFailed(
                    "INVALID PAYMENT AMOUNT.");

                return;
            }

            if (amount <= 0)
            {
                ShowPaymentFailed(
                    "INVALID PAYMENT AMOUNT.");

                return;
            }


            // --------------------------------------------------------
            // CREATE PHONEPE PAYMENT
            // --------------------------------------------------------

            try
            {
                string orderId =
                    string.IsNullOrWhiteSpace(CurrentOrder.OrderId)
                        ? Guid.NewGuid().ToString("N")
                        : CurrentOrder.OrderId;

                CreatePaymentApiResponse result =
                    await _paymentApiClient.CreatePaymentAsync(
                        _provider,
                        _merchantId,
                        orderId,
                        amount,
                        Drinks.PaymentProvider == "Razorpay"
                            ? Drinks.RazorpayKeySecret
                            : null);

                _transactionId = result.PaymentId;

                if (string.IsNullOrWhiteSpace(result.QrPayload) &&
                    string.IsNullOrWhiteSpace(result.QrImageBase64))
                {
                    ShowPaymentFailed(
                        "QR CODE NOT RECEIVED.");

                    return;
                }


                // ----------------------------------------------------
                // SHOW QR
                // ----------------------------------------------------

                ShowQrCode(result);


                // ----------------------------------------------------
                // START COUNTDOWN
                // ----------------------------------------------------

                StartPaymentCountdown();


                // ----------------------------------------------------
                // START STATUS CHECK
                // ----------------------------------------------------

                StartPaymentStatusChecking();
            }
            catch (Exception ex)
            {
                ShowPaymentFailed(
                    ex.Message);
            }
        }


        // ============================================================
        // QR IMAGE
        // ============================================================

        private void ShowQrCode(
            CreatePaymentApiResponse result)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(result.QrImageBase64))
                {
                    byte[] imageBytes =
                        Convert.FromBase64String(result.QrImageBase64);

                    using var imageStream =
                        new System.IO.MemoryStream(imageBytes);

                    QrImage.Source =
                        new Bitmap(imageStream);
                }
                else
                {
                    BarcodeWriterPixelData writer =
                        new BarcodeWriterPixelData
                        {
                            Format = BarcodeFormat.QR_CODE,
                            Options = new EncodingOptions
                            {
                                Width = 520,
                                Height = 520,
                                Margin = 0
                            }
                        };

                    var pixelData =
                        writer.Write(result.QrPayload);

                    var bitmap =
                        new WriteableBitmap(
                            new PixelSize(pixelData.Width, pixelData.Height),
                            new Vector(96, 96),
                            Avalonia.Platform.PixelFormat.Bgra8888);

                    using (var frame = bitmap.Lock())
                    {
                        System.Runtime.InteropServices.Marshal.Copy(
                            pixelData.Pixels,
                            0,
                            frame.Address,
                            pixelData.Pixels.Length);
                    }

                    QrImage.Source = bitmap;
                }

                QrPlaceholder.IsVisible =
                    false;

                QrImage.IsVisible =
                    true;

                StartQrAnimation();
            }
            catch
            {
                ShowPaymentFailed(
                    "UNABLE TO DISPLAY QR CODE.");
            }
        }


        // ============================================================
        // PAYMENT COUNTDOWN
        // ============================================================

        private void StartPaymentCountdown()
        {
            _countdownTimer?.Stop();

            _paymentSecondsLeft = 180;

            UpdatePaymentCountdown();

            _countdownTimer =
                new DispatcherTimer
                {
                    Interval =
                        TimeSpan.FromSeconds(1)
                };

            _countdownTimer.Tick +=
                PaymentCountdownTimer_Tick;

            _countdownTimer.Start();
        }


        private void PaymentCountdownTimer_Tick(
            object? sender,
            EventArgs e)
        {
            if (_paymentFinished)
            {
                _countdownTimer?.Stop();

                return;
            }

            _paymentSecondsLeft--;

            if (_paymentSecondsLeft <= 0)
            {
                _paymentSecondsLeft = 0;

                UpdatePaymentCountdown();

                _countdownTimer?.Stop();

                _countdownTimer = null;

                ShowPaymentFailed(
                    "PAYMENT TIME EXPIRED.");

                return;
            }

            UpdatePaymentCountdown();
        }


        private void UpdatePaymentCountdown()
        {
            PaymentCountdownText.Text =
                $"PAYMENT TIME LEFT {_paymentSecondsLeft} SEC";

            // Lime normally, coral for the last 30 seconds.
            PaymentCountdownText.Foreground =
                _paymentSecondsLeft <= 30
                    ? Coral
                    : Lime;
        }


        // ============================================================
        // PHONEPE STATUS CHECK
        // ============================================================

        private void StartPaymentStatusChecking()
        {
            _statusTimer?.Stop();

            _statusTimer =
                new DispatcherTimer
                {
                    Interval =
                        TimeSpan.FromSeconds(4)
                };

            _statusTimer.Tick +=
                PaymentStatusTimer_Tick;

            _statusTimer.Start();
        }


        private async void PaymentStatusTimer_Tick(
            object? sender,
            EventArgs e)
        {
            if (_paymentFinished)
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(
                _transactionId))
            {
                return;
            }

            try
            {
                PaymentStatusApiResponse result =
                    await _paymentApiClient.GetStatusAsync(_transactionId);


                // ----------------------------------------------------
                // SUCCESS
                // ----------------------------------------------------

                if (result.Status.Equals(
                    "Paid",
                    StringComparison.OrdinalIgnoreCase))
                {
                    ShowPaymentSuccess(
                        result.ProviderReference ?? result.PaymentId);

                    return;
                }


                // ----------------------------------------------------
                // FAILED
                // ----------------------------------------------------

                if (result.Status.Equals(
                        "Failed",
                        StringComparison.OrdinalIgnoreCase)
                    || result.Status.Equals(
                        "Expired",
                        StringComparison.OrdinalIgnoreCase)
                    || result.Status.Equals(
                        "Cancelled",
                        StringComparison.OrdinalIgnoreCase))
                {
                    ShowPaymentFailed(
                        "PAYMENT FAILED OR EXPIRED.");

                    return;
                }

                // Pending = keep checking.
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceWarning(
                    "Payment API status check failed: {0}",
                    ex.Message);
            }
        }


        // ============================================================
        // PAYMENT SUCCESS
        // ============================================================

        private void ShowPaymentSuccess(
            string transactionId)
        {
            if (_paymentFinished)
            {
                return;
            }

            _paymentFinished = true;

            _statusTimer?.Stop();
            _statusTimer = null;

            _countdownTimer?.Stop();
            _countdownTimer = null;

            PayTextColumn.IsVisible = false;

            WaitingPanel.IsVisible = false;

            QrCard.IsVisible = false;
            CountdownCard.IsVisible = false;
            OrangeAccent.IsVisible = false;

            FailedPanel.IsVisible = false;
            PaymentFailedCircle.IsVisible = false;

            ReceivedPanel.IsVisible = true;
            PaymentReceivedCircle.IsVisible = true;

            PaymentCountdownText.IsVisible = false;

            TransactionIdText.Text =
                transactionId;

            StartSuccessAnimation();


            _drinkTimer?.Stop();

            _drinkTimer =
                new DispatcherTimer
                {
                    Interval =
                        TimeSpan.FromSeconds(3)
                };

            _drinkTimer.Tick +=
                DrinkTimer_Tick;

            _drinkTimer.Start();
        }


        // ============================================================
        // PAYMENT FAILED
        // ============================================================

        private async void ShowPaymentFailed(
            string message)
        {
            if (_paymentFinished)
            {
                return;
            }

            _paymentFinished = true;

            _statusTimer?.Stop();
            _statusTimer = null;

            _countdownTimer?.Stop();
            _countdownTimer = null;

            string? paidReference = await CancelPaymentSessionAsync();
            if (!string.IsNullOrWhiteSpace(paidReference))
            {
                _paymentFinished = false;
                ShowPaymentSuccess(paidReference);
                return;
            }

            PayTextColumn.IsVisible = false;

            WaitingPanel.IsVisible = false;

            QrCard.IsVisible = false;
            CountdownCard.IsVisible = false;
            OrangeAccent.IsVisible = false;

            ReceivedPanel.IsVisible = false;
            PaymentReceivedCircle.IsVisible = false;

            PaymentFailedCircle.IsVisible = true;

            PaymentCountdownText.IsVisible = false;

            FailedPanel.IsVisible = true;

            FailedMessageText.Text =
                string.IsNullOrWhiteSpace(message)
                    ? "PAYMENT FAILED"
                    : message.ToUpperInvariant();

            StartFailureAnimation();


            _homeTimer?.Stop();

            _homeTimer =
                new DispatcherTimer
                {
                    Interval =
                        TimeSpan.FromSeconds(3)
                };

            _homeTimer.Tick +=
                HomeTimer_Tick;

            _homeTimer.Start();
        }


        // ============================================================
        // SUCCESS -> DRINK
        // ============================================================

        private void DrinkTimer_Tick(
            object? sender,
            EventArgs e)
        {
            _drinkTimer?.Stop();

            _drinkTimer = null;

            DrinkRequested?.Invoke();
        }


        // ============================================================
        // FAILURE -> HOME
        // ============================================================

        private void HomeTimer_Tick(
            object? sender,
            EventArgs e)
        {
            _homeTimer?.Stop();

            _homeTimer = null;

            HomeRequested?.Invoke();
        }


        // ============================================================
        // QR ANIMATION
        // ============================================================

        private void StartQrAnimation()
        {
            _animationStep = 0;

            _animationTimer?.Stop();

            _animationTimer =
                new DispatcherTimer
                {
                    Interval =
                        TimeSpan.FromMilliseconds(40)
                };

            _animationTimer.Tick +=
                QrAnimationTimer_Tick;

            _animationTimer.Start();
        }


        private void QrAnimationTimer_Tick(
            object? sender,
            EventArgs e)
        {
            _animationStep++;

            double scale;

            if (_animationStep < 8)
            {
                scale =
                    0.92 +
                    (_animationStep * 0.01);
            }
            else
            {
                scale = 1.0;

                _animationTimer?.Stop();
            }

            QrImage.RenderTransform =
                new ScaleTransform(
                    scale,
                    scale);
        }


        // ============================================================
        // SUCCESS ANIMATION
        // ============================================================

        private void StartSuccessAnimation()
        {
            _animationStep = 0;

            _animationTimer?.Stop();

            _animationTimer =
                new DispatcherTimer
                {
                    Interval =
                        TimeSpan.FromMilliseconds(40)
                };

            _animationTimer.Tick +=
                SuccessAnimationTimer_Tick;

            _animationTimer.Start();
        }


        private void SuccessAnimationTimer_Tick(
            object? sender,
            EventArgs e)
        {
            _animationStep++;

            double scale =
                0.85 +
                (_animationStep * 0.025);

            if (scale >= 1.0)
            {
                scale = 1.0;

                _animationTimer?.Stop();
            }

            PaymentReceivedCircle.RenderTransform =
                new ScaleTransform(
                    scale,
                    scale);
        }


        // ============================================================
        // FAILURE ANIMATION
        // ============================================================

        private void StartFailureAnimation()
        {
            _animationStep = 0;

            _animationTimer?.Stop();

            _animationTimer =
                new DispatcherTimer
                {
                    Interval =
                        TimeSpan.FromMilliseconds(50)
                };

            _animationTimer.Tick +=
                FailureAnimationTimer_Tick;

            _animationTimer.Start();
        }


        private void FailureAnimationTimer_Tick(
            object? sender,
            EventArgs e)
        {
            _animationStep++;

            double scale;

            if (_animationStep <= 5)
            {
                scale =
                    0.85 +
                    (_animationStep * 0.03);
            }
            else
            {
                scale = 1.0;

                _animationTimer?.Stop();
            }

            PaymentFailedCircle.RenderTransform =
                new ScaleTransform(
                    scale,
                    scale);
        }


        // ============================================================
        // VISUAL ANIMATION (soft pulse on the lime line)
        // ============================================================

        private void StartVisualAnimation()
        {
            _animationStep = 0;

            _animationTimer?.Stop();

            _animationTimer =
                new DispatcherTimer
                {
                    Interval =
                        TimeSpan.FromMilliseconds(80)
                };

            _animationTimer.Tick +=
                VisualAnimationTimer_Tick;

            _animationTimer.Start();
        }


        private void VisualAnimationTimer_Tick(
            object? sender,
            EventArgs e)
        {
            _animationStep++;

            if (_animationStep % 2 == 0)
            {
                OrangeAccent.Opacity = 1.0;
            }
            else
            {
                OrangeAccent.Opacity = 0.75;
            }
        }


        // ============================================================
        // STOP ALL TIMERS
        // ============================================================

        private void StopAllTimers()
        {
            _statusTimer?.Stop();
            _drinkTimer?.Stop();
            _homeTimer?.Stop();
            _countdownTimer?.Stop();
            _animationTimer?.Stop();

            _statusTimer = null;
            _drinkTimer = null;
            _homeTimer = null;
            _countdownTimer = null;
            _animationTimer = null;
        }


        // ============================================================
        // CLEANUP
        // ============================================================

        protected override void OnDetachedFromVisualTree(
            VisualTreeAttachmentEventArgs e)
        {
            StopAllTimers();

            base.OnDetachedFromVisualTree(e);
        }
    }
}