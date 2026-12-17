using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Timers;

namespace AvaloniaApplication2.Assets.Pages;

// "What's your fuel?" screen: one card per category (Whey Protein, Pre-Workout, Creatine, Yeast Protein).
// Tapping a card opens that category's product page (the add-on page).
public partial class MenuPage : UserControl
{
    public event Action? BackRequested;

    // Fired after a category was tapped.
    public event Action<string>? CategoryRequested;

    // Fired together with CategoryRequested. CurrentOrder already holds the first drink
    // of the chosen category that can be ordered, so the existing wiring keeps working.
    public event Action? ContinueRequested;

    private const double InactivityTime = 2 * 60 * 1000;

    // Logo picture for the header. If the file is missing, the SHAKESTOP text is shown instead.
    private const string LogoUri = "avares://AvaloniaApplication2/Assets/Image/GymloLogo.png";

    private readonly Timer inactivityTimer;
    private bool isDisposed;

    // Every picture loaded on this page, released when the page closes.
    private readonly List<Bitmap> bitmaps = new();

    // ---------- look (taken from the reference screen) ----------
    private static readonly IBrush Ink = Brush.Parse("#F2F5EF");
    private static readonly IBrush Grey = Brush.Parse("#B8C2B0");
    private static readonly IBrush LabelGreen = Brush.Parse("#A3FF00");
    private static readonly IBrush PriceGreen = Brush.Parse("#A3FF00");
    private static readonly IBrush Lime = Brush.Parse("#A3FF00");
    private static readonly IBrush LimeOff = Brush.Parse("#B8C2B0");
    private static readonly IBrush White = Brush.Parse("#FFFFFF");

    private static readonly FontFamily Headline = new FontFamily("Arial Black, Arial");

    public MenuPage()
    {
        InitializeComponent();

        inactivityTimer = new Timer(InactivityTime);
        inactivityTimer.AutoReset = false;
        inactivityTimer.Elapsed += InactivityTimer_Elapsed;

        LoadLogo();
        CreateCategoryCards();
        ResetInactivityTimer();
    }

    // Card colours per category: protein green, pre-workout peach, creatine and yeast blue.
    private static (IBrush Fill, IBrush Line) CardColors(string category) => category switch
    {
        DrinkCategories.Protein => (Brush.Parse("#111711"), Brush.Parse("#35442A")),
        DrinkCategories.PreWorkout => (Brush.Parse("#111711"), Brush.Parse("#35442A")),
        _ => (Brush.Parse("#111711"), Brush.Parse("#35442A"))
    };

    // Name on the card. The data category is "Protein", the screen says "WHEY PROTEIN".
    private static string CardTitle(string category) =>
        category == DrinkCategories.Protein ? "WHEY PROTEIN" : category.ToUpperInvariant();

    // ---------------- header ----------------

    private void LoadLogo()
    {
        Bitmap? logo = TryLoad(LogoUri);

        if (logo == null)
            return;

        LogoImage.Source = logo;
        LogoImage.IsVisible = true;
        LogoText.IsVisible = false;
    }

    // ---------------- building the screen ----------------

    private void CreateCategoryCards()
    {
        // Release only the card pictures (the logo stays).
        ReleaseCardImages();
        CategoriesGrid.Children.Clear();

        // A category with no switched-on drink is not shown, so it leaves no empty tile.
        List<string> categories = DrinkCategories.All
            .Where(c => Drink.GetByCategory(c).Count > 0)
            .ToList();

        SubtitleText.Text = categories.Count == 1
            ? "Choose from 1 performance category."
            : $"Choose from {categories.Count} performance categories.";

        for (int i = 0; i < categories.Count && i < 4; i++)
        {
            int row = i / 2;
            int column = i % 2;

            Button card = CreateCategoryCard(categories[i]);

            // 24 px gap between the cards (12 px on each touching side).
            card.Margin = new Thickness(
                column == 0 ? 0 : 12,
                row == 0 ? 0 : 12,
                column == 0 ? 12 : 0,
                row == 0 ? 12 : 0);

            Grid.SetRow(card, row);
            Grid.SetColumn(card, column);
            CategoriesGrid.Children.Add(card);
        }
    }

