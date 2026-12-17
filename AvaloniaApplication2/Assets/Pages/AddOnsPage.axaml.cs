using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using AvaloniaApplication2.Services;

namespace AvaloniaApplication2.Assets.Pages
{
    // Product page for one category (Protein, Pre-Workout, Creatine, Yeast Protein).
    // The selection screen does not scroll. "Full nutrition & ingredients" opens as a popup:
    // only the popup body scrolls, the CLOSE button stays fixed at the bottom.
    //
    // Use:
    //   addOnsPage.Load(DrinkCategories.Protein);
    //   addOnsPage.BackRequested     += () => ShowCategories();
    //   addOnsPage.ContinueRequested += () => ShowPaymentMode();   // CurrentOrder is already filled
    public partial class AddOnsPage : UserControl
    {
        public event Action? BackRequested;
        public event Action? ContinueRequested;

        private const string LogoUri = "avares://AvaloniaApplication2/Assets/Image/GymloLogo.png";

        // ---------------- colours ----------------
        private static readonly IBrush Ink = Brush.Parse("#F2F5EF");
        private static readonly IBrush Grey = Brush.Parse("#B8C2B0");
        private static readonly IBrush DarkGreen = Brush.Parse("#A3FF00");
        private static readonly IBrush LabelGreen = Brush.Parse("#A3FF00");
        private static readonly IBrush CardBg = Brush.Parse("#111711");
        private static readonly IBrush CardBorder = Brush.Parse("#35442A");
        private static readonly IBrush SelectedBg = Brush.Parse("#1B2815");
        private static readonly IBrush SelectedBorder = Brush.Parse("#A3FF00");
        private static readonly IBrush TableHeaderBg = Brush.Parse("#182416");
        private static readonly IBrush Line = Brush.Parse("#35442A");

        private static readonly FontFamily Heavy = new FontFamily("Arial Black, Arial");

        // ---------------- state ----------------
        private string _category = DrinkCategories.Protein;
        private List<DrinkData> _flavours = new();
        private DrinkData? _drink;
        private int _scoopIndex;
        private bool _milk;
        private bool _creatine;
        private string _waterType = "Child Water";

        private Bitmap? _logoBitmap;
        private Bitmap? _productBitmap;

        // True once Load() has filled the page. If the host never calls Load(),
        // the page loads itself from CurrentOrder when it appears on screen.
        private bool _loaded;

        public AddOnsPage()
        {
            InitializeComponent();

            BackButton.Click += (_, _) =>
            {
                CloseNutrition();
                BackRequested?.Invoke();
            };

            ContinueButton.Click += (_, _) => Continue();

            NutritionButton.Click += (_, _) => OpenNutrition();
            NutritionCloseButton.Click += (_, _) => CloseNutrition();
            NutritionCloseX.Click += (_, _) => CloseNutrition();
            NutritionBackdrop.PointerPressed += (_, _) => CloseNutrition();

            LoadLogo();
        }

        private DrinkProduct Product => _drink?.Product ?? DrinkProducts.For(_category);

        private ScoopOption Scoop
        {
            get
            {
                List<ScoopOption> options = Product.ScoopOptions;
                return options[Math.Clamp(_scoopIndex, 0, options.Count - 1)];
            }
        }

        private string BaseType => _milk ? "Milk" : _waterType;

        // Protein products allow Milk + Creatine add-ons.
        private bool AddOnsAllowed => _drink?.Product.AllowsAddOns == true;

        // Milk is allowed for Protein products, Creatine (CreAMP), Pre-Workout, and Yeast Protein.
        private bool MilkAllowed =>
            _drink != null && (AddOnsAllowed
                || _drink.Category == DrinkCategories.Creatine
                || _drink.Category == DrinkCategories.PreWorkout
                || _drink.Category == DrinkCategories.YeastProtein);

        // =====================================================================
        // Open the page for one category. Call every time the page is shown.
        // =====================================================================
        public void Load(string category)
        {
            _loaded = true;
            _category = DrinkCategories.Normalize(category) ?? DrinkCategories.Protein;
            _flavours = Drink.GetByCategory(_category);

            // First flavour that can be ordered, otherwise the first one (shown as out of stock).
            _drink = _flavours.FirstOrDefault(Drinks.IsInStock) ?? _flavours.FirstOrDefault();

            _scoopIndex = Product.DefaultScoopIndex;
            _milk = false;
            _creatine = false;
            _waterType = "Child Water";

            CloseNutrition();
            BuildHeader();
            RefreshAll();
        }

        // Re-reads stock / prices without changing the selection (e.g. after admin changes).
        public void Refresh()
        {
            _flavours = Drink.GetByCategory(_category);

            if (_drink == null || !_flavours.Contains(_drink))
                _drink = _flavours.FirstOrDefault(Drinks.IsInStock) ?? _flavours.FirstOrDefault();

            RefreshAll();
        }

