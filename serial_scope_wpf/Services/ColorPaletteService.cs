using System.Windows.Media;

namespace serial_scope_wpf.Services
{
    public sealed class ColorPaletteService
    {
        public Brush[] GetDefaultPalette()
        {
            // 使用 Hex 字符串，便于在 VS / VS Code 中直接预览颜色
            string[] hexPalette =
            {
                "#0000FF",
                "#E60000",
                "#008000",
                "#000033",
                "#CC0092",
                "#008A17",
                "#806A00",
                "#0070F7",
                "#9A4D42",
                "#00805F",
                "#783FC1",
                "#1F8198",
                "#697900",
                "#8B7500",
                "#5C8200",
                "#5A0000",
                "#008A23",
                "#00005A",
                "#618100",
                "#5A005A",
                "#005A5A",
                "#6E6E6E",
                "#A30000",
                "#008A00",
                "#0000A3",
                "#4D8500",
                "#A300A3",
                "#008670",
                "#B35900",
                "#0072E6",
                "#7F00FF",
                "#E60072",
                "#408000",
                "#008040",
                "#996300",
                "#0D6DFF",
                "#A500FF",
                "#CC0084",
                "#528000",
                "#008053",
                "#CC3333",
                "#1F7A1F",
                "#3333CC",
                "#687F20",
                "#B82EB8",
                "#22875D",
                "#4A4A64",
                "#993300"
            };

            var palette = hexPalette
                .Select(hex => new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)!))
                .Cast<Brush>()
                .ToArray();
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
