using System.Windows.Media;

namespace serial_scope_wpf.Services
{
    public sealed class ColorPaletteService
    {
        public Brush[] GetDefaultPalette()
        {
            var palette = new Brush[]
            {
                new SolidColorBrush(Color.FromRgb(0x00, 0x00, 0xFF)),
                new SolidColorBrush(Color.FromRgb(0xFF, 0x00, 0x00)),
                new SolidColorBrush(Color.FromRgb(0x00, 0xFF, 0x00)),
                new SolidColorBrush(Color.FromRgb(0x00, 0x00, 0x33)),
                new SolidColorBrush(Color.FromRgb(0xFF, 0x00, 0xB6)),
                new SolidColorBrush(Color.FromRgb(0x00, 0x53, 0x00)),
                new SolidColorBrush(Color.FromRgb(0xFF, 0xD3, 0x00)),
                new SolidColorBrush(Color.FromRgb(0x00, 0x9F, 0xFF)),
                new SolidColorBrush(Color.FromRgb(0x9A, 0x4D, 0x42)),
                new SolidColorBrush(Color.FromRgb(0x00, 0xFF, 0xBE)),
                new SolidColorBrush(Color.FromRgb(0x78, 0x3F, 0xC1)),
                new SolidColorBrush(Color.FromRgb(0x1F, 0x96, 0x98)),
                new SolidColorBrush(Color.FromRgb(0xAC, 0xC5, 0x00)),
                new SolidColorBrush(Color.FromRgb(0xBF, 0xC0, 0x00)),
                new SolidColorBrush(Color.FromRgb(0xFF, 0xF5, 0x00)),
                new SolidColorBrush(Color.FromRgb(0x5A, 0x00, 0x00)),
                new SolidColorBrush(Color.FromRgb(0x00, 0x5A, 0x00)),
                new SolidColorBrush(Color.FromRgb(0x00, 0x00, 0x5A)),
                new SolidColorBrush(Color.FromRgb(0x5A, 0x5A, 0x00)),
                new SolidColorBrush(Color.FromRgb(0x5A, 0x00, 0x5A)),
                new SolidColorBrush(Color.FromRgb(0x00, 0x5A, 0x5A)),
                new SolidColorBrush(Color.FromRgb(0x7B, 0x7B, 0x7B)),
                new SolidColorBrush(Color.FromRgb(0xA3, 0x00, 0x00)),
                new SolidColorBrush(Color.FromRgb(0x00, 0xA3, 0x00)),
                new SolidColorBrush(Color.FromRgb(0x00, 0x00, 0xA3)),
                new SolidColorBrush(Color.FromRgb(0xA3, 0xA3, 0x00)),
                new SolidColorBrush(Color.FromRgb(0xA3, 0x00, 0xA3)),
                new SolidColorBrush(Color.FromRgb(0x00, 0xA3, 0xA3)),
                new SolidColorBrush(Color.FromRgb(0xFF, 0x7F, 0x00)),
                new SolidColorBrush(Color.FromRgb(0x00, 0x7F, 0xFF)),
                new SolidColorBrush(Color.FromRgb(0x7F, 0x00, 0xFF)),
                new SolidColorBrush(Color.FromRgb(0xFF, 0x00, 0x7F)),
                new SolidColorBrush(Color.FromRgb(0x7F, 0xFF, 0x00)),
                new SolidColorBrush(Color.FromRgb(0x00, 0xFF, 0x7F)),
                new SolidColorBrush(Color.FromRgb(0xFF, 0xA5, 0x00)),
                new SolidColorBrush(Color.FromRgb(0x00, 0xA5, 0xFF)),
                new SolidColorBrush(Color.FromRgb(0xA5, 0x00, 0xFF)),
                new SolidColorBrush(Color.FromRgb(0xFF, 0x00, 0xA5)),
                new SolidColorBrush(Color.FromRgb(0xA5, 0xFF, 0x00)),
                new SolidColorBrush(Color.FromRgb(0x00, 0xFF, 0xA5)),
                new SolidColorBrush(Color.FromRgb(0xCC, 0x33, 0x33)),
                new SolidColorBrush(Color.FromRgb(0x33, 0xCC, 0x33)),
                new SolidColorBrush(Color.FromRgb(0x33, 0x33, 0xCC)),
                new SolidColorBrush(Color.FromRgb(0xCC, 0xCC, 0x33)),
                new SolidColorBrush(Color.FromRgb(0xCC, 0x33, 0xCC)),
                new SolidColorBrush(Color.FromRgb(0x33, 0xCC, 0xCC)),
                new SolidColorBrush(Color.FromRgb(0x66, 0x66, 0x66)),
                new SolidColorBrush(Color.FromRgb(0x99, 0x33, 0x00)),
            };
            foreach (var brush in palette)
            {
                if (brush.CanFreeze)
                {
                    brush.Freeze();
                }
            }

            return palette;
        }
    }
}