        private void RefreshAll()
        {
            FixAddOns();
            BuildTiles();
            BuildFlavours();
            BuildScoops();
            BuildAddOns();
            UpdateProductImage();
            NutritionButton.IsVisible = _drink != null;

            // The yeast photo has no picture note; the other three do.
            ImageNoteText.IsVisible = _drink != null && _category != DrinkCategories.YeastProtein;

            UpdateBottomBar();
        }

        // Drops add-ons that are not allowed / not available any more.
        private void FixAddOns()
        {
            if (!MilkAllowed || !Drinks.MilkAvailable)
                _milk = false;

            if (!AddOnsAllowed || !Drinks.CreatineAddOnAvailable)
                _creatine = false;
        }

        // =====================================================================
        // Header (logo + product)
        // =====================================================================
        private void LoadLogo()
        {
            if (_logoBitmap != null)
                return;

            _logoBitmap = LoadBitmap(LogoUri);

            LogoImage.Source = _logoBitmap;
            LogoImage.IsVisible = _logoBitmap != null;
            LogoText.IsVisible = _logoBitmap == null;
        }

        private void BuildHeader()
        {
            DrinkProduct p = Product;

            OfficialText.Text = $"OFFICIAL {p.Brand.ToUpperInvariant()} PRODUCT";
            ProductNameText.Text = p.Name;
            TaglineText.Text = p.Tagline;
            TaglineText.IsVisible = p.Tagline.Length > 0;
            BadgeText.Text = p.Badge;

            UpdateProductImage();
        }

        /// <summary>
        /// Updates the displayed drink image on the page according to the currently selected flavour.
        /// Prioritizes:
        /// 1. Any administrator-uploaded custom image for the selected flavour (via DrinkImageService)
        /// 2. The selected flavour's bundled asset image (e.g. Drink1.png ... Drink4.png for Whey flavours)
        /// 3. The product/category generic image fallback
        /// </summary>
        private void UpdateProductImage()
        {
            DrinkProduct p = Product;

            Bitmap? old = _productBitmap;

            _productBitmap = DrinkImageService.LoadDrinkBitmap(_drink)
                             ?? LoadBitmap(_drink?.Image ?? "")
                             ?? LoadBitmap(p.Image);

            ProductImage.Source = _productBitmap;

            if (old != null && !ReferenceEquals(old, _productBitmap))
            {
                old.Dispose();
            }
        }

        private static Bitmap? LoadBitmap(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return null;

            try
            {
                if (System.IO.File.Exists(path))
                    return new Bitmap(path);

                using var stream = AssetLoader.Open(new Uri(path));
                return new Bitmap(stream);
            }
            catch
            {
                return null;
            }
        }

        // =====================================================================
        // 4 big tiles
        // =====================================================================
        private void BuildTiles()
        {
            TilesGrid.Children.Clear();
            TilesGrid.ColumnDefinitions.Clear();
            TilesGrid.RowDefinitions.Clear();

            if (_drink == null || !_drink.NutritionEnabled)
            {
                TilesGrid.IsVisible = false;
                return;
            }

            List<KeyFact> facts = TileFacts(_drink)
                .Where(f => f.Value.Length > 0)
                .ToList();

            TilesGrid.IsVisible = facts.Count > 0;

            var tiles = new List<Control>();

            foreach (KeyFact fact in facts)
            {
                tiles.Add(new Border
                {
                    Background = CardBg,
                    BorderBrush = CardBorder,
                    BorderThickness = new Thickness(2),
                    CornerRadius = new CornerRadius(24),
                    Padding = new Thickness(8, 26),
                    Child = new StackPanel
                    {
                        Spacing = 6,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        Children =
                        {
                            Text(fact.Display, 40, Ink, FontWeight.Bold, center: true),
                            Text(fact.Label, 24, Grey, FontWeight.SemiBold, center: true)
                        }
                    }
                });
            }

            Place(TilesGrid, tiles, Math.Max(1, tiles.Count), 18);
        }

        // Tiles as in the photos:
        //   Pre-Workout : label values (200mg / 8g / 3.5g / 5.8 kcal), they do not change with the size.
        //   Yeast       : Protein, Calories, BCAAs, Fibre (Fibre tile hidden until a fibre value is entered).
        //   Whey/CreAMP : as before, scaled to the selected scoop.
        private List<KeyFact> TileFacts(DrinkData d)
        {
            DrinkNutrition n = d.Nutrition;

            switch (d.Category)
            {
                case DrinkCategories.PreWorkout:
                    return d.KeyFacts(new ScoopOption("label", 1.0));

                case DrinkCategories.YeastProtein:
                    {
                        double f = Scoop.Multiplier;
                        return new List<KeyFact>
                        {
                            TileFact(n.Protein, "Protein", f),
                            TileFact(n.Calories, "Calories", f),
                            TileFact(n.BCAA, "BCAAs", f),
                            TileFact(n.Fibre, "Fibre", f)
                        };
                    }

                default:
                    return d.KeyFacts(Scoop);
            }
        }

