using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using AvaloniaApplication2;
using System;

namespace AvaloniaApplication2.Assets.Pages;

public partial class DrinkSettingsPage : UserControl
{
    public event Action? BackRequested;

    public event Action<int>? DrinkSelectedRequested;

    // COLORS (same palette as the admin page)

    private static readonly IBrush InkBrush = Brush.Parse("#F2F5EF");
    private static readonly IBrush MutedBrush = Brush.Parse("#B8C2B0");
    private static readonly IBrush DarkGreenBrush = Brush.Parse("#A3FF00");
    private static readonly IBrush LimeBrush = Brush.Parse("#A3FF00");
    private static readonly IBrush ImageBoxBrush = Brush.Parse("#111711");
    private static readonly IBrush ImageBoxBorderBrush = Brush.Parse("#35442A");
    private static readonly IBrush OffPillBrush = Brush.Parse("#1A2118");

    // CONSTRUCTOR

    public DrinkSettingsPage()
    {
        InitializeComponent();

        BackButton.Click += BackButton_Click;

        RefreshDrinks();
    }

    // REFRESH ALL EIGHT DRINKS

    public void RefreshDrinks()
    {
        DrinksPanel.Children.Clear();

        for (int drinkId = 1; drinkId <= 8; drinkId++)
        {
            DrinkData? drink = GetDrink(drinkId);

            if (drink == null)
                continue;

            DrinksPanel.Children.Add(
                CreateDrinkCard(drink));
        }
    }

    // CREATE DRINK CARD

    private Button CreateDrinkCard(DrinkData drink)
    {
        int drinkId = drink.Id;

        Button card = new Button
        {
            Height = 250,
            Padding = new Thickness(28, 0, 32, 0)
        };

        card.Classes.Add("drink");

        // CARD LAYOUT: image | details | arrow

        Grid content = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("190,*,Auto")
        };

        // FIXED IMAGE FROM DRINK ID

        Image image = new Image
        {
            Stretch = Stretch.Uniform,
            Margin = new Thickness(10)
        };

        try
        {
            if (System.IO.File.Exists(drink.Image))
            {
                image.Source = new Bitmap(drink.Image);
            }
            else
            {
                using var stream =
                    AssetLoader.Open(new Uri(drink.Image));

                image.Source = new Bitmap(stream);
            }
        }
        catch
        {
            // Keep the card available if its image is missing.
        }

        Border imageBox = new Border
        {
            Width = 170,
            Height = 200,
            CornerRadius = new CornerRadius(28),
            Background = ImageBoxBrush,
            BorderBrush = ImageBoxBorderBrush,
            BorderThickness = new Thickness(2),
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left,
            Child = image
        };

        Grid.SetColumn(imageBox, 0);
        content.Children.Add(imageBox);

        // DETAILS

        StackPanel details = new StackPanel
        {
            Spacing = 6,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
            Margin = new Thickness(10, 0, 20, 0)
        };

        // FIXED DRINK ID + CATEGORY

        details.Children.Add(new TextBlock
        {
            Text = $"DRINK {drinkId:00}  ·  {drink.Category.ToUpperInvariant()}",
            FontSize = 20,
            FontWeight = FontWeight.Bold,
            LetterSpacing = 3,
            Foreground = DarkGreenBrush
        });

        // EDITABLE DRINK NAME

        details.Children.Add(new TextBlock
        {
            Text = drink.Name,
            FontSize = 38,
            FontWeight = FontWeight.Bold,
            Foreground = InkBrush,
            TextWrapping = TextWrapping.Wrap,
            MaxLines = 2
        });

        // PRICE

        details.Children.Add(new TextBlock
        {
            Text = $"Rs {drink.Price}",
            FontSize = 28,
            Foreground = MutedBrush
        });

        // ENABLED STATUS

        details.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(20),
            Padding = new Thickness(22, 6),
            Margin = new Thickness(0, 6, 0, 0),
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left,
            Background = drink.Enabled ? LimeBrush : OffPillBrush,
            Child = new TextBlock
            {
                Text = drink.Enabled ? "ON" : "OFF",
                FontSize = 20,
                FontWeight = FontWeight.Bold,
                LetterSpacing = 3,
                Foreground = InkBrush
            }
        });

        Grid.SetColumn(details, 1);
        content.Children.Add(details);

        // ARROW

        Border arrow = new Border
        {
            Width = 84,
            Height = 84,
            CornerRadius = new CornerRadius(42),
            Background = LimeBrush,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = "→",
                FontSize = 44,
                Foreground = InkBrush,
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                Margin = new Thickness(0, -4, 0, 0)
            }
        };

        Grid.SetColumn(arrow, 2);
        content.Children.Add(arrow);

        card.Content = content;

        // OPEN EDIT PAGE USING FIXED ID

        card.Click += (sender, e) =>
        {
            DrinkSelectedRequested?.Invoke(drinkId);
        };

        return card;
    }

    // GET DRINK BY FIXED ID

    private static DrinkData? GetDrink(int drinkId)
    {
        DrinkData[] drinks =
        {
            Drink.First,
            Drink.Second,
            Drink.Third,
            Drink.Fourth,
            Drink.Fifth,
            Drink.Sixth,
            Drink.Seventh,
            Drink.Eighth
        };

        foreach (DrinkData drink in drinks)
        {
            if (drink.Id == drinkId)
                return drink;
        }

        return null;
    }

    // BACK BUTTON

    private void BackButton_Click(
        object? sender,
        RoutedEventArgs e)
    {
        BackRequested?.Invoke();
    }
}