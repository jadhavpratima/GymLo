using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using System;
using System.Globalization;
using System.Threading.Tasks;

namespace AvaloniaApplication2.Assets.Pages
{
    public partial class UpdateStockPage : UserControl
    {
        public event Action? BackRequested;

        private bool isSaving = false;
        private TextBox[] _stockBoxes = Array.Empty<TextBox>();
        private TextBlock[] _rowLabels = Array.Empty<TextBlock>();
        private readonly string[] _stockLabels = {
            "Canister 1_milk",
            "Canister 2 _Whey Protein_RichChocolate",
            "Canister 3 _Whey Protein _VanillaCream",
            "Canister 4 _Whey Protein_BlueTokaiCoffe",
            "Canister 5 _Whey Protein_ChocolateHazelnut",
            "Canister 6 _PreWorkout",
            "Canister 7 _Creatine",
            "Canister 8 _YeastProtein"
        };
        private int _activeStockIndex = 0;

        // Keypad drag and scale transforms
        private readonly TranslateTransform _keypadTranslate = new();
        private readonly ScaleTransform _keypadScale = new();

        // Keypad drag state
        private bool _isDragging = false;
        private Point _dragStartPointer;
        private double _dragStartX = 0;
        private double _dragStartY = 0;
        private DispatcherTimer? _holdTimer;
        private bool _holdUnlocked = false;

        public UpdateStockPage()
        {
            InitializeComponent();

            // Wire render transform group to KeypadBorder
            var transformGroup = new TransformGroup();
            transformGroup.Children.Add(_keypadScale);
            transformGroup.Children.Add(_keypadTranslate);
            KeypadBorder.RenderTransform = transformGroup;

            _stockBoxes = new[]
            {
                MilkStockBox,
                Drink1StockBox,
                Drink2StockBox,
                Drink3StockBox,
                Drink4StockBox,
                Drink5StockBox,
                Drink6StockBox,
                Drink7StockBox
            };

            _rowLabels = new[]
            {
                StockLabel0,
                StockLabel1,
                StockLabel2,
                StockLabel3,
                StockLabel4,
                StockLabel5,
                StockLabel6,
                StockLabel7
            };

            for (int i = 0; i < _stockBoxes.Length; i++)
            {
                int captured = i;
                _stockBoxes[i].AddHandler(InputElement.PointerPressedEvent, (_, _) => SelectActiveField(captured, true),
                    RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
                _stockBoxes[i].GotFocus += (_, _) => SelectActiveField(captured, true);
            }

            UpdateStockLabels();
            LoadStock();
            SelectActiveField(0, showKeypad: false);

            AttachedToVisualTree += (_, _) =>
            {
                UpdateStockLabels();
                if (ActiveFieldLabel != null)
                    ActiveFieldLabel.Text = _stockLabels[_activeStockIndex];
            };

            SaveStockButton.Click += async (_, _) =>
            {
                if (KeypadBorder != null) KeypadBorder.IsVisible = false;
                if (KeypadUnhideButton != null) KeypadUnhideButton.IsVisible = false;
                await SaveStockAsync();
            };

            BackButton.Click += (_, _) =>
            {
                if (KeypadBorder != null) KeypadBorder.IsVisible = false;
                if (KeypadUnhideButton != null) KeypadUnhideButton.IsVisible = false;
                BackRequested?.Invoke();
            };

            // Setup direct dragging via handle
            if (KeypadDragHandle != null)
            {
                KeypadDragHandle.PointerPressed += DragHandle_PointerPressed;
                KeypadDragHandle.PointerMoved += DragHandle_PointerMoved;
                KeypadDragHandle.PointerReleased += DragHandle_PointerReleased;
                KeypadDragHandle.PointerCaptureLost += DragHandle_PointerCaptureLost;
            }

            // Setup press-and-hold & drag anywhere on keypad frame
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

        #region Dragging & Resizing Handlers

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
            // Do not initiate hold-to-drag if user is tapping an interactive button or text box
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
                {
                    KeypadDragPromptText.Text = "DRAGGING (RELEASE TO PLACE)";
                }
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
                {
                    KeypadDragPromptText.Text = "HOLD & DRAG TO MOVE ANYWHERE";
                }
                e.Handled = true;
            }
        }

