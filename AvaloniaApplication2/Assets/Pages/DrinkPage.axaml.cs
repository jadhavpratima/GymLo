using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using System;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using AvaloniaApplication2.Services;

namespace AvaloniaApplication2.Assets.Pages
{
    // Drink preparation screen (as in the reference photo).
    //   - The cup is still: it never moves, shakes or fills.
    //   - 5 steps: Cup Ready -> Adding Water/Milk -> Adding Protein -> Blending -> Ready to Collect
    //   - "8 SEC REMAINING" counts down, then "READY / COLLECT YOUR SHAKE".
    // Stock and VendiBite API logic is the same as before (plus the creatine add-on stock).
    public partial class DrinkPage : UserControl
    {
        private const string VendiBiteApiUrl =
            "https://vmm.vendibite.com/machinetoserver.php";

        private static readonly HttpClient VendiBiteHttpClient =
            new HttpClient
            {
                Timeout = TimeSpan.FromSeconds(5)
            };

        private static readonly HttpClient ControllerHttpClient =
            new HttpClient
            {
                Timeout = TimeSpan.FromSeconds(5)
            };

        private const string LogoUri = "avares://AvaloniaApplication2/Assets/Image/GymloLogo.png";

        // Optional real cup photo. If this file exists it replaces the drawn cup.
        private const string CupPhotoUri = "avares://AvaloniaApplication2/Assets/Image/PrepCup.png";

        private bool _apiRequestsStarted = false;

        public event Action? DrinkCompleted;

        // Raised when the drink cannot be made (no stock / stock could not be saved).
        // If nobody listens, DrinkCompleted is raised after FailFallbackSeconds so the kiosk never gets stuck.
        public event Action? PreparationFailed;
        public event Action<string>? DrinkFailed;

        private const double FailFallbackSeconds = 15.0;
        private const double RescanIntervalSeconds = 5.0;

        private DispatcherTimer? _timer;
        private DispatcherTimer? _failTimer;
        private CancellationTokenSource? _hardwareCts;

        private DateTime _prepStartTime;
        private DateTime _fallbackStepStartTime;
        private volatile bool _hasDrinkTime = false;
        private int _estimatedTotalSeconds = 0;
        private volatile bool _fallbackStepMode = false;
        private volatile bool _seenBusyBit = false;

        private int _currentStep = -1;      // 0..4, 5 = all done
        private volatile bool _finished = false;
        private bool _completionRaised = false;

        private readonly string[] _stepNames = new string[5];

        private Bitmap? _logoBitmap;
        private Bitmap? _cupBitmap;

        // ---------------- colours ----------------
        private static readonly IBrush Ink = Brush.Parse("#F2F5EF");
        private static readonly IBrush CupInk = Brush.Parse("#080A08");
        private static readonly IBrush Green = Brush.Parse("#A3FF00");
        private static readonly IBrush GreenLine = Brush.Parse("#35442A");
        private static readonly IBrush GreyLine = Brush.Parse("#344035");
        private static readonly IBrush GreyText = Brush.Parse("#B8C2B0");
        private static readonly IBrush White = Brush.Parse("#FFFFFF");
        private static readonly IBrush ErrorBrush = Brush.Parse("#B3261E");

        // ============================================================
        // CONSTRUCTOR
        // ============================================================