        private static KeyFact TileFact(string value, string label, double factor)
        {
            string scaled = NutritionText.Scale(value, factor, true);
            return new KeyFact(NutritionText.Number(scaled), NutritionText.Unit(scaled), label);
        }

        // =====================================================================
        // 01 Choose flavour
        // =====================================================================
        private void BuildFlavours()
        {
            FlavourGrid.Children.Clear();
            FlavourGrid.ColumnDefinitions.Clear();
            FlavourGrid.RowDefinitions.Clear();

            FlavourCountText.Text = Drink.OptionsText(_category);

            if (_flavours.Count == 0)
            {
                FlavourGrid.Children.Add(Text("No flavours available right now.", 28, Grey));
                return;
            }

            var cards = new List<Control>();

            foreach (DrinkData flavour in _flavours)
            {
                bool inStock = Drinks.IsInStock(flavour);
                bool selected = flavour == _drink;

                string status = !inStock ? "OUT OF STOCK"
                    : selected ? "✓ SELECTED"
                    : "TAP TO CHOOSE";

                var content = new StackPanel
                {
                    Margin = new Thickness(28, 22),
                    Spacing = 6,
                    Children =
                    {
                        Text(flavour.Name, 31, Ink, FontWeight.Bold, wrap: true),
                        Text(status, 22, selected && inStock ? DarkGreen : Grey,
                            selected ? FontWeight.Bold : FontWeight.Normal)
                    }
                };

                DrinkData target = flavour;
                cards.Add(Card(content, selected, inStock, () => SelectFlavour(target)));
            }

            Place(FlavourGrid, cards, _flavours.Count == 1 ? 1 : 2, 20);
        }

        private void SelectFlavour(DrinkData flavour)
        {
            if (flavour == _drink)
                return;

            _drink = flavour;
            _scoopIndex = Math.Clamp(_scoopIndex, 0, Product.ScoopOptions.Count - 1);
            UpdateProductImage();
            RefreshAll();
        }

        // =====================================================================
        // 02 Choose scoop size
        // =====================================================================
        private void BuildScoops()
        {
            ScoopGrid.Children.Clear();
            ScoopGrid.ColumnDefinitions.Clear();
            ScoopGrid.RowDefinitions.Clear();

            DrinkProduct p = Product;
            ScoopHeadingText.Text = p.ScoopHeading;

            List<ScoopOption> options = p.ScoopOptions;
            bool compact = options.Count > 3;      // WrathX: 6 g ... 18 g as small chips
            bool canOrder = _drink != null && Drinks.IsInStock(_drink);

            var cards = new List<Control>();

            for (int i = 0; i < options.Count; i++)
            {
                ScoopOption option = options[i];
                bool selected = i == _scoopIndex;
                Control content;

                if (compact || _drink == null)
                {
                    TextBlock label = Text(option.Label, 38, Ink, FontWeight.Bold, center: true);
                    label.VerticalAlignment = VerticalAlignment.Center;
                    content = new Border { Height = 110, Child = label };
                }
                else
                {
                    content = new StackPanel
                    {
                        Margin = new Thickness(10, 20),
                        Spacing = 4,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        Children =
                        {
                            Text(option.Label, 28, Ink, FontWeight.Bold, center: true),
                            Text(_drink.ScoopHeadline(option), 44, DarkGreen, FontWeight.Black,
                                center: true, heavy: true),
                            Text(_drink.ScoopKind, 22, Grey, FontWeight.Normal, center: true),
                            Text(_drink.ScoopPowder(option), 22, Grey, FontWeight.Normal, center: true)
                        }
                    };
                }

                int index = i;
                cards.Add(Card(content, selected, canOrder, () => SelectScoop(index)));
            }

            Place(ScoopGrid, cards, options.Count, compact ? 14 : 18);

            string note = _drink?.ProteinNote(Scoop) ?? "";
            ProteinNoteText.Text = note;
            ProteinNoteBorder.IsVisible = note.Length > 0;
        }

        private void SelectScoop(int index)
        {
            if (index == _scoopIndex)
                return;

            _scoopIndex = index;

            BuildTiles();
            BuildScoops();
            UpdateBottomBar();
        }

