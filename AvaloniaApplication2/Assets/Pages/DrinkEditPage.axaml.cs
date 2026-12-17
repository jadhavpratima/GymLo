using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AvaloniaApplication2.Assets.Pages;

// Drink edit page (admin): category, flavour name, price, ingredients, drink ON/OFF.
// Milk and stock are NOT here. Image and nutrition open their own pages (MainWindow opens them).
// Saving goes through Drinks.SaveDetails, which never touches nutrition, stock or milk.
public partial class DrinkEditPage : UserControl
{
    // Same four events as before, so MainWindow needs no change.
    public event Action? SaveRequested;
    public event Action? CancelRequested;

    public event Action<int>? EditImageRequested;
    public event Action<int>? EditNutritionRequested;

    private int _drinkId;
    private bool _drinkEnabled;
    private bool _nutritionEnabled;     // button hidden, value still loaded and saved
    private string _category = DrinkCategories.Protein;
    private string _loadedCategory = DrinkCategories.Protein;
    private bool _loaded;
    private bool _unused;               // drink 8: always OFF

    private readonly Button[] _categoryButtons;

    // On-screen touch keypad fields
    private readonly TextBox[] _boxes;
    private readonly string[] _boxLabels = { "FLAVOUR NAME", "PRICE (₹)", "INGREDIENTS" };
    private int _activeBoxIndex = 0;
    private bool _isNumericMode = false;
    private bool _isCaps = true;
    private bool _isSelectingField = false;
    private readonly Button[] _letterButtons;

    // Selected controls use lime with dark text; inactive controls use the dark surface.
    private static readonly IBrush InkBrush = Brush.Parse("#080A08");
    private static readonly IBrush WhiteBrush = Brush.Parse("#F2F5EF");
    private static readonly IBrush LimeBrush = Brush.Parse("#A3FF00");
    private static readonly IBrush SoftWhiteBrush = Brush.Parse("#111711");
    private static readonly IBrush LineBrush = Brush.Parse("#35442A");
    private static readonly IBrush GreyBrush = Brush.Parse("#B8C2B0");
    private static readonly IBrush OkBrush = Brush.Parse("#A3FF00");
    private static readonly IBrush ErrorBrush = Brush.Parse("#B3261E");

    public DrinkEditPage()
    {
        InitializeComponent();

        _categoryButtons = new[]
        {
            CategoryProteinButton,
            CategoryPreWorkoutButton,
            CategoryCreatineButton,
            CategoryYeastButton
        };

        foreach (Button button in _categoryButtons)
            button.Click += CategoryButton_Click;

        DrinkEnabledButton.Click += DrinkEnabledButton_Click;
        NutritionEnabledButton.Click += NutritionEnabledButton_Click;

        EditImageButton.Click += EditImageButton_Click;
        EditNutritionButton.Click += EditNutritionButton_Click;

        SaveButton.Click += SaveButton_Click;
        CancelButton.Click += CancelButton_Click;

        // Live price preview while typing.
        PriceTextBox.TextChanged += (_, _) => UpdatePricePreview();

        // Initialize text boxes for on-screen touch keypad
        _boxes = new[] { NameTextBox, PriceTextBox, IngredientsTextBox };

        _letterButtons = new[]
        {
            KeyQ, KeyW, KeyE, KeyR, KeyT, KeyY, KeyU, KeyI, KeyO, KeyP,
            KeyA, KeyS, KeyD, KeyF, KeyG, KeyH, KeyJ, KeyK, KeyL,
            KeyZ, KeyX, KeyC, KeyV, KeyB, KeyN, KeyM
        };

        for (int i = 0; i < _boxes.Length; i++)
        {
            int captured = i;
            _boxes[i].AddHandler(InputElement.PointerPressedEvent, (s, e) =>
            {
                SelectActiveField(captured);
            }, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);

            _boxes[i].GotFocus += (_, _) =>
            {
                SelectActiveField(captured);
            };
        }
    }

    // ============================================================
    // LOAD
    // Boxes show the current value (factory value from DrinkDefaults,
    // or the saved value from drinks.json). The grey hint in each box is
    // the factory value: empty the box and save to go back to it.
    // ============================================================

