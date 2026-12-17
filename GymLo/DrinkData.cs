using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GymLo;

public static class AdminPasswordDefaults
{
    public const string DefaultPassword = "1234";
}

// =====================================================================
// CATEGORIES: the 4 cards on the "What's your fuel?" screen, in screen order.
// Factory layout (each drink's category can be changed on the edit page):
//   1 Protein       (Build & recover)   4 drinks  (ids 1-4)
//   2 Pre-Workout   (Energy & focus)    1 drink   (id 5)
//   3 Creatine      (Strength & power)  1 drink   (id 6)
//   4 Yeast Protein (Dairy-free powder) 1 drink   (id 7)   - drink 8 is not used (always disabled)
// =====================================================================
public static class DrinkCategories
{
    public const string Protein = "Protein";
    public const string PreWorkout = "Pre-Workout";
    public const string Creatine = "Creatine";
    public const string YeastProtein = "Yeast Protein";

    public static readonly string[] All =
    {
        Protein, PreWorkout, Creatine, YeastProtein
    };

    private static string Key(string s) =>
        new string(s.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();

    // Exact category name for any casing / spacing / hyphen ("pre workout" -> "Pre-Workout"), or null.
    public static string? Normalize(string? category)
    {
        if (string.IsNullOrWhiteSpace(category))
            return null;

        string wanted = Key(category);

        foreach (string c in All)
        {
            if (Key(c) == wanted)
                return c;
        }

        return null;
    }

    // Small line under the category name on the category card.
    public static string Tagline(string category) => category switch
    {
        Protein => "Build & recover",
        PreWorkout => "Energy & focus",
        Creatine => "Strength & power",
        YeastProtein => "Dairy-free powder",
        _ => ""
    };

    // "01", "02", ... for the "01 / MUSCLEBLAZE" label on the card.
    public static string Number(string category)
    {
        int index = Array.IndexOf(All, category);
        return (index < 0 ? 0 : index + 1).ToString("00");
    }
}

// =====================================================================
// Splits / scales stored values such as "144.08 kcal", "25 g", "<0.004 g".
//   Number("144 kcal") -> "144"     Unit("144 kcal") -> "kcal"
//   Scale("25 g", 1.5) -> "37.5 g"  (full table format, up to 3 decimals)
//   Scale("144.08 kcal", 1, true) -> "144 kcal"  (short format for the big tiles)
// =====================================================================
public static class NutritionText
{
    public static string Number(string? value)
    {
        string text = (value ?? "").Trim();
        int space = text.IndexOf(' ');
        return space < 0 ? text : text.Substring(0, space);
    }

    public static string Unit(string? value)
    {
        string text = (value ?? "").Trim();
        int space = text.IndexOf(' ');
        return space < 0 ? "" : text.Substring(space + 1).Trim();
    }

    public static string Scale(string? value, double factor, bool shortFormat = false)
    {
        string original = (value ?? "").Trim();
        if (original.Length == 0)
            return "";

        string text = original;
        string prefix = "";

        if (text[0] == '<' || text[0] == '>')
        {
            prefix = text[0].ToString();
            text = text.Substring(1).Trim();
        }

        if (!double.TryParse(Number(text), NumberStyles.Float,
                CultureInfo.InvariantCulture, out double number))
            return original;

        string scaled = shortFormat ? FormatShort(number * factor) : Format(number * factor);
        string unit = Unit(text);

        return prefix + scaled + (unit.Length > 0 ? " " + unit : "");
    }

    // Table format: 144.08, 37.5, 0.067
    public static string Format(double value) =>
        Math.Round(value, 3, MidpointRounding.AwayFromZero)
            .ToString("0.###", CultureInfo.InvariantCulture);

    // Tile format (as in the reference app): 144, 5.5, 0.09
    public static string FormatShort(double value)
    {
        double a = Math.Abs(value);

        if (a >= 100)
            return Math.Round(value, 0, MidpointRounding.AwayFromZero)
                .ToString("0", CultureInfo.InvariantCulture);

        if (a >= 1)
            return Math.Round(value, 1, MidpointRounding.AwayFromZero)
                .ToString("0.#", CultureInfo.InvariantCulture);

        return Math.Round(value, 2, MidpointRounding.AwayFromZero)
            .ToString("0.##", CultureInfo.InvariantCulture);
    }
}

// One of the 4 big tiles under the product image: "25g" + "Protein", "144 kcal" + "Calories".
public class KeyFact
{
    public string Value { get; }
    public string Unit { get; }
    public string Label { get; }

    public KeyFact(string value, string unit, string label)
    {
        Value = value;
        Unit = unit;
        Label = label;
    }

    // "144 kcal" for calories, "25g" / "200mg" for everything else.
    public string Display =>
        Unit == "kcal" ? $"{Value} kcal" : $"{Value}{Unit}";
}

// One row of the "Full nutrition & ingredients" table.
public class NutrientRow
{
    public string Label { get; }
    public string Value { get; }

    public NutrientRow(string label, string value)
    {
        Label = label;
        Value = value;
    }
}

// Scoop choice on the product page.
//   Multiplier = size compared with the LABEL scoop (36 g whey/yeast, 18 g WrathX, 3.1 g CreAMP).
//               Used to scale the nutrition values.
//   The PRICE is based on the FIRST scoop option instead (see Drinks.GetOrderPrice).
public class ScoopOption
{
    public string Label { get; }
    public double Multiplier { get; }

    public ScoopOption(string label, double multiplier)
    {
        Label = label;
        Multiplier = multiplier;
    }
}

// Everything shared by all flavours of one category (the product header and the scoop sizes).
public class DrinkProduct
{
    public string Category { get; init; } = DrinkCategories.Protein;
    public string Brand { get; init; } = "MuscleBlaze";
    public string Name { get; init; } = "";              // "Biozyme Performance Whey"
    public string Tagline { get; init; } = "";           // "Whey protein concentrate • Enhanced Absorption Formula"
    public string Image { get; init; } = "";             // tub photo (category card and product header)
    public string Badge { get; init; } = "LABEL-BASED NUTRITION";

    // "Actual protein grams" (whey, yeast) or "Powder weight" (WrathX, CreAMP)
    public string ScoopHeading { get; init; } = "Powder weight";

    // true: big scoop number is protein grams, small line is powder grams. false: big number is powder grams.
    public bool HeadlineIsProtein { get; init; } = false;

    public int DefaultScoopIndex { get; init; } = 0;

    // "03 ADD SOMETHING EXTRA" is shown only for products where this is true (Protein only, as in the reference app).
    public bool AllowsAddOns { get; init; } = false;

    // Show the "Powder quantity" row in the nutrition table (whey and CreAMP do, yeast and WrathX do not).
    public bool ShowPowderRow { get; init; } = true;

    // Name of the special label row: "MB EnzymePro®", "BioFerm™" ("" = none).
    public string SpecialName { get; init; } = "";

    public List<ScoopOption> ScoopOptions { get; init; } = new();
}

public static class DrinkProducts
{
    private static readonly DrinkProduct Whey = new DrinkProduct
    {
        Category = DrinkCategories.Protein,
        Name = "Biozyme Performance Whey",
        Tagline = "Whey protein concentrate • Enhanced Absorption Formula",
        Image = "avares://GymLo/Assets/Image/Category1.png",
        ScoopHeading = "Actual protein grams",
        HeadlineIsProtein = true,
        DefaultScoopIndex = 0,
        AllowsAddOns = true,
        ShowPowderRow = true,
        SpecialName = "MB EnzymePro®",
        ScoopOptions = new List<ScoopOption>
        {
            new ScoopOption("1 scoop", 1.0),
            new ScoopOption("1.5 scoops", 1.5),
            new ScoopOption("2 scoops", 2.0)
        }
    };