        public DrinkPage()
        {
            InitializeComponent();

            // Ignore all screen touches while preparing the drink so nothing jumps pages.
            TouchGuard.BlockTouchInput(this);

            LoadPictures();

            if (CurrentOrder.DrinkId <= 0)
            {
                CurrentOrder.SetOrder(Drink.First, "Water");
            }

            DrinkData? selectedDrink =
                CurrentOrder.Drink ?? Drink.GetById(CurrentOrder.DrinkId);

            if (selectedDrink == null)
            {
                selectedDrink = Drink.First;
                CurrentOrder.SetOrder(selectedDrink, CurrentOrder.Base);
            }

            ShowDrink(selectedDrink);
            BuildSteps(0);
            SecondsText.Text = "WAIT...";
            RemainingText.Text = "DISPENSING CUP";


            // --------------------------------------------------------
            // STEP 1: Check every stock BEFORE reducing anything.
            // --------------------------------------------------------

            bool milkSelected =
                string.Equals(
                    CurrentOrder.Base,
                    "Milk",
                    StringComparison.OrdinalIgnoreCase);

            if (milkSelected && Drinks.GetMilkStock() <= 0)
            {
                ShowFailure("MILK IS OUT OF STOCK.");
                return;
            }

            if (CurrentOrder.AddCreatine && Drinks.GetStock(Drinks.CreatineDrinkId) <= 0)
            {
                ShowFailure("CREATINE IS OUT OF STOCK.");
                return;
            }


            // --------------------------------------------------------
            // STEP 2: Reduce selected drink stock.
            // --------------------------------------------------------

            if (!Drinks.ReduceStock(CurrentOrder.DrinkId))
            {
                ShowFailure("THIS DRINK IS OUT OF STOCK.");
                return;
            }


            // --------------------------------------------------------
            // STEP 3: Reduce Milk stock only for Milk orders.
            // --------------------------------------------------------

            if (milkSelected && !Drinks.ReduceMilkStock())
            {
                ShowFailure("MILK STOCK COULD NOT BE SAVED.");
                return;
            }


            // --------------------------------------------------------
            // STEP 4: Creatine add-on uses one serving of the CreAMP drink (drink 6).
            // --------------------------------------------------------

            if (CurrentOrder.AddCreatine)
            {
                // Checked above; if saving fails the shake is still made (it is already paid).
                Drinks.ReduceStock(Drinks.CreatineDrinkId);
            }


            // --------------------------------------------------------
            // STEP 5: Start the preparation UI & bit-driven controller flow.
            // --------------------------------------------------------

            _hardwareCts = new CancellationTokenSource();
            StartTimer();


            // --------------------------------------------------------
            // STEP 6: Send API updates asynchronously.
            // Place Order first, then updated Stock.
            // --------------------------------------------------------

            _ = SendVendiBiteUpdatesAsync(selectedDrink);


            // --------------------------------------------------------
            // STEP 7: Send bits to Raspberry Pi 5 & receive status bits
            // (/drinktime + /getbits + 5s /status rescan).
            // --------------------------------------------------------

            _ = RunHardwareProcessAsync(selectedDrink, _hardwareCts.Token);
        }


        // ============================================================
        // TEXTS AND CUP COLOUR FOR THE ORDERED DRINK
        // ============================================================

        private void ShowDrink(DrinkData drink)
        {
            string category = DrinkCategories.Normalize(drink.Category) ?? DrinkCategories.Protein;
            bool milk = string.Equals(CurrentOrder.Base, "Milk", StringComparison.OrdinalIgnoreCase);

            // Top headline: "CREATINE DRINK." for Creatine, otherwise "{FLAVOUR} PROTEIN SHAKE." / "PRE-WORKOUT."
            if (category == DrinkCategories.Creatine || drink.Id == 6)
            {
                FlavourText.Text = "CREATINE";
                ProductLineText.Text = "DRINK.";
            }
            else
            {
                FlavourText.Text = drink.Name.ToUpperInvariant();
                ProductLineText.Text = category switch
                {
                    DrinkCategories.PreWorkout => "PRE-WORKOUT.",
                    _ => "PROTEIN SHAKE."
                };
            }

            // ORDER ID box: "-" when there is no order ID yet (updated when the server answers).
            ShowOrderId();

            // DRINK box: full selected drink name (e.g. "Creatine Monohydrate CreAMP" or "Biozyme Performance Whey • Rich Chocolate").
            string drinkTitle = drink.DisplayName;
            if (CurrentOrder.AddCreatine && drink.Category != DrinkCategories.Creatine && drink.Id != 6)
            {
                drinkTitle += " (+ Creatine)";
            }
            DrinkNameText.Text = drinkTitle;

            SubtitleText.Text = category switch
            {
                DrinkCategories.PreWorkout => "Freshly mixed for energy, focus and endurance.",
                DrinkCategories.Creatine => "Freshly mixed for strength and power.",
                _ => "Freshly blended for the perfect taste and nutrition."
            };

            // Step names
            bool normalWater = string.Equals(CurrentOrder.WaterType, "Normal Water", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(CurrentOrder.Base, "Normal Water", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(CurrentOrder.WaterType, "NormalWater", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(CurrentOrder.Base, "NormalWater", StringComparison.OrdinalIgnoreCase);

            _stepNames[0] = "Cup Ready";
            _stepNames[1] = milk
                ? (normalWater ? "Milk & Normal Water" : "Milk & Child Water")
                : (normalWater ? "Adding Normal Water" : "Adding Child Water");
            _stepNames[2] = category switch
            {
                DrinkCategories.PreWorkout => "Adding Pre-Workout",
                DrinkCategories.Creatine => "Adding Creatine",
                _ => "Adding Protein"
            };
            _stepNames[3] = "Blending";
            _stepNames[4] = "Ready to Collect";

            // Cup colour from the flavour (milk makes it lighter)
            Color liquid = LiquidColor(drink.Name, category);

            if (milk)
                liquid = Mix(liquid, Colors.White, 0.22);

            LiquidPath.Fill = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0.5, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 0.5, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Mix(liquid, Colors.White, 0.12), 0),
                    new GradientStop(liquid, 0.45),
                    new GradientStop(Mix(liquid, Colors.Black, 0.18), 1)
                }
            };

            // Light drinks (vanilla, unflavoured) get a dark logo so it stays readable.
            bool light = Brightness(liquid) > 0.62;
            IBrush logo = light ? CupInk : White;

            CupIconBody.Stroke = logo;
            CupShakeText.Foreground = logo;
            CupTagText.Foreground = logo;
        }