        // =====================================================================
        // 03 Add something extra (Milk + Creatine) & Add Water (Normal + Child)
        // =====================================================================
        private void BuildAddOns()
        {
            AddOnsGrid.Children.Clear();
            AddOnsGrid.ColumnDefinitions.Clear();
            AddOnsGrid.RowDefinitions.Clear();

            DrinkData? creatineDrink = Drink.GetById(Drinks.CreatineDrinkId);

            bool showMilk = MilkAllowed && Drinks.MilkEnabled;
            bool showCreatine = AddOnsAllowed && creatineDrink != null && creatineDrink.Enabled;
            bool hasExtras = showMilk || showCreatine;

            AddOnsHeader.IsVisible = hasExtras;
            AddOnsGrid.IsVisible = hasExtras;
            AddOnsNoteText.IsVisible = hasExtras;

            if (hasExtras)
            {
                var cards = new List<Control>();

                if (showMilk)
                    cards.Add(AddOnCard("Milk", Drinks.MilkPrice, _milk, Drinks.MilkAvailable, ToggleMilk));

                if (showCreatine)
                {
                    string price = Drinks.AddOnPrice(Drinks.CreatineDrinkId)
                        .ToString("0.##", CultureInfo.InvariantCulture);
                    cards.Add(AddOnCard("Creatine", price, _creatine, Drinks.CreatineAddOnAvailable, ToggleCreatine));
                }

                Place(AddOnsGrid, cards, cards.Count, 20);
                AddOnsNoteText.Text = showCreatine
                    ? ShakeText.MilkNote
                    : "Milk nutrition is excluded until a specific milk volume is defined.";
            }

            BuildWater();
            AddOnsSection.IsVisible = true;
        }

        private void BuildWater()
        {
            WaterGrid.Children.Clear();
            WaterGrid.ColumnDefinitions.Clear();
            WaterGrid.RowDefinitions.Clear();

            var cards = new List<Control>
            {
                WaterCard("Normal Water", "Included", _waterType == "Normal Water", () => SelectWater("Normal Water")),
                WaterCard("Child Water", "Included", _waterType == "Child Water", () => SelectWater("Child Water"))
            };

            Place(WaterGrid, cards, 2, 20);
        }

        private void SelectWater(string type)
        {
            _waterType = type;
            BuildWater();
            UpdateBottomBar();
        }

        private Button AddOnCard(string name, string price, bool selected, bool available, Action onClick)
        {
            string status = !available ? "UNAVAILABLE" : selected ? "✓ ADDED" : " ";

            var content = new StackPanel
            {
                Margin = new Thickness(16, 12),
                Spacing = 3,
                HorizontalAlignment = HorizontalAlignment.Center,
                Children =
                {
                    Text(name, 26, Ink, FontWeight.Bold, center: true),
                    Text($"+ Rs {price}", 24, DarkGreen, FontWeight.Bold, center: true),
                    Text(status.Length > 0 ? status : " ", 18,
                        selected ? DarkGreen : Grey, FontWeight.Bold, center: true)
                }
            };

            return Card(content, selected, available, onClick);
        }

        private Button WaterCard(string name, string subtext, bool selected, Action onClick)
        {
            string status = selected ? "✓ SELECTED" : "TAP TO CHOOSE";

            var content = new StackPanel
            {
                Margin = new Thickness(16, 12),
                Spacing = 3,
                HorizontalAlignment = HorizontalAlignment.Center,
                Children =
                {
                    Text(name, 26, Ink, FontWeight.Bold, center: true),
                    Text(subtext, 24, DarkGreen, FontWeight.Bold, center: true),
                    Text(status, 18, selected ? DarkGreen : Grey, FontWeight.Bold, center: true)
                }
            };

            return Card(content, selected, true, onClick);
        }

        private void ToggleMilk()
        {
            // Milk and Creatine are independent: each one turns on / off by itself, both can be on.
            _milk = !_milk;

            BuildAddOns();
            UpdateBottomBar();
        }

        private void ToggleCreatine()
        {
            _creatine = !_creatine;

            BuildAddOns();
            UpdateBottomBar();
        }

        // =====================================================================
        // NUTRITION POPUP
        // =====================================================================
        private void OpenNutrition()
        {
            if (_drink == null)
                return;

            BuildNutritionBody();
            NutritionScroll.Offset = new Vector(0, 0);
            NutritionOverlay.IsVisible = true;
        }

        private void CloseNutrition()
        {
            NutritionOverlay.IsVisible = false;
            NutritionBody.Children.Clear();
        }

        private bool _isLargeNutrition = true; // default to large height

        private void NutritionSize_Click(object? sender, RoutedEventArgs e)
        {
            _isLargeNutrition = !_isLargeNutrition;
            if (_isLargeNutrition)
            {
                NutritionRowVerticalPadding = 32;
                NutritionHeaderVerticalPadding = 28;
                NutritionCellFontSize = 28;
                NutritionHeaderFontSize = 28;
                NutritionTableMinHeight = 580;
                NutritionValueColWidth = 190;
                if (NutritionSizeText != null) NutritionSizeText.Text = "SIZE: LARGE";
            }
            else
            {
                NutritionRowVerticalPadding = 16;
                NutritionHeaderVerticalPadding = 18;
                NutritionCellFontSize = 24;
                NutritionHeaderFontSize = 24;
                NutritionTableMinHeight = 380;
                NutritionValueColWidth = 170;
                if (NutritionSizeText != null) NutritionSizeText.Text = "SIZE: NORM";
            }

            BuildNutritionBody();
        }