    // Label scoop = 18 g. The machine sells 3 g steps; 3 g is the price unit.
    private static readonly DrinkProduct WrathX = new DrinkProduct
    {
        Category = DrinkCategories.PreWorkout,
        Name = "Pre Workout WrathX",
        Tagline = "Energy • Focus • Endurance",
        Image = "avares://GymLo/Assets/Image/Category2.png",
        ScoopHeading = "Powder weight",
        HeadlineIsProtein = false,
        DefaultScoopIndex = 0,      // 3 g is selected first
        AllowsAddOns = false,
        ShowPowderRow = false,
        SpecialName = "",
        ScoopOptions = new List<ScoopOption>
        {
            new ScoopOption("3g", 3.0 / 18.0),
            new ScoopOption("6g", 6.0 / 18.0),
            new ScoopOption("9g", 9.0 / 18.0),
            new ScoopOption("12g", 12.0 / 18.0),
            new ScoopOption("15g", 15.0 / 18.0)
        }
    };

    private static readonly DrinkProduct CreAmp = new DrinkProduct
    {
        Category = DrinkCategories.Creatine,
        Name = "Creatine Monohydrate CreAMP",
        Tagline = "Micronised creatine • MB CreAbsorb™",
        Image = "avares://GymLo/Assets/Image/Category3.png",
        ScoopHeading = "Powder weight",
        HeadlineIsProtein = false,
        DefaultScoopIndex = 0,
        AllowsAddOns = false,
        ShowPowderRow = true,
        SpecialName = "",
        ScoopOptions = new List<ScoopOption>
        {
            new ScoopOption("1 scoop (3g)", 1.0),
            new ScoopOption("2 scoops (6g)", 2.0),
            new ScoopOption("3 scoops (9g)", 3.0)
        }
    };

    private static readonly DrinkProduct Yeast = new DrinkProduct
    {
        Category = DrinkCategories.YeastProtein,
        Name = "Yeast Protein",
        Tagline = "Plant-based • Clean nutrition",
        Image = "avares://GymLo/Assets/Image/Category4.png",
        ScoopHeading = "Actual protein grams",
        HeadlineIsProtein = true,
        DefaultScoopIndex = 0,
        AllowsAddOns = false,
        ShowPowderRow = false,
        SpecialName = "BioFerm™",
        ScoopOptions = new List<ScoopOption>
        {
            new ScoopOption("1 scoop", 1.0),
            new ScoopOption("1.5 scoops", 1.5),
            new ScoopOption("2 scoops", 2.0)
        }
    };

    public static DrinkProduct For(string? category)
    {
        switch (DrinkCategories.Normalize(category))
        {
            case DrinkCategories.PreWorkout: return WrathX;
            case DrinkCategories.Creatine: return CreAmp;
            case DrinkCategories.YeastProtein: return Yeast;
            default: return Whey;
        }
    }

    // The 4 products in category-screen order.
    public static DrinkProduct[] All => new[] { Whey, WrathX, CreAmp, Yeast };
}

// Texts of the product page.
public static class ShakeText
{
    public const string MilkNote =
        "Milk nutrition is excluded until a specific milk volume is defined. " +
        "CreAMP and milk cannot be combined under the listed instructions.";

    public const string VariesNote =
        "Nutrition varies by flavour and product batch. Refer to the product package.";
}

// =====================================================================
// Nutrition for ONE label scoop (36 g whey/yeast, 18 g WrathX, 3.1 g CreAMP).
// Values keep their unit ("25 g", "144.08 kcal"). A blank value hides that row / tile.
// Other scoop sizes are calculated by multiplying (see DrinkData.NutritionRows).
// =====================================================================
public class DrinkNutrition
{
    public string Serving { get; set; } = "";        // "1 scoop (36 g)"
    public string Protein { get; set; } = "";
    public string Calories { get; set; } = "";
    public string BCAA { get; set; } = "";
    public string TotalSugars { get; set; } = "";

    public string Scoop { get; set; } = "";          // powder per label scoop: "36 g" (always needed for the scoop cards)
    public string Carbs { get; set; } = "";
    public string AddedSugars { get; set; } = "";
    public string Fat { get; set; } = "";
    public string SatFat { get; set; } = "";
    public string TransFat { get; set; } = "";
    public string Cholesterol { get; set; } = "";
    public string Sodium { get; set; } = "";
    public string Fibre { get; set; } = "";

    public string EAA { get; set; } = "";
    public string SEAA { get; set; } = "";
    public string NEAA { get; set; } = "";
    public string GlutamicAcid { get; set; } = "";

    // Value of the product's special row (EnzymePro 189 mg / BioFerm 482.04 mg).
    public string Special { get; set; } = "";

    // Pre-workout tiles only (not shown in the table).
    public string Caffeine { get; set; } = "";
    public string Citrulline { get; set; } = "";
    public string BetaAlanine { get; set; } = "";

    // Creatine tile and table row.
    public string Creatine { get; set; } = "";

    // Same data, the names the new screens use.
    public string Energy
    {
        get => Calories;
        set => Calories = value;
    }

    public string Sugars
    {
        get => TotalSugars;
        set => TotalSugars = value;
    }

    public void CopyFrom(DrinkNutrition s)
    {
        Serving = s.Serving;
        Protein = s.Protein;
        Calories = s.Calories;
        BCAA = s.BCAA;
        TotalSugars = s.TotalSugars;
        Scoop = s.Scoop;
        Carbs = s.Carbs;
        AddedSugars = s.AddedSugars;
        Fat = s.Fat;
        SatFat = s.SatFat;
        TransFat = s.TransFat;
        Cholesterol = s.Cholesterol;
        Sodium = s.Sodium;
        Fibre = s.Fibre;
        EAA = s.EAA;
        SEAA = s.SEAA;
        NEAA = s.NEAA;
        GlutamicAcid = s.GlutamicAcid;
        Special = s.Special;
        Caffeine = s.Caffeine;
        Citrulline = s.Citrulline;
        BetaAlanine = s.BetaAlanine;
        Creatine = s.Creatine;
    }
}

public class MilkNutrition
{
    public double Protein { get; set; } = 0;
    public double Calories { get; set; } = 0;
    public double BCAA { get; set; } = 0;
    public double TotalSugars { get; set; } = 0;
}

public class DrinkData
{
    // FIXED: set once when the drink is created, can never be changed afterwards.
    public int Id { get; init; }

    // CHANGEABLE (edit page): the category decides the product, scoop sizes and menu card.
    // The factory category comes from DrinkDefaults.
    public string Category { get; set; } = DrinkCategories.Protein;

    public bool Enabled { get; set; } = true;

    // The flavour: "Rich Chocolate", "Fruit Fury", "Unflavoured" ...
    public string Name { get; set; } = "";

    // Image: returns custom image from EditImageWindow if present, otherwise default asset
    private string _image = "";
    public string Image
    {
        get
        {
            try
            {
                string customPath = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "GYMLO", "DrinkImages", $"Drink{Id}.png");

                if (File.Exists(customPath))
                    return customPath;
            }
            catch
            {
                
            }

            return _image;
        }
        set => _image = value;
    }

    // Price of the FIRST scoop option (1 scoop whey/yeast/CreAMP, 6 g WrathX).
    // Bigger sizes cost proportionally more: see Drinks.GetOrderPrice.
    public string Price { get; set; } = "0";

    public bool NutritionEnabled { get; set; } = true;

    public string Ingredients { get; set; } = "";

    public DrinkNutrition Nutrition { get; set; } = new DrinkNutrition();

    // Same data, the name the new screens use.
    public string Flavour
    {
        get => Name;
        set => Name = value;
    }

    /// <summary>
    /// Gets the formatted display name of the selected drink:
    /// e.g. "Creatine Monohydrate CreAMP" for Creatine, or "Biozyme Performance Whey • Rich Chocolate" for flavours.
    /// </summary>
    public string DisplayName
    {
        get
        {
            if (Category == DrinkCategories.Creatine || Id == 6)
            {
                return !string.IsNullOrWhiteSpace(Product?.Name) ? Product.Name : "Creatine Monohydrate CreAMP";
            }

            string productName = Product?.Name ?? "";
            if (!string.IsNullOrWhiteSpace(productName) && !string.IsNullOrWhiteSpace(Name))
            {
                return $"{productName} • {Name}";
            }

            return !string.IsNullOrWhiteSpace(productName) ? productName : (!string.IsNullOrWhiteSpace(Name) ? Name : "-");
        }
    }