        // Order ID, or "-" when there is none (no machine ID, no internet, server error).
        private void ShowOrderId()
        {
            string id = CurrentOrder.OrderId?.Trim() ?? "";

            OrderIdText.Text = string.IsNullOrWhiteSpace(id) ? "-" : id;
        }

        private static Color LiquidColor(string name, string category)
        {
            string n = (name ?? "").ToLowerInvariant();

            if (n.Contains("vanilla")) return Color.Parse("#E6D4AC");
            if (n.Contains("coffee")) return Color.Parse("#6B4430");
            if (n.Contains("hazelnut")) return Color.Parse("#7B4B2E");
            if (n.Contains("chocolate")) return Color.Parse("#6A3A25");
            if (n.Contains("fruit")) return Color.Parse("#E0554A");
            if (n.Contains("unflavoured") || n.Contains("unflavored")) return Color.Parse("#E4EBF0");

            return category switch
            {
                DrinkCategories.PreWorkout => Color.Parse("#E0554A"),
                DrinkCategories.Creatine => Color.Parse("#E4EBF0"),
                _ => Color.Parse("#6A3A25")
            };
        }

        private static Color Mix(Color a, Color b, double t)
        {
            byte M(byte x, byte y) => (byte)Math.Round(x + (y - x) * t);
            return Color.FromRgb(M(a.R, b.R), M(a.G, b.G), M(a.B, b.B));
        }