    public void LoadDrink(int drinkId)
    {
        DrinkData? drink = Drink.GetById(drinkId);

        if (drink == null)
        {
            _loaded = false;
            ShowStatus("INVALID DRINK ID", error: true);
            return;
        }

        DrinkData factory = DrinkDefaults.Create(drinkId);

        _drinkId = drink.Id;
        _unused = Drink.IsUnused(drink.Id);
        _drinkEnabled = drink.Enabled && !_unused;
        _nutritionEnabled = drink.NutritionEnabled;
        _category = DrinkCategories.Normalize(drink.Category) ?? DrinkCategories.Protein;
        _loadedCategory = _category;

        DrinkIdText.Text = $"DRINK ID: {_drinkId}";

        NameTextBox.Text = drink.Name;
        PriceTextBox.Text = drink.Price;
        IngredientsTextBox.Text = drink.Ingredients;

        NameTextBox.PlaceholderText = factory.Name;
        PriceTextBox.PlaceholderText = factory.Price;
        IngredientsTextBox.PlaceholderText = factory.Ingredients.Length > 0
            ? factory.Ingredients
            : "Blank = \"Refer to the product packaging for the complete ingredient list.\"";

        // Unused slot (drink 8): nothing can be switched on.
        DrinkEnabledButton.IsEnabled = !_unused;

        UpdateCategoryButtons();
        UpdateDrinkEnabledButton();
        UpdateNutritionEnabledButton();

        if (_unused)
            ShowStatus("THIS DRINK SLOT IS NOT USED - IT STAYS OFF", error: true);
        else
            ShowStatus("", error: false);

        if (KeypadBorder != null)
            KeypadBorder.IsVisible = false;

        _loaded = true;
    }

    // ============================================================
    // CATEGORY
    // ============================================================

    private void CategoryButton_Click(object? sender, RoutedEventArgs e)
    {
        if (!_loaded || sender is not Button button)
            return;

        string? category = DrinkCategories.Normalize(button.Tag as string);

        if (category == null)
            return;

        _category = category;
        UpdateCategoryButtons();
    }

    private void UpdateCategoryButtons()
    {
        foreach (Button button in _categoryButtons)
        {
            bool selected = DrinkCategories.Normalize(button.Tag as string) == _category;

            button.Background = selected ? LimeBrush : SoftWhiteBrush;
            button.BorderBrush = selected ? LimeBrush : LineBrush;
            button.Foreground = selected ? InkBrush : WhiteBrush;
        }

        DrinkProduct product = DrinkProducts.For(_category);

        ProductText.Text = $"Product: {product.Brand} {product.Name}";

        // "Label serving: 1 scoop (36 g) • Sizes: 1 scoop, 1.5 scoops, 2 scoops"
        DrinkData? drink = _drinkId > 0 ? Drink.GetById(_drinkId) : null;
        string serving = drink != null && drink.Nutrition.Serving.Length > 0
            ? $"Label serving: {drink.Nutrition.Serving} • "
            : "";
        ServingText.Text = serving + "Sizes: " + string.Join(", ", product.ScoopOptions.Select(o => o.Label));

        // Price is for the FIRST scoop size: "PRICE FOR 1 SCOOP (₹)" or "PRICE FOR 6G (₹)".
        string first = product.ScoopOptions.Count > 0
            ? product.ScoopOptions[0].Label.ToUpperInvariant()
            : "1 SCOOP";

        PriceLabel.Text = $"PRICE FOR {first} (₹)";

        UpdateCategoryWarning();
        UpdatePricePreview();
    }

    // The nutrition values belong to the label serving of the OLD product
    // (36 g whey/yeast, 18 g WrathX, 3.1 g CreAMP). After a category change they must be checked.
    private void UpdateCategoryWarning()
    {
        bool changed = _loaded && _category != _loadedCategory;

        CategoryWarningBorder.IsVisible = changed;

        if (!changed)
            return;

        DrinkProduct from = DrinkProducts.For(_loadedCategory);
        DrinkProduct to = DrinkProducts.For(_category);

        CategoryWarningText.Text =
            $"Category changed: {from.Name} → {to.Name}. The nutrition values still belong to " +
            $"{from.Name}. SAVE first, then open EDIT NUTRITION and enter the {to.Name} label values.";
    }

    // "1 scoop ₹149  •  1.5 scoops ₹224  •  2 scoops ₹298" (same maths as Drinks.ScoopPrice).
    private void UpdatePricePreview()
    {
        string text = (PriceTextBox.Text ?? "").Trim();

        if (text.Length == 0)
            text = PriceTextBox.PlaceholderText ?? "";

        if (!decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal unit) ||
            unit < 0)
        {
            PricePreviewText.Foreground = ErrorBrush;
            PricePreviewText.Text = "Enter a number, 0 or more.";
            AddOnNoteText.IsVisible = false;
            return;
        }

