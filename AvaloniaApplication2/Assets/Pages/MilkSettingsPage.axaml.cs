using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using System;
using System.Globalization;

namespace AvaloniaApplication2.Assets.Pages;

public partial class MilkSettingsPage : UserControl
{
    public event Action? BackRequested;

    private bool _milkEnabled;
    private bool _milkNutritionEnabled = true;

    private readonly TextBox[] _boxes;
    private readonly string[] _boxLabels = { "MILK PRICE (₹)", "PROTEIN (g)", "CALORIES (kcal)", "BCAA (g)", "TOTAL SUGARS (g)" };
    private int _activeBoxIndex = 0;

    // ================================================================
    // BRUSHES
    // Selected controls use lime; unselected controls use the dark surface.
    // ================================================================

    private static readonly IBrush BlackBrush =
        Brush.Parse("#A3FF00");

    private static readonly IBrush WhiteBrush =
        Brush.Parse("#111711");

    private static readonly IBrush LimeBrush =
        Brush.Parse("#A3FF00");

    private static readonly IBrush DefaultBorderBrush =
        Brush.Parse("#35442A");

    // ================================================================
    // CONSTRUCTOR
    // ================================================================

    public MilkSettingsPage()
    {
        InitializeComponent();

        _boxes = new[] { MilkPriceTextBox, ProteinTextBox, CaloriesTextBox, BCAAtextBox, TotalSugarsTextBox };

        for (int i = 0; i < _boxes.Length; i++)
        {
            int captured = i;
            _boxes[i].AddHandler(InputElement.PointerPressedEvent, (_, _) => SelectActiveField(captured, true),
                RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
            _boxes[i].GotFocus += (_, _) => SelectActiveField(captured, true);
        }

        LoadMilkSettings();

        MilkOnButton.Click += MilkOnButton_Click;
        MilkOffButton.Click += MilkOffButton_Click;

        NutritionOnButton.Click += NutritionOnButton_Click;
        NutritionOffButton.Click += NutritionOffButton_Click;

        EditNutritionButton.Click += EditNutritionButton_Click;

        SaveButton.Click += SaveButton_Click;
        CancelButton.Click += CancelButton_Click;

        NutritionSaveButton.Click += NutritionSaveButton_Click;
        NutritionCancelButton.Click += NutritionCancelButton_Click;
    }

    // ================================================================
    // LOAD SETTINGS
    // ================================================================

    private void LoadMilkSettings()
    {
        _milkEnabled = Drinks.MilkEnabled;

        MilkPriceTextBox.Text = Drinks.MilkPrice;

        _milkNutritionEnabled = true;

        LoadNutritionValues();

        UpdateMilkButtons();
        UpdateNutritionButtons();
    }

    // ================================================================
    // LOAD NUTRITION
    // ================================================================

    private void LoadNutritionValues()
    {
        ProteinTextBox.Text =
            Drinks.Milk.Protein.ToString(
                "0.##",
                CultureInfo.InvariantCulture);

        CaloriesTextBox.Text =
            Drinks.Milk.Calories.ToString(
                "0.##",
                CultureInfo.InvariantCulture);

        BCAAtextBox.Text =
            Drinks.Milk.BCAA.ToString(
                "0.##",
                CultureInfo.InvariantCulture);

        TotalSugarsTextBox.Text =
            Drinks.Milk.TotalSugars.ToString(
                "0.##",
                CultureInfo.InvariantCulture);
    }

    // ================================================================
    // MILK ON
    // ================================================================

    private void MilkOnButton_Click(
        object? sender,
        RoutedEventArgs e)
    {
        _milkEnabled = true;

        UpdateMilkButtons();
    }

    // ================================================================
    // MILK OFF
    // ================================================================

    private void MilkOffButton_Click(
        object? sender,
        RoutedEventArgs e)
    {
        _milkEnabled = false;

        UpdateMilkButtons();
    }

    // ================================================================
    // MILK BUTTONS
    // ================================================================

    private void UpdateMilkButtons()
    {
        if (_milkEnabled)
        {
            MilkOnButton.Background = BlackBrush;
            MilkOnButton.Foreground = WhiteBrush;
            MilkOnButton.BorderBrush = LimeBrush;

            MilkOffButton.Background = WhiteBrush;
            MilkOffButton.Foreground = BlackBrush;
            MilkOffButton.BorderBrush = DefaultBorderBrush;
        }
        else
        {
            MilkOnButton.Background = WhiteBrush;
            MilkOnButton.Foreground = BlackBrush;
            MilkOnButton.BorderBrush = DefaultBorderBrush;

            MilkOffButton.Background = BlackBrush;
            MilkOffButton.Foreground = WhiteBrush;
            MilkOffButton.BorderBrush = LimeBrush;
        }
    }

    // ================================================================
    // NUTRITION ON
    // ================================================================

    private void NutritionOnButton_Click(
        object? sender,
        RoutedEventArgs e)
    {
        _milkNutritionEnabled = true;

        UpdateNutritionButtons();
    }

    // ================================================================
    // NUTRITION OFF
    // ================================================================

    private void NutritionOffButton_Click(
        object? sender,
        RoutedEventArgs e)
    {
        _milkNutritionEnabled = false;

        UpdateNutritionButtons();
    }

    // ================================================================
    // NUTRITION BUTTONS
    // ================================================================

    private void UpdateNutritionButtons()
    {
        if (_milkNutritionEnabled)
        {
            NutritionOnButton.Background = BlackBrush;
            NutritionOnButton.Foreground = WhiteBrush;
            NutritionOnButton.BorderBrush = LimeBrush;

            NutritionOffButton.Background = WhiteBrush;
            NutritionOffButton.Foreground = BlackBrush;
            NutritionOffButton.BorderBrush = DefaultBorderBrush;
        }
        else
        {
            NutritionOnButton.Background = WhiteBrush;
            NutritionOnButton.Foreground = BlackBrush;
            NutritionOnButton.BorderBrush = DefaultBorderBrush;

            NutritionOffButton.Background = BlackBrush;
            NutritionOffButton.Foreground = WhiteBrush;
            NutritionOffButton.BorderBrush = LimeBrush;
        }
    }

    // ================================================================
    // OPEN NUTRITION
    // ================================================================

    private void EditNutritionButton_Click(
        object? sender,
        RoutedEventArgs e)
    {
        LoadNutritionValues();

        NutritionEditor.IsVisible = true;
    }

    // ================================================================
    // SAVE NUTRITION
    // ================================================================

    private void NutritionSaveButton_Click(
        object? sender,
        RoutedEventArgs e)
    {
        Drinks.Milk.Protein =
            ParseNutritionValue(ProteinTextBox.Text);

        Drinks.Milk.Calories =
            ParseNutritionValue(CaloriesTextBox.Text);

        Drinks.Milk.BCAA =
            ParseNutritionValue(BCAAtextBox.Text);

        Drinks.Milk.TotalSugars =
            ParseNutritionValue(TotalSugarsTextBox.Text);

        NutritionEditor.IsVisible = false;
    }

    // ================================================================
    // CANCEL NUTRITION
    // ================================================================

    private void NutritionCancelButton_Click(
        object? sender,
        RoutedEventArgs e)
    {
        LoadNutritionValues();

        NutritionEditor.IsVisible = false;
    }

    // ================================================================
    // PARSE VALUE
    // ================================================================

    private static double ParseNutritionValue(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return 0;

        if (!double.TryParse(
                value.Trim(),
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out double result))
        {
            return 0;
        }

        if (result < 0)
            return 0;

        return result;
    }

    // ================================================================
    // SAVE MAIN SETTINGS
    // ================================================================

    private void SaveButton_Click(
        object? sender,
        RoutedEventArgs e)
    {
        if (KeypadBorder != null) KeypadBorder.IsVisible = false;
        Drinks.SetMilkEnabled(_milkEnabled);

        Drinks.SetMilkPrice(MilkPriceTextBox.Text);

        BackRequested?.Invoke();
    }

    // ================================================================
    // CANCEL MAIN SETTINGS
    // ================================================================

    private void CancelButton_Click(
        object? sender,
        RoutedEventArgs e)
    {
        if (KeypadBorder != null) KeypadBorder.IsVisible = false;
        BackRequested?.Invoke();
    }

    // ================================================================
    // ON-SCREEN TOUCH NUMERIC KEYPAD LOGIC
    // ================================================================

    private void SelectActiveField(int index, bool showKeypad = true)
    {
        _activeBoxIndex = Math.Clamp(index, 0, _boxes.Length - 1);
        TextBox active = _boxes[_activeBoxIndex];

        if (ActiveFieldLabel != null)
        {
            ActiveFieldLabel.Text = _boxLabels[_activeBoxIndex];
        }

        if (showKeypad && KeypadBorder != null)
        {
            KeypadBorder.IsVisible = true;
            if (KeypadUnhideButton != null) KeypadUnhideButton.IsVisible = false;
        }

        active.Focus();
        active.BringIntoView();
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
        SelectActiveField(prev, true);
    }

    private void NextField_Click(object? sender, RoutedEventArgs e)
    {
        int next = (_activeBoxIndex + 1) % _boxes.Length;
        SelectActiveField(next, true);
    }

    private void InsertText(string text)
    {
        if (_activeBoxIndex < 0 || _activeBoxIndex >= _boxes.Length) return;
        TextBox active = _boxes[_activeBoxIndex];

        if (text == "." && (active.Text?.Contains('.') == true)) return;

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

    private void QuickPrice_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button btn) return;
        string tag = (btn.Tag as string) ?? (btn.Content?.ToString() ?? "");
        if (tag.StartsWith("+") && int.TryParse(tag.Substring(1), out int delta))
        {
            TextBox active = _boxes[_activeBoxIndex];
            if (decimal.TryParse(active.Text, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal current))
            {
                current = Math.Max(0, current + delta);
                active.Text = current.ToString("0.##", CultureInfo.InvariantCulture);
            }
            else
            {
                active.Text = delta.ToString();
            }
        }
    }
}
