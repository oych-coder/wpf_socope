using System.Windows.Media;

namespace serial_scope_wpf.Services
{
    public sealed class ColorPaletteService
    {
        public Brush[] GetDefaultPalette()
        {
            return new Brush[]
            {
                Brushes.SteelBlue,
                Brushes.Red,
                Brushes.LimeGreen,
                Brushes.Goldenrod,
                Brushes.MediumPurple,
                Brushes.CadetBlue,
                Brushes.DarkSlateGray,
            };
        }
    }
}
