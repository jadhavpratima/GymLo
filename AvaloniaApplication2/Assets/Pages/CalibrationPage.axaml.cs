using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using AvaloniaApplication2.Services;
using System;
using System.Globalization;
using System.Threading.Tasks;

namespace AvaloniaApplication2.Assets.Pages;

public partial class CalibrationPage : UserControl
{
    public event Action? BackRequested;

    private readonly CalibrationService _calibrationService = new CalibrationService();
    private readonly TextBox[] _timingBoxes = new TextBox[16];
    private readonly TextBlock[] _menuLabels = new TextBlock[8];
    private readonly TextBlock[] _menuSubLabels = new TextBlock[8];
    private readonly string[] _canisterShortNames = new string[8];

    private int _activeIndex = 0;
    private bool _editingIp = false;

    // Keypad drag & scale transforms
    private readonly TranslateTransform _keypadTranslate = new();
    private readonly ScaleTransform _keypadScale = new();
    private bool _isDragging = false;
    private Point _dragStartPointer;
    private double _dragStartX = 0;
    private double _dragStartY = 0;
    private DispatcherTimer? _holdTimer;
    private bool _holdUnlocked = false;

    private static readonly IBrush GreenAccentBrush = new SolidColorBrush(Color.Parse("#A3FF00"));
    private static readonly IBrush DarkGreenBrush = new SolidColorBrush(Color.Parse("#A3FF00"));
    private static readonly IBrush WaterBlueBrush = new SolidColorBrush(Color.Parse("#2A8FD4"));
    private static readonly IBrush PowderBorderDefault = new SolidColorBrush(Color.Parse("#35442A"));
    private static readonly IBrush WaterBorderDefault = new SolidColorBrush(Color.Parse("#BDD8EA"));
    private static readonly IBrush ActiveBgBrush = new SolidColorBrush(Color.Parse("#1B2815"));
    private static readonly IBrush PowderBgDefault = new SolidColorBrush(Color.Parse("#111711"));
    private static readonly IBrush WaterBgDefault = new SolidColorBrush(Color.Parse("#11191D"));
    private static readonly IBrush AmberBrush = new SolidColorBrush(Color.Parse("#C98A00"));
    private static readonly IBrush RedBrush = new SolidColorBrush(Color.Parse("#C62828"));

    public CalibrationPage()
    {
        InitializeComponent();

        var transformGroup = new TransformGroup();
        transformGroup.Children.Add(_keypadScale);
        transformGroup.Children.Add(_keypadTranslate);
        KeypadBorder.RenderTransform = transformGroup;

        BindControls();
        SetupFieldListeners();
        SetupKeypadDragListeners();

        AttachedToVisualTree += CalibrationPage_AttachedToVisualTree;
    }

    private void BindControls()
    {
        for (int i = 1; i <= 8; i++)
        {
            _timingBoxes[i - 1] = this.FindControl<TextBox>($"PowderBox_{i}")!;
            _timingBoxes[i + 7] = this.FindControl<TextBox>($"WaterBox_{i}")!;
            _menuLabels[i - 1] = this.FindControl<TextBlock>($"Menu{i}Label")!;
            _menuSubLabels[i - 1] = this.FindControl<TextBlock>($"Menu{i}SubLabel")!;
        }
    }