    public DrinkProduct Product => DrinkProducts.For(Category);

    public string Brand => Product.Brand;

    public ScoopOption DefaultScoop => Product.ScoopOptions[Product.DefaultScoopIndex];

    // ---------- scoop cards ----------

    // Big number on a scoop card: actual protein ("37.5 g") or powder weight ("18 g").
    public string ScoopHeadline(ScoopOption option) =>
        NutritionText.Scale(
            Product.HeadlineIsProtein ? Nutrition.Protein : Nutrition.Scoop,
            option.Multiplier);

    // Small word under it: "PROTEIN" or "POWDER".
    public string ScoopKind => Product.HeadlineIsProtein ? "PROTEIN" : "POWDER";

    // Last line of the scoop card: "54 g powder".
    public string ScoopPowder(ScoopOption option) =>
        NutritionText.Scale(Nutrition.Scoop, option.Multiplier) + " powder";

    // Note under the scoop cards (protein products only, otherwise "").
    public string ProteinNote(ScoopOption option)
    {
        if (!Product.HeadlineIsProtein)
            return "";

        return "Protein quantity = actual protein, not powder. Your choice supplies " +
               $"{NutritionText.Scale(Nutrition.Protein, option.Multiplier)} protein from approximately " +
               $"{NutritionText.Scale(Nutrition.Scoop, option.Multiplier)} {Name} powder.";
    }

    // "Your mix" line in the bottom bar: "25g protein" or "3.1 g powder".
    public string MixSummary(ScoopOption option)
    {
        string text = Product.HeadlineIsProtein
            ? NutritionText.Scale(Nutrition.Protein, option.Multiplier) + " protein"
            : NutritionText.Scale(Nutrition.Scoop, option.Multiplier) + " powder";

        return text.Replace(" g ", "g ");
    }

    // ---------- the 4 big tiles ----------

    private static KeyFact Fact(string value, string label, double factor)
    {
        string scaled = NutritionText.Scale(value, factor, true);
        return new KeyFact(NutritionText.Number(scaled), NutritionText.Unit(scaled), label);
    }

    public List<KeyFact> KeyFacts(ScoopOption option)
    {
        double f = option.Multiplier;
        DrinkNutrition n = Nutrition;

        switch (Category)
        {
            case DrinkCategories.PreWorkout:
                return new List<KeyFact>
                {
                    Fact(n.Caffeine, "Caffeine", f),
                    Fact(n.Citrulline, "Citrulline", f),
                    Fact(n.BetaAlanine, "Beta alanine", f),
                    Fact(n.Calories, "Calories", f)
                };

            case DrinkCategories.Creatine:
                return new List<KeyFact>
                {
                    Fact(n.Creatine, "Creatine", f),
                    Fact(n.Scoop, "Powder", f),
                    Fact(n.Calories, "Calories", f),
                    Fact(n.TotalSugars, "Sugar", f)
                };

            default:   // Protein and Yeast Protein
                return new List<KeyFact>
                {
                    Fact(n.Protein, "Protein", f),
                    Fact(n.Calories, "Calories", f),
                    Fact(n.BCAA, "BCAAs", f),
                    Fact(n.Carbs, "Carbs", f)
                };
        }
    }

    // ---------- "Full nutrition & ingredients" ----------

    // Line above the table: "Values shown per serving: 36 g powder • 25 g protein. ..."
    public string NutritionIntro(ScoopOption option)
    {
        string powder = NutritionText.Scale(Nutrition.Scoop, option.Multiplier);

        string shown = Product.HeadlineIsProtein
            ? $"{powder} powder • {NutritionText.Scale(Nutrition.Protein, option.Multiplier)} protein"
            : $"{powder} powder";

        string text = $"Values shown per serving: {shown}.";

        if (Product.AllowsAddOns)
            text += " Add-on nutrition excluded where unavailable.";

        return text;
    }

    // Rows in the order of the reference app. Blank values are left out.
    public List<NutrientRow> NutritionRows(ScoopOption option)
    {
        double f = option.Multiplier;
        DrinkNutrition n = Nutrition;
        var rows = new List<NutrientRow>();

        void Add(string label, string value)
        {
            string scaled = NutritionText.Scale(value, f);
            if (scaled.Length > 0)
                rows.Add(new NutrientRow(label, scaled));
        }

        if (Product.ShowPowderRow)
            Add("Powder quantity", n.Scoop);

        Add("Creatine", n.Creatine);
        Add("Energy", n.Calories);
        Add("Protein", n.Protein);
        Add("Carbohydrates", n.Carbs);
        Add("Total sugars", n.TotalSugars);
        Add("Added sugars", n.AddedSugars);
        Add("Total fat", n.Fat);
        Add("Saturated fat", n.SatFat);
        Add("Trans fatty acids", n.TransFat);
        Add("Cholesterol", n.Cholesterol);
        Add("Sodium", n.Sodium);
        Add("Dietary fibre", n.Fibre);
        Add("BCAAs", n.BCAA);
        Add("EAAs", n.EAA);
        Add("Semi-essential amino acids", n.SEAA);
        Add("Non-essential amino acids", n.NEAA);
        Add("Glutamic acid", n.GlutamicAcid);

        if (Product.SpecialName.Length > 0)
            Add(Product.SpecialName, n.Special);

        // Caffeine / citrulline / beta alanine are tiles only (not in the label table).

        return rows;
    }

    // Copies every changeable value from another drink (never Id or Image).
    public void ResetTo(DrinkData source)
    {
        Category = source.Category;
        Enabled = source.Enabled;
        Name = source.Name;
        Price = source.Price;
        NutritionEnabled = source.NutritionEnabled;
        Ingredients = source.Ingredients;
        Nutrition.CopyFrom(source.Nutrition);
    }
}

public class DrinkSaveNutrition
{
    public string? Serving { get; set; }
    public string? Protein { get; set; }
    public string? Calories { get; set; }
    public string? BCAA { get; set; }
    public string? TotalSugars { get; set; }

    // New fields: old drinks.json files do not have them, they stay null and the defaults are used.
    public string? Scoop { get; set; }
    public string? Carbs { get; set; }
    public string? AddedSugars { get; set; }
    public string? Fat { get; set; }
    public string? SatFat { get; set; }
    public string? TransFat { get; set; }
    public string? Cholesterol { get; set; }
    public string? Sodium { get; set; }
    public string? Fibre { get; set; }
    public string? EAA { get; set; }
    public string? SEAA { get; set; }
    public string? NEAA { get; set; }
    public string? GlutamicAcid { get; set; }
    public string? Special { get; set; }
    public string? Caffeine { get; set; }
    public string? Citrulline { get; set; }
    public string? BetaAlanine { get; set; }
    public string? Creatine { get; set; }
}

public class DrinkSaveData
{
    // No Id here on purpose: the Drink ID is fixed and is never saved or changed.
    public bool? Enabled { get; set; }

    // Saved category (null = the factory category from DrinkDefaults).
    public string? Category { get; set; }

    public string? Name { get; set; }
    public string? Price { get; set; }
    public bool? NutritionEnabled { get; set; }
    public string? Ingredients { get; set; }
    public DrinkSaveNutrition? Nutrition { get; set; }
}

public class DrinksSaveFile
{
    public string AdminPassword { get; set; } =
        AdminPasswordDefaults.DefaultPassword;

    public DrinkSaveData? Drink1 { get; set; }
    public DrinkSaveData? Drink2 { get; set; }
    public DrinkSaveData? Drink3 { get; set; }
    public DrinkSaveData? Drink4 { get; set; }
    public DrinkSaveData? Drink5 { get; set; }
    public DrinkSaveData? Drink6 { get; set; }
    public DrinkSaveData? Drink7 { get; set; }
    public DrinkSaveData? Drink8 { get; set; }