    private Button CreateCategoryCard(string category)
    {
        DrinkProduct product = DrinkProducts.For(category);
        bool available = Drinks.IsCategoryAvailable(category);
        (IBrush fill, IBrush line) = CardColors(category);

        var button = new Button
        {
            Classes = { "categoryCard" },
            Background = fill,
            BorderBrush = line,
            BorderThickness = new Thickness(2),
            Tag = category,
            IsEnabled = available,
            Opacity = available ? 1.0 : 0.55,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch
        };

        var root = new Grid { Margin = new Thickness(28, 30, 28, 30) };
        root.RowDefinitions.Add(new RowDefinition(GridLength.Auto));                         // 01 / MUSCLEBLAZE
        root.RowDefinitions.Add(new RowDefinition(new GridLength(1, GridUnitType.Star)));    // picture
        root.RowDefinitions.Add(new RowDefinition(GridLength.Auto));                         // name
        root.RowDefinitions.Add(new RowDefinition(GridLength.Auto));                         // tagline
        root.RowDefinitions.Add(new RowDefinition(GridLength.Auto));                         // price row

        // 1. Small label: "01 / MUSCLEBLAZE"
        var label = new TextBlock
        {
            Text = $"{DrinkCategories.Number(category)} / {product.Brand.ToUpperInvariant()}",
            FontSize = 22,
            FontWeight = FontWeight.Bold,
            LetterSpacing = 3.5,
            Foreground = LabelGreen
        };
        Grid.SetRow(label, 0);
        root.Children.Add(label);

        // 2. Picture on a wide white tile with a soft shadow (fills the card width like the photo)
        var pictureTile = new Border
        {
            Background = White,
            CornerRadius = new CornerRadius(6),
            BoxShadow = BoxShadows.Parse("0 14 30 0 #22000000"),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            Margin = new Thickness(46, 22, 46, 26),
            Padding = new Thickness(16),
            Child = CreateCategoryImage(category, product)
        };
        Grid.SetRow(pictureTile, 1);
        root.Children.Add(pictureTile);

        // 3. Category name: "WHEY PROTEIN"
        var name = new TextBlock
        {
            Text = CardTitle(category),
            FontFamily = Headline,
            FontSize = 38,
            FontWeight = FontWeight.Black,
            Foreground = Ink,
            TextWrapping = TextWrapping.NoWrap,
            TextTrimming = TextTrimming.None
        };
        Grid.SetRow(name, 2);
        root.Children.Add(name);

        // 4. Tagline: (Build & recover)
        var tagline = new TextBlock
        {
            Text = $"({DrinkCategories.Tagline(category)})",
            FontSize = 26,
            Foreground = Grey,
            Margin = new Thickness(0, 4, 0, 0)
        };
        Grid.SetRow(tagline, 3);
        root.Children.Add(tagline);

        // 5. "Starting Price - ₹149" (or OUT OF STOCK) and the round lime arrow
        var bottom = new Grid { Margin = new Thickness(0, 26, 0, 0) };
        bottom.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(1, GridUnitType.Star)));
        bottom.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));

        var price = new TextBlock
        {
            Text = available ? $"Starting Price - ₹{StartingPrice(category)}" : "OUT OF STOCK",
            FontSize = 26,
            FontWeight = FontWeight.Bold,
            Foreground = PriceGreen,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(price, 0);
        bottom.Children.Add(price);

        var arrow = new Border
        {
            Width = 66,
            Height = 66,
            CornerRadius = new CornerRadius(33),
            Background = available ? Lime : LimeOff,
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = "→",
                FontSize = 36,
                Foreground = Ink,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, -4, 0, 0)
            }
        };
        Grid.SetColumn(arrow, 1);
        bottom.Children.Add(arrow);

        Grid.SetRow(bottom, 4);
        root.Children.Add(bottom);

        button.Content = root;
        button.Click += CategoryCard_Click;
        return button;
    }

    // Lowest first-size price among the flavours of this category that can be ordered.
    private static string StartingPrice(string category)
    {
        double lowest = double.MaxValue;

        foreach (DrinkData drink in Drink.GetByCategory(category))
        {
            if (!Drinks.IsInStock(drink))
                continue;

            if (double.TryParse(drink.Price, NumberStyles.Number, CultureInfo.InvariantCulture, out double p) &&
                p >= 0 && p < lowest)
            {
                lowest = p;
            }
        }

        return lowest == double.MaxValue
            ? "-"
            : lowest.ToString("0.##", CultureInfo.InvariantCulture);
    }

    // ---------------- pictures ----------------

    // The photo shows the product tub, so the CATEGORY picture (Category1-4.png) comes first.
    // If it is missing, the first drink's picture (Drink1/5/6/7.png), then a text placeholder.
    private Control CreateCategoryImage(string category, DrinkProduct product)
    {
        Bitmap? bitmap = TryLoad(product.Image);

        if (bitmap == null)
        {
            DrinkData? first = Drink.GetByCategory(category).FirstOrDefault();
            if (first != null)
                bitmap = TryLoad(first.Image);
        }

        if (bitmap == null)
        {
            return new TextBlock
            {
                Text = product.Brand.ToUpperInvariant(),
                FontFamily = Headline,
                FontSize = 30,
                Foreground = LabelGreen,
                Margin = new Thickness(40),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        return new Image
        {
            Source = bitmap,
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
    }

    private Bitmap? TryLoad(string uri)
    {
        if (string.IsNullOrWhiteSpace(uri))
            return null;

        try
        {
            var bitmap = new Bitmap(AssetLoader.Open(new Uri(uri)));
            bitmaps.Add(bitmap);
            return bitmap;
        }
        catch
        {
            // A missing picture must never break the menu.
            return null;
        }
    }

    // Releases card pictures but keeps the logo.
    private void ReleaseCardImages()
    {
        IImage? logo = LogoImage.Source;

        foreach (Bitmap bitmap in bitmaps.Where(b => !ReferenceEquals(b, logo)).ToList())
        {
            bitmap.Dispose();
            bitmaps.Remove(bitmap);
        }
    }

    private void ReleaseAllImages()
    {
        LogoImage.Source = null;

        foreach (Bitmap bitmap in bitmaps)
            bitmap.Dispose();

        bitmaps.Clear();
    }

    // ---------------- selection ----------------

    private void CategoryCard_Click(object? sender, RoutedEventArgs e)
    {
        ResetInactivityTimer();

        if (sender is not Button button || button.Tag is not string category)
            return;

        // First flavour of this category that can still be ordered.
        DrinkData? first = Drink.GetByCategory(category).FirstOrDefault(Drinks.IsInStock);

        if (first == null)
        {
            // Stock changed while the screen was open: redraw so the card shows OUT OF STOCK.
            CreateCategoryCards();
            return;
        }

        CurrentOrder.SetOrder(first, "Water");

        CategoryRequested?.Invoke(category);
        ContinueRequested?.Invoke();
    }

    // ---------------- navigation ----------------

    private void BackButton_Click(object? sender, RoutedEventArgs e)
    {
        ResetInactivityTimer();
        BackRequested?.Invoke();
    }

    private void ResetInactivityTimer()
    {
        if (isDisposed)
            return;

        inactivityTimer.Stop();
        inactivityTimer.Start();
    }

    private void InactivityTimer_Elapsed(object? sender, ElapsedEventArgs e)
    {
        inactivityTimer.Stop();

        Dispatcher.UIThread.Post(() =>
        {
            BackRequested?.Invoke();
        });
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        isDisposed = true;

        inactivityTimer.Stop();
        inactivityTimer.Dispose();

        CategoriesGrid.Children.Clear();
        ReleaseAllImages();

        base.OnDetachedFromVisualTree(e);
    }
}