    private void SetupFieldListeners()
    {
        for (int i = 0; i < 16; i++)
        {
            int index = i;
            TextBox? box = _timingBoxes[i];
            if (box == null) continue;

            box.AddHandler(InputElement.PointerPressedEvent, (_, _) => SelectActiveField(index, true),
                RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
            box.GotFocus += (_, _) => SelectActiveField(index, true);
        }

        if (ControllerIpBox != null)
        {
            ControllerIpBox.Text = Drinks.ControllerIp;
            ControllerIpBox.AddHandler(InputElement.PointerPressedEvent, (_, _) => SelectIpField(true),
                RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
            ControllerIpBox.GotFocus += (_, _) => SelectIpField(true);
        }
    }

    private void SetupKeypadDragListeners()
    {
        if (KeypadDragHandle != null)
        {
            KeypadDragHandle.PointerPressed += DragHandle_PointerPressed;
            KeypadDragHandle.PointerMoved += DragHandle_PointerMoved;
            KeypadDragHandle.PointerReleased += DragHandle_PointerReleased;
            KeypadDragHandle.PointerCaptureLost += DragHandle_PointerCaptureLost;
        }

        if (KeypadBorder != null)
        {
            KeypadBorder.AddHandler(InputElement.PointerPressedEvent, KeypadBorder_PointerPressed,
                RoutingStrategies.Tunnel | RoutingStrategies.Bubble);
            KeypadBorder.AddHandler(InputElement.PointerMovedEvent, KeypadBorder_PointerMoved,
                RoutingStrategies.Tunnel | RoutingStrategies.Bubble);
            KeypadBorder.AddHandler(InputElement.PointerReleasedEvent, KeypadBorder_PointerReleased,
                RoutingStrategies.Tunnel | RoutingStrategies.Bubble);
            KeypadBorder.AddHandler(InputElement.PointerCaptureLostEvent, KeypadBorder_PointerCaptureLost,
                RoutingStrategies.Tunnel | RoutingStrategies.Bubble);
        }
    }

    private async void CalibrationPage_AttachedToVisualTree(object? sender, Avalonia.VisualTreeAttachmentEventArgs e)
    {
        if (ControllerIpBox != null)
            ControllerIpBox.Text = Drinks.ControllerIp;

        UpdateCanisterLabels();
        LoadLocalTimings();
        SelectActiveField(0, showKeypad: false);
        HideKeypad();

        await RefreshControllerDataAsync(loadTimingsFromController: true);
    }

    private async void RefreshStatus_Click(object? sender, RoutedEventArgs e)
    {
        string ip = ControllerIpBox?.Text?.Trim() ?? "";
        if (!string.IsNullOrWhiteSpace(ip))
        {
            Drinks.SetControllerIp(ip);
        }

        // Refresh machine status only so unsaved edits in the boxes are not wiped out.
        await RefreshControllerDataAsync(loadTimingsFromController: false);
    }

    private void UpdateCanisterLabels()
    {
        // Canister 1 = Milk; Canisters 2..8 = Drinks 1..7
        _canisterShortNames[0] = "C1 • Milk";
        if (_menuLabels[0] != null) _menuLabels[0].Text = "Milk (Canister 1)";
        if (_menuSubLabels[0] != null) _menuSubLabels[0].Text = "Milk Base • Canister 1";

        DrinkData[] drinks =
        {
            Drink.First, Drink.Second, Drink.Third, Drink.Fourth,
            Drink.Fifth, Drink.Sixth, Drink.Seventh
        };

        for (int i = 0; i < 7; i++)
        {
            int canisterIdx = i + 1; // 1..7 -> Canister 2..8
            DrinkData? d = drinks[i];
            string category = d?.Category ?? $"Drink {i + 1}";
            bool isDefaultCreatine = d != null && d.Category == DrinkCategories.Creatine &&
                (string.Equals(d.Name, "Unflavoured", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(d.Name, "Unflavored", StringComparison.OrdinalIgnoreCase));
            string name = d == null || string.IsNullOrWhiteSpace(d.Name)
                ? $"Drink {i + 1}"
                : (isDefaultCreatine ? d.Product.Name : d.Name);

            _canisterShortNames[canisterIdx] = $"C{canisterIdx + 1} • {name}";
            if (_menuLabels[canisterIdx] != null)
                _menuLabels[canisterIdx].Text = name;
            if (_menuSubLabels[canisterIdx] != null)
                _menuSubLabels[canisterIdx].Text = $"{category} • Drink {i + 1} (Canister {canisterIdx + 1})";
        }
    }

    private void LoadLocalTimings()
    {
        double[] local = Drinks.GetSavedCalibration();
        PopulateTimingBoxes(local);
    }

    private void PopulateTimingBoxes(double[] timings)
    {
        if (timings == null || timings.Length != 16) return;

        Dispatcher.UIThread.Post(() =>
        {
            for (int i = 0; i < 16; i++)
            {
                if (_timingBoxes[i] != null)
                {
                    _timingBoxes[i].Text = timings[i].ToString("0.##", CultureInfo.InvariantCulture);
                }
            }
        });
    }

    private void SelectIpField(bool showKeypad = true)
    {
        _editingIp = true;
        if (showKeypad) ShowKeypad();

        Dispatcher.UIThread.Post(() =>
        {
            ClearTimingHighlights();
            if (ActiveFieldLabel != null)
            {
                ActiveFieldLabel.Text = "RASPBERRY PI 5 IP ADDRESS";
            }
        });
    }

    private void SelectActiveField(int index, bool showKeypad = true)
    {
        if (index < 0 || index >= 16) return;
        _editingIp = false;
        _activeIndex = index;

        if (showKeypad) ShowKeypad();

        Dispatcher.UIThread.Post(() =>
        {
            for (int i = 0; i < 16; i++)
            {
                TextBox? box = _timingBoxes[i];
                if (box == null) continue;

                bool isWater = i >= 8;
                if (i == _activeIndex)
                {
                    box.BorderBrush = isWater ? WaterBlueBrush : GreenAccentBrush;
                    box.Background = ActiveBgBrush;
                }
                else
                {
                    box.BorderBrush = isWater ? WaterBorderDefault : PowderBorderDefault;
                    box.Background = isWater ? WaterBgDefault : PowderBgDefault;
                }
            }

            string type = _activeIndex < 8 ? "POWDER (SEC)" : "WATER (SEC)";
            int canister = _activeIndex < 8 ? _activeIndex : (_activeIndex - 8);
            string canisterTitle = _canisterShortNames[canister] ?? $"C{canister + 1}";
            if (ActiveFieldLabel != null)
            {
                ActiveFieldLabel.Text = $"{canisterTitle} - {type}";
            }
        });
    }

    private void ClearTimingHighlights()
    {
        for (int i = 0; i < 16; i++)
        {
            TextBox? box = _timingBoxes[i];
            if (box == null) continue;
            bool isWater = i >= 8;
            box.BorderBrush = isWater ? WaterBorderDefault : PowderBorderDefault;
            box.Background = isWater ? WaterBgDefault : PowderBgDefault;
        }
    }

    private void ShowKeypad()
    {
        if (KeypadBorder != null) KeypadBorder.IsVisible = true;
        if (KeypadUnhideButton != null) KeypadUnhideButton.IsVisible = false;
    }

    private void HideKeypad()
    {
        if (KeypadBorder != null) KeypadBorder.IsVisible = false;
        if (KeypadUnhideButton != null) KeypadUnhideButton.IsVisible = true;
    }

    private void KeypadHide_Click(object? sender, RoutedEventArgs e) => HideKeypad();
    private void KeypadUnhide_Click(object? sender, RoutedEventArgs e) => ShowKeypad();

    private async Task RefreshControllerDataAsync(bool loadTimingsFromController)
    {
        SetLoadingState(true);

        try
        {
            Task<(bool Success, string Status, string Error)> statusTask = _calibrationService.GetMachineStatusAsync();
            Task<CalibrationResult>? calibTask = loadTimingsFromController
                ? _calibrationService.GetCalibrationAsync()
                : null;

            if (calibTask != null)
                await Task.WhenAll(statusTask, calibTask);
            else
                await statusTask;

            var (statusOk, status, _) = await statusTask;
            UpdateStatusBadge(statusOk, status);

            if (calibTask != null)
            {
                CalibrationResult calibResult = await calibTask;
                if (calibResult.Success && calibResult.Timings != null)
                {
                    PopulateTimingBoxes(calibResult.Timings);
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[CalibrationPage] RefreshControllerDataAsync error: {ex.Message}");
            UpdateStatusBadge(false, "OFFLINE");
        }
        finally
        {
            SetLoadingState(false);
        }
    }

    private void UpdateStatusBadge(bool ok, string status)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (MachineStatusDot == null || MachineStatusText == null || MachineStatusBadge == null)
                return;

            if (!ok || string.IsNullOrWhiteSpace(status))
            {
                MachineStatusDot.Background = RedBrush;
                MachineStatusText.Text = "OFFLINE";
                MachineStatusText.Foreground = RedBrush;
                MachineStatusBadge.BorderBrush = RedBrush;
                return;
            }

            string cleanStatus = status.ToUpperInvariant();
            if (cleanStatus == MachineBits.StatusIdle || cleanStatus == "B10")
            {
                MachineStatusDot.Background = GreenAccentBrush;
                MachineStatusText.Text = "B10 (IDLE)";
                MachineStatusText.Foreground = DarkGreenBrush;
                MachineStatusBadge.BorderBrush = GreenAccentBrush;
            }
            else if (cleanStatus == MachineBits.StatusBusy || cleanStatus == "B6")
            {
                MachineStatusDot.Background = AmberBrush;
                MachineStatusText.Text = "B6 (BUSY)";
                MachineStatusText.Foreground = AmberBrush;
                MachineStatusBadge.BorderBrush = AmberBrush;
            }
            else
            {
                MachineStatusDot.Background = AmberBrush;
                MachineStatusText.Text = cleanStatus;
                MachineStatusText.Foreground = AmberBrush;
                MachineStatusBadge.BorderBrush = AmberBrush;
            }
        });
    }

    private void SetLoadingState(bool isLoading)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (LoadingProgressBar != null) LoadingProgressBar.IsVisible = isLoading;
            if (SaveCalibrationButton != null) SaveCalibrationButton.IsEnabled = !isLoading;
        });
    }

    private void ShowMessage(string message, IBrush color)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (StatusMessageText != null)
            {
                StatusMessageText.Text = message;
                StatusMessageText.Foreground = color;
            }
        });
    }

    // ============================================================
    // SAVE CALIBRATION
    // ============================================================

    private async void SaveCalibrationButton_Click(object? sender, RoutedEventArgs e)
    {
        HideKeypad();

        double[] timings = new double[16];
        for (int i = 0; i < 16; i++)
        {
            string text = _timingBoxes[i]?.Text?.Trim() ?? "";
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) || value <= 0)
            {
                SelectActiveField(i);
                ShowMessage("ENTER VALID POSITIVE TIMINGS FOR ALL CANISTERS", RedBrush);
                return;
            }
            timings[i] = value;
        }

        string ip = ControllerIpBox?.Text?.Trim() ?? "";
        if (!string.IsNullOrWhiteSpace(ip))
        {
            Drinks.SetControllerIp(ip);
        }

        bool localSaved = Drinks.SetSavedCalibration(timings);
        if (!localSaved)
        {
            ShowMessage("FAILED TO SAVE CALIBRATION TO DRINKS.JSON", RedBrush);
            return;
        }

        SetLoadingState(true);
        ShowMessage("SAVING & SENDING TO CONTROLLER...", DarkGreenBrush);

        bool appliedOnController = false;
        try
        {
            CalibrationResult result = await _calibrationService.SaveCalibrationAsync(timings);
            bool online = !string.IsNullOrWhiteSpace(result.MachineStatus) && result.MachineStatus != "OFFLINE";
            UpdateStatusBadge(online, result.MachineStatus ?? "");

            if (result.Success)
            {
                appliedOnController = true;
                ShowMessage("CALIBRATION SAVED & APPLIED TO RASPBERRY PI 5", DarkGreenBrush);
            }
            else if (result.MachineStatus == "OFFLINE")
            {
                ShowMessage("SAVED LOCALLY (RASPBERRY PI 5 OFFLINE)", AmberBrush);
            }
            else
            {
                ShowMessage($"SAVED LOCALLY — {result.Message.ToUpperInvariant()}", AmberBrush);
            }
        }
        catch (Exception ex)
        {
            ShowMessage($"SAVED LOCALLY — CONTROLLER ERROR: {ex.Message.ToUpperInvariant()}", AmberBrush);
        }
        finally
        {
            SetLoadingState(false);
        }

        if (appliedOnController)
        {
            await Task.Delay(900);
            BackRequested?.Invoke();
        }
    }

    private void BackButton_Click(object? sender, RoutedEventArgs e)
    {
        HideKeypad();
        BackRequested?.Invoke();
    }

    // ============================================================
    // KEYPAD DRAG & RESIZE
    // ============================================================

    private void DragHandle_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control control)
        {
            _isDragging = true;
            _dragStartPointer = e.GetPosition(this);
            _dragStartX = _keypadTranslate.X;
            _dragStartY = _keypadTranslate.Y;
            e.Pointer.Capture(control);
            e.Handled = true;
        }
    }

    private void DragHandle_PointerMoved(object? sender, PointerEventArgs e)
    {
        if (_isDragging)
        {
            Point current = e.GetPosition(this);
            Vector delta = current - _dragStartPointer;
            _keypadTranslate.X = _dragStartX + delta.X;
            _keypadTranslate.Y = _dragStartY + delta.Y;
            e.Handled = true;
        }
    }

    private void DragHandle_PointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_isDragging)
        {
            _isDragging = false;
            e.Pointer.Capture(null);
            e.Handled = true;
        }
    }

    private void DragHandle_PointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        _isDragging = false;
    }

    private void KeypadBorder_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Source is Button || e.Source is TextBox) return;

        _dragStartPointer = e.GetPosition(this);
        _dragStartX = _keypadTranslate.X;
        _dragStartY = _keypadTranslate.Y;

        _holdUnlocked = false;
        _holdTimer?.Stop();
        _holdTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(1000)
        };
        _holdTimer.Tick += (_, _) =>
        {
            _holdTimer.Stop();
            _holdUnlocked = true;
            _isDragging = true;
            if (KeypadDragPromptText != null)
                KeypadDragPromptText.Text = "DRAGGING (RELEASE TO PLACE)";
            e.Pointer.Capture(KeypadBorder);
        };
        _holdTimer.Start();
    }

    private void KeypadBorder_PointerMoved(object? sender, PointerEventArgs e)
    {
        if (_isDragging && _holdUnlocked)
        {
            Point current = e.GetPosition(this);
            Vector delta = current - _dragStartPointer;
            _keypadTranslate.X = _dragStartX + delta.X;
            _keypadTranslate.Y = _dragStartY + delta.Y;
            e.Handled = true;
        }
        else if (_holdTimer != null && _holdTimer.IsEnabled)
        {
            Point current = e.GetPosition(this);
            if (Math.Abs(current.X - _dragStartPointer.X) > 20 || Math.Abs(current.Y - _dragStartPointer.Y) > 20)
            {
                _holdTimer.Stop();
            }
        }
    }

    private void KeypadBorder_PointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        _holdTimer?.Stop();
        if (_isDragging && _holdUnlocked)
        {
            _isDragging = false;
            _holdUnlocked = false;
            e.Pointer.Capture(null);
            if (KeypadDragPromptText != null)
                KeypadDragPromptText.Text = "HOLD & DRAG TO MOVE ANYWHERE";
            e.Handled = true;
        }
    }

    private void KeypadBorder_PointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        _holdTimer?.Stop();
        _isDragging = false;
        _holdUnlocked = false;
        if (KeypadDragPromptText != null)
            KeypadDragPromptText.Text = "HOLD & DRAG TO MOVE ANYWHERE";
    }

    private void KeypadScale_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button btn) return;
        string tag = (btn.Tag as string) ?? "1.0";
        if (double.TryParse(tag, NumberStyles.Float, CultureInfo.InvariantCulture, out double scale))
        {
            _keypadScale.ScaleX = scale;
            _keypadScale.ScaleY = scale;
        }
    }

    private void KeypadResetPosition_Click(object? sender, RoutedEventArgs e)
    {
        _keypadScale.ScaleX = 1.0;
        _keypadScale.ScaleY = 1.0;
        _keypadTranslate.X = 0;
        _keypadTranslate.Y = 0;
        if (KeypadDragPromptText != null)
            KeypadDragPromptText.Text = "HOLD & DRAG TO MOVE ANYWHERE";
    }

    // ============================================================
    // KEYPAD INPUT HANDLERS (TIMINGS & CONTROLLER IP)
    // ============================================================

    private TextBox? ActiveBox => _editingIp ? ControllerIpBox : _timingBoxes[_activeIndex];

    private void KeypadDigit_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button btn) return;
        string digit = (btn.Tag as string) ?? (btn.Content?.ToString() ?? "");
        if (string.IsNullOrEmpty(digit)) return;

        TextBox? active = ActiveBox;
        if (active == null) return;

        string current = active.Text ?? "";
        if (!_editingIp && current == "0") current = "";

        int maxLen = _editingIp ? 15 : 6;
        if (current.Length < maxLen)
        {
            active.Text = current + digit;
        }
    }

    private void KeypadDot_Click(object? sender, RoutedEventArgs e)
    {
        TextBox? active = ActiveBox;
        if (active == null) return;

        string current = active.Text ?? "";
        if (_editingIp)
        {
            if (current.Length < 15 && !current.EndsWith('.'))
                active.Text = current + ".";
            return;
        }

        if (string.IsNullOrEmpty(current))
            active.Text = "0.";
        else if (!current.Contains('.'))
            active.Text = current + ".";
    }

    private void KeypadBackspace_Click(object? sender, RoutedEventArgs e)
    {
        TextBox? active = ActiveBox;
        if (active == null) return;

        string current = active.Text ?? "";
        if (current.Length > 0)
        {
            active.Text = current.Substring(0, current.Length - 1);
        }
    }

    private void KeypadClear_Click(object? sender, RoutedEventArgs e)
    {
        TextBox? active = ActiveBox;
        if (active != null)
        {
            active.Text = "";
        }
    }

    private void KeypadAddHalf_Click(object? sender, RoutedEventArgs e)
    {
        if (!_editingIp) AdjustActiveValue(0.5);
    }

    private void KeypadAddOne_Click(object? sender, RoutedEventArgs e)
    {
        if (!_editingIp) AdjustActiveValue(1.0);
    }

    private void AdjustActiveValue(double delta)
    {
        TextBox? active = _timingBoxes[_activeIndex];
        if (active == null) return;

        if (!double.TryParse(active.Text?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double val))
        {
            val = _activeIndex < 8 ? 9.0 : 17.0;
        }

        val = Math.Max(0.1, Math.Round(val + delta, 2));
        active.Text = val.ToString("0.##", CultureInfo.InvariantCulture);
    }

    private void KeypadResetDefault_Click(object? sender, RoutedEventArgs e)
    {
        if (_editingIp)
        {
            if (ControllerIpBox != null) ControllerIpBox.Text = "127.0.0.1";
            return;
        }

        TextBox? active = _timingBoxes[_activeIndex];
        if (active == null) return;

        double def = _activeIndex < 8 ? 9.0 : 17.0;
        active.Text = def.ToString("0.##", CultureInfo.InvariantCulture);
    }

    private void PrevField_Click(object? sender, RoutedEventArgs e)
    {
        if (_editingIp)
        {
            SelectActiveField(15);
            return;
        }
        int prev = _activeIndex - 1;
        if (prev < 0) prev = 15;
        SelectActiveField(prev);
    }

    private void NextField_Click(object? sender, RoutedEventArgs e)
    {
        if (_editingIp)
        {
            SelectActiveField(0);
            return;
        }
        int next = (_activeIndex + 1) % 16;
        SelectActiveField(next);
    }
}