    public bool PaymentEnabled { get; set; } = true;
    public string MerchantId { get; set; } = "";
    public string RazorpayKeyId { get; set; } = "";
    public string RazorpayKeySecret { get; set; } = "";
    public string PaymentProvider { get; set; } = "PhonePe";

    public bool MilkEnabled { get; set; } = true;
    public string MilkPrice { get; set; } = "10";

    public string MachineId { get; set; } = "";
    public string MachineName { get; set; } = "";

    public int Drink1Stock { get; set; } = 0;
    public int Drink2Stock { get; set; } = 0;
    public int Drink3Stock { get; set; } = 0;
    public int Drink4Stock { get; set; } = 0;
    public int Drink5Stock { get; set; } = 0;
    public int Drink6Stock { get; set; } = 0;
    public int Drink7Stock { get; set; } = 0;
    public int Drink8Stock { get; set; } = 0;

    public int MilkStock { get; set; } = 0;

    public string ServiceContactNumber { get; set; } = "+91 98765 43210";
    public string ControllerIp { get; set; } = "127.0.0.1";
    public double[]? CalibrationTimings { get; set; }

    // Admin switch: true = the out-of-service screen replaces every screen.
    public bool OutOfService { get; set; } = false;
}

// Factory defaults for the 8 drinks (used at start and when settings are reset).
// Label values come from the manufacturer labels. PLACEHOLDER marks data still to be replaced.
public static class DrinkDefaults
{
    private const string Whey = "Whey protein concentrate (86%), cocoa powder, inulin, nature-identical flavours, " +
                                "lecithin, MB EnzymePro®, salt, bromelain and sucralose.";

    // Rich Chocolate label, 1 scoop (36 g).
    private static DrinkNutrition RichChocolateLabel() => new DrinkNutrition
    {
        Serving = "1 scoop (36 g)",
        Scoop = "36 g",
        Protein = "25 g",
        Calories = "144.08 kcal",
        Carbs = "6.51 g",
        TotalSugars = "0.56 g",
        AddedSugars = "0 g",
        Fat = "2.24 g",
        SatFat = "1.13 g",
        TransFat = "<0.004 g",
        Cholesterol = "29.87 mg",
        Sodium = "148.87 mg",
        Fibre = "1.48 g",
        BCAA = "5.51 g",
        EAA = "11.75 g",
        SEAA = "3.8 g",
        NEAA = "9.45 g",
        GlutamicAcid = "4.38 g",
        Special = "189 mg"
    };

    // Yeast Protein Rich Chocolate label, 1 scoop (36 g).
    private static DrinkNutrition YeastLabel() => new DrinkNutrition
    {
        Serving = "1 scoop (36 g)",
        Scoop = "36 g",
        Protein = "26 g",
        Calories = "149.49 kcal",
        Carbs = "6.49 g",
        TotalSugars = "<0.09 g",
        AddedSugars = "0 g",
        Fat = "2.2 g",
        SatFat = "1.49 g",
        TransFat = "<0.004 g",
        Cholesterol = "<1.8 mg",
        Sodium = "197.7 mg",
        BCAA = "5.28 g",
        EAA = "11.72 g",
        SEAA = "5.23 g",
        NEAA = "9.05 g",
        GlutamicAcid = "3.23 g",
        Special = "482.04 mg"
    };

    private static DrinkData Make(
        int id,
        string category,
        string name,
        string price,
        string ingredients,
        DrinkNutrition nutrition,
        bool enabled = true)
    {
        return new DrinkData
        {
            Id = id,
            Category = category,
            Enabled = enabled,
            Name = name,
            Image = "avares://GymLo/Assets/Image/Drink" + id + ".png",
            Price = price,
            NutritionEnabled = true,
            Ingredients = ingredients,
            Nutrition = nutrition
        };
    }

    public static DrinkData Create(int id)
    {
        switch (id)
        {
            // ---------- PROTEIN: Biozyme Performance Whey (4 flavours), Rs 149 per scoop ----------
            case 1:
                return Make(1, DrinkCategories.Protein, "Rich Chocolate", "149", Whey,
                    RichChocolateLabel());

            case 2:
                {
                    // French Vanilla Creme: values from the earlier MIORA data (no full label yet).
                    var n = new DrinkNutrition
                    {
                        Serving = "1 scoop (36 g)",
                        Scoop = "36 g",
                        Protein = "25 g",
                        Calories = "141.8 kcal",
                        Carbs = "7.6 g",
                        TotalSugars = "4.0 g",
                        AddedSugars = "0 g",
                        Fat = "1.2 g",
                        SatFat = "0.6 g",
                        TransFat = "<0.01 g",
                        Cholesterol = "30.5 mg",
                        Sodium = "128.5 mg",
                        BCAA = "6.10 g"
                    };
                    return Make(2, DrinkCategories.Protein, "French Vanilla Creme", "149", "", n);
                }

            // PLACEHOLDER: Rich Chocolate label values until the real labels are sent.
            case 3:
                return Make(3, DrinkCategories.Protein, "Blue Tokai Coffee", "149", "",
                    RichChocolateLabel());
            case 4:
                return Make(4, DrinkCategories.Protein, "Chocolate Hazelnut", "149", "",
                    RichChocolateLabel());

            // ---------- PRE-WORKOUT: WrathX Fruit Fury, Rs 29 per 6 g ----------
            // Values are for the 18 g label scoop; the 6-15 g sizes are scaled down.
            case 5:
                return Make(5, DrinkCategories.PreWorkout, "Fruit Fury", "29", "",
                    new DrinkNutrition
                    {
                        Serving = "1 level scoop (18 g)",
                        Scoop = "18 g",
                        Protein = "0 g",
                        Calories = "5.75 kcal",
                        Carbs = "1.345 g",
                        TotalSugars = "<0.045 g",
                        AddedSugars = "0 g",
                        Fat = "0.04 g",
                        Sodium = "76.08 mg",
                        Caffeine = "200 mg",
                        Citrulline = "8 g",
                        BetaAlanine = "3.5 g"
                    });

            // ---------- CREATINE: CreAMP Unflavoured, Rs 19 per scoop ----------
            case 6:
                return Make(6, DrinkCategories.Creatine, "Unflavoured", "19", "",
                    new DrinkNutrition
                    {
                        Serving = "1 level scoop (3 g)",
                        Scoop = "3 g",
                        Creatine = "3 g",
                        Calories = "0.09 kcal",
                        TotalSugars = "0 g"
                    });

            // ---------- YEAST PROTEIN: Rich Chocolate, Rs 89 per scoop ----------
            case 7:
                return Make(7, DrinkCategories.YeastProtein, "Rich Chocolate", "89", "",
                    YeastLabel());

            // ---------- DRINK 8: not used, always disabled ----------
            case 8:
                return Make(8, DrinkCategories.YeastProtein, "Not used", "0", "",
                    YeastLabel(), enabled: false);

            default:
                throw new ArgumentOutOfRangeException(nameof(id));
        }
    }
}

public static class Drink
{
    // Drinks that are switched off whatever drinks.json or the admin page says.
    public static readonly int[] UnusedIds = { 8 };

    public static bool IsUnused(int id) => UnusedIds.Contains(id);

    public static readonly DrinkData First = DrinkDefaults.Create(1);
    public static readonly DrinkData Second = DrinkDefaults.Create(2);
    public static readonly DrinkData Third = DrinkDefaults.Create(3);
    public static readonly DrinkData Fourth = DrinkDefaults.Create(4);
    public static readonly DrinkData Fifth = DrinkDefaults.Create(5);
    public static readonly DrinkData Sixth = DrinkDefaults.Create(6);
    public static readonly DrinkData Seventh = DrinkDefaults.Create(7);
    public static readonly DrinkData Eighth = DrinkDefaults.Create(8);

    // All 8 drinks in ID order.
    public static DrinkData[] All => new[]
    {
        First, Second, Third, Fourth, Fifth, Sixth, Seventh, Eighth
    };