        private static double Brightness(Color c) =>
            (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255.0;


        // ============================================================
        // PICTURES (logo + optional cup photo)
        // ============================================================

        private void LoadPictures()
        {
            _logoBitmap ??= LoadBitmap(LogoUri);
            LogoImage.Source = _logoBitmap;
            LogoImage.IsVisible = _logoBitmap != null;
            LogoText.IsVisible = _logoBitmap == null;

            _cupBitmap ??= LoadBitmap(CupPhotoUri);
            CupPhoto.Source = _cupBitmap;
            CupPhoto.IsVisible = _cupBitmap != null;
            DrawnCup.IsVisible = _cupBitmap == null;
        }

        private static Bitmap? LoadBitmap(string path)
        {
            try
            {
                using var stream = AssetLoader.Open(new Uri(path));
                return new Bitmap(stream);
            }
            catch
            {
                return null;
            }
        }


        // ============================================================
        // STEPS ROW
        //   done    : green ring + check mark
        //   current : green ring + green dot, label bold green
        //   waiting : grey ring, grey label
        // ============================================================

        private void BuildSteps(int current)
        {
            if (current == _currentStep)
                return;

            _currentStep = current;

            StepsGrid.Children.Clear();
            StepsGrid.ColumnDefinitions.Clear();
            StepsGrid.RowDefinitions.Clear();

            StepsGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));   // circles
            StepsGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));   // labels

            const double circle = 80;

            for (int i = 0; i < 5; i++)
            {
                StepsGrid.ColumnDefinitions.Add(new ColumnDefinition(circle, GridUnitType.Pixel));

                if (i < 4)
                    StepsGrid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
            }

            for (int i = 0; i < 5; i++)
            {
                bool done = i < current;
                bool now = i == current;
                int col = i * 2;

                // Circle
                Control inside = done
                    ? new TextBlock
                    {
                        Text = "✓",
                        FontSize = 42,
                        FontWeight = FontWeight.Bold,
                        Foreground = Green,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(0, -4, 0, 0)
                    }
                    : now
                        ? new Ellipse
                        {
                            Width = 40,
                            Height = 40,
                            Fill = Green,
                            HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Center
                        }
                        : new Panel();

                var ring = new Border
                {
                    Width = circle,
                    Height = circle,
                    CornerRadius = new CornerRadius(circle / 2),
                    Background = White,
                    BorderBrush = done || now ? GreenLine : GreyLine,
                    BorderThickness = new Thickness(5),
                    Child = inside
                };
                Grid.SetColumn(ring, col);
                Grid.SetRow(ring, 0);
                StepsGrid.Children.Add(ring);

                // Label (wider than the circle, centred under it)
                var label = new TextBlock
                {
                    Text = _stepNames[i],
                    FontSize = 25,
                    FontWeight = now ? FontWeight.Bold : FontWeight.Normal,
                    Foreground = now ? Green : done ? Ink : GreyText,
                    TextAlignment = TextAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    TextWrapping = TextWrapping.NoWrap,
                    Margin = new Thickness(-80, 18, -80, 0)
                };
                Grid.SetColumn(label, col);
                Grid.SetRow(label, 1);
                StepsGrid.Children.Add(label);

                // Line to the next step: green once this step is done
                if (i < 4)
                {
                    var line = new Border
                    {
                        Height = 4,
                        CornerRadius = new CornerRadius(2),
                        Background = done ? GreenLine : GreyLine,
                        VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(14, 0, 14, 0)
                    };
                    Grid.SetColumn(line, col + 1);
                    Grid.SetRow(line, 0);
                    StepsGrid.Children.Add(line);
                }
            }
        }


        // ============================================================
        // TIMER (driven by Raspberry Pi 5 /drinktime & bit events;
        // never jumps to the next page until B20 / post-busy B10 arrives)
        // ============================================================

        private void StartTimer()
        {
            _timer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(100)
            };

            _timer.Tick += Timer_Tick;
            _timer.Start();
        }

        private void Timer_Tick(object? sender, EventArgs e)
        {
            if (_finished)
                return;

            if (_hasDrinkTime)
            {
                double elapsed = (DateTime.Now - _prepStartTime).TotalSeconds;
                double total = Math.Max(1.0, _estimatedTotalSeconds);
                double remaining = Math.Max(0.0, total - elapsed);
                double ratio = elapsed / total;

                int step = ratio switch
                {
                    < 0.35 => 1,
                    < 0.70 => 2,
                    < 0.96 => 3,
                    _ => 4
                };

                BuildSteps(step);

                if (remaining > 0.0)
                {
                    UpdateSeconds(remaining);
                }
                else
                {
                    SecondsText.Text = "0 SEC";
                    RemainingText.Text = "FINISHING...";
                    FooterText.Text = "WAITING FOR MACHINE COMPLETION (B20)...";
                }
                return;
            }

            if (_fallbackStepMode)
            {
                double elapsed = (DateTime.Now - _fallbackStepStartTime).TotalSeconds;
                int step = Math.Min(4, 1 + (int)(elapsed / RescanIntervalSeconds));
                BuildSteps(step);
                SecondsText.Text = "WAIT...";
                RemainingText.Text = step < 4 ? "PREPARING" : "WAITING MACHINE";
                return;
            }

            BuildSteps(0);
            SecondsText.Text = "WAIT...";
            RemainingText.Text = _seenBusyBit ? "DISPENSING CUP" : "STARTING";
        }

        private void UpdateSeconds(double remaining)
        {
            int seconds = Math.Max(0, (int)Math.Ceiling(remaining));
            SecondsText.Text = $"{seconds} SEC";
            RemainingText.Text = "REMAINING";
        }


        // ============================================================
        // FINISH (called only when Raspberry Pi 5 signals completion bit)
        // ============================================================

        private void Finish()
        {
            if (_finished)
                return;

            _finished = true;

            _timer?.Stop();
            _timer = null;

            _hardwareCts?.Cancel();

            BuildSteps(5);      // all 5 steps ticked

            KickerText.Text = "ENJOY YOUR";
            SecondsText.Text = "READY";
            RemainingText.Text = "COLLECT YOUR SHAKE";
            FooterText.Text = "PLEASE COLLECT YOUR SHAKE";

            if (!_completionRaised)
            {
                _completionRaised = true;
                DrinkCompleted?.Invoke();
            }
        }


        // ============================================================
        // FAILURE (no stock / B3 error): no preparation, stop listeners
        // ============================================================

        private void ShowFailure(string reason)
        {
            if (_finished)
                return;

            _finished = true;

            _timer?.Stop();
            _timer = null;

            _hardwareCts?.Cancel();

            KickerText.Text = "SORRY, WE COULD NOT PREPARE YOUR";
            TimerBox.IsVisible = false;
            StepsGrid.IsVisible = false;

            FooterText.Foreground = ErrorBrush;
            FooterText.Text = $"{reason} PLEASE CONTACT STAFF.";

            Dispatcher.UIThread.Post(() =>
            {
                if (DrinkFailed != null)
                {
                    DrinkFailed.Invoke(reason);
                    return;
                }

                if (PreparationFailed != null)
                {
                    PreparationFailed.Invoke();
                    return;
                }

                // Nobody handles the failure: go on after a short wait so the kiosk is never stuck.
                _failTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(FailFallbackSeconds) };
                _failTimer.Tick += (_, _) =>
                {
                    _failTimer?.Stop();
                    _failTimer = null;

                    if (!_completionRaised)
                    {
                        _completionRaised = true;
                        DrinkCompleted?.Invoke();
                    }
                };
                _failTimer.Start();
            });
        }


        // ============================================================
        // RASPBERRY PI 5 CONTROLLER FLOW
        // Sends 16-bit packet, reads /drinktime & /getbits + 5s /status rescan.
        // Never leaves DrinkPage until B20/B21/post-busy B10 (or B3 fail).
        // ============================================================

        private async Task RunHardwareProcessAsync(DrinkData selectedDrink, CancellationToken ct)
        {
            try
            {
                int drinkId = CurrentOrder.DrinkId > 0 ? CurrentOrder.DrinkId : selectedDrink.Id;
                double scoopSize = CurrentOrder.ScoopSize > 0
                    ? CurrentOrder.ScoopSize
                    : MachineBits.ParseScoopSize(CurrentOrder.ScoopLabel, CurrentOrder.ScoopMultiplier);
                string baseType = CurrentOrder.Base;
                string waterType = CurrentOrder.WaterType;
                bool addCreatine = CurrentOrder.AddCreatine;
                bool addPreWorkout = CurrentOrder.AddPreWorkout;

                string packet16 = MachineBits.CreateBitsPacketString16(drinkId, baseType, waterType, addCreatine, addPreWorkout, scoopSize);
                string packet13 = MachineBits.CreateBitsPacketString13(drinkId, baseType, waterType, addCreatine, addPreWorkout, scoopSize);
                string scoopPacket = MachineBits.CreateScoopPacketString(scoopSize);
                Console.WriteLine($"[HARDWARE DISPENSE] Sending to Raspberry Pi 5: 16-Bit={packet16}, 13-Bit={packet13}, Scoop={scoopPacket}");

                // Send /sendbits:
                // - "RECEIVED": machine accepted the drink order -> monitor /drinktime & status bits.
                // - "INVALID": packet rejected -> show failure.
                // - "BUSY": wait 1s and retry up to 5 times in case previous step was ending, then monitor live cycle.
                // - null (offline/timeout): keep retrying every 5s until machine responds.
                string cleanSend = "";
                int sendAttempt = 0;
                int busyCount = 0;
                while (!ct.IsCancellationRequested && !_finished)
                {
                    sendAttempt++;
                    string? sendResult = await MachineBits.SendDrinkBitsAsync(
                        ControllerHttpClient,
                        drinkId,
                        scoopSize,
                        baseType,
                        waterType,
                        addCreatine,
                        addPreWorkout);

                    cleanSend = (sendResult ?? string.Empty).Trim();
                    Console.WriteLine($"[HARDWARE SEND ATTEMPT {sendAttempt}] Response='{sendResult ?? "(null)"}'");

                    if (string.Equals(cleanSend, "RECEIVED", StringComparison.OrdinalIgnoreCase))
                        break;

                    if (string.Equals(cleanSend, "INVALID", StringComparison.OrdinalIgnoreCase))
                    {
                        Dispatcher.UIThread.Post(() => ShowFailure("INVALID DRINK COMMAND REJECTED BY MACHINE."));
                        return;
                    }

                    if (string.Equals(cleanSend, "BUSY", StringComparison.OrdinalIgnoreCase))
                    {
                        busyCount++;
                        if (busyCount >= 5)
                            break;

                        await Task.Delay(MachineBits.StatusPollIntervalMilliseconds, ct);
                        continue;
                    }

                    Dispatcher.UIThread.Post(() =>
                    {
                        if (!_finished) FooterText.Text = "CONNECTING TO MACHINE — RESCANNING...";
                    });

                    int delayMs = sendAttempt <= 5
                        ? MachineBits.StatusPollIntervalMilliseconds
                        : MachineBits.RescanDelayMilliseconds;
                    await Task.Delay(delayMs, ct);
                }

                if (ct.IsCancellationRequested || _finished)
                    return;

                _seenBusyBit = true;

                // Listen to /drinktime (glass check + T<sec>) and /getbits + 1s /status polling in parallel
                Task drinkTimeTask = MonitorDrinkTimeAsync(ct);
                Task statusBitsTask = MonitorStatusBitsAsync(ct);

                await Task.WhenAll(drinkTimeTask, statusBitsTask);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                // Page cancelled or finished cleanly
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[HARDWARE ERROR] Raspberry Pi 5 loop error: {ex.Message}");
            }
        }

        private async Task MonitorDrinkTimeAsync(CancellationToken ct)
        {
            int attempts = 0;
            DateTime waitStart = DateTime.UtcNow;

            while (!ct.IsCancellationRequested && !_finished && !_hasDrinkTime)
            {
                attempts++;
                string? response = await MachineBits.GetDrinkTimeAsync(ct);
                Console.WriteLine($"[DRINKTIME] Attempt {attempts} -> {response ?? "(no response)"}");

                if (string.Equals(response, MachineBits.StatusGlassFailed, StringComparison.OrdinalIgnoreCase))
                {
                    Dispatcher.UIThread.Post(() => ShowFailure("GLASS DISPENSE FAILED OR MACHINE HOMING ERROR."));
                    return;
                }

                if (MachineBits.TryParsePrefixedSeconds(response, 'T', out int estSeconds))
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        if (_finished) return;
                        _hasDrinkTime = true;
                        _estimatedTotalSeconds = Math.Max(1, estSeconds);
                        _prepStartTime = DateTime.Now;
                        _fallbackStepMode = false;
                        FooterText.Text = $"PREPARING YOUR SHAKE ({estSeconds} SEC)";
                    });
                    return;
                }

                // B6 (glass result not ready yet), INVALID, or no response -> check again after 1 second
                await Task.Delay(MachineBits.StatusPollIntervalMilliseconds, ct);

                // After 5 seconds without T<sec>, begin advancing visual steps every 5s while still checking every second
                if (!_hasDrinkTime && !_fallbackStepMode &&
                    (DateTime.UtcNow - waitStart).TotalMilliseconds >= MachineBits.RescanDelayMilliseconds)
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        if (_finished || _hasDrinkTime || _fallbackStepMode) return;
                        _fallbackStepMode = true;
                        _fallbackStepStartTime = DateTime.Now;
                    });
                }
            }
        }

        private async Task MonitorStatusBitsAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested && !_finished)
            {
                string receivedBit = await MachineBits.WaitForBitWithRescanAsync(
                    isTargetBit: code =>
                        string.Equals(code, MachineBits.StatusPickupWait, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(code, MachineBits.StatusPickedUp, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(code, MachineBits.StatusGlassFailed, StringComparison.OrdinalIgnoreCase) ||
                        (string.Equals(code, MachineBits.StatusIdle, StringComparison.OrdinalIgnoreCase) && (_seenBusyBit || _hasDrinkTime)),
                    onBitObserved: code =>
                    {
                        Console.WriteLine($"[GETBITS / STATUS] Observed bit: {code}");
                        if (string.Equals(code, MachineBits.StatusBusy, StringComparison.OrdinalIgnoreCase))
                        {
                            _seenBusyBit = true;
                            Dispatcher.UIThread.Post(() =>
                            {
                                if (!_finished && !_hasDrinkTime)
                                {
                                    FooterText.Text = "MACHINE BUSY (B6) — PREPARING YOUR SHAKE";
                                }
                            });
                        }
                    },
                    drainImmediately: code =>
                        string.Equals(code, MachineBits.StatusIdle, StringComparison.OrdinalIgnoreCase) && !_seenBusyBit && !_hasDrinkTime,
                    cancellationToken: ct);

                if (ct.IsCancellationRequested || _finished || string.IsNullOrWhiteSpace(receivedBit))
                    return;

                Console.WriteLine($"[HARDWARE BIT RECEIVED] Candidate transition bit = {receivedBit}");

                if (string.Equals(receivedBit, MachineBits.StatusGlassFailed, StringComparison.OrdinalIgnoreCase))
                {
                    Dispatcher.UIThread.Post(() => ShowFailure("GLASS DISPENSE FAILED OR MACHINE HOMING ERROR."));
                    return;
                }

                // Guard against a stale startup/previous-order "B10" popped from /getbits while the
                // controller's live /status is still B6 (busy making the current drink).
                if (string.Equals(receivedBit, MachineBits.StatusIdle, StringComparison.OrdinalIgnoreCase))
                {
                    string? liveStatus = await MachineBits.GetStatusBitAsync(ct);
                    if (!string.Equals(liveStatus, MachineBits.StatusIdle, StringComparison.OrdinalIgnoreCase))
                    {
                        Console.WriteLine($"[HARDWARE BIT IGNORED] Stale queued B10 ignored because live /status is '{liveStatus ?? "(null)"}'.");
                        await Task.Delay(MachineBits.StatusPollIntervalMilliseconds, ct);
                        continue;
                    }

                    // If B10 truly is live without B20, verify /drinktime & /actualtime for kept B3 failure.
                    string? drinkTimeCheck = await MachineBits.GetDrinkTimeAsync(ct);
                    string? actualTimeCheck = await MachineBits.GetActualTimeAsync(ct);
                    if (string.Equals(drinkTimeCheck, MachineBits.StatusGlassFailed, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(actualTimeCheck, MachineBits.StatusGlassFailed, StringComparison.OrdinalIgnoreCase))
                    {
                        Dispatcher.UIThread.Post(() => ShowFailure("GLASS DISPENSE FAILED OR MACHINE HOMING ERROR."));
                        return;
                    }
                }

                if (string.Equals(receivedBit, MachineBits.StatusPickupWait, StringComparison.OrdinalIgnoreCase))
                {
                    string? actualTime = await MachineBits.GetActualTimeAsync(ct);
                    if (!string.IsNullOrWhiteSpace(actualTime))
                    {
                        Console.WriteLine($"[ACTUAL TIME] {actualTime}");
                    }
                }

                Dispatcher.UIThread.Post(Finish);
                return;
            }
        }


        // ============================================================
        // VENDIBITE API FLOW
        // PLACE ORDER FIRST, THEN UPDATE STOCK
        // ============================================================

        private async Task SendVendiBiteUpdatesAsync(
            DrinkData selectedDrink)
        {
            if (_apiRequestsStarted)
                return;

            _apiRequestsStarted = true;

            try
            {
                string machineId =
                    Drinks.MachineId?.Trim() ?? "";

                if (string.IsNullOrWhiteSpace(machineId))
                    return;

                // PLACE ORDER API
                await SendPlaceOrderAsync(
                    selectedDrink,
                    machineId);

                // STOCK API
                // Reads the latest locally saved stock values.
                await SendStockUpdateAsync(machineId);
            }
            catch
            {
                // API failures must not interrupt drink preparation.
            }
        }


        // ============================================================
        // PLACE ORDER API
        // ============================================================

        private async Task SendPlaceOrderAsync(
            DrinkData selectedDrink,
            string machineId)
        {
            try
            {
                // Same start as before, plus the scoop size and the creatine add-on.
                string orderDetails =
                    $"SHAKE LAB - {selectedDrink.Name} - Base: {CurrentOrder.Base}";

                if (!string.IsNullOrWhiteSpace(CurrentOrder.ScoopLabel))
                    orderDetails += $" - {CurrentOrder.ScoopLabel}";

                if (CurrentOrder.AddCreatine)
                    orderDetails += " - + Creatine";

                string amount =
                    CurrentOrder.Price?.Trim() ?? "";

                if (string.IsNullOrWhiteSpace(amount))
                    return;

                string requestUrl =
                    $"{VendiBiteApiUrl}?action=place_order" +
                    $"&machine_id={Uri.EscapeDataString(machineId)}" +
                    $"&order_details={Uri.EscapeDataString(orderDetails)}" +
                    $"&amount={Uri.EscapeDataString(amount)}";

                using HttpResponseMessage response =
                    await VendiBiteHttpClient.GetAsync(requestUrl);

                if (!response.IsSuccessStatusCode)
                    return;

                string responseBody =
                    await response.Content.ReadAsStringAsync();

                if (string.IsNullOrWhiteSpace(responseBody))
                    return;

                using JsonDocument document =
                    JsonDocument.Parse(responseBody);

                JsonElement root = document.RootElement;

                if (root.ValueKind != JsonValueKind.Object)
                    return;

                if (root.TryGetProperty(
                        "success",
                        out JsonElement successElement) &&
                    successElement.ValueKind == JsonValueKind.False)
                {
                    return;
                }

                if (!root.TryGetProperty(
                        "order_id",
                        out JsonElement orderIdElement))
                {
                    return;
                }

                string? apiOrderId =
                    orderIdElement.ValueKind switch
                    {
                        JsonValueKind.String =>
                            orderIdElement.GetString(),

                        JsonValueKind.Number =>
                            orderIdElement.GetRawText(),

                        _ => null
                    };

                if (string.IsNullOrWhiteSpace(apiOrderId) ||
                    apiOrderId.Trim() == "-")
                {
                    return;
                }

                CurrentOrder.SetOrderId(apiOrderId.Trim());

                await Dispatcher.UIThread.InvokeAsync(ShowOrderId);
            }
            catch
            {
                // Silent failure. Continue preparation.
            }
        }


        // ============================================================
        // UPDATE STOCK API
        // 9 NAME / QUANTITY PAIRS
        // DRINKS 1-8 + MILK
        // ============================================================

        private async Task SendStockUpdateAsync(string machineId)
        {
            try
            {
                DrinkData[] drinks = Drink.All;

                var stock = new
                {
                    name1 = drinks[0].Name,
                    quantity1 = Drinks.GetStock(1),

                    name2 = drinks[1].Name,
                    quantity2 = Drinks.GetStock(2),

                    name3 = drinks[2].Name,
                    quantity3 = Drinks.GetStock(3),

                    name4 = drinks[3].Name,
                    quantity4 = Drinks.GetStock(4),

                    name5 = drinks[4].Name,
                    quantity5 = Drinks.GetStock(5),

                    name6 = drinks[5].Name,
                    quantity6 = Drinks.GetStock(6),

                    name7 = drinks[6].Name,
                    quantity7 = Drinks.GetStock(7),

                    name8 = drinks[7].Name,
                    quantity8 = Drinks.GetStock(8),

                    // Ninth pair: Milk
                    name9 = "Milk",
                    quantity9 = Drinks.GetMilkStock()
                };

                string stockJson =
                    JsonSerializer.Serialize(new[] { stock });

                string requestUrl =
                    $"{VendiBiteApiUrl}?action=update_stock" +
                    $"&machine_unique_id={Uri.EscapeDataString(machineId)}" +
                    $"&stock_data={Uri.EscapeDataString(stockJson)}";

                using HttpResponseMessage response =
                    await VendiBiteHttpClient.GetAsync(requestUrl);

                _ = response.IsSuccessStatusCode;
            }
            catch
            {
                // Silent failure. Continue preparation.
            }
        }


        // ============================================================
        // CLEANUP
        // ============================================================

        protected override void OnDetachedFromVisualTree(
            VisualTreeAttachmentEventArgs e)
        {
            _timer?.Stop();
            _timer = null;

            _failTimer?.Stop();
            _failTimer = null;

            _hardwareCts?.Cancel();
            _hardwareCts?.Dispose();
            _hardwareCts = null;

            LogoImage.Source = null;
            _logoBitmap?.Dispose();
            _logoBitmap = null;

            CupPhoto.Source = null;
            _cupBitmap?.Dispose();
            _cupBitmap = null;

            base.OnDetachedFromVisualTree(e);
        }
    }
}
