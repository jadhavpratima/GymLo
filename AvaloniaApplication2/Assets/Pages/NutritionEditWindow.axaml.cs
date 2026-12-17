using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AvaloniaApplication2.Assets.Pages;

// Nutrition edit (admin) for ONE drink, by its Drink ID.
// Values are for ONE label scoop of the drink's product
// (36 g whey / yeast, 18 g WrathX, 3.1 g CreAMP); other scoop sizes are calculated.
// Only the fields the product page really shows for this category are visible:
//   Whey (Protein)  : full label table, MB EnzymePro®, amino acids      (tiles: Protein, Energy, BCAAs, Carbs)
//   Yeast Protein   : same as whey + fibre, BioFerm™, amino acids         (tiles: Protein, Energy, BCAAs, Fibre)
//   Pre-Workout     : energy, protein, carbs, sugars, fat, sodium
//                     + caffeine / citrulline / beta alanine (tiles only, label values)
//   Creatine        : powder, creatine, energy, sugar                     (tiles: Creatine, Powder, Energy, Sugar)
// Name, price, ingredients, category, stock and milk are NOT touched here.
public partial class NutritionEditWindow : Window
{
    // One field: name, its cell, its box, read / write, when it is shown, which units are allowed.
    private sealed record Row(
        string Name,
        Control Cell,
        TextBox Box,
        Func<DrinkNutrition, string> Get,
        Action<DrinkSaveNutrition, string?> Set,
        Func<DrinkData, bool> Shown,
        string[] Units);

    private readonly List<Row> _rows = new();

    private int _drinkId;
    private bool _loaded;
    private int _activeRowIndex = 0;

    private static readonly IBrush OkBrush = Brush.Parse("#A3FF00");
    private static readonly IBrush ErrorBrush = Brush.Parse("#B3261E");

    // Typed value: "25 g", "25g", "144.08 kcal", "<0.004 g", "189 mg".
    // "-" = not on the label: the row / tile is hidden (needs the small Drinks.cs change, see below).
    private static readonly Regex ValueFormat =
        new(@"^(?<p>[<>])?\s*(?<n>\d+(\.\d+)?)\s*(?<u>[A-Za-zµ]+)$", RegexOptions.Compiled);

    public const string NotOnLabel = "-";

    private static readonly string[] Grams = { "g", "mg", "mcg", "µg" };
    private static readonly string[] Milligrams = { "mg", "g", "mcg", "µg" };
    private static readonly string[] Kcal = { "kcal" };

    public NutritionEditWindow()
    {
        InitializeComponent();

        BuildRows();

        for (int i = 0; i < _rows.Count; i++)
        {
            int captured = i;
            _rows[i].Box.AddHandler(InputElement.PointerPressedEvent, (_, _) => SelectActiveField(captured, true),
                RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
            _rows[i].Box.GotFocus += (_, _) => SelectActiveField(captured, true);
        }

        SaveButton.Click += SaveButton_Click;
        CancelButton.Click += (_, _) =>
        {
            if (KeypadBorder != null) KeypadBorder.IsVisible = false;
            Close();
        };

        // Red border disappears as soon as the box is changed.
        foreach (Row row in _rows)
            row.Box.TextChanged += (_, _) => row.Box.Classes.Remove("bad");
    }

    private void SelectActiveField(int index, bool showKeypad = true)
    {
        if (index < 0 || index >= _rows.Count) return;
        _activeRowIndex = index;
        Row activeRow = _rows[_activeRowIndex];

        if (ActiveFieldLabel != null)
        {
            ActiveFieldLabel.Text = activeRow.Name;
        }

        if (showKeypad && KeypadBorder != null)
        {
            KeypadBorder.IsVisible = true;
            if (KeypadUnhideButton != null) KeypadUnhideButton.IsVisible = false;
        }

        activeRow.Box.Focus();
        activeRow.Box.BringIntoView();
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
        int prev = _activeRowIndex - 1;
        if (prev < 0) prev = _rows.Count - 1;
        SelectActiveField(prev, true);
    }

    private void NextField_Click(object? sender, RoutedEventArgs e)
    {
        int next = (_activeRowIndex + 1) % _rows.Count;
        SelectActiveField(next, true);
    }

    private void InsertText(string text)
    {
        if (_activeRowIndex < 0 || _activeRowIndex >= _rows.Count) return;
        TextBox active = _rows[_activeRowIndex].Box;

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
        if (_activeRowIndex < 0 || _activeRowIndex >= _rows.Count) return;
        TextBox active = _rows[_activeRowIndex].Box;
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
        if (_activeRowIndex < 0 || _activeRowIndex >= _rows.Count) return;
        _rows[_activeRowIndex].Box.Text = "";
        _rows[_activeRowIndex].Box.CaretIndex = 0;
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

    private void Unit_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button btn) return;
        string tag = (btn.Tag as string) ?? (btn.Content?.ToString() ?? "");
        if (string.IsNullOrEmpty(tag)) return;

        if (tag == "-")
        {
            if (_activeRowIndex >= 0 && _activeRowIndex < _rows.Count)
            {
                _rows[_activeRowIndex].Box.Text = "-";
            }
        }
        else
        {
            InsertText(tag);
        }
    }