    public static DrinkData? GetById(int id)
    {
        return All.FirstOrDefault(d => d.Id == id);
    }

    // Flavours of one category in ID order (switched-off drinks are left out).
    public static List<DrinkData> GetByCategory(string category)
    {
        return All
            .Where(d => d.Enabled &&
                        !IsUnused(d.Id) &&
                        string.Equals(d.Category, category, StringComparison.OrdinalIgnoreCase))
            .OrderBy(d => d.Id)
            .ToList();
    }

    // "4 options" / "1 option" on the flavour title row.
    public static string OptionsText(string category)
    {
        int count = GetByCategory(category).Count;
        return count == 1 ? "1 option" : $"{count} options";
    }
}

public static class Drinks
{
    private static readonly string ConfigFile =
        Path.Combine(AppContext.BaseDirectory, "drinks.json");

    private static DrinksSaveFile _savedData = new DrinksSaveFile();

    // Add-ons on the Protein page reuse the price and stock of the stand-alone drinks.
    public const int PreWorkoutDrinkId = 5;   // WrathX
    public const int CreatineDrinkId = 6;     // CreAMP

    // ADMIN PASSWORD: FIXED PROPERTY
    public static string AdminPassword =>
        string.IsNullOrWhiteSpace(_savedData.AdminPassword)
            ? AdminPasswordDefaults.DefaultPassword
            : _savedData.AdminPassword;

    public static bool SetAdminPassword(string newPassword)
    {
        if (string.IsNullOrWhiteSpace(newPassword) ||
            newPassword.Length != 4)
            return false;

        foreach (char c in newPassword)
        {
            if (c < '0' || c > '9')
                return false;
        }

        string oldPassword = _savedData.AdminPassword;

        _savedData.AdminPassword = newPassword;

        if (SaveJson())
            return true;

        _savedData.AdminPassword = oldPassword;
        return false;
    }

    public static bool PaymentEnabled => _savedData.PaymentEnabled;

    public static string MerchantId => _savedData.MerchantId ?? "";

    public static string RazorpayKeyId =>
        _savedData.RazorpayKeyId?.Trim() ?? "";

    public static string RazorpayKeySecret =>
        _savedData.RazorpayKeySecret?.Trim() ?? "";

    public static string PaymentProvider =>
        string.Equals(
            _savedData.PaymentProvider,
            "Razorpay",
            StringComparison.OrdinalIgnoreCase)
            ? "Razorpay"
            : "PhonePe";

    public static string MachineId => _savedData.MachineId ?? "";

    public static string MachineName => _savedData.MachineName ?? "";

    // ---------------- MILK (unchanged: same logic as before) ----------------

    public static bool MilkEnabled => _savedData.MilkEnabled;

    public static string MilkPrice
    {
        get
        {
            if (!double.TryParse(_savedData.MilkPrice, out double price))
                return "0";

            if (price < 0)
                return "0";

            return price.ToString("0.##");
        }
    }

    // Milk nutrition is not counted on the product page (see ShakeText.MilkNote).
    public static readonly MilkNutrition Milk = new MilkNutrition
    {
        Protein = 3.2,
        Calories = 61,
        BCAA = 0.5,
        TotalSugars = 5.0
    };

    static Drinks()
    {
        Load();
    }

    public static void Load()
    {
        try
        {
            _savedData = new DrinksSaveFile();

            if (!File.Exists(ConfigFile))
                return;

            string json = File.ReadAllText(ConfigFile);

            if (string.IsNullOrWhiteSpace(json))
                return;

            DrinksSaveFile? loaded =
                JsonSerializer.Deserialize<DrinksSaveFile>(json);

            if (loaded == null)
                return;

            _savedData = loaded;

            // USE DEFAULT IF PASSWORD IS MISSING OR EMPTY
            if (string.IsNullOrWhiteSpace(_savedData.AdminPassword))
            {
                _savedData.AdminPassword =
                    AdminPasswordDefaults.DefaultPassword;
            }

            _savedData.MerchantId ??= "";
            _savedData.RazorpayKeyId ??= "";
            _savedData.RazorpayKeySecret ??= "";
            _savedData.PaymentProvider ??= "PhonePe";
            _savedData.MachineId ??= "";
            _savedData.MachineName ??= "";
            _savedData.ControllerIp ??= "127.0.0.1";
            _savedData.ServiceContactNumber ??= "+91 98765 43210";

            NormalizeMilkPrice();

            ResetRuntimeToDefaults();
            ApplyAllSavedData();
        }
        catch
        {
            _savedData = new DrinksSaveFile();
        }
    }

    private static void ApplyAllSavedData()
    {
        for (int id = 1; id <= 8; id++)
        {
            DrinkData? drink = Drink.GetById(id);

            if (drink == null)
                continue;

            ApplySavedData(drink, GetSavedData(id));

            // Unused drinks stay off even if the saved file switched them on.
            if (Drink.IsUnused(id))
                drink.Enabled = false;
        }
    }

    private static void NormalizeMilkPrice()
    {
        if (string.IsNullOrWhiteSpace(_savedData.MilkPrice))
        {
            _savedData.MilkPrice = "0";
            return;
        }

        if (!double.TryParse(_savedData.MilkPrice, out double price))
        {
            _savedData.MilkPrice = "0";
            return;
        }

        if (price < 0)
        {
            _savedData.MilkPrice = "0";
            return;
        }

        _savedData.MilkPrice = price.ToString("0.##");
    }

    // Saved value if there is one, otherwise the value already on the drink.
    private static string Pick(string? saved, string current) =>
        string.IsNullOrWhiteSpace(saved) ? current : saved;

    private static void ApplySavedData(
        DrinkData drink,
        DrinkSaveData? saved)
    {
        if (saved == null)
            return;

        if (saved.Enabled.HasValue)
            drink.Enabled = saved.Enabled.Value;

        // Category: only accepted if it is one of the 4 real categories
        string? category = DrinkCategories.Normalize(saved.Category);
        if (category != null)
            drink.Category = category;

        drink.Name = Pick(saved.Name, drink.Name);
        drink.Price = Pick(saved.Price, drink.Price);
        drink.Ingredients = Pick(saved.Ingredients, drink.Ingredients);

        if (saved.NutritionEnabled.HasValue)
            drink.NutritionEnabled = saved.NutritionEnabled.Value;

        DrinkSaveNutrition? s = saved.Nutrition;

        if (s == null)
            return;

        DrinkNutrition n = drink.Nutrition;

        n.Serving = Pick(s.Serving, n.Serving);
        n.Protein = Pick(s.Protein, n.Protein);
        n.Calories = Pick(s.Calories, n.Calories);
        n.BCAA = Pick(s.BCAA, n.BCAA);
        n.TotalSugars = Pick(s.TotalSugars, n.TotalSugars);

        n.Scoop = Pick(s.Scoop, n.Scoop);
        n.Carbs = Pick(s.Carbs, n.Carbs);
        n.AddedSugars = Pick(s.AddedSugars, n.AddedSugars);
        n.Fat = Pick(s.Fat, n.Fat);
        n.SatFat = Pick(s.SatFat, n.SatFat);
        n.TransFat = Pick(s.TransFat, n.TransFat);
        n.Cholesterol = Pick(s.Cholesterol, n.Cholesterol);
        n.Sodium = Pick(s.Sodium, n.Sodium);
        n.Fibre = Pick(s.Fibre, n.Fibre);
        n.EAA = Pick(s.EAA, n.EAA);
        n.SEAA = Pick(s.SEAA, n.SEAA);
        n.NEAA = Pick(s.NEAA, n.NEAA);
        n.GlutamicAcid = Pick(s.GlutamicAcid, n.GlutamicAcid);
        n.Special = Pick(s.Special, n.Special);
        n.Caffeine = Pick(s.Caffeine, n.Caffeine);
        n.Citrulline = Pick(s.Citrulline, n.Citrulline);
        n.BetaAlanine = Pick(s.BetaAlanine, n.BetaAlanine);
        n.Creatine = Pick(s.Creatine, n.Creatine);
    }