        // One row of a nutrition table. Section = green band ("TYPICAL AMINO ACID PROFILE").
        private sealed class TableRow
        {
            public string Label = "";
            public string[] Values = Array.Empty<string>();
            public bool Indent;
            public bool Section;
        }

        private static TableRow R(string label, params string[] values) =>
            new TableRow { Label = label, Values = values };

        private static TableRow Sub(string label, params string[] values) =>
            new TableRow { Label = label, Values = values, Indent = true };

        private static TableRow SectionRow(string label) =>
            new TableRow { Label = label, Section = true };

        private void BuildNutritionBody()
        {
            NutritionBody.Children.Clear();

            if (_drink == null)
                return;

            DrinkData d = _drink;

            if (!d.NutritionEnabled)
            {
                AddTitle(d);
                AddNote("Nutrition information is not available for this drink.");
                AddIngredientsBlock(d);
                return;
            }

            switch (d.Category)
            {
                case DrinkCategories.PreWorkout:
                    BuildPreWorkoutNutrition(d);
                    break;

                case DrinkCategories.Creatine:
                    BuildCreatineNutrition(d);
                    break;

                case DrinkCategories.YeastProtein:
                    BuildYeastNutrition(d);
                    break;

                default:
                    BuildWheyNutrition(d);
                    break;
            }
        }

        // ---------- Whey (as in the Biozyme photo) ----------
        private void BuildWheyNutrition(DrinkData d)
        {
            ScoopOption s = Scoop;

            AddNote(d.NutritionIntro(s));

            List<TableRow> rows = d.NutritionRows(s)
                .Select(r => R(r.Label, r.Value))
                .ToList();

            NutritionBody.Children.Add(BuildTable(new[] { "Nutrient / component", "Amount" }, rows));

            // "Ingredients: ..." on one line, label in bold green
            var ingredients = new TextBlock
            {
                FontSize = 24,
                Foreground = Grey,
                TextWrapping = TextWrapping.Wrap
            };
            ingredients.Inlines = new InlineCollection
            {
                new Run("Ingredients: ") { FontWeight = FontWeight.Bold, Foreground = LabelGreen },
                new Run(IngredientsText(d))
            };
            NutritionBody.Children.Add(ingredients);

            AddLink();
            AddNote(ShakeText.VariesNote);
        }

        // ---------- Yeast protein (as in the Yeast photo) ----------
        private void BuildYeastNutrition(DrinkData d)
        {
            ScoopOption s = Scoop;
            double f = s.Multiplier;
            DrinkNutrition n = d.Nutrition;
            string powder = NutritionText.Scale(n.Scoop, f);

            AddTitle(d);
            AddNote("Nutritional information (approx. values).");

            string S(string v) => NutritionText.Scale(v, f);

            var rows = new List<TableRow>
            {
                R("Energy", S(n.Calories)),
                R("Protein", S(n.Protein)),
                R("Carbohydrate", S(n.Carbs)),
                Sub("Total sugars", S(n.TotalSugars)),
                Sub("Added sugars", S(n.AddedSugars)),
                R("Total fat", S(n.Fat)),
                Sub("Saturated fatty acids", S(n.SatFat)),
                Sub("Trans fatty acids", S(n.TransFat)),
                R("Cholesterol", S(n.Cholesterol)),
                R("Sodium", S(n.Sodium)),
                R("Dietary fibre", S(n.Fibre))
            };

            if (d.Product.SpecialName.Length > 0)
                rows.Add(R(d.Product.SpecialName, S(n.Special)));

            rows.Add(SectionRow("TYPICAL AMINO ACID PROFILE"));
            rows.Add(R("Essential amino acids (EAAs)", S(n.EAA)));
            rows.Add(R("Branched-chain amino acids (BCAAs)", S(n.BCAA)));
            rows.Add(R("Semi-essential amino acids (SEAAs)", S(n.SEAA)));
            rows.Add(R("Non-essential amino acids (NEAAs)", S(n.NEAA)));
            rows.Add(R("Glutamic acid", S(n.GlutamicAcid)));

            NutritionBody.Children.Add(BuildTable(
                new[] { "Nutrient / component", $"Per serving ({powder})" }, rows));

            AddNote("All amino acids are naturally occurring in protein.\nContains naturally occurring sugars.");
            AddIngredientsBlock(d);
        }