    // ============================================================
    // FIELDS (order = XAML order = nutrition popup on the product page)
    // ============================================================

    private void BuildRows()
    {
        static string Cat(DrinkData d) =>
            DrinkCategories.Normalize(d.Category) ?? DrinkCategories.Protein;

        static bool Always(DrinkData d) => true;
        static bool PreWorkout(DrinkData d) => Cat(d) == DrinkCategories.PreWorkout;
        static bool Creatine(DrinkData d) => Cat(d) == DrinkCategories.Creatine;
        static bool NotCreatine(DrinkData d) => !Creatine(d);
        static bool ProteinType(DrinkData d) =>
            Cat(d) == DrinkCategories.Protein || Cat(d) == DrinkCategories.YeastProtein;
        static bool HasSpecial(DrinkData d) => d.Product.SpecialName.Length > 0;

        void Add(string name, Control cell, TextBox box,
                 Func<DrinkNutrition, string> get,
                 Action<DrinkSaveNutrition, string?> set,
                 Func<DrinkData, bool> shown,
                 string[] units)
        {
            _rows.Add(new Row(name, cell, box, get, set, shown, units));
        }

        Add("POWDER PER SCOOP", ScoopCell, ScoopBox, n => n.Scoop, (s, v) => s.Scoop = v, Always, Grams);
        Add("CREATINE", CreatineCell, CreatineBox, n => n.Creatine, (s, v) => s.Creatine = v, Creatine, Grams);
        Add("ENERGY", CaloriesCell, CaloriesBox, n => n.Calories, (s, v) => s.Calories = v, Always, Kcal);
        Add("PROTEIN", ProteinCell, ProteinBox, n => n.Protein, (s, v) => s.Protein = v, NotCreatine, Grams);
        Add("CARBOHYDRATES", CarbsCell, CarbsBox, n => n.Carbs, (s, v) => s.Carbs = v, NotCreatine, Grams);
        Add("TOTAL SUGARS", TotalSugarsCell, TotalSugarsBox, n => n.TotalSugars, (s, v) => s.TotalSugars = v, Always, Grams);
        Add("ADDED SUGARS", AddedSugarsCell, AddedSugarsBox, n => n.AddedSugars, (s, v) => s.AddedSugars = v, NotCreatine, Grams);
        Add("TOTAL FAT", FatCell, FatBox, n => n.Fat, (s, v) => s.Fat = v, NotCreatine, Grams);
        Add("SATURATED FAT", SatFatCell, SatFatBox, n => n.SatFat, (s, v) => s.SatFat = v, ProteinType, Grams);
        Add("TRANS FATTY ACIDS", TransFatCell, TransFatBox, n => n.TransFat, (s, v) => s.TransFat = v, ProteinType, Grams);
        Add("CHOLESTEROL", CholesterolCell, CholesterolBox, n => n.Cholesterol, (s, v) => s.Cholesterol = v, ProteinType, Milligrams);
        Add("SODIUM", SodiumCell, SodiumBox, n => n.Sodium, (s, v) => s.Sodium = v, NotCreatine, Milligrams);
        Add("DIETARY FIBRE", FibreCell, FibreBox, n => n.Fibre, (s, v) => s.Fibre = v, ProteinType, Grams);
        Add("SPECIAL", SpecialCell, SpecialBox, n => n.Special, (s, v) => s.Special = v, HasSpecial, Milligrams);

        Add("BCAAs", BcaaCell, BcaaBox, n => n.BCAA, (s, v) => s.BCAA = v, ProteinType, Grams);
        Add("EAAs", EaaCell, EaaBox, n => n.EAA, (s, v) => s.EAA = v, ProteinType, Grams);
        Add("SEMI-ESSENTIAL AA", SeaaCell, SeaaBox, n => n.SEAA, (s, v) => s.SEAA = v, ProteinType, Grams);
        Add("NON-ESSENTIAL AA", NeaaCell, NeaaBox, n => n.NEAA, (s, v) => s.NEAA = v, ProteinType, Grams);
        Add("GLUTAMIC ACID", GlutamicCell, GlutamicBox, n => n.GlutamicAcid, (s, v) => s.GlutamicAcid = v, ProteinType, Grams);

        Add("CAFFEINE", CaffeineCell, CaffeineBox, n => n.Caffeine, (s, v) => s.Caffeine = v, PreWorkout, Milligrams);
        Add("CITRULLINE", CitrullineCell, CitrullineBox, n => n.Citrulline, (s, v) => s.Citrulline = v, PreWorkout, Grams);
        Add("BETA ALANINE", BetaAlanineCell, BetaAlanineBox, n => n.BetaAlanine, (s, v) => s.BetaAlanine = v, PreWorkout, Grams);
    }

