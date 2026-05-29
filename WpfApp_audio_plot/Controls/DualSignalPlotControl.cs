using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace WpfApp_audio_plot.Controls
{
    /// <summary>
    /// Dual-subplot oscilloscope control:
    ///   Top subplot  (~60%) — PCM waveform (red),   Y-axis zoomable 0~4096
    ///   Bottom subplot (~40%) — Energy dots+line (blue), Y-axis zoomable 0~1000
    ///   Shared scrolling X-axis: 2-second time window, sample-rate based
    ///   
    ///   X-axis zoom (paused): scroll wheel = zoom, left-drag = pan
    ///   Y-axis zoom (always): right-click drag on Y-axis area = zoom/pan Y range
    /// </summary>
    public sealed class DualSignalPlotControl : FrameworkElement
    {
        // ── Layout ────────────────────────────────────────────────────
        private const double YAxisWidth   = 70;
        private const double XAxisHeight  = 32;
        private const double SubplotGap   = 18;
        private const double PcmPlotRatio = 0.60;

        // ── Y-axis full ranges ──────────────────────────────────────
        private const double PcmYFullMin    = 0;
        private const double PcmYFullMax    = 4096;
        private const double EnergyYFullMin = 0;
        private const double EnergyYFullMax = 1000;

        // ── Y-axis visible ranges (zoomable) ────────────────────────
        private double _pcmYVisMin    = PcmYFullMin;
        private double _pcmYVisMax    = PcmYFullMax;
        private double _energyYVisMin = EnergyYFullMin;
        private double _energyYVisMax = EnergyYFullMax;

        // ── PCM time window ──────────────────────────────────────────
        private const int    SampleRate      = 8000;
        private const double TimeWindowSec   = 2.0;
        private const double DataCacheSec    = 10.0;
        private const int    PcmBufferSize   = (int)(SampleRate * DataCacheSec);

        // ── Energy ───────────────────────────────────────────────────
        private const int EnergyMaxLen = 400;

        // ── PCM data: rolling array ──────────────────────────────────
        private readonly short[] _pcmBuf = new short[PcmBufferSize];
        private int _pcmCount;
        private long _pcmStartIndex;

        // ── Energy data ──────────────────────────────────────────────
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
        private readonly Brush  _zoomInfoBrush;
        private readonly Typeface _typeface;

        // ── Render throttle ──────────────────────────────────────────
        private bool _renderPending;

        private Rect _pcmRect, _energyRect;

        // ── X-axis zoom / pan (paused mode) ─────────────────────────
        private bool   _isRunning = true;
        private double _zoomFactor = 1.0;
        private double _viewCenterSec;
        private bool   _isDraggingX;
        private double _dragStartMouseX;
        private double _dragStartViewCenter;

        private const double MinZoomFactor = 0.005;
        private const double MaxZoomFactor = 5.0;
        private const double ZoomStep = 1.25;

        // ── Y-axis zoom / pan (right-click drag) ────────────────────
        private bool   _isDraggingY;
        private double _dragStartMouseY;
        private double _dragStartYVisMin;
        private double _dragStartYVisMax;
        private bool   _dragYIsPcm;  // true = PCM subplot, false = Energy subplot

        public bool IsRunning
        {
            get => _isRunning;
            set
            {
                if (_isRunning == value) return;
                _isRunning = value;
                if (_isRunning)
                {
                    _zoomFactor = 1.0;
                }
                else
                {
                    long newestSample = _pcmStartIndex + _pcmCount;
                    _viewCenterSec = (double)newestSample / SampleRate - TimeWindowSec / 2;
                    if (_viewCenterSec < 0) _viewCenterSec = TimeWindowSec / 2;
                    _zoomFactor = 1.0;
                }
                Cursor = _isRunning ? Cursors.Arrow : Cursors.Hand;
                InvalidateVisual();
            }
        }

        // ══════════════════════════════════════════════════════════════
        //  Construction
        // ══════════════════════════════════════════════════════════════

        public DualSignalPlotControl()
        {
            _bgBrush           = F(new SolidColorBrush(Color.FromRgb(0xFF, 0xFF, 0xFF)));
            _axisBgBrush       = F(new SolidColorBrush(Color.FromRgb(0xF0, 0xF0, 0xF0)));
            _labelBrush        = F(new SolidColorBrush(Color.FromRgb(0x33, 0x33, 0x33)));
            _legendEnergyBrush = F(new SolidColorBrush(Color.FromRgb(0x00, 0x56, 0xA0)));
            _legendPcmBrush    = F(new SolidColorBrush(Color.FromRgb(0xC0, 0x00, 0x10)));
            _energyDotBrush    = F(new SolidColorBrush(Color.FromRgb(0x00, 0x56, 0xA0)));
            _zoomInfoBrush     = F(new SolidColorBrush(Color.FromRgb(0x80, 0x00, 0x80)));

            _gridPen           = F(new Pen(F(new SolidColorBrush(Color.FromRgb(0xD0,0xD0,0xD0))), 1) { DashStyle = DashStyles.Dot });
            _subplotBorderPen  = F(new Pen(F(new SolidColorBrush(Color.FromRgb(0xA0,0xA0,0xA0))), 1));
            _energyPen         = F(new Pen(F(new SolidColorBrush(Color.FromRgb(0x00,0x56,0xA0))), 1.5));
            _pcmPen            = F(new Pen(F(new SolidColorBrush(Color.FromRgb(0xC0,0x00,0x10))), 1.0));

            _typeface = new Typeface("Consolas");
            ClipToBounds = true;
            Focusable = true;
        }

        private static T F<T>(T o) where T : Freezable { o.Freeze(); return o; }

        // ══════════════════════════════════════════════════════════════
        //  Public API
        // ══════════════════════════════════════════════════════════════

        public void AddFrame(int energy, short[] pcmSamples)
        {
            int n = pcmSamples.Length;
            long frameStartIndex = _pcmStartIndex + _pcmCount;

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
            _zoomFactor = 1.0;
            _pcmYVisMin = PcmYFullMin;
            _pcmYVisMax = PcmYFullMax;
            _energyYVisMin = EnergyYFullMin;
            _energyYVisMax = EnergyYFullMax;
            InvalidateVisual();
        }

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
        //  Mouse handling
        // ══════════════════════════════════════════════════════════════

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            base.OnMouseWheel(e);

            Point pos = e.GetPosition(this);
            double mouseX = pos.X;
            double mouseY = pos.Y;

            // Y-axis zoom works in BOTH running and paused modes
            if (mouseX < YAxisWidth)
            {
                bool isPcm = mouseY < _pcmRect.Bottom;
                ZoomYAxis(isPcm, e.Delta > 0, mouseY);
                InvalidateVisual();
                e.Handled = true;
                return;
            }

            // X-axis zoom only in paused mode
            if (_isRunning) return;

            // If mouse is in plot area → zoom X-axis
            double plotLeft = _pcmRect.X;
            double plotWidth = _pcmRect.Width;
            if (mouseX < plotLeft || mouseX > plotLeft + plotWidth) return;

            double currentWindow = TimeWindowSec * _zoomFactor;
            double xMin = _viewCenterSec - currentWindow / 2;
            double tMouse = xMin + (mouseX - plotLeft) / plotWidth * currentWindow;

            double factor = e.Delta > 0 ? 1.0 / ZoomStep : ZoomStep;
            double newZoom = _zoomFactor * factor;
            if (newZoom < MinZoomFactor) newZoom = MinZoomFactor;
            if (newZoom > MaxZoomFactor) newZoom = MaxZoomFactor;
            _zoomFactor = newZoom;

            double newWindow = TimeWindowSec * _zoomFactor;
            double ratio = (mouseX - plotLeft) / plotWidth;
            _viewCenterSec = tMouse + newWindow * (0.5 - ratio);

            ClampViewCenter();
            InvalidateVisual();
            e.Handled = true;
        }

        private void ZoomYAxis(bool isPcm, bool zoomIn, double mouseY)
        {
            double visMin, visMax, fullMin, fullMax;
            if (isPcm)
            {
                visMin = _pcmYVisMin; visMax = _pcmYVisMax;
                fullMin = PcmYFullMin; fullMax = PcmYFullMax;
            }
            else
            {
                visMin = _energyYVisMin; visMax = _energyYVisMax;
                fullMin = EnergyYFullMin; fullMax = EnergyYFullMax;
            }

            double range = visMax - visMin;
            Rect r = isPcm ? _pcmRect : _energyRect;

            // Calculate Y value under mouse
            double mouseRatio = 1.0 - (mouseY - r.Y) / r.Height;
            mouseRatio = Math.Max(0, Math.Min(1, mouseRatio));
            double yMouse = visMin + mouseRatio * range;

            double factor = zoomIn ? 1.0 / ZoomStep : ZoomStep;
            double newRange = range * factor;

            // Clamp: minimum range = 10 units, maximum = full range
            if (newRange < 10) newRange = 10;
            if (newRange > fullMax - fullMin) newRange = fullMax - fullMin;

            // Recalculate visMin/visMax keeping yMouse at same screen position
            visMin = yMouse - mouseRatio * newRange;
            visMax = yMouse + (1 - mouseRatio) * newRange;

            // Clamp to full range
            if (visMin < fullMin) { visMax += fullMin - visMin; visMin = fullMin; }
            if (visMax > fullMax) { visMin -= visMax - fullMax; visMax = fullMax; }
            if (visMin < fullMin) visMin = fullMin;

            if (isPcm)
            {
                _pcmYVisMin = visMin;
                _pcmYVisMax = visMax;
            }
            else
            {
                _energyYVisMin = visMin;
                _energyYVisMax = visMax;
            }
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            if (_isRunning) return;

            double mouseX = e.GetPosition(this).X;
            if (mouseX < _pcmRect.X || mouseX > _pcmRect.Right) return;

            _isDraggingX = true;
            _dragStartMouseX = mouseX;
            _dragStartViewCenter = _viewCenterSec;
            CaptureMouse();
            e.Handled = true;
        }

        protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseRightButtonDown(e);

            Point pos = e.GetPosition(this);
            // Only start Y drag if mouse is in Y-axis area or plot area
            double mouseY = pos.Y;
            double mouseX = pos.X;
            if (mouseX > _pcmRect.Right) return;

            bool isPcm = mouseY < _pcmRect.Bottom;
            Rect r = isPcm ? _pcmRect : _energyRect;
            if (mouseY < r.Y || mouseY > r.Bottom) return;

            _isDraggingY = true;
            _dragYIsPcm = isPcm;
            _dragStartMouseY = mouseY;
            if (isPcm)
            {
                _dragStartYVisMin = _pcmYVisMin;
                _dragStartYVisMax = _pcmYVisMax;
            }
            else
            {
                _dragStartYVisMin = _energyYVisMin;
                _dragStartYVisMax = _energyYVisMax;
            }
            CaptureMouse();
            e.Handled = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);

            if (_isDraggingX && !_isRunning)
            {
                double mouseX = e.GetPosition(this).X;
                double dx = mouseX - _dragStartMouseX;
                double currentWindow = TimeWindowSec * _zoomFactor;
                double dt = -dx / _pcmRect.Width * currentWindow;

                _viewCenterSec = _dragStartViewCenter + dt;
                ClampViewCenter();
                InvalidateVisual();
                e.Handled = true;
                return;
            }

            if (_isDraggingY)
            {
                double mouseY = e.GetPosition(this).Y;
                double dy = mouseY - _dragStartMouseY;
                Rect r = _dragYIsPcm ? _pcmRect : _energyRect;
                double range = _dragStartYVisMax - _dragStartYVisMin;
                double dyVal = dy / r.Height * range; // drag down = increase visible range (move up in values)

                double fullMin = _dragYIsPcm ? PcmYFullMin : EnergyYFullMin;
                double fullMax = _dragYIsPcm ? PcmYFullMax : EnergyYFullMax;

                double newMin = _dragStartYVisMin + dyVal;
                double newMax = _dragStartYVisMax + dyVal;

                // Clamp
                if (newMin < fullMin) { newMax += fullMin - newMin; newMin = fullMin; }
                if (newMax > fullMax) { newMin -= newMax - fullMax; newMax = fullMax; }
                if (newMin < fullMin) newMin = fullMin;

                if (_dragYIsPcm)
                {
                    _pcmYVisMin = newMin;
                    _pcmYVisMax = newMax;
                }
                else
                {
                    _energyYVisMin = newMin;
                    _energyYVisMax = newMax;
                }

                InvalidateVisual();
                e.Handled = true;
                return;
            }
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            if (_isDraggingX)
            {
                _isDraggingX = false;
                ReleaseMouseCapture();
                e.Handled = true;
            }
        }

        protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseRightButtonUp(e);
            if (_isDraggingY)
            {
                _isDraggingY = false;
                ReleaseMouseCapture();
                e.Handled = true;
            }
        }

        private void ClampViewCenter()
        {
            double halfWin = TimeWindowSec * _zoomFactor / 2;
            if (_viewCenterSec - halfWin < 0)
                _viewCenterSec = halfWin;
            long newestSample = _pcmStartIndex + _pcmCount;
            double maxTime = (double)newestSample / SampleRate;
            if (_viewCenterSec + halfWin > maxTime)
                _viewCenterSec = maxTime - halfWin;
            if (_viewCenterSec - halfWin < 0)
                _viewCenterSec = halfWin;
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

            // X-axis range
            double xMinSec, xMaxSec;
            if (_isRunning)
            {
                long newestSample = _pcmStartIndex + _pcmCount;
                xMaxSec = (double)newestSample / SampleRate;
                xMinSec = xMaxSec - TimeWindowSec;
                if (xMinSec < 0) xMinSec = 0;
            }
            else
            {
                double currentWindow = TimeWindowSec * _zoomFactor;
                xMinSec = _viewCenterSec - currentWindow / 2;
                xMaxSec = _viewCenterSec + currentWindow / 2;
                if (xMinSec < 0) { xMinSec = 0; xMaxSec = currentWindow; }
            }

            // PCM subplot
            if (_pcmCount >= 2)
            {
                DrawBorder(dc, _pcmRect);
                DrawYGrid(dc, _pcmRect, _pcmYVisMin, _pcmYVisMax);
                DrawPcm(dc, xMinSec, xMaxSec);
            }

            // Energy subplot
            if (_energyItems.Count >= 1)
            {
                DrawBorder(dc, _energyRect);
                DrawYGrid(dc, _energyRect, _energyYVisMin, _energyYVisMax);
                DrawEnergy(dc, xMinSec, xMaxSec);
            }

            // Shared X-axis grid
            DrawSharedXGrid(dc, xMinSec, xMaxSec);
            DrawXLabels(dc, _energyRect, xMinSec, xMaxSec);
            DrawLegend(dc, _pcmRect.X + 8, _pcmRect.Y + 4, _energyRect.X + 8, _energyRect.Y + 4);

            if (!_isRunning)
                DrawZoomInfo(dc);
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
            double topY = _pcmRect.Y;
            double bottomY = _energyRect.Bottom;
            double plotLeft = _pcmRect.X;
            double plotWidth = _pcmRect.Width;

            var (xStep, _) = TickStep(xRange);
            for (double sv = Math.Ceiling(xMin / xStep) * xStep; sv <= xMax; sv += xStep)
            {
                double px = plotLeft + (sv - xMin) / xRange * plotWidth;
                if (px < plotLeft || px > plotLeft + plotWidth) continue;
                dc.DrawLine(_gridPen, new Point(px, topY), new Point(px, bottomY));
            }
        }

        private void DrawXLabels(DrawingContext dc, Rect r, double xMin, double xMax)
        {
            double xRange = xMax - xMin;
            if (xRange <= 0) return;
            double ly = r.Bottom + 4;

            var (xStep, _) = TickStep(xRange);
            string fmt = xStep >= 1.0 ? "F0" : xStep >= 0.1 ? "F1" : "F2";

            for (double sv = Math.Ceiling(xMin / xStep) * xStep; sv <= xMax; sv += xStep)
            {
                double px = r.X + (sv - xMin) / xRange * r.Width;
                if (px < r.X || px > r.Right) continue;
                var ft = new FormattedText($"{sv.ToString(fmt)}s", CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight, _typeface, 10, _labelBrush, 1.0);
                dc.DrawText(ft, new Point(px - ft.Width / 2, ly));
            }
        }

        // ══════════════════════════════════════════════════════════════
        //  PCM Curve — min/max per pixel column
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

            double yMin = _pcmYVisMin, yMax = _pcmYVisMax;
            double yRange = yMax - yMin;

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

            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                for (int c = 0; c < cols; c++)
                {
                    if (!_colHas[c]) continue;
                    double px = r.X + (double)c / cols * r.Width;
                    double pyLo = r.Bottom - (_colMax[c] - yMin) / yRange * r.Height;
                    double pyHi = r.Bottom - (_colMin[c] - yMin) / yRange * r.Height;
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

            double yMin = _energyYVisMin, yMax = _energyYVisMax;
            double yRange = yMax - yMin;
            double invRate = 1.0 / SampleRate;

            _ePts.Clear();
            for (int i = 0; i < _energyItems.Count; i++)
            {
                double t = _energyItems[i].index * invRate;
                if (t < xMinSec) continue;
                if (t > xMaxSec) break;
                double px = r.X + (t - xMinSec) / xRange * r.Width;
                double py = r.Bottom - (_energyItems[i].value - yMin) / yRange * r.Height;
                py = Math.Max(r.Y, Math.Min(r.Bottom, py));
                _ePts.Add(new Point(px, py));
            }

            if (_ePts.Count == 0) return;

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

            for (int i = 0; i < _ePts.Count; i++)
                dc.DrawEllipse(_energyDotBrush, null, _ePts[i], 3, 3);
        }

        // ══════════════════════════════════════════════════════════════
        //  Legend
        // ══════════════════════════════════════════════════════════════

        private void DrawLegend(DrawingContext dc, double pcmLx, double pcmLy, double engLx, double engLy)
        {
            dc.DrawLine(_pcmPen, new Point(pcmLx, pcmLy + 7), new Point(pcmLx + 20, pcmLy + 7));
            dc.DrawText(new FormattedText("PCM Audio", CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, _typeface, 10, _legendPcmBrush, 1.0),
                new Point(pcmLx + 24, pcmLy));

            dc.DrawEllipse(_energyDotBrush, null, new Point(engLx + 4, engLy + 7), 3, 3);
            dc.DrawLine(_energyPen, new Point(engLx + 8, engLy + 7), new Point(engLx + 20, engLy + 7));
            dc.DrawText(new FormattedText("Energy", CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, _typeface, 10, _legendEnergyBrush, 1.0),
                new Point(engLx + 24, engLy));
        }

        // ══════════════════════════════════════════════════════════════
        //  Zoom Info (paused mode)
        // ══════════════════════════════════════════════════════════════

        private void DrawZoomInfo(DrawingContext dc)
        {
            double currentWindow = TimeWindowSec * _zoomFactor;

            string windowText = currentWindow >= 1.0
                ? $"{currentWindow:F1}s"
                : $"{currentWindow * 1000:F0}ms";

            string zoomText;
            if (_zoomFactor < 1.0)
                zoomText = $"X轴 {(int)Math.Round(1.0 / _zoomFactor)}x";
            else if (_zoomFactor > 1.0)
                zoomText = $"X轴 缩小{Math.Round(_zoomFactor, 1)}x";
            else
                zoomText = "1x";

            // Y-axis zoom info
            string pcmYText = $"{_pcmYVisMin:F0}~{_pcmYVisMax:F0}";
            string engYText = $"{_energyYVisMin:F0}~{_energyYVisMax:F0}";

            string info = $"⏸ 暂停 | {zoomText} | 窗口 {windowText} | 滚轮=X缩放  左拖=X平移  右拖=Y平移";

            var ft = new FormattedText(info, CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, _typeface, 11, _zoomInfoBrush, 1.0);
            double x = _pcmRect.Right - ft.Width - 8;
            double y = _pcmRect.Y + 4;
            dc.DrawText(ft, new Point(x, y));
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