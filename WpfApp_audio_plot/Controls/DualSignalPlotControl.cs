using WpfApp_audio_plot.Helpers;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace WpfApp_audio_plot.Controls
{
    public sealed class DualSignalPlotControl : FrameworkElement
    {
        private const double YAxisWidth = 60;
        private const double XAxisHeight = 32;
        private const int MaxDrawPoints = 2000;
        private const int PcmBufferCapacity = 200_000;
        private const int EnergyBufferCapacity = 10_000;

        private readonly RingBuffer<double> _pcmData = new(PcmBufferCapacity);
        private readonly RingBuffer<double> _energyData = new(EnergyBufferCapacity);
        private int _pcmPointCount;
        private readonly List<int> _energyXPositions = new(EnergyBufferCapacity);

        private readonly Pen _energyPen;
        private readonly Pen _pcmPen;
        private readonly Pen _gridPen;
        private readonly Pen _axisPen;
        private readonly Brush _bgBrush;
        private readonly Brush _axisBgBrush;
        private readonly Brush _labelBrush;
        private readonly Typeface _typeface;
        private readonly StreamGeometry _energyGeom = new();
        private readonly StreamGeometry _pcmGeom = new();

        private volatile bool _renderDirty;
        private readonly DispatcherTimer _refreshTimer;

        public DualSignalPlotControl()
        {
            _bgBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x1E, 0x1E, 0x1E)));
            _axisBgBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x2D, 0x2D, 0x2D)));
            _labelBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xA0, 0xA8, 0xB0)));

            var gridBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x40, 0x44, 0x4A)));
            _gridPen = Freeze(new Pen(gridBrush, 1) { DashStyle = DashStyles.Dot });

            var axisBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x60, 0x68, 0x72)));
            _axisPen = Freeze(new Pen(axisBrush, 1));

            var energyBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x00, 0x78, 0xD4)));
            _energyPen = Freeze(new Pen(energyBrush, 2.0));

            var pcmBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xE8, 0x11, 0x23)));
            _pcmPen = Freeze(new Pen(pcmBrush, 1.0));

            _typeface = new Typeface("Consolas");
            ClipToBounds = true;

            _refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
            _refreshTimer.Tick += (_, _) =>
            {
                if (_renderDirty) { _renderDirty = false; InvalidateVisual(); }
            };

            Loaded += (_, _) => _refreshTimer.Start();
            Unloaded += (_, _) => _refreshTimer.Stop();
        }

        private static T Freeze<T>(T obj) where T : Freezable { obj.Freeze(); return obj; }

        public void AddFrame(int energy, short[] pcmSamples)
        {
            int pcmStart = _pcmPointCount;
            for (int i = 0; i < pcmSamples.Length; i++)
            {
                _pcmData.Push(pcmSamples[i]);
                _pcmPointCount++;
            }
            _energyData.Push(energy);
            _energyXPositions.Add(pcmStart + pcmSamples.Length / 2);
            while (_energyXPositions.Count > EnergyBufferCapacity + 1000)
                _energyXPositions.RemoveAt(0);
            _renderDirty = true;
        }

        public void ClearAll()
        {
            _pcmData.Clear();
            _energyData.Clear();
            _energyXPositions.Clear();
            _pcmPointCount = 0;
            _renderDirty = true;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            double w = ActualWidth, h = ActualHeight;
            if (w <= 0 || h <= 0) return;

            double plotLeft = YAxisWidth, plotRight = w;
            double plotTop = 0, plotBottom = h - XAxisHeight;
            double plotWidth = plotRight - plotLeft, plotHeight = plotBottom - plotTop;
            if (plotWidth <= 0 || plotHeight <= 0) return;

            int pcmCount = _pcmData.Count;
            if (pcmCount < 2) return;

            dc.DrawRectangle(_bgBrush, null, new Rect(0, 0, w, h));
            dc.DrawRectangle(_axisBgBrush, null, new Rect(0, 0, YAxisWidth, plotBottom));
            dc.DrawRectangle(_axisBgBrush, null, new Rect(0, plotBottom, w, XAxisHeight));

            int xMax = _pcmPointCount;
            int xMin = Math.Max(0, xMax - MaxDrawPoints);

            double yMin = double.MaxValue, yMax = double.MinValue;
            int dataStart = Math.Max(0, pcmCount - MaxDrawPoints);
            for (int i = dataStart; i < pcmCount; i++)
            {
                double v = _pcmData[i];
                if (v < yMin) yMin = v;
                if (v > yMax) yMax = v;
            }
            for (int i = _energyData.Count - 1; i >= 0; i--)
            {
                if (_energyXPositions[i] < xMin) break;
                double v = _energyData[i];
                if (v < yMin) yMin = v;
                if (v > yMax) yMax = v;
            }
            if (yMin >= yMax) { yMin -= 1; yMax += 1; }
            double yMargin = (yMax - yMin) * 0.05;
            if (yMargin < 1) yMargin = 10;
            yMin -= yMargin;
            yMax += yMargin;

            DrawGrid(dc, plotLeft, plotRight, plotTop, plotBottom, yMin, yMax, xMin, xMax);
            DrawPcmCurve(dc, xMin, xMax, yMin, yMax, plotLeft, plotTop, plotBottom, plotWidth, plotHeight);
            DrawEnergyCurve(dc, xMin, xMax, yMin, yMax, plotLeft, plotTop, plotBottom, plotWidth, plotHeight);
            dc.DrawRectangle(null, _axisPen, new Rect(plotLeft, plotTop, plotWidth, plotHeight));
            DrawLegend(dc, plotLeft, plotTop);
        }

        private void DrawGrid(DrawingContext dc,
            double plotLeft, double plotRight, double plotTop, double plotBottom,
            double yMin, double yMax, int xMin, int xMax)
        {
            double plotWidth = plotRight - plotLeft;
            double plotHeight = plotBottom - plotTop;

            var (yTickStep, yLabelFormat) = CalcTickStep(yMax - yMin);
            double yStart = Math.Floor(yMin / yTickStep) * yTickStep;
            for (double yv = yStart; yv <= yMax; yv += yTickStep)
            {
                double py = plotBottom - (yv - yMin) / (yMax - yMin) * plotHeight;
                if (py >= plotTop - 1 && py <= plotBottom + 1)
                {
                    dc.DrawLine(_gridPen, new Point(plotLeft, py), new Point(plotRight, py));
                    var ft = new FormattedText(yv.ToString(yLabelFormat),
                        System.Globalization.CultureInfo.InvariantCulture,
                        FlowDirection.LeftToRight, _typeface, 10, _labelBrush, 1.0);
                    dc.DrawText(ft, new Point(plotLeft - ft.Width - 6, py - ft.Height / 2));
                }
            }

            int xRange = xMax - xMin;
            var (xTickStepF, _) = CalcTickStep(xRange);
            int xTickStep = xTickStepF < 1 ? 1 : (int)xTickStepF;
            int xStart = (xMin / xTickStep) * xTickStep;
            for (int xv = xStart; xv <= xMax; xv += xTickStep)
            {
                double px = plotLeft + (double)(xv - xMin) / xRange * plotWidth;
                if (px >= plotLeft && px <= plotRight)
                {
                    dc.DrawLine(_gridPen, new Point(px, plotTop), new Point(px, plotBottom));
                    var ft = new FormattedText(xv.ToString(),
                        System.Globalization.CultureInfo.InvariantCulture,
                        FlowDirection.LeftToRight, _typeface, 10, _labelBrush, 1.0);
                    dc.DrawText(ft, new Point(px - ft.Width / 2, plotBottom + 4));
                }
            }
        }

        private void DrawPcmCurve(DrawingContext dc,
            int xMin, int xMax, double yMin, double yMax,
            double plotLeft, double plotTop, double plotBottom, double plotWidth, double plotHeight)
        {
            int dataCount = _pcmData.Count;
            int dataStart = Math.Max(0, dataCount - (xMax - xMin));
            int visibleCount = dataCount - dataStart;
            if (visibleCount < 2) return;

            int pixelCols = Math.Min(MaxDrawPoints, (int)plotWidth);
            if (pixelCols < 2) pixelCols = 2;

            // Build min/max per pixel column
            double[] colMin = new double[pixelCols];
            double[] colMax = new double[pixelCols];
            bool[] colHas = new bool[pixelCols];
            for (int i = 0; i < pixelCols; i++) colHas[i] = false;

            for (int i = 0; i < visibleCount; i++)
            {
                double val = _pcmData[dataStart + i];
                int col = (int)((double)i / (xMax - xMin) * pixelCols);
                if (col >= pixelCols) col = pixelCols - 1;

                if (!colHas[col])
                {
                    colMin[col] = val;
                    colMax[col] = val;
                    colHas[col] = true;
                }
                else
                {
                    if (val < colMin[col]) colMin[col] = val;
                    if (val > colMax[col]) colMax[col] = val;
                }
            }

            _pcmGeom.Clear();
            using (var ctx = _pcmGeom.Open())
            {
                for (int col = 0; col < pixelCols; col++)
                {
                    if (!colHas[col]) continue;
                    double px1 = plotLeft + (double)col / pixelCols * plotWidth;
                    double px2 = plotLeft + (double)(col + 1) / pixelCols * plotWidth;
                    double pyMin = plotBottom - (colMin[col] - yMin) / (yMax - yMin) * plotHeight;
                    double pyMax = plotBottom - (colMax[col] - yMin) / (yMax - yMin) * plotHeight;
                    ctx.BeginFigure(new Point(px1, pyMin), false, false);
                    ctx.LineTo(new Point(px1, pyMax), true, false);
                    ctx.LineTo(new Point(px2, pyMax), true, false);
                    ctx.LineTo(new Point(px2, pyMin), true, false);
                }
            }
            dc.DrawGeometry(null, _pcmPen, _pcmGeom);
        }

        private void DrawEnergyCurve(DrawingContext dc,
            int xMin, int xMax, double yMin, double yMax,
            double plotLeft, double plotTop, double plotBottom, double plotWidth, double plotHeight)
        {
            int n = _energyData.Count;
            if (n < 2) return;
            double xRange = xMax - xMin;
            if (xRange <= 0) return;

            _energyGeom.Clear();
            using (var ctx = _energyGeom.Open())
            {
                bool first = true;
                for (int i = 0; i < n; i++)
                {
                    int ex = _energyXPositions[i];
                    if (ex < xMin) continue;
                    if (ex > xMax) break;
                    double px = plotLeft + (ex - xMin) / xRange * plotWidth;
                    double py = plotBottom - (_energyData[i] - yMin) / (yMax - yMin) * plotHeight;
                    py = Math.Max(plotTop, Math.Min(plotBottom, py));
                    if (first) { ctx.BeginFigure(new Point(px, py), false, false); first = false; }
                    else { ctx.LineTo(new Point(px, py), true, false); }
                }
            }
            dc.DrawGeometry(null, _energyPen, _energyGeom);
        }

        private void DrawLegend(DrawingContext dc, double plotLeft, double plotTop)
        {
            double lx = plotLeft + 8, ly = plotTop + 4;
            dc.DrawLine(_energyPen, new Point(lx, ly), new Point(lx + 20, ly));
            dc.DrawText(new FormattedText("Energy / Value", System.Globalization.CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, _typeface, 10,
                new SolidColorBrush(Color.FromRgb(0x00, 0x78, 0xD4)), 1.0), new Point(lx + 24, ly - 7));
            ly += 16;
            dc.DrawLine(_pcmPen, new Point(lx, ly), new Point(lx + 20, ly));
            dc.DrawText(new FormattedText("PCM Audio", System.Globalization.CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, _typeface, 10,
                new SolidColorBrush(Color.FromRgb(0xE8, 0x11, 0x23)), 1.0), new Point(lx + 24, ly - 7));
        }

        private static (double step, string format) CalcTickStep(double range)
        {
            if (range <= 0) return (1, "F0");
            double rough = range / 6.0;
            double exp = Math.Floor(Math.Log10(rough));
            double mantissa = rough / Math.Pow(10, exp);
            double step = mantissa <= 1.5 ? Math.Pow(10, exp)
                        : mantissa <= 3.5 ? 2 * Math.Pow(10, exp)
                        : mantissa <= 7.5 ? 5 * Math.Pow(10, exp)
                        : 10 * Math.Pow(10, exp);
            string fmt = exp >= 3 ? "F0" : exp >= 0 ? "F0" : $"F{-((int)exp - 1)}";
            return (step, fmt);
        }
    }
}