    // ============================================================
    // LOAD (by Drink ID)
    //   Box       = this drink's current value
    //   Grey hint = this drink's factory value (empty the box and save to go back to it)
    // ============================================================

    public void LoadDrink(int drinkId)
    {
        DrinkData? drink = Drink.GetById(drinkId);

        if (drink == null)
        {
            _loaded = false;
            ShowStatus("INVALID DRINK ID", error: true);
            SaveButton.IsEnabled = false;
            return;
        }

        DrinkData factory = DrinkDefaults.Create(drinkId);
        DrinkProduct product = drink.Product;
        string category = DrinkCategories.Normalize(drink.Category) ?? DrinkCategories.Protein;

        _drinkId = drink.Id;

        DrinkIdText.Text = $"DRINK ID: {_drinkId}";
        ProductText.Text = $"{drink.Name}  •  {drink.Brand} {product.Name}";

        string scoop = drink.Nutrition.Scoop.Length > 0 ? drink.Nutrition.Scoop : factory.Nutrition.Scoop;

        InfoText.Text =
            $"Enter the values for 1 label scoop ({scoop}) with the unit, e.g. 25 g, 144 kcal, 189 mg, <0.004 g. " +
            $"Other scoop sizes are calculated. Empty box = factory value (grey). \"{NotOnLabel}\" = not on the label (row hidden).";

        TilesInfoText.Text = "Big tiles on the product page: " + category switch
        {
            DrinkCategories.PreWorkout => "Caffeine, Citrulline, Beta alanine, Energy (label scoop values, same for every size).",
            DrinkCategories.Creatine => "Creatine, Powder, Energy, Sugar (scaled to the chosen size).",
            DrinkCategories.YeastProtein => "Protein, Energy, BCAAs, Fibre (scaled to the chosen size).",
            _ => "Protein, Energy, BCAAs, Carbs (scaled to the chosen size)."
        };

        SpecialLabel.Text = $"{product.SpecialName.ToUpperInvariant()} (mg)";

        // Creatine page calls this row "Sugar".
        TotalSugarsLabel.Text = category == DrinkCategories.Creatine ? "SUGAR (g)" : "TOTAL SUGARS (g)";

        foreach (Row row in _rows)
        {
            row.Cell.IsVisible = row.Shown(drink);
            row.Box.Text = row.Get(drink.Nutrition);
            row.Box.PlaceholderText = row.Get(factory.Nutrition);
            row.Box.Classes.Remove("bad");
        }

        // Group headings only when their fields are visible.
        AminoGroupText.IsVisible = BcaaCell.IsVisible;
        TilesGroupText.IsVisible = CaffeineCell.IsVisible;

        // The drink's factory product is different from its category: factory hints belong to another product.
        string factoryCategory = DrinkCategories.Normalize(factory.Category) ?? DrinkCategories.Protein;

        if (Drink.IsUnused(drink.Id))
            ShowStatus("THIS DRINK SLOT IS NOT USED", error: true);
        else if (factoryCategory != category)
            ShowStatus($"CATEGORY CHANGED TO {category.ToUpperInvariant()}: GREY HINTS ARE FROM THE OLD PRODUCT, ENTER THE NEW LABEL VALUES", error: true);
        else
            ShowStatus("", error: false);

        SaveButton.IsEnabled = true;
        _loaded = true;
    }