    public static DrinkSaveData? GetSavedData(int drinkId)
    {
        return drinkId switch
        {
            1 => _savedData.Drink1,
            2 => _savedData.Drink2,
            3 => _savedData.Drink3,
            4 => _savedData.Drink4,
            5 => _savedData.Drink5,
            6 => _savedData.Drink6,
            7 => _savedData.Drink7,
            8 => _savedData.Drink8,
            _ => null
        };
    }

    private static bool SetSavedData(int drinkId, DrinkSaveData saved)
    {
        switch (drinkId)
        {
            case 1: _savedData.Drink1 = saved; return true;
            case 2: _savedData.Drink2 = saved; return true;
            case 3: _savedData.Drink3 = saved; return true;
            case 4: _savedData.Drink4 = saved; return true;
            case 5: _savedData.Drink5 = saved; return true;
            case 6: _savedData.Drink6 = saved; return true;
            case 7: _savedData.Drink7 = saved; return true;
            case 8: _savedData.Drink8 = saved; return true;
            default: return false;
        }
    }

    private static string? Keep(string? incoming, string? existing) =>
        string.IsNullOrWhiteSpace(incoming) ? existing : incoming.Trim();

    // Copies every non-blank value from "source" into "target".
    private static void MergeNutrition(DrinkSaveNutrition target, DrinkSaveNutrition? source)
    {
        if (source == null)
            return;

        target.Serving = Keep(source.Serving, target.Serving);
        target.Protein = Keep(source.Protein, target.Protein);
        target.Calories = Keep(source.Calories, target.Calories);
        target.BCAA = Keep(source.BCAA, target.BCAA);
        target.TotalSugars = Keep(source.TotalSugars, target.TotalSugars);
        target.Scoop = Keep(source.Scoop, target.Scoop);
        target.Carbs = Keep(source.Carbs, target.Carbs);
        target.AddedSugars = Keep(source.AddedSugars, target.AddedSugars);
        target.Fat = Keep(source.Fat, target.Fat);
        target.SatFat = Keep(source.SatFat, target.SatFat);
        target.TransFat = Keep(source.TransFat, target.TransFat);
        target.Cholesterol = Keep(source.Cholesterol, target.Cholesterol);
        target.Sodium = Keep(source.Sodium, target.Sodium);
        target.Fibre = Keep(source.Fibre, target.Fibre);
        target.EAA = Keep(source.EAA, target.EAA);
        target.SEAA = Keep(source.SEAA, target.SEAA);
        target.NEAA = Keep(source.NEAA, target.NEAA);
        target.GlutamicAcid = Keep(source.GlutamicAcid, target.GlutamicAcid);
        target.Special = Keep(source.Special, target.Special);
        target.Caffeine = Keep(source.Caffeine, target.Caffeine);
        target.Citrulline = Keep(source.Citrulline, target.Citrulline);
        target.BetaAlanine = Keep(source.BetaAlanine, target.BetaAlanine);
        target.Creatine = Keep(source.Creatine, target.Creatine);
    }

    // The Drink ID is fixed: it picks the drink but is never changed.
    // Same first 10 parameters as before, so the existing admin page still compiles.
    // "moreNutrition" carries the new label values (carbs, fat, sodium ...), blanks are ignored.
    public static bool SaveSelected(
        int drinkId,
        bool enabled,
        string? name,
        string? price,
        bool nutritionEnabled,
        string? serving,
        string? protein,
        string? calories,
        string? bcaa,
        string? sugars,
        string? ingredients = null,
        DrinkSaveNutrition? moreNutrition = null)
    {
        try
        {
            if (drinkId < 1 || drinkId > 8)
                return false;

            DrinkSaveData saved = GetSavedData(drinkId) ?? new DrinkSaveData();

            saved.Enabled = enabled;

            if (!string.IsNullOrWhiteSpace(name))
                saved.Name = name.Trim();

            if (!string.IsNullOrWhiteSpace(price))
                saved.Price = price.Trim();

            if (!string.IsNullOrWhiteSpace(ingredients))
                saved.Ingredients = ingredients.Trim();

            saved.NutritionEnabled = nutritionEnabled;

            saved.Nutrition ??= new DrinkSaveNutrition();

            MergeNutrition(saved.Nutrition, new DrinkSaveNutrition
            {
                Serving = serving,
                Protein = protein,
                Calories = calories,
                BCAA = bcaa,
                TotalSugars = sugars
            });

            MergeNutrition(saved.Nutrition, moreNutrition);

            if (!SetSavedData(drinkId, saved))
                return false;

            if (!SaveJson())
                return false;

            ResetRuntimeToDefaults();
            ApplyAllSavedData();

            return true;
        }
        catch
        {
            return false;
        }
    }

    // =====================================================================
    // Used by the drink edit page (details only, no nutrition values).
    //  - A blank text box is saved as null, so the factory default comes back.
    //  - A blank price is saved as null (default price).
    //  - A typed price that is not a valid number, or is negative, returns false.
    //  - The category is saved as the exact category name
    //    (an invalid or empty category is saved as null = factory category).
    //  - Nutrition values, stock and milk are not touched.
    // =====================================================================
    public static bool SaveDetails(
        int drinkId,
        bool enabled,
        string? name,
        string? category,
        string? price,
        string? ingredients,
        bool nutritionEnabled)
    {
        try
        {
            if (drinkId < 1 || drinkId > 8)
                return false;

            // Price: blank = default, otherwise it must be a valid number (0 or more).
            string? cleanPrice = null;

            if (!string.IsNullOrWhiteSpace(price))
            {
                if (!decimal.TryParse(
                        price.Trim(),
                        NumberStyles.Number,
                        CultureInfo.InvariantCulture,
                        out decimal parsedPrice) ||
                    parsedPrice < 0)
                {
                    return false;
                }

                cleanPrice = parsedPrice.ToString(
                    "0.##",
                    CultureInfo.InvariantCulture);
            }

            DrinkSaveData saved = GetSavedData(drinkId) ?? new DrinkSaveData();

            saved.Enabled = enabled;
            saved.Category = DrinkCategories.Normalize(category);
            saved.Name = string.IsNullOrWhiteSpace(name) ? null : name.Trim();
            saved.Price = cleanPrice;
            saved.Ingredients = string.IsNullOrWhiteSpace(ingredients) ? null : ingredients.Trim();
            saved.NutritionEnabled = nutritionEnabled;

            if (!SetSavedData(drinkId, saved))
                return false;

            if (!SaveJson())
                return false;

            ResetRuntimeToDefaults();
            ApplyAllSavedData();

            return true;
        }
        catch
        {
            return false;
        }
    }

    public static bool SetPaymentEnabled(bool enabled)
    {
        try
        {
            _savedData.PaymentEnabled = enabled;
            return SaveJson();
        }
        catch
        {
            return false;
        }
    }

    public static bool SetMerchantId(string? merchantId)
    {
        try
        {
            _savedData.MerchantId = merchantId?.Trim() ?? "";
            return SaveJson();
        }
        catch
        {
            return false;
        }
    }

    public static bool SetPaymentSettings(
        string? paymentProvider,
        string? accountId)
    {
        return SetPaymentSettings(
            paymentProvider,
            accountId,
            paymentProvider == "Razorpay" ? accountId : null,
            null);
    }

