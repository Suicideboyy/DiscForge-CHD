using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics.Imaging;

sealed partial class MainWindow
{
    async Task SaveSnapshotAsync(string path)
    {
        // RenderTargetBitmap cannot sample a SystemBackdrop; use the solid canvas
        // while capturing so real screenshots show the complete dark surface.
        Border rootCard = null;
        Panel rootPanel = null;
        Brush previousBackground = null;
        var rootElement = Content as FrameworkElement;
        if (rootElement is Border border) { rootCard = border; previousBackground = border.Background; border.Background = VisualTheme.Canvas; }
        else if (rootElement is Panel panel) { rootPanel = panel; previousBackground = panel.Background; panel.Background = VisualTheme.Canvas; }
        try
        {
            await Task.Delay(60);
            var bitmap = new RenderTargetBitmap();
            await bitmap.RenderAsync((FrameworkElement)Content);
            var pixels = await bitmap.GetPixelsAsync();
            using var output = File.Create(path);
            using var stream = output.AsRandomAccessStream();
            var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream);
            encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied,
                (uint)bitmap.PixelWidth, (uint)bitmap.PixelHeight, 96, 96, pixels.ToArray());
            await encoder.FlushAsync();
        }
        finally
        {
            if (rootCard != null) rootCard.Background = previousBackground;
            else if (rootPanel != null) rootPanel.Background = previousBackground;
        }
    }
}
