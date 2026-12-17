using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using System;
using System.IO;

namespace AvaloniaApplication2.Assets.Pages;

public partial class EditImageWindow : Window
{
    private int _drinkId;
    private string? _pendingImagePath;
    private Bitmap? _previewBitmap;
    private bool _initialized;

    public EditImageWindow()
    {
        InitializeComponent();

        NewImageButton.Click += NewImageButton_Click;
        SaveButton.Click += SaveButton_Click;
        CancelButton.Click += CancelButton_Click;

        Closed += EditImageWindow_Closed;
    }

    // ============================================================
    // LOAD IMAGE FOR SELECTED DRINK
    // ============================================================

    public void LoadDrink(int drinkId)
    {
        if (drinkId < 1 || drinkId > 8)
        {
            _initialized = false;
            StatusText.Text = "INVALID DRINK ID";
            SaveButton.IsEnabled = false;
            return;
        }

        _drinkId = drinkId;
        _pendingImagePath = null;
        _initialized = true;

        DrinkIdText.Text = $"DRINK ID: {_drinkId}";

        SaveButton.IsEnabled = false;
        NewImageButton.IsEnabled = true;

        LoadCurrentImage();

        StatusText.Text = "SELECT A NEW IMAGE TO REPLACE";
    }

    // ============================================================
    // IMAGE STORAGE
    // ============================================================

    private static string GetImageDirectory()
    {
        string directory = Path.Combine(
            Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData),
            "SHAKE LAB",
            "DrinkImages");

        Directory.CreateDirectory(directory);

        return directory;
    }

    private string GetSavedImagePath()
    {
        return Path.Combine(
            GetImageDirectory(),
            $"Drink{_drinkId}.png");
    }

    private Uri GetDefaultImageUri()
    {
        return new Uri(
            $"avares://AvaloniaApplication2/Assets/Image/Drink{_drinkId}.png");
    }

    // ============================================================
    // LOAD CURRENT IMAGE
    // ============================================================

    private void LoadCurrentImage()
    {
        try
        {
            string savedPath = GetSavedImagePath();

            if (File.Exists(savedPath))
            {
                using FileStream stream = File.OpenRead(savedPath);
                SetPreview(new Bitmap(stream));
            }
            else
            {
                using Stream stream = AssetLoader.Open(
                    GetDefaultImageUri());

                SetPreview(new Bitmap(stream));
            }
        }
        catch (Exception ex)
        {
            DrinkImagePreview.Source = null;

            _previewBitmap?.Dispose();
            _previewBitmap = null;

            StatusText.Text = $"IMAGE LOAD FAILED: {ex.Message}";
        }
    }

    // ============================================================
    // UPDATE PREVIEW
    // ============================================================

    private void SetPreview(Bitmap bitmap)
    {
        Bitmap? oldBitmap = _previewBitmap;

        _previewBitmap = bitmap;
        DrinkImagePreview.Source = bitmap;

        oldBitmap?.Dispose();
    }

    // ============================================================
    // SELECT NEW IMAGE
    // ============================================================

    private async void NewImageButton_Click(
        object? sender,
        RoutedEventArgs e)
    {
        if (!_initialized)
            return;

        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(
                new FilePickerOpenOptions
                {
                    Title = "SELECT DRINK IMAGE",
                    AllowMultiple = false,
                    FileTypeFilter =
                    [
                        new FilePickerFileType("Image files")
                        {
                            Patterns =
                            [
                                "*.png",
                                "*.jpg",
                                "*.jpeg",
                                "*.bmp"
                            ]
                        }
                    ]
                });

            if (files.Count == 0)
                return;

            string selectedPath = files[0].TryGetLocalPath()
                ?? throw new InvalidOperationException(
                    "The selected image is not a local file.");

            using (FileStream stream = File.OpenRead(selectedPath))
            {
                SetPreview(new Bitmap(stream));
            }

            _pendingImagePath = selectedPath;

            SaveButton.IsEnabled = true;
            StatusText.Text = "NEW IMAGE SELECTED";
        }
        catch (Exception ex)
        {
            StatusText.Text =
                $"IMAGE SELECTION FAILED: {ex.Message}";
        }
    }

    // ============================================================
    // SAVE IMAGE
    // ============================================================

    private void SaveButton_Click(
        object? sender,
        RoutedEventArgs e)
    {
        if (!_initialized ||
            string.IsNullOrWhiteSpace(_pendingImagePath))
        {
            StatusText.Text = "SELECT AN IMAGE FIRST";
            return;
        }

        SaveButton.IsEnabled = false;
        NewImageButton.IsEnabled = false;

        string finalPath = GetSavedImagePath();
        string temporaryPath = finalPath + ".tmp";

        try
        {
            // Validate the selected image.
            using (FileStream source = File.OpenRead(_pendingImagePath))
            using (Bitmap validation = new Bitmap(source))
            {
                if (validation.PixelSize.Width <= 0 ||
                    validation.PixelSize.Height <= 0)
                {
                    throw new InvalidDataException(
                        "The selected image is invalid.");
                }
            }

            // Convert the selected image to a temporary PNG.
            using (FileStream source = File.OpenRead(_pendingImagePath))
            using (Bitmap bitmap = new Bitmap(source))
            using (FileStream destination = File.Create(temporaryPath))
            {
                bitmap.Save(
                    destination,
                    new PngBitmapEncoderOptions());
            }

            // Delete the previous saved image only after
            // the temporary PNG has been created successfully.
            if (File.Exists(finalPath))
            {
                File.Delete(finalPath);
            }

            // Rename the temporary file to DrinkN.png.
            File.Move(temporaryPath, finalPath);

            _pendingImagePath = null;

            StatusText.Text = "IMAGE SAVED";

            Close();
        }
        catch (Exception ex)
        {
            if (File.Exists(temporaryPath))
            {
                try
                {
                    File.Delete(temporaryPath);
                }
                catch
                {
                    // Ignore temporary-file cleanup errors.
                }
            }

            StatusText.Text = $"SAVE FAILED: {ex.Message}";

            SaveButton.IsEnabled = true;
            NewImageButton.IsEnabled = true;
        }
    }

    // ============================================================
    // CANCEL
    // ============================================================

    private void CancelButton_Click(
        object? sender,
        RoutedEventArgs e)
    {
        _pendingImagePath = null;
        Close();
    }

    // ============================================================
    // CLEANUP
    // ============================================================

    private void EditImageWindow_Closed(
        object? sender,
        EventArgs e)
    {
        DrinkImagePreview.Source = null;

        _previewBitmap?.Dispose();
        _previewBitmap = null;
    }
}