    // ============================================================
    // CHECK + CLEAN ONE VALUE
    //   ""        -> null  (factory value)
    //   "-"       -> "-"   (not on label)
    //   "25g"     -> "25 g"
    //   "144 KCAL"-> "144 kcal"
    //   wrong     -> error text
    // ============================================================

    private static bool TryClean(Row row, string text, out string? cleaned, out string error)
    {
        cleaned = null;
        error = "";

        text = text.Trim();

        if (text.Length == 0)
            return true;

        if (text == NotOnLabel)
        {
            cleaned = NotOnLabel;
            return true;
        }

        Match m = ValueFormat.Match(text);

        if (!m.Success)
        {
            error = "USE NUMBER + UNIT, E.G. 25 g";
            return false;
        }

        string unit = m.Groups["u"].Value.ToLowerInvariant();

        if (!row.Units.Contains(unit))
        {
            error = $"UNIT MUST BE {string.Join(" / ", row.Units)}";
            return false;
        }

        cleaned = m.Groups["p"].Value + m.Groups["n"].Value + " " + unit;
        return true;
    }

    // ============================================================
    // SAVE (this drink only)
    //   visible box filled : saved (cleaned)
    //   visible box empty  : null = factory value
    //   hidden box         : null (not used by this product's page)
    // ============================================================

    private void SaveButton_Click(object? sender, RoutedEventArgs e)
    {
        if (!_loaded)
        {
            ShowStatus("NO DRINK SELECTED", error: true);
            return;
        }

        DrinkData? drink = Drink.GetById(_drinkId);

        if (drink == null)
        {
            ShowStatus("INVALID DRINK ID", error: true);
            return;
        }

        // 1) Check every visible box first, keep the cleaned values.
        var values = new Dictionary<Row, string?>();

        foreach (Row row in _rows)
        {
            if (!row.Cell.IsVisible)
            {
                values[row] = null;
                continue;
            }

            if (!TryClean(row, row.Box.Text ?? "", out string? cleaned, out string error))
            {
                string name = row.Box == SpecialBox
                    ? drink.Product.SpecialName.ToUpperInvariant()
                    : row.Name;

                row.Box.Classes.Add("bad");
                row.Box.Focus();
                ShowStatus($"CHECK {name}: {error}", error: true);
                return;
            }

            values[row] = cleaned;
        }

        // The powder per scoop is needed for the scoop cards and every calculation.
        string? scoop = values[_rows.First(r => r.Box == ScoopBox)];
        if (scoop == NotOnLabel)
        {
            ScoopBox.Classes.Add("bad");
            ShowStatus("POWDER PER SCOOP IS NEEDED (EMPTY = FACTORY VALUE)", error: true);
            return;
        }

        // 2) Make sure this drink has a saved entry (only creates it, blank values are ignored).
        bool ensured = Drinks.SaveSelected(
            _drinkId,
            drink.Enabled,
            null,
            null,
            drink.NutritionEnabled,
            null, null, null, null, null);

        DrinkSaveData? entry = ensured ? Drinks.GetSavedData(_drinkId) : null;

        if (entry == null)
        {
            ShowStatus("SAVE FAILED", error: true);
            return;
        }

        // 3) Write all fields of this drink.
        DrinkSaveNutrition nutrition = entry.Nutrition ?? new DrinkSaveNutrition();

        foreach (Row row in _rows)
            row.Set(nutrition, values[row]);

        // Serving text is not shown anywhere: always the factory value.
        nutrition.Serving = null;

        entry.Nutrition = nutrition;

        // 4) Write drinks.json and load it again (factory values first, then saved values).
        if (!Drinks.Save())
        {
            ShowStatus("SAVE FAILED", error: true);
            return;
        }

        Drinks.Load();

        if (KeypadBorder != null) KeypadBorder.IsVisible = false;
        Close();
    }

    private void ShowStatus(string text, bool error)
    {
        StatusText.Foreground = error ? ErrorBrush : OkBrush;
        StatusText.Text = text;
    }
}