        // ---------- CreAMP (as in the Creatine photo) ----------
        private void BuildCreatineNutrition(DrinkData d)
        {
            ScoopOption s = Scoop;
            double f = s.Multiplier;
            DrinkNutrition n = d.Nutrition;
            string powder = NutritionText.Scale(n.Scoop, f);

            AddTitle(d);

            string S(string v) => NutritionText.Scale(v, f);

            var rows = new List<TableRow>
            {
                R("Powder quantity", powder),
                R("Creatine", S(n.Creatine)),
                R("Energy", S(n.Calories)),
                R("Sugar", S(n.TotalSugars))
            };

            string header = Math.Abs(f - 1.0) < 0.0001
                ? $"Per {powder} scoop"
                : $"Per {s.Label} ({powder})";

            NutritionBody.Children.Add(BuildTable(new[] { "Nutrient / component", header }, rows));

            AddNote("Values shown match the product screen. Verify against the product label.");
            AddIngredientsBlock(d);
            AddLink();
            AddNote("Nutrition may vary by product batch. Refer to the product package.");
        }

        // ---------- WrathX (as in the Pre-workout photo: 9 g and 18 g label columns) ----------
        private void BuildPreWorkoutNutrition(DrinkData d)
        {
            ScoopOption s = Scoop;
            DrinkNutrition n = d.Nutrition;

            string half = NutritionText.Scale(n.Scoop, 0.5);     // "9 g"
            string full = NutritionText.Scale(n.Scoop, 1.0);     // "18 g"
            string mine = NutritionText.Scale(n.Scoop, s.Multiplier);

            AddNote("Nutritional information (approx. values).");
            AddNote($"½ scoop: {half} • 1 level scoop: {full}");

            // Label columns 9 g and 18 g. If the customer picked another size (6 g, 12 g, 15 g),
            // a first column shows that size too, so they see what they actually get.
            var factors = new List<double>();
            var headers = new List<string> { "Nutrient / component" };

            bool isLabelSize = Math.Abs(s.Multiplier - 0.5) < 0.0001 || Math.Abs(s.Multiplier - 1.0) < 0.0001;

            if (!isLabelSize)
            {
                factors.Add(s.Multiplier);
                headers.Add($"Your {mine}");
            }

            factors.Add(0.5);
            headers.Add(half);
            factors.Add(1.0);
            headers.Add(full);

            string[] V(string value) => factors.Select(x => NutritionText.Scale(value, x)).ToArray();

            var rows = new List<TableRow>
            {
                R("Energy", V(n.Calories)),
                R("Protein", V(n.Protein)),
                R("Carbohydrate", V(n.Carbs)),
                R("Total sugar", V(n.TotalSugars)),
                R("Added sugar", V(n.AddedSugars)),
                R("Total fat", V(n.Fat)),
                R("Sodium", V(n.Sodium))
            };

            NutritionBody.Children.Add(BuildTable(headers.ToArray(), rows));

            string footer = $"Values shown for label serving sizes of {half} and {full}.";
            if (!isLabelSize)
                footer += $" The \"Your {mine}\" column is scaled to the size you picked.";

            AddNote(footer);
            AddLink();
            AddNote(ShakeText.VariesNote);
        }

        // ---------- popup helpers ----------

        // "Yeast Protein • Rich Chocolate" + "Selected serving: 1 scoop • 36 g powder"
        private void AddTitle(DrinkData d)
        {
            ScoopOption s = Scoop;
            string powder = NutritionText.Scale(d.Nutrition.Scoop, s.Multiplier);

            string title = d.Category == DrinkCategories.Creatine
                ? d.Product.Name
                : $"{d.Product.Name} • {d.Name}";

            NutritionBody.Children.Add(new StackPanel
            {
                Spacing = 6,
                Children =
                {
                    Text(title, 32, Ink, FontWeight.Bold, wrap: true),
                    Text($"Selected serving: {s.Label} • {powder} powder", 24, Grey, FontWeight.Normal, wrap: true)
                }
            });
        }

        private void AddNote(string text)
        {
            if (!string.IsNullOrWhiteSpace(text))
                NutritionBody.Children.Add(Text(text, 22, Grey, FontWeight.Normal, wrap: true));
        }

        // "Product on MuscleBlaze.com ↗" in green, underlined (as in the photos).
        private void AddLink()
        {
            NutritionBody.Children.Add(new TextBlock
            {
                Text = "Product on MuscleBlaze.com ↗",
                FontSize = 25,
                Foreground = LabelGreen,
                TextDecorations = TextDecorations.Underline
            });
        }

        private static string IngredientsText(DrinkData d) =>
            string.IsNullOrWhiteSpace(d.Ingredients)
                ? "Refer to the product packaging for the complete ingredient list."
                : d.Ingredients;

        private void AddIngredientsBlock(DrinkData d)
        {
            NutritionBody.Children.Add(new Border
            {
                BorderBrush = Line,
                BorderThickness = new Thickness(0, 2, 0, 0),
                Padding = new Thickness(0, 22, 0, 0),
                Child = new StackPanel
                {
                    Spacing = 10,
                    Children =
                    {
                        Text("INGREDIENTS", 28, Ink, FontWeight.Black, heavy: true),
                        Text(IngredientsText(d), 24, Grey, FontWeight.Normal, wrap: true)
                    }
                }
            });
        }