        private void KeypadBorder_PointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
        {
            _holdTimer?.Stop();
            _isDragging = false;
            _holdUnlocked = false;
            if (KeypadDragPromptText != null)
            {
                KeypadDragPromptText.Text = "HOLD & DRAG TO MOVE ANYWHERE";
            }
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
            {
                KeypadDragPromptText.Text = "HOLD & DRAG TO MOVE ANYWHERE";
            }
        }

        #endregion

        private void UpdateStockLabels()
        {
            _stockLabels[0] = "Canister 1_milk";
            if (_rowLabels.Length > 0 && _rowLabels[0] != null)
                _rowLabels[0].Text = _stockLabels[0];

            DrinkData[] drinks =
            {
                Drink.First, Drink.Second, Drink.Third, Drink.Fourth,
                Drink.Fifth, Drink.Sixth, Drink.Seventh
            };

            for (int i = 0; i < 7; i++)
            {
                int canisterIndex = i + 1; // 1..7 -> Canister 2..8
                DrinkData? d = drinks[i];
                string label;

                if (d == null)
                {
                    label = $"Canister {canisterIndex + 1}_Drink {i + 1}";
                }
                else
                {
                    string catTag = d.Category switch
                    {
                        DrinkCategories.Protein => "Whey Protein",
                        DrinkCategories.PreWorkout => "PreWorkout",
                        DrinkCategories.Creatine => "Creatine",
                        DrinkCategories.YeastProtein => "YeastProtein",
                        _ => d.Category
                    };

                    bool isUnflavouredCreatine = d.Category == DrinkCategories.Creatine &&
                        (string.Equals(d.Name, "Unflavoured", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(d.Name, "Unflavored", StringComparison.OrdinalIgnoreCase));

                    label = isUnflavouredCreatine || string.IsNullOrWhiteSpace(d.Name)
                        ? $"Canister {canisterIndex + 1} _{catTag}"
                        : $"Canister {canisterIndex + 1} _{catTag}_{d.Name}";
                }

                _stockLabels[canisterIndex] = label;
                if (canisterIndex < _rowLabels.Length && _rowLabels[canisterIndex] != null)
                {
                    _rowLabels[canisterIndex].Text = label;
                }
            }
        }

        private void SelectActiveField(int index, bool showKeypad = true)
        {
            _activeStockIndex = Math.Clamp(index, 0, _stockBoxes.Length - 1);
            if (ActiveFieldLabel != null)
            {
                ActiveFieldLabel.Text = _stockLabels[_activeStockIndex];
            }
            if (showKeypad && KeypadBorder != null)
            {
                KeypadBorder.IsVisible = true;
                if (KeypadUnhideButton != null) KeypadUnhideButton.IsVisible = false;
            }
            _stockBoxes[_activeStockIndex].Focus();
            _stockBoxes[_activeStockIndex].BringIntoView();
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

            TextBox active = _stockBoxes[_activeStockIndex];
            string current = active.Text ?? "";
            if (current == "0") current = "";

            if (current.Length < 6)
            {
                active.Text = current + digit;
                StatusText.Text = "";
            }
        }

        private void KeypadBackspace_Click(object? sender, RoutedEventArgs e)
        {
            TextBox active = _stockBoxes[_activeStockIndex];
            string current = active.Text ?? "";
            if (current.Length > 0)
            {
                active.Text = current.Substring(0, current.Length - 1);
                if (string.IsNullOrEmpty(active.Text))
                {
                    active.Text = "0";
                }
                StatusText.Text = "";
            }
        }

        private void KeypadClear_Click(object? sender, RoutedEventArgs e)
        {
            _stockBoxes[_activeStockIndex].Text = "0";
            StatusText.Text = "";
        }

        private void QuickAdd_Click(object? sender, RoutedEventArgs e)
        {
            if (sender is not Button btn) return;
            string tag = (btn.Tag as string) ?? (btn.Content?.ToString() ?? "0");
            if (!int.TryParse(tag, out int delta)) return;

            TextBox active = _stockBoxes[_activeStockIndex];
            int current = int.TryParse(active.Text, out int v) ? v : 0;
            current = Math.Max(0, current + delta);
            active.Text = current.ToString();
            StatusText.Text = "";
        }

        private void QuickZero_Click(object? sender, RoutedEventArgs e)
        {
            _stockBoxes[_activeStockIndex].Text = "0";
            StatusText.Text = "";
        }

        private void PrevField_Click(object? sender, RoutedEventArgs e)
        {
            int prev = _activeStockIndex - 1;
            if (prev < 0) prev = _stockBoxes.Length - 1;
            SelectActiveField(prev);
        }

        private void NextField_Click(object? sender, RoutedEventArgs e)
        {
            int next = (_activeStockIndex + 1) % _stockBoxes.Length;
            SelectActiveField(next);
        }

        private void LoadStock()
        {
            MilkStockBox.Text = Drinks.GetMilkStock().ToString();

            Drink1StockBox.Text = Drinks.GetStock(1).ToString();
            Drink2StockBox.Text = Drinks.GetStock(2).ToString();
            Drink3StockBox.Text = Drinks.GetStock(3).ToString();
            Drink4StockBox.Text = Drinks.GetStock(4).ToString();
            Drink5StockBox.Text = Drinks.GetStock(5).ToString();
            Drink6StockBox.Text = Drinks.GetStock(6).ToString();
            Drink7StockBox.Text = Drinks.GetStock(7).ToString();
            if (Drink8StockBox != null)
                Drink8StockBox.Text = Drinks.GetStock(8).ToString();
        }

        private async Task SaveStockAsync()
        {
            // Prevent multiple clicks while saving
            if (isSaving)
                return;

            if (!int.TryParse(MilkStockBox.Text, out int milkStock) || milkStock < 0 ||
                !int.TryParse(Drink1StockBox.Text, out int stock1) || stock1 < 0 ||
                !int.TryParse(Drink2StockBox.Text, out int stock2) || stock2 < 0 ||
                !int.TryParse(Drink3StockBox.Text, out int stock3) || stock3 < 0 ||
                !int.TryParse(Drink4StockBox.Text, out int stock4) || stock4 < 0 ||
                !int.TryParse(Drink5StockBox.Text, out int stock5) || stock5 < 0 ||
                !int.TryParse(Drink6StockBox.Text, out int stock6) || stock6 < 0 ||
                !int.TryParse(Drink7StockBox.Text, out int stock7) || stock7 < 0)
            {
                StatusText.Text = "ENTER VALID STOCK (0 OR MORE)";
                return;
            }

            int stock8 = 0;
            if (Drink8StockBox != null)
                int.TryParse(Drink8StockBox.Text, out stock8);

            isSaving = true;
            SaveStockButton.IsEnabled = false;

            try
            {
                // Save milk stock
                if (!Drinks.SetMilkStock(milkStock))
                {
                    StatusText.Text = "MILK STOCK SAVE FAILED";
                    return;
                }

                // Save drink stocks (Canisters 2-8)
                bool saved =
                    Drinks.SetStock(1, stock1) &&
                    Drinks.SetStock(2, stock2) &&
                    Drinks.SetStock(3, stock3) &&
                    Drinks.SetStock(4, stock4) &&
                    Drinks.SetStock(5, stock5) &&
                    Drinks.SetStock(6, stock6) &&
                    Drinks.SetStock(7, stock7) &&
                    Drinks.SetStock(8, stock8);

                if (!saved)
                {
                    StatusText.Text = "SAVE FAILED - PLEASE TRY AGAIN";
                    return;
                }

                // Show success message before leaving
                StatusText.Text = "STOCK SAVED SUCCESSFULLY";

                // Keep the message visible for 1.5 seconds
                await Task.Delay(1500);

                // Return to Admin Page
                BackRequested?.Invoke();
            }
            finally
            {
                isSaving = false;
                SaveStockButton.IsEnabled = true;
            }
        }
    }
}
