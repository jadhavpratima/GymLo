using System;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace AvaloniaApplication2.Assets.Pages
{
    // Payment method screen.
    //   UPI    -> UpiRequested    (host opens PaymentPage)
    //   Wallet -> WalletRequested (host opens MemberSignUpPage)
    //   Back   -> BackRequested   (host goes back to the add-ons page)
    public partial class PaymentModePage : UserControl
    {
        public event Action? BackRequested;
        public event Action? UpiRequested;
        public event Action? WalletRequested;

        private const string LogoUri = "avares://AvaloniaApplication2/Assets/Image/GymloLogo.png";

        private Bitmap? _logoBitmap;

        public PaymentModePage()
        {
            InitializeComponent();

            BackButton.Click += (_, _) => BackRequested?.Invoke();
            UpiButton.Click += (_, _) => UpiRequested?.Invoke();
            WalletButton.Click += (_, _) => WalletRequested?.Invoke();

            LoadLogo();
        }

        // Shows the total on the screen, for example SetTotal("581") shows "₹581".
        public void SetTotal(string price)
        {
            PriceText.Text = "₹" + price;
        }

        private void LoadLogo()
        {
            if (_logoBitmap == null)
            {
                try
                {
                    using var stream = AssetLoader.Open(new Uri(LogoUri));
                    _logoBitmap = new Bitmap(stream);
                }
                catch
                {
                    _logoBitmap = null;
                }
            }

            LogoImage.Source = _logoBitmap;
            LogoImage.IsVisible = _logoBitmap != null;
            LogoText.IsVisible = _logoBitmap == null;
        }

        protected override void OnAttachedToVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
        {
            base.OnAttachedToVisualTree(e);
            LoadLogo();
        }

        protected override void OnDetachedFromVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
        {
            LogoImage.Source = null;
            _logoBitmap?.Dispose();
            _logoBitmap = null;

            base.OnDetachedFromVisualTree(e);
        }
    }
}