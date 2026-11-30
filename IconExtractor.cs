using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace BawahSaja;

public static class IconExtractor
{
    public static ImageSource? FromExecutable(string exePath)
    {
        if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
            return null;

        using Icon? icon = Icon.ExtractAssociatedIcon(exePath);
        if (icon is null)
            return null;

        ImageSource source = Imaging.CreateBitmapSourceFromHIcon(
            icon.Handle,
            Int32Rect.Empty,
            BitmapSizeOptions.FromEmptyOptions()
        );

        source.Freeze();
        return source;
    }
}