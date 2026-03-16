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
                "#FF0000",
                "#00FF00",
                "#000033",
                "#FF00B6",
                "#005300",
                "#FFD300",
                "#009FFF",
                "#9A4D42",
                "#00FFBE",
                "#783FC1",
                "#1F9698",
                "#ACC500",
                "#BFC000",
                "#FFF500",
                "#5A0000",
                "#005A00",
                "#00005A",
                "#5A5A00",
                "#5A005A",
                "#005A5A",
                "#7B7B7B",
                "#A30000",
                "#00A300",
                "#0000A3",
                "#A3A300",
                "#A300A3",
                "#00A3A3",
                "#FF7F00",
                "#007FFF",
                "#7F00FF",
                "#FF007F",
                "#7FFF00",
                "#00FF7F",
                "#FFA500",
                "#00A5FF",
                "#A500FF",
                "#FF00A5",
                "#A5FF00",
                "#00FFA5",
                "#CC3333",
                "#33CC33",
                "#3333CC",
                "#CCCC33",
                "#CC33CC",
                "#33CCCC",
                "#666666",
                "#993300",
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
