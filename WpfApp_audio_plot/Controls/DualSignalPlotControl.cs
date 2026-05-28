using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace WpfApp_audio_plot.Controls
{
    /// <summary>
    /// Dual-subplot oscilloscope control:
    ///   Top subplot  (~60%) — PCM waveform (red),   Y-axis fixed 1000~4000
    ///   Bottom subplot (~40%) — Energy dots+line (blue), Y-axis fixed 0~1000
    ///   Shared scrolling X-axis: 2-second time window, sample-rate based
    ///   PCM first sample of each frame aligns with energy point on X-axis
    /// </summary>
    public sealed class DualSignalPlotControl : FrameworkElement
    {
        // ── Layout ────────────────────────────────────────────────────
        private const double YAxisWidth   = 70;
        private const double XAxisHeight  = 32;
        private const double SubplotGap   = 18;  // at least one character height between subplots
        private const double PcmPlotRatio = 0.60;

        // ── Fixed Y-axis ranges ──────────────────────────────────────
        private const double PcmYMin    = 1000;
        private const double PcmYMax    = 4000;
        private const double EnergyYMin = 0;
        private const double EnergyYMax = 1000;

        // ── PCM time window ──────────────────────────────────────────
        private const int    SampleRate      = 8000;
        private const double TimeWindowSec   = 2.0;
        private const int    PcmBufferSize   = (int)(SampleRate * TimeWindowSec); // 16000

        // ── Energy ───────────────────────────────────────────────────
        private const int EnergyMaxLen = 500;

        // ── PCM data: rolling array ──────────────────────────────────
        private readonly short[] _pcmBuf = new short[PcmBufferSize];
        private int _pcmCount;          // valid samples in buffer
        private long _pcmStartIndex;    // global sample index of _pcmBuf[0]

        // ── Energy data: list of (globalSampleIndex, value) ──────────
        private readonly List<(long index, int value)> _energyItems = new(EnergyMaxLen);

        // ── Pre-allocated render buffers ─────────────────────────────
        private double[] _colMin = Array.Empty<double>();
        private double[] _colMax = Array.Empty<double>();
        private bool[]   _colHas = Array.Empty<bool>();
        private int _allocCols;
        private readonly List<Point> _ePts = new(512);

        // ── Drawing resources (frozen) ───────────────────────────────
        private readonly Pen    _energyPen;
        private readonly Pen    _pcmPen;
        private readonly Pen    _gridPen;
        private readonly Pen    _subplotBorderPen;
        private readonly Brush  _bgBrush;
        private readonly Brush  _axisBgBrush;
        private readonly Brush  _labelBrush;
        private readonly Brush  _legendEnergyBrush;
        private readonly Brush  _legendPcmBrush;
        private readonly Brush  _energyDotBrush;
        private readonly Typeface _typeface;

        // ── Render throttle ──────────────────────────────────────────
        // Immediate rendering: schedule InvalidateVisual on the next WPF
        // render frame via Dispatcher.BeginInvoke, so display is in sync
        // with incoming data instead of waiting for a polling timer.
        private bool _renderPending;  // true if a render callback is already queued

        private Rect _pcmRect, _energyRect;

        // ══════════════════════════════════════════════════════════════
        //  Construction
        // ══════════════════════════════════════════════════════════════

        public DualSignalPlotControl()
        {
            _bgBrush           = F(new SolidColorBrush(Color.FromRgb(0x1E, 0x1E, 0x1E)));
            _axisBgBrush       = F(new SolidColorBrush(Color.FromRgb(0x2D, 0x2D, 0x2D)));
            _labelBrush        = F(new SolidColorBrush(Color.FromRgb(0xA0, 0xA8, 0xB0)));
            _legendEnergyBrush = F(new SolidColorBrush(Color.FromRgb(0x00, 0x78, 0xD4)));
            _legendPcmBrush    = F(new SolidColorBrush(Color.FromRgb(0xE8, 0x11, 0x23)));
            _energyDotBrush    = F(new SolidColorBrush(Color.FromRgb(0x60, 0xA0, 0xE0)));

            _gridPen           = F(new Pen(F(new SolidColorBrush(Color.FromRgb(0x40,0x44,0x4A))), 1) { DashStyle = DashStyles.Dot });
            _subplotBorderPen  = F(new Pen(F(new SolidColorBrush(Color.FromRgb(0x50,0x54,0x5A))), 1));
            _energyPen         = F(new Pen(F(new SolidColorBrush(Color.FromRgb(0x00,0x78,0xD4))), 1.5));
            _pcmPen            = F(new Pen(F(new SolidColorBrush(Color.FromRgb(0xE8,0x11,0x23))), 1.0));

            _typeface = new Typeface("Consolas");
            ClipToBounds = true;
        }

        private static T F<T>(T o) where T : Freezable { o.Freeze(); return o; }

        // ══════════════════════════════════════════════════════════════
        //  Public API
        // ══════════════════════════════════════════════════════════════

        public void AddFrame(int energy, short[] pcmSamples)
        {
            int n = pcmSamples.Length;
            long frameStartIndex = _pcmStartIndex + _pcmCount;

            // Roll PCM buffer if needed
            if (_pcmCount + n <= PcmBufferSize)
            {
                Array.Copy(pcmSamples, 0, _pcmBuf, _pcmCount, n);
                _pcmCount += n;
            }
            else
            {
                int shift = _pcmCount + n - PcmBufferSize;
                if (shift > 0 && _pcmCount > shift)
                    Array.Copy(_pcmBuf, shift, _pcmBuf, 0, _pcmCount - shift);
                _pcmStartIndex += shift;
                _pcmCount = Math.Max(_pcmCount - shift, 0);
                if (_pcmCount > PcmBufferSize - n)
                {
                    _pcmStartIndex += _pcmCount - (PcmBufferSize - n);
                    _pcmCount = PcmBufferSize - n;
                }
                Array.Copy(pcmSamples, 0, _pcmBuf, _pcmCount, n);
                _pcmCount += n;
            }

            // Energy: store with the global sample index of the frame's first sample
            // This ensures alignment: energy point X == PCM first sample X
            _energyItems.Add((frameStartIndex, energy));
            if (_energyItems.Count > EnergyMaxLen)
                _energyItems.RemoveAt(0);

            ScheduleRender();
        }

        public void ClearAll()
        {
            _pcmCount = 0;
            _pcmStartIndex = 0;
            _energyItems.Clear();
            InvalidateVisual();
        }

        /// <summary>
        /// Schedule a render on the next WPF render frame.
        /// Uses Dispatcher.BeginInvoke at Render priority so the display
        /// updates immediately when data arrives — no polling delay.
        /// Coalesces multiple AddFrame calls into one render.
        /// </summary>
        private void ScheduleRender()
        {
            if (_renderPending) return;
            _renderPending = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Render, () =>
            {
                _renderPending = false;
                InvalidateVisual();
            });
        }

        // ══════════════════════════════════════════════════════════════
        //  Render
        // ══════════════════════════════════════════════════════════════

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            double w = ActualWidth, h = ActualHeight;
            if (w <= YAxisWidth + 20 || h <= XAxisHeight + 20) return;

            double pw = w - YAxisWidth;
            double ah = h - XAxisHeight - SubplotGap;
            double pcmH = ah * PcmPlotRatio;
            double engH = ah * (1 - PcmPlotRatio);

            _pcmRect    = new Rect(YAxisWidth, 0,                pw, pcmH);
            _energyRect = new Rect(YAxisWidth, pcmH + SubplotGap, pw, engH);

            dc.DrawRectangle(_bgBrush,    null, new Rect(0, 0, w, h));
            dc.DrawRectangle(_axisBgBrush, null, new Rect(0, 0, YAxisWidth, h - XAxisHeight));
            dc.DrawRectangle(_axisBgBrush, null, new Rect(0, h - XAxisHeight, w, XAxisHeight));

            // Scrolling X-axis: show last 2 seconds
            long newestSample = _pcmStartIndex + _pcmCount;
            double xMaxSec = (double)newestSample / SampleRate;
            double xMinSec = xMaxSec - TimeWindowSec;
            if (xMinSec < 0) xMinSec = 0;

            // PCM subplot
            if (_pcmCount >= 2)
            {
                DrawBorder(dc, _pcmRect);
                DrawYGrid(dc, _pcmRect, PcmYMin, PcmYMax);
                DrawPcm(dc, xMinSec, xMaxSec);
            }

            // Energy subplot
            if (_energyItems.Count >= 1)
            {
                DrawBorder(dc, _energyRect);
                DrawYGrid(dc, _energyRect, EnergyYMin, EnergyYMax);
                DrawEnergy(dc, xMinSec, xMaxSec);
            }

            // Shared X-axis: vertical grid lines span BOTH subplots + gap
            DrawSharedXGrid(dc, xMinSec, xMaxSec);

            // X-axis labels at the very bottom
            DrawXLabels(dc, _energyRect, xMinSec, xMaxSec);

            DrawLegend(dc, _pcmRect.X + 8, _pcmRect.Y + 4);
        }

        // ══════════════════════════════════════════════════════════════
        //  Grid
        // ══════════════════════════════════════════════════════════════

        private void DrawBorder(DrawingContext dc, Rect r)
            => dc.DrawRectangle(null, _subplotBorderPen, r);

        private void DrawYGrid(DrawingContext dc, Rect r, double yMin, double yMax)
        {
            var (yStep, yFmt) = TickStep(yMax - yMin);
            for (double yv = Math.Floor(yMin / yStep) * yStep; yv <= yMax; yv += yStep)
            {
                double py = r.Bottom - (yv - yMin) / (yMax - yMin) * r.Height;
                if (py < r.Y - 1 || py > r.Bottom + 1) continue;
                dc.DrawLine(_gridPen, new Point(r.X, py), new Point(r.Right, py));
                var ft = new FormattedText(yv.ToString(yFmt), CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight, _typeface, 10, _labelBrush, 1.0);
                dc.DrawText(ft, new Point(r.X - ft.Width - 6, py - ft.Height / 2));
            }
        }

        private void DrawSharedXGrid(DrawingContext dc, double xMin, double xMax)
        {
            double xRange = xMax - xMin;
            if (xRange <= 0) return;
            // Vertical lines span from top of PCM subplot to bottom of Energy subplot
            double topY = _pcmRect.Y;
            double bottomY = _energyRect.Bottom;
            double plotLeft = _pcmRect.X;
            double plotWidth = _pcmRect.Width;

            for (double sv = Math.Ceiling(xMin); sv <= xMax; sv += 1.0)
            {
                double px = plotLeft + (sv - xMin) / xRange * plotWidth;
                if (px < plotLeft || px > plotLeft + plotWidth) continue;
                dc.DrawLine(_gridPen, new Point(px, topY), new Point(px, bottomY));
            }
        }

        // X-axis labels (drawn once at the bottom of the whole control)
        // Called from OnRender after both subplots
        private void DrawXLabels(DrawingContext dc, Rect r, double xMin, double xMax)
        {
            double xRange = xMax - xMin;
            if (xRange <= 0) return;
            double ly = r.Bottom + 4;
            for (double sv = Math.Ceiling(xMin); sv <= xMax; sv += 1.0)
            {
                double px = r.X + (sv - xMin) / xRange * r.Width;
                if (px < r.X || px > r.Right) continue;
                var ft = new FormattedText($"{sv:F0}s", CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight, _typeface, 10, _labelBrush, 1.0);
                dc.DrawText(ft, new Point(px - ft.Width / 2, ly));
            }
        }

        // ══════════════════════════════════════════════════════════════
        //  PCM Curve — min/max per pixel column, scrolling X-axis
        // ══════════════════════════════════════════════════════════════

        private void DrawPcm(DrawingContext dc, double xMinSec, double xMaxSec)
        {
            Rect r = _pcmRect;
            int n = _pcmCount;
            if (n < 2) return;

            double xRange = xMaxSec - xMinSec;
            if (xRange <= 0) return;

            int cols = Math.Min(2000, (int)r.Width);
            if (cols < 2) cols = 2;
            EnsureCols(cols);

            double yRange = PcmYMax - PcmYMin;

            // Map each PCM sample to a pixel column based on its time
            // Sample at buffer index i has global index = _pcmStartIndex + i
            // Time = (_pcmStartIndex + i) / SampleRate
            long startIdx = _pcmStartIndex;
            double invRate = 1.0 / SampleRate;
            double invXRange = r.Width / xRange;

            for (int i = 0; i < n; i++)
            {
                double t = (startIdx + i) * invRate;
                double pxRel = (t - xMinSec) * invXRange;
                int col = (int)(pxRel / r.Width * cols);
                if (col < 0) col = 0;
                if (col >= cols) col = cols - 1;

                double val = _pcmBuf[i];
                if (!_colHas[col])
                {
                    _colMin[col] = val;
                    _colMax[col] = val;
                    _colHas[col] = true;
                }
                else
                {
                    if (val < _colMin[col]) _colMin[col] = val;
                    if (val > _colMax[col]) _colMax[col] = val;
                }
            }

            // Build geometry
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                for (int c = 0; c < cols; c++)
                {
                    if (!_colHas[c]) continue;
                    double px = r.X + (double)c / cols * r.Width;
                    double pyLo = r.Bottom - (_colMax[c] - PcmYMin) / yRange * r.Height;
                    double pyHi = r.Bottom - (_colMin[c] - PcmYMin) / yRange * r.Height;
                    ctx.BeginFigure(new Point(px, pyLo), false, false);
                    ctx.LineTo(new Point(px, pyHi), true, false);
                }
            }
            g.Freeze();
            dc.DrawGeometry(null, _pcmPen, g);
        }

        // ══════════════════════════════════════════════════════════════
        //  Energy Curve — dots + line, X-aligned with PCM
        // ══════════════════════════════════════════════════════════════

        private void DrawEnergy(DrawingContext dc, double xMinSec, double xMaxSec)
        {
            Rect r = _energyRect;
            double xRange = xMaxSec - xMinSec;
            if (xRange <= 0) return;
            double yRange = EnergyYMax - EnergyYMin;
            double invRate = 1.0 / SampleRate;

            _ePts.Clear();
            for (int i = 0; i < _energyItems.Count; i++)
            {
                double t = _energyItems[i].index * invRate;
                if (t < xMinSec) continue;
                if (t > xMaxSec) break;
                double px = r.X + (t - xMinSec) / xRange * r.Width;
                double py = r.Bottom - (_energyItems[i].value - EnergyYMin) / yRange * r.Height;
                py = Math.Max(r.Y, Math.Min(r.Bottom, py));
                _ePts.Add(new Point(px, py));
            }

            if (_ePts.Count == 0) return;

            // Draw line connecting points
            if (_ePts.Count >= 2)
            {
                var lg = new StreamGeometry();
                using (var ctx = lg.Open())
                {
                    ctx.BeginFigure(_ePts[0], false, false);
                    for (int i = 1; i < _ePts.Count; i++)
                        ctx.LineTo(_ePts[i], true, false);
                }
                lg.Freeze();
                dc.DrawGeometry(null, _energyPen, lg);
            }

            // Draw dots at each point
            for (int i = 0; i < _ePts.Count; i++)
                dc.DrawEllipse(_energyDotBrush, null, _ePts[i], 3, 3);
        }

        // ══════════════════════════════════════════════════════════════
        //  Legend
        // ══════════════════════════════════════════════════════════════

        private void DrawLegend(DrawingContext dc, double lx, double ly)
        {
            // Energy: dot + line
            dc.DrawEllipse(_energyDotBrush, null, new Point(lx + 4, ly + 7), 3, 3);
            dc.DrawLine(_energyPen, new Point(lx + 8, ly + 7), new Point(lx + 20, ly + 7));
            dc.DrawText(new FormattedText("Energy", CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, _typeface, 10, _legendEnergyBrush, 1.0),
                new Point(lx + 24, ly));

            ly += 16;
            dc.DrawLine(_pcmPen, new Point(lx, ly + 7), new Point(lx + 20, ly + 7));
            dc.DrawText(new FormattedText("PCM Audio", CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, _typeface, 10, _legendPcmBrush, 1.0),
                new Point(lx + 24, ly));
        }

        // ══════════════════════════════════════════════════════════════
        //  Helpers
        // ══════════════════════════════════════════════════════════════

        private void EnsureCols(int cols)
        {
            if (cols == _allocCols) { Array.Clear(_colHas, 0, cols); return; }
            _colMin = new double[cols];
            _colMax = new double[cols];
            _colHas = new bool[cols];
            _allocCols = cols;
        }

        private static (double step, string fmt) TickStep(double range)
        {
            if (range <= 0) return (1, "F0");
            double rough = range / 6.0;
            double exp = Math.Floor(Math.Log10(rough));
            double m = rough / Math.Pow(10, exp);
            double step = m <= 1.5 ? Math.Pow(10, exp)
                        : m <= 3.5 ? 2 * Math.Pow(10, exp)
                        : m <= 7.5 ? 5 * Math.Pow(10, exp)
                        : 10 * Math.Pow(10, exp);
            return (step, exp >= 0 ? "F0" : $"F{-((int)exp - 1)}");
        }
    }
}