        // =========================================================================
        // NUTRITION TABLE SIZING & HEIGHT SETTINGS (MANUAL ADJUSTMENT)
        // Edit these values anytime to adjust the nutrition / components data box:
        // =========================================================================
        public static double NutritionRowVerticalPadding = 32;    // Height/padding inside each data row (default: 32, was 15)
        public static double NutritionHeaderVerticalPadding = 28; // Height/padding inside table header (default: 28, was 20)
        public static double NutritionCellFontSize = 28;          // Text font size for labels and values (default: 28, was 24)
        public static double NutritionHeaderFontSize = 28;        // Text font size for table header labels (default: 28, was 24)
        public static double NutritionValueColWidth = 190;        // Width of each value column in pixels (default: 190, was 170)
        public static double NutritionTableMinHeight = 580;       // Minimum height of the entire data table box (default: 580)

        // Table with a label column and 1+ value columns. Rows whose values are all blank are left out.
        private static Control BuildTable(string[] headers, List<TableRow> rows)
        {
            int valueColumns = Math.Max(1, headers.Length - 1);
            bool multi = valueColumns > 1;

            Grid MakeGrid()
            {
                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));

                for (int c = 0; c < valueColumns; c++)
                {
                    g.ColumnDefinitions.Add(multi
                        ? new ColumnDefinition(NutritionValueColWidth, GridUnitType.Pixel)
                        : new ColumnDefinition(GridLength.Auto));
                }

                return g;
            }

            void AddCells(Grid g, string label, string[] values, IBrush brush, FontWeight weight, bool indent, double fontSize = 0)
            {
                double fSize = fontSize > 0 ? fontSize : NutritionCellFontSize;
                TextBlock left = Text(label, fSize, brush, weight, wrap: true);
                left.Margin = new Thickness(indent ? 28 : 0, 0, 0, 0);
                left.VerticalAlignment = VerticalAlignment.Center;
                g.Children.Add(left);

                for (int c = 0; c < valueColumns; c++)
                {
                    string value = c < values.Length ? values[c] : "";
                    TextBlock cell = Text(value, fSize, brush, weight);
                    cell.VerticalAlignment = VerticalAlignment.Center;
                    cell.HorizontalAlignment = multi ? HorizontalAlignment.Center : HorizontalAlignment.Right;
                    cell.TextAlignment = multi ? TextAlignment.Center : TextAlignment.Right;
                    cell.Margin = new Thickness(multi ? 0 : 20, 0, 0, 0);
                    Grid.SetColumn(cell, c + 1);
                    g.Children.Add(cell);
                }
            }

            var stack = new StackPanel();

            // Header row
            Grid headerGrid = MakeGrid();
            AddCells(headerGrid, headers[0], headers.Skip(1).ToArray(), LabelGreen, FontWeight.Bold, false, NutritionHeaderFontSize);
            stack.Children.Add(new Border
            {
                Background = TableHeaderBg,
                Padding = new Thickness(28, NutritionHeaderVerticalPadding),
                Child = headerGrid
            });

            bool first = true;

            foreach (TableRow row in rows)
            {
                if (row.Section)
                {
                    stack.Children.Add(new Border
                    {
                        Background = TableHeaderBg,
                        Padding = new Thickness(28, NutritionHeaderVerticalPadding),
                        Child = Text(row.Label, NutritionHeaderFontSize, LabelGreen, FontWeight.Bold)
                    });
                    first = true;
                    continue;
                }

                if (row.Values.All(string.IsNullOrWhiteSpace))
                    continue;

                Grid g = MakeGrid();
                AddCells(g, row.Label, row.Values, Ink, FontWeight.Normal, row.Indent);

                stack.Children.Add(new Border
                {
                    BorderBrush = Line,
                    BorderThickness = new Thickness(0, first ? 0 : 2, 0, 0),
                    Padding = new Thickness(28, NutritionRowVerticalPadding),
                    Child = g
                });

                first = false;
            }