    public static bool SetPaymentSettings(
        string? paymentProvider,
        string? accountId,
        string? razorpayKeyId,
        string? razorpayKeySecret)
    {
        string normalizedProvider =
            string.Equals(
                paymentProvider,
                "Razorpay",
                StringComparison.OrdinalIgnoreCase)
                ? "Razorpay"
                : string.Equals(
                    paymentProvider,
                    "PhonePe",
                    StringComparison.OrdinalIgnoreCase)
                    ? "PhonePe"
                    : "";

        if (string.IsNullOrEmpty(normalizedProvider))
            return false;

        string previousProvider = _savedData.PaymentProvider ?? "PhonePe";
        string previousAccountId = _savedData.MerchantId ?? "";
        string previousRazorpayKeyId = _savedData.RazorpayKeyId ?? "";
        string previousRazorpayKeySecret = _savedData.RazorpayKeySecret ?? "";

        _savedData.PaymentProvider = normalizedProvider;
        _savedData.MerchantId = accountId?.Trim() ?? "";

        if (normalizedProvider == "Razorpay")
        {
            _savedData.RazorpayKeyId = razorpayKeyId?.Trim() ?? "";
            _savedData.RazorpayKeySecret = razorpayKeySecret?.Trim() ?? "";
        }

        if (SaveJson())
            return true;

        _savedData.PaymentProvider = previousProvider;
        _savedData.MerchantId = previousAccountId;
        _savedData.RazorpayKeyId = previousRazorpayKeyId;
        _savedData.RazorpayKeySecret = previousRazorpayKeySecret;
        return false;
    }

    public static bool SetVMMSettings(
        string? machineId,
        string? machineName)
    {
        try
        {
            _savedData.MachineId = machineId?.Trim() ?? "";
            _savedData.MachineName = machineName?.Trim() ?? "";
            return SaveJson();
        }
        catch
        {
            return false;
        }
    }

    public static bool SetMilkEnabled(bool enabled)
    {
        try
        {
            _savedData.MilkEnabled = enabled;
            return SaveJson();
        }
        catch
        {
            return false;
        }
    }

    public static bool SetMilkPrice(string? price)
    {
        try
        {
            double finalPrice = 0;

            if (!string.IsNullOrWhiteSpace(price) &&
                double.TryParse(price.Trim(), out double parsed) &&
                parsed >= 0)
            {
                finalPrice = parsed;
            }

            _savedData.MilkPrice = finalPrice.ToString("0.##");
            return SaveJson();
        }
        catch
        {
            return false;
        }
    }

    // ---------------- PRICE ----------------

    private static double ParsePrice(string? text)
    {
        if (!double.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out double value) ||
            value < 0)
            return 0;

        return value;
    }

    // How many "first scoops" a size is worth.
    //   CreAMP : 1 scoop = 1,  2 scoops = 2,  3 scoops = 3
    //   Whey   : 1 scoop = 1,  1.5 scoops = 1.5,  2 scoops = 2
    //   WrathX : 3 g = 1,  6 g = 2,  9 g = 3,  12 g = 4,  15 g = 5
    public static double PriceUnits(DrinkData drink, double scoopMultiplier)
    {
        List<ScoopOption> options = drink.Product.ScoopOptions;
        double first = options.Count > 0 ? options[0].Multiplier : 1.0;

        if (first <= 0)
            return scoopMultiplier;

        return Math.Round(scoopMultiplier / first, 4, MidpointRounding.AwayFromZero);
    }

    // Price of one scoop size only (no milk, no add-ons), e.g. for a price line on each scoop card.
    //   1 scoop = Rs 15  ->  2 scoops = Rs 30,  1.5 scoops = Rs 22.5 -> Rs 23
    public static double ScoopPrice(DrinkData drink, double scoopMultiplier)
    {
        double unitPrice = ParsePrice(drink.Price);
        double total = unitPrice * PriceUnits(drink, scoopMultiplier);
        return Math.Round(total, 0, MidpointRounding.AwayFromZero);
    }

    // Price of the order.
    //   scoopMultiplier : the selected ScoopOption.Multiplier (1 = label scoop).
    //                     Price = first-scoop price x number of first scoops, rounded to the rupee (0.5 rounds up).
    //   Milk            : same logic as before (drink price + milk price).
    //   addCreatine     : + price of one CreAMP scoop (Protein products only, not together with milk).
    //   addPreWorkout   : + price of the first WrathX size (Protein products only).
    public static string GetOrderPrice(
        DrinkData drink,
        string baseType,
        double scoopMultiplier = 1.0,
        bool addCreatine = false,
        bool addPreWorkout = false)
    {
        double total = ScoopPrice(drink, scoopMultiplier);

        bool milk = string.Equals(baseType, "Milk", StringComparison.OrdinalIgnoreCase);

        if (milk)
            total += ParsePrice(MilkPrice);

        if (drink.Product.AllowsAddOns)
        {
            if (addCreatine)
                total += AddOnPrice(CreatineDrinkId);

            if (addPreWorkout)
                total += AddOnPrice(PreWorkoutDrinkId);
        }

        return total.ToString("0.##", CultureInfo.InvariantCulture);
    }

    // "+ Rs 19" / "+ Rs 29": the price of the first size of that stand-alone drink.
    public static double AddOnPrice(int drinkId)
    {
        DrinkData? drink = Drink.GetById(drinkId);
        return drink == null ? 0 : ParsePrice(drink.Price);
    }

    private static bool SaveJson()
    {
        try
        {
            NormalizeMilkPrice();

            _savedData.MerchantId =
                _savedData.MerchantId?.Trim() ?? "";

            JsonSerializerOptions options = new JsonSerializerOptions
            {
                WriteIndented = true,
                DefaultIgnoreCondition =
                    JsonIgnoreCondition.WhenWritingNull
            };

            string json = JsonSerializer.Serialize(_savedData, options);
            string temporaryFile = ConfigFile + ".tmp";

            File.WriteAllText(temporaryFile, json);

            if (File.Exists(ConfigFile))
            {
                File.Replace(temporaryFile, ConfigFile, null);
            }
            else
            {
                File.Move(temporaryFile, ConfigFile);
            }

            return true;
        }
        catch
        {
            return false;
        }
    }

    // Puts all 8 drinks back to the factory values from DrinkDefaults.
    private static void ResetRuntimeToDefaults()
    {
        foreach (DrinkData drink in Drink.All)
        {
            drink.ResetTo(DrinkDefaults.Create(drink.Id));
        }
    }

    public static bool Save()
    {
        try
        {
            return SaveJson();
        }
        catch
        {
            return false;
        }
    }

    public static void DeleteSavedConfiguration()
    {
        try
        {
            if (File.Exists(ConfigFile))
                File.Delete(ConfigFile);

            _savedData = new DrinksSaveFile();
            ResetRuntimeToDefaults();
        }
        catch
        {
        }
    }

    // ---------------- STOCK ----------------

    public static int GetStock(int drinkId)
    {
        return drinkId switch
        {
            1 => _savedData.Drink1Stock,
            2 => _savedData.Drink2Stock,
            3 => _savedData.Drink3Stock,
            4 => _savedData.Drink4Stock,
            5 => _savedData.Drink5Stock,
            6 => _savedData.Drink6Stock,
            7 => _savedData.Drink7Stock,
            8 => _savedData.Drink8Stock,
            _ => 0
        };
    }

    public static int GetMilkStock()
    {
        return _savedData.MilkStock;
    }

    public static bool SetMilkStock(int quantity)
    {
        if (quantity < 0)
            return false;

        try
        {
            _savedData.MilkStock = quantity;
            return SaveJson();
        }
        catch
        {
            return false;
        }
    }

    public static bool ReduceMilkStock()
    {
        int stock = GetMilkStock();

        if (stock <= 0)
            return false;

        return SetMilkStock(stock - 1);
    }

    public static bool SetStock(int drinkId, int quantity)
    {
        if (quantity < 0)
            return false;

        switch (drinkId)
        {
            case 1: _savedData.Drink1Stock = quantity; break;
            case 2: _savedData.Drink2Stock = quantity; break;
            case 3: _savedData.Drink3Stock = quantity; break;
            case 4: _savedData.Drink4Stock = quantity; break;
            case 5: _savedData.Drink5Stock = quantity; break;
            case 6: _savedData.Drink6Stock = quantity; break;
            case 7: _savedData.Drink7Stock = quantity; break;
            case 8: _savedData.Drink8Stock = quantity; break;
            default: return false;
        }

        return SaveJson();
    }

    public static bool ReduceStock(int drinkId)
    {
        int stock = GetStock(drinkId);

        if (drinkId < 1 || drinkId > 8 || stock <= 0)
            return false;

        return SetStock(drinkId, stock - 1);
    }

    // ---------------- STATUS AND HELPERS FOR THE NEW SCREENS ----------------

    // A drink can be ordered: switched on, not an unused slot, and stock above zero.
    public static bool IsInStock(DrinkData? drink)
    {
        return drink != null &&
               drink.Enabled &&
               !Drink.IsUnused(drink.Id) &&
               GetStock(drink.Id) > 0;
    }

    // True when no drink can be ordered at all.
    public static bool AllOutOfStock => !Drink.All.Any(IsInStock);

    // A category card is tappable only while at least one of its flavours can be ordered.
    public static bool IsCategoryAvailable(string category)
    {
        return Drink.GetByCategory(category).Any(IsInStock);
    }

    // Admin switch: the machine is turned off (fault, no cups, no water, no network ...).
    public static bool OutOfServiceSwitch => _savedData.OutOfService;

    public static string ServiceContactNumber =>
        string.IsNullOrWhiteSpace(_savedData.ServiceContactNumber)
            ? "+91 98765 43210"
            : _savedData.ServiceContactNumber;

    public static bool SetServiceContactNumber(string number)
    {
        _savedData.ServiceContactNumber = number?.Trim() ?? "+91 98765 43210";
        return SaveJson();
    }

    public static string ControllerIp =>
        string.IsNullOrWhiteSpace(_savedData.ControllerIp)
            ? "127.0.0.1"
            : _savedData.ControllerIp.Trim();

    public static bool SetControllerIp(string? ip)
    {
        _savedData.ControllerIp = string.IsNullOrWhiteSpace(ip) ? "127.0.0.1" : ip.Trim();
        return SaveJson();
    }

    public static double[] GetSavedCalibration()
    {
        if (_savedData.CalibrationTimings != null && _savedData.CalibrationTimings.Length == 16)
        {
            return (double[])_savedData.CalibrationTimings.Clone();
        }
        return new double[] { 9.0, 9.0, 9.0, 9.0, 9.0, 9.0, 9.0, 9.0, 17.0, 17.0, 17.0, 17.0, 17.0, 17.0, 17.0, 17.0 };
    }

    public static bool SetSavedCalibration(double[] timings)
    {
        if (timings == null || timings.Length != 16)
            return false;

        _savedData.CalibrationTimings = (double[])timings.Clone();
        return SaveJson();
    }

    public static bool SetOutOfService(bool value)
    {
        try
        {
            _savedData.OutOfService = value;
            return SaveJson();
        }
        catch
        {
            return false;
        }
    }

    // The out-of-service screen shows when the admin switched it on, or when every drink is out of stock.
    public static bool IsOutOfService => _savedData.OutOfService || AllOutOfStock;

    // "With milk" can be chosen only while milk is switched on and in stock (milk logic itself is unchanged).
    public static bool MilkAvailable => MilkEnabled && GetMilkStock() > 0;

    // The Creatine / Pre-workout add-on cards: available while the stand-alone drink can be ordered.
    public static bool CreatineAddOnAvailable => IsInStock(Drink.GetById(CreatineDrinkId));
    public static bool PreWorkoutAddOnAvailable => IsInStock(Drink.GetById(PreWorkoutDrinkId));

    // Creatine and milk can both be selected independently for protein drinks.
    public static bool CanCombineAddOns(bool milk, bool creatine) => true;

    // Lowest price among drinks that can be ordered (first-size price, 0 if none).
    public static string LowestInStockPrice()
    {
        double lowest = double.MaxValue;

        foreach (DrinkData drink in Drink.All)
        {
            if (!IsInStock(drink))
                continue;

            double price = ParsePrice(drink.Price);

            if (price < lowest)
                lowest = price;
        }

        return lowest == double.MaxValue
            ? "0"
            : lowest.ToString("0.##", CultureInfo.InvariantCulture);
    }
}