        List<ScoopOption> options = DrinkProducts.For(_category).ScoopOptions;

        if (options.Count == 0)
        {
            PricePreviewText.Text = "";
            AddOnNoteText.IsVisible = false;
            return;
        }

        double first = options[0].Multiplier <= 0 ? 1.0 : options[0].Multiplier;

        IEnumerable<string> parts = options.Select(o =>
        {
            double units = Math.Round(o.Multiplier / first, 4, MidpointRounding.AwayFromZero);
            double price = Math.Round((double)unit * units, 0, MidpointRounding.AwayFromZero);
            return $"{o.Label} ₹{price.ToString("0", CultureInfo.InvariantCulture)}";
        });

        PricePreviewText.Foreground = GreyBrush;
        PricePreviewText.Text = string.Join("  •  ", parts);

        UpdateAddOnNote(unit);
    }

    // Drink 6 (CreAMP) is also sold as the "Creatine" add-on on the Whey page,
    // drink 5 (WrathX) as the pre-workout add-on: they use this same price.
    private void UpdateAddOnNote(decimal unit)
    {
        string price = unit.ToString("0.##", CultureInfo.InvariantCulture);

        if (_drinkId == Drinks.CreatineDrinkId)
        {
            AddOnNoteText.Text = $"This price is also the Creatine add-on on the Whey page (+ Rs {price}).";
            AddOnNoteText.IsVisible = true;
        }
        else if (_drinkId == Drinks.PreWorkoutDrinkId)
        {
            AddOnNoteText.Text = $"This price is also the Pre-workout add-on price (+ Rs {price}).";
            AddOnNoteText.IsVisible = true;
        }
        else
        {
            AddOnNoteText.IsVisible = false;
        }
    }

    // ============================================================
    // DRINK ON / OFF
    // ============================================================

    private void DrinkEnabledButton_Click(object? sender, RoutedEventArgs e)
    {
        if (!_loaded)
            return;

        if (_unused)
        {
            ShowStatus("THIS DRINK SLOT IS NOT USED - IT STAYS OFF", error: true);
            return;
        }

        _drinkEnabled = !_drinkEnabled;
        UpdateDrinkEnabledButton();
    }

    private void UpdateDrinkEnabledButton()
    {
        DrinkEnabledButton.Content =
            _unused ? "DRINK: OFF (NOT USED)"
            : _drinkEnabled ? "DRINK: ON" : "DRINK: OFF";

        SetOnOff(DrinkEnabledButton, _drinkEnabled);
        DrinkEnabledButton.Opacity = _unused ? 0.5 : 1.0;

        DrinkEnabledHint.Text = _unused
            ? "This slot is not used and cannot be switched on."
            : _drinkEnabled
                ? "ON = this flavour is shown on the menu."
                : "OFF = this flavour is hidden from the menu.";
    }

    // ============================================================
    // NUTRITION DISPLAY ON / OFF (button hidden; value kept)
    // ============================================================

    private void NutritionEnabledButton_Click(object? sender, RoutedEventArgs e)
    {
        if (!_loaded)
            return;

        _nutritionEnabled = !_nutritionEnabled;
        UpdateNutritionEnabledButton();
    }

    private void UpdateNutritionEnabledButton()
    {
        NutritionEnabledButton.Content = _nutritionEnabled ? "NUTRITION: ON" : "NUTRITION: OFF";
        SetOnOff(NutritionEnabledButton, _nutritionEnabled);
    }

    private static void SetOnOff(Button button, bool on)
    {
        button.Background = on ? LimeBrush : InkBrush;
        button.BorderBrush = on ? LimeBrush : InkBrush;
        button.Foreground = on ? InkBrush : WhiteBrush;
    }

    // ============================================================
    // IMAGE / NUTRITION PAGES (MainWindow opens them, they save by themselves)
    // ============================================================

    private void EditImageButton_Click(object? sender, RoutedEventArgs e)
    {
        if (!_loaded)
            return;

        EditImageRequested?.Invoke(_drinkId);
    }

    private void EditNutritionButton_Click(object? sender, RoutedEventArgs e)
    {
        if (!_loaded)
            return;

        // The nutrition page works with the SAVED category: ask to save a changed category first.
        if (_category != _loadedCategory)
        {
            ShowStatus("SAVE THE NEW CATEGORY FIRST, THEN EDIT NUTRITION", error: true);
            return;
        }

        EditNutritionRequested?.Invoke(_drinkId);
    }

    // ============================================================
    // SAVE (Drinks.SaveDetails does all the steps)
    //  - filled box  : saved to drinks.json
    //  - empty box   : saved as null, the factory value comes back
    //  - price       : number, 0 or more (price of the FIRST scoop size)
    //  - category    : the selected pill
    // Nutrition values, stock and milk are not touched.
    // ============================================================

    private void SaveButton_Click(object? sender, RoutedEventArgs e)
    {
        if (!_loaded)
        {
            ShowStatus("NO DRINK SELECTED", error: true);
            return;
        }

        string name = NameTextBox.Text?.Trim() ?? "";
        string price = PriceTextBox.Text?.Trim() ?? "";
        string ingredients = IngredientsTextBox.Text?.Trim() ?? "";

        if (price.Length > 0 &&
            (!decimal.TryParse(price, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal parsed) ||
             parsed < 0))
        {
            ShowStatus("ENTER VALID PRICE", error: true);
            return;
        }

        bool saved = Drinks.SaveDetails(
            _drinkId,
            _drinkEnabled && !_unused,
            name,
            _category,
            price,
            ingredients,
            _nutritionEnabled);

        if (!saved)
        {
            ShowStatus("SAVE FAILED", error: true);
            return;
        }

        _loadedCategory = _category;
        UpdateCategoryWarning();

        if (KeypadBorder != null)
            KeypadBorder.IsVisible = false;

        ShowStatus("SAVED", error: false);
        SaveRequested?.Invoke();
    }

    // ============================================================
    // CANCEL: always works (also when the drink could not be loaded)
    // ============================================================

    private void CancelButton_Click(object? sender, RoutedEventArgs e)
    {
        if (KeypadBorder != null)
            KeypadBorder.IsVisible = false;

        CancelRequested?.Invoke();
    }

    private void ShowStatus(string text, bool error)
    {
        StatusText.Foreground = error ? ErrorBrush : OkBrush;
        StatusText.Text = text;
    }

    // ============================================================
    // ON-SCREEN TOUCH KEYPAD LOGIC (QWERTY & NUMERIC MODES)
    // ============================================================

    private void SelectActiveField(int index)
    {
        if (_isSelectingField) return;
        try
        {
            _isSelectingField = true;
            _activeBoxIndex = Math.Clamp(index, 0, _boxes.Length - 1);
            TextBox active = _boxes[_activeBoxIndex];

            if (ActiveFieldLabel != null)
            {
                ActiveFieldLabel.Text = _boxLabels[_activeBoxIndex];
            }

            // Price field defaults to 123 (numeric); Name & Ingredients default to ABC (QWERTY)
            SetKeypadMode(_activeBoxIndex == 1);

            if (KeypadBorder != null)
            {
                KeypadBorder.IsVisible = true;
            }
            if (KeypadUnhideButton != null)
            {
                KeypadUnhideButton.IsVisible = false;
            }

            active.Focus();
            active.BringIntoView();
        }
        finally
        {
            _isSelectingField = false;
        }
    }

    private int _keypadHeightLevel = 0; // 0=Norm(390), 1=Tall(480), 2=Max(560), 3=Min(320)

    private void KeypadHeight_Click(object? sender, RoutedEventArgs e)
    {
        _keypadHeightLevel = (_keypadHeightLevel + 1) % 4;
        ApplyKeypadHeight();
    }

    private void ApplyKeypadHeight()
    {
        double h = _keypadHeightLevel switch { 1 => 480, 2 => 560, 3 => 320, _ => 390 };
        string label = _keypadHeightLevel switch { 1 => "SIZE: TALL", 2 => "SIZE: MAX", 3 => "SIZE: MIN", _ => "SIZE: NORM" };
        if (KeypadHeightButton != null) KeypadHeightButton.Content = label;
        if (NumericKeypadGrid != null) NumericKeypadGrid.Height = h;
        if (QwertyKeypadGrid != null) QwertyKeypadGrid.Height = h;
    }

    private void SetKeypadMode(bool numeric)
    {
        _isNumericMode = numeric;
        if (NumericKeypadGrid != null) NumericKeypadGrid.IsVisible = numeric;
        if (QwertyKeypadGrid != null) QwertyKeypadGrid.IsVisible = !numeric;
        if (KeypadModeButton != null) KeypadModeButton.Content = numeric ? "ABC" : "123";
    }

    private void KeypadMode_Click(object? sender, RoutedEventArgs e)
    {
        SetKeypadMode(!_isNumericMode);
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

    private void KeypadCaps_Click(object? sender, RoutedEventArgs e)
    {
        _isCaps = !_isCaps;
        UpdateCapsState();
    }

    private void UpdateCapsState()
    {
        if (CapsButton != null)
        {
            CapsButton.Content = _isCaps ? "CAPS" : "caps";
            CapsButton.Foreground = _isCaps ? LimeBrush : WhiteBrush;
        }

        foreach (Button btn in _letterButtons)
        {
            if (btn.Tag is string s && !string.IsNullOrEmpty(s))
            {
                btn.Content = _isCaps ? s.ToUpperInvariant() : s.ToLowerInvariant();
            }
        }
    }

    private void InsertText(string text)
    {
        if (_activeBoxIndex < 0 || _activeBoxIndex >= _boxes.Length) return;
        TextBox active = _boxes[_activeBoxIndex];

        // For price, only allow digits and at most one decimal point
        if (active == PriceTextBox)
        {
            if (text == "." && (active.Text?.Contains('.') == true)) return;
            if (text != "." && !char.IsDigit(text, 0)) return;
        }

        string current = active.Text ?? "";
        int start = Math.Clamp(active.SelectionStart, 0, current.Length);
        int end = Math.Clamp(active.SelectionEnd, 0, current.Length);
        if (start > end) { int t = start; start = end; end = t; }

        int len = end - start;
        if (len > 0)
        {
            active.Text = current.Remove(start, len).Insert(start, text);
            active.CaretIndex = start + text.Length;
            active.SelectionStart = active.CaretIndex;
            active.SelectionEnd = active.CaretIndex;
        }
        else
        {
            int caret = Math.Clamp(active.CaretIndex, 0, current.Length);
            active.Text = current.Insert(caret, text);
            active.CaretIndex = caret + text.Length;
        }
    }

    private void DeleteText()
    {
        if (_activeBoxIndex < 0 || _activeBoxIndex >= _boxes.Length) return;
        TextBox active = _boxes[_activeBoxIndex];
        string current = active.Text ?? "";
        if (current.Length == 0) return;

        int start = Math.Clamp(active.SelectionStart, 0, current.Length);
        int end = Math.Clamp(active.SelectionEnd, 0, current.Length);
        if (start > end) { int t = start; start = end; end = t; }

        int len = end - start;
        if (len > 0)
        {
            active.Text = current.Remove(start, len);
            active.CaretIndex = start;
            active.SelectionStart = start;
            active.SelectionEnd = start;
        }
        else
        {
            int caret = Math.Clamp(active.CaretIndex, 0, current.Length);
            if (caret > 0)
            {
                active.Text = current.Remove(caret - 1, 1);
                active.CaretIndex = caret - 1;
            }
        }
    }

    private void ClearText()
    {
        if (_activeBoxIndex < 0 || _activeBoxIndex >= _boxes.Length) return;
        _boxes[_activeBoxIndex].Text = "";
        _boxes[_activeBoxIndex].CaretIndex = 0;
    }

    private void KeypadDigit_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button btn) return;
        string digit = (btn.Tag as string) ?? (btn.Content?.ToString() ?? "");
        if (string.IsNullOrEmpty(digit)) return;
        InsertText(digit);
    }

    private void KeypadDot_Click(object? sender, RoutedEventArgs e)
    {
        InsertText(".");
    }

    private void KeypadBackspace_Click(object? sender, RoutedEventArgs e)
    {
        DeleteText();
    }

    private void KeypadClear_Click(object? sender, RoutedEventArgs e)
    {
        ClearText();
    }

    private void QwertyKey_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button btn) return;
        string text = btn.Content?.ToString() ?? "";
        if (string.IsNullOrEmpty(text)) return;
        InsertText(text);
    }

    private void KeypadSpace_Click(object? sender, RoutedEventArgs e)
    {
        InsertText(" ");
    }

    private void QuickPrice_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button btn) return;
        string tag = (btn.Tag as string) ?? (btn.Content?.ToString() ?? "");
        if (tag.StartsWith("+") && int.TryParse(tag.Substring(1), out int delta))
        {
            if (decimal.TryParse(PriceTextBox.Text, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal current))
            {
                current = Math.Max(0, current + delta);
                PriceTextBox.Text = current.ToString("0.##", CultureInfo.InvariantCulture);
            }
            else
            {
                PriceTextBox.Text = delta.ToString();
            }
        }
    }
}