            return new Border
            {
                BorderBrush = CardBorder,
                BorderThickness = new Thickness(2),
                CornerRadius = new CornerRadius(18),
                MinHeight = NutritionTableMinHeight,
                ClipToBounds = true,
                Child = stack
            };
        }

        // =====================================================================
        // Bottom bar: price + mix line + ADD TO CART
        // =====================================================================
        private void UpdateBottomBar()
        {
            bool canOrder = _drink != null && Drinks.IsInStock(_drink);

            if (_drink == null)
            {
                PriceText.Text = "₹0";
                MixText.Text = "";
            }
            else
            {
                ScoopOption scoop = Scoop;
                DrinkNutrition n = _drink.Nutrition;

                string price = Drinks.GetOrderPrice(_drink, BaseType, scoop.Multiplier, _creatine, false);
                PriceText.Text = "₹" + price;

                string powder = NutritionText.Scale(n.Scoop, scoop.Multiplier);

                // "25g protein • 36 g powder" (protein products) or "3.1 g powder" (as in the photos)
                string mix = _drink.Product.HeadlineIsProtein
                    ? $"{NutritionText.Scale(n.Protein, scoop.Multiplier).Replace(" g", "g")} protein • {powder} powder"
                    : $"{powder} powder";

                string waterMix = (_waterType == "Normal Water" || _waterType == "NormalWater")
                    ? "normal water"
                    : "child water";

                if (_milk)
                    mix += $" • with milk & {waterMix}";
                else
                    mix += $" • with {waterMix}";

                if (_creatine)
                    mix += " • with creatine";

                MixText.Text = mix;
            }

            ContinueButton.IsEnabled = canOrder;
            ContinueButton.Opacity = canOrder ? 1.0 : 0.4;
        }

        private void Continue()
        {
            if (_drink == null || !Drinks.IsInStock(_drink))
                return;

            CloseNutrition();
            CurrentOrder.SetOrder(_drink, BaseType, _scoopIndex, _creatine, false, _waterType);
            ContinueRequested?.Invoke();
        }

        // =====================================================================
        // Pictures are released when the page leaves the screen and reloaded when it comes back.
        // =====================================================================
        protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnAttachedToVisualTree(e);

            LoadLogo();

            if (!_loaded)
            {
                // The menu page already put the first in-stock drink of the tapped category
                // into CurrentOrder, so its category tells us which product to show.
                string category = CurrentOrder.Drink?.Category ?? DrinkCategories.Protein;
                Load(category);

                // Keep the exact flavour the menu chose, if it is in this list.
                DrinkData? chosen = CurrentOrder.Drink;
                if (chosen != null && _flavours.Contains(chosen) && chosen != _drink)
                    SelectFlavour(chosen);
            }
            else if (_productBitmap == null)
            {
                BuildHeader();
            }
        }

        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
        {
            CloseNutrition();

            LogoImage.Source = null;
            _logoBitmap?.Dispose();
            _logoBitmap = null;

            ProductImage.Source = null;
            _productBitmap?.Dispose();
            _productBitmap = null;

            // Next time the page is shown it reloads (from Load() or from CurrentOrder).
            _loaded = false;

            base.OnDetachedFromVisualTree(e);
        }

        // =====================================================================
        // Small helpers
        // =====================================================================
        private static TextBlock Text(
            string text,
            double size,
            IBrush brush,
            FontWeight? weight = null,
            bool center = false,
            bool wrap = false,
            bool heavy = false)
        {
            var tb = new TextBlock
            {
                Text = text,
                FontSize = size,
                Foreground = brush,
                FontWeight = weight ?? FontWeight.Normal,
                TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
                TextAlignment = center ? TextAlignment.Center : TextAlignment.Left,
                HorizontalAlignment = center ? HorizontalAlignment.Center : HorizontalAlignment.Left
            };

            if (heavy)
                tb.FontFamily = Heavy;

            return tb;
        }

        private static Button Card(Control content, bool selected, bool enabled, Action onClick)
        {
            bool thick = selected && enabled;

            // Selected border is 4 px, normal border 2 px. The 2 px difference is given back as
            // margin, so a card is exactly the same size whether it is selected or not.
            var holder = new Border
            {
                Margin = new Thickness(thick ? 0 : 2),
                Child = content
            };

            var button = new Button
            {
                Classes = { "card" },
                Content = holder,
                IsEnabled = enabled,
                Opacity = enabled ? 1.0 : 0.45,
                Background = selected && enabled ? SelectedBg : CardBg,
                BorderBrush = selected && enabled ? SelectedBorder : CardBorder,
                BorderThickness = new Thickness(selected && enabled ? 4 : 2)
            };

            button.Click += (_, _) => onClick();
            return button;
        }

        // Puts controls into a grid with equal columns and a gap between them.
        private static void Place(Grid grid, List<Control> items, int columns, double gap)
        {
            grid.Children.Clear();
            grid.ColumnDefinitions.Clear();
            grid.RowDefinitions.Clear();

            if (items.Count == 0)
                return;

            columns = Math.Max(1, columns);
            int rows = (items.Count + columns - 1) / columns;

            for (int c = 0; c < columns; c++)
                grid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));

            for (int r = 0; r < rows; r++)
                grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

            for (int i = 0; i < items.Count; i++)
            {
                int row = i / columns;
                int col = i % columns;
                Control item = items[i];

                item.Margin = new Thickness(
                    col == 0 ? 0 : gap / 2,
                    row == 0 ? 0 : gap,
                    col == columns - 1 ? 0 : gap / 2,
                    0);

                Grid.SetRow(item, row);
                Grid.SetColumn(item, col);
                grid.Children.Add(item);
            }
        }
    }
}