public static class CurrentOrder
{
    public static int DrinkId { get; private set; }

    // The flavour, e.g. "Rich Chocolate".
    public static string DrinkName { get; private set; } = "";

    // The product, e.g. "Biozyme Performance Whey".
    public static string ProductName { get; private set; } = "";

    public static string Base { get; private set; } = "Water";

    public static string WaterType { get; private set; } = "Child Water";

    public static string ScoopLabel { get; private set; } = "";

    public static double ScoopMultiplier { get; private set; } = 1.0;

    public static double ScoopSize { get; private set; } = 1.0;

    public static bool AddCreatine { get; private set; }

    public static bool AddPreWorkout { get; private set; }

    public static string Price { get; private set; } = "0";

    public static string OrderId { get; private set; } = "-";

    public static DrinkData? Drink { get; private set; }

    /// <summary>
    /// Gets the formatted display name of the currently selected drink.
    /// </summary>
    public static string SelectedDrinkName
    {
        get
        {
            if (Drink != null)
                return Drink.DisplayName;

            if (DrinkId == 6)
                return !string.IsNullOrWhiteSpace(ProductName) ? ProductName : "Creatine Monohydrate CreAMP";

            if (!string.IsNullOrWhiteSpace(ProductName) && !string.IsNullOrWhiteSpace(DrinkName))
                return $"{ProductName} • {DrinkName}";

            return !string.IsNullOrWhiteSpace(ProductName) ? ProductName : (!string.IsNullOrWhiteSpace(DrinkName) ? DrinkName : "-");
        }
    }

    // Old call: the product's default scoop, no add-ons. Still works for code that has not been updated.
    public static void SetOrder(DrinkData drink, string baseType)
    {
        SetOrder(drink, baseType, drink.Product.DefaultScoopIndex, false, false);
    }

    // New call from the product page: scoop size, optional extras, and water type.
    public static void SetOrder(
        DrinkData drink,
        string baseType,
        int scoopIndex,
        bool addCreatine,
        bool addPreWorkout,
        string waterType = "Child Water")
    {
        List<ScoopOption> options = drink.Product.ScoopOptions;
        ScoopOption scoop = options[Math.Clamp(scoopIndex, 0, options.Count - 1)];

        bool milk = string.Equals(baseType, "Milk", StringComparison.OrdinalIgnoreCase);
        bool extrasAllowed = drink.Product.AllowsAddOns;

        // Extras only where the product allows them (Creatine can be combined with Water or Milk).
        addCreatine = extrasAllowed && addCreatine;
        addPreWorkout = extrasAllowed && addPreWorkout;

        Drink = drink;
        DrinkId = drink.Id;
        DrinkName = drink.Name;
        ProductName = drink.Product.Name;
        Base = baseType;
        WaterType = string.IsNullOrWhiteSpace(waterType) ? "Child Water" : waterType;
        ScoopLabel = scoop.Label;
        ScoopMultiplier = scoop.Multiplier;
        ScoopSize = GymLo.Services.MachineBits.ParseScoopSize(scoop.Label, scoop.Multiplier);
        AddCreatine = addCreatine;
        AddPreWorkout = addPreWorkout;
        Price = Drinks.GetOrderPrice(drink, baseType, scoop.Multiplier, addCreatine, addPreWorkout);
    }

    public static void SetOrderId(string? apiOrderId)
    {
        OrderId = string.IsNullOrWhiteSpace(apiOrderId)
            ? "-"
            : apiOrderId.Trim();
    }

    public static void Clear()
    {
        Drink = null;
        DrinkId = 0;
        DrinkName = "";
        ProductName = "";
        Base = "Water";
        WaterType = "Child Water";
        ScoopLabel = "";
        ScoopMultiplier = 1.0;
        ScoopSize = 1.0;
        AddCreatine = false;
        AddPreWorkout = false;
        Price = "0";
        OrderId = "-";
    }

    public static void SetScoopSize(double size)
    {
        if (size > 0)
            ScoopSize = size;
    }
}
