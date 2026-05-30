using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace WpfApp_audio_plot.Controls
{
    /// <summary>
    /// Triple-subplot oscilloscope control:
    ///   Top subplot    (~40%) — PCM waveform (red), Y-axis zoomable 0~4096
    ///   Middle subplot (~35%) — 5 metric curves (Energy/Min/Max/Mean/P2P), Y-axis zoomable 0~4096
    ///   Bottom subplot (~25%) — 4 data curves (Data1~Data4), Y-axis zoomable 0~255
    ///   Shared scrolling X-axis: 2-second time window, sample-rate based
    ///   
    ///   X-axis zoom (paused): scroll wheel = zoom, left-drag = pan
    ///   Y-axis zoom (always): right-click drag = zoom/pan Y range
    /// </summary>
    public sealed class DualSignalPlotControl : FrameworkElement
    {
        // ── Layout ────────────────────────────────────────────────────
        private const double YAxisWidth    = 70;
        private const double XAxisHeight   = 32;
        private const double SubplotGap    = 18;
        private const double PcmPlotRatio   = 0.40;
        private const double MetricPlotRatio = 0.35;
        private const double DataPlotRatio   = 0.25;

        // ── Y-axis full ranges ──────────────────────────────────────
        private const double PcmYFullMin    = 0;
        private const double PcmYFullMax    = 4096;
        private const double MetricYFullMin = 0;
        private const double MetricYFullMax = 4096;
        private const double DataYFullMin   = 0;
        private const double DataYFullMax   = 130;

        // ── Y-axis visible ranges (zoomable) ────────────────────────
        private double _pcmYVisMin    = PcmYFullMin;
        private double _pcmYVisMax    = PcmYFullMax;
        private double _metricYVisMin = MetricYFullMin;
        private double _metricYVisMax = MetricYFullMax;
        private double _dataYVisMin   = DataYFullMin;
        private double _dataYVisMax   = DataYFullMax;

        // ── PCM time window ──────────────────────────────────────────
        private const int    SampleRate      = 8000;
        private const double TimeWindowSec   = 2.0;
        private const double DataCacheSec    = 10.0;
        private const int    PcmBufferSize   = (int)(SampleRate * DataCacheSec);

        // ── Metric data ──────────────────────────────────────────────
        private const int MetricMaxLen = 400;

        // ── PCM data: rolling array ──────────────────────────────────
        private readonly short[] _pcmBuf = new short[PcmBufferSize];
        private int _pcmCount;
        private long _pcmStartIndex;

        // ── Metric + Data: 9 signals per frame ──────────────────────
        private readonly List<(long index, int energy, int min, int max, int mean, int p2p, int data1, int data2, int data3, int data4)> _metricItems = new(MetricMaxLen);

        // ── Pre-allocated render buffers ─────────────────────────────
        private double[] _colMin = Array.Empty<double>();
        private double[] _colMax = Array.Empty<double>();
        private bool[]   _colHas = Array.Empty<bool>();
        private int _allocCols;
        private readonly List<Point> _tmpPts = new(512);

        // ── Drawing resources (frozen) ───────────────────────────────
        private readonly Pen   _pcmPen, _gridPen, _subplotBorderPen;
        private readonly Pen   _energyPen, _minPen, _maxPen, _meanPen, _p2pPen;
        private readonly Pen   _data1Pen, _data2Pen, _data3Pen, _data4Pen;
        private readonly Brush _bgBrush, _axisBgBrush, _labelBrush, _zoomInfoBrush;
        private readonly Brush _energyDotBrush, _minDotBrush, _maxDotBrush, _meanDotBrush, _p2pDotBrush;
        private readonly Brush _data1DotBrush, _data2DotBrush, _data3DotBrush, _data4DotBrush;
        private readonly Brush _legendPcmBrush, _legendEnergyBrush, _legendMinBrush, _legendMaxBrush, _legendMeanBrush, _legendP2pBrush;
        private readonly Brush _legendData1Brush, _legendData2Brush, _legendData3Brush, _legendData4Brush;
        private readonly Typeface _typeface;

        // ── Render throttle ──────────────────────────────────────────
        private bool _renderPending;
        private Rect _pcmRect, _metricRect, _dataRect;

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
        // _dragYSubplot: 0=PCM, 1=Metric, 2=Data
        private bool   _isDraggingY;
        private int    _dragYSubplot;
        private double _dragStartMouseY;
        private double _dragStartYVisMin;
        private double _dragStartYVisMax;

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
            _zoomInfoBrush     = F(new SolidColorBrush(Color.FromRgb(0x80, 0x00, 0x80)));

            _legendPcmBrush    = F(new SolidColorBrush(Color.FromRgb(0xC0, 0x00, 0x10)));
            _legendEnergyBrush = F(new SolidColorBrush(Color.FromRgb(0xE0, 0x00, 0x00)));  // red
            _legendMinBrush    = F(new SolidColorBrush(Color.FromRgb(0x00, 0xAA, 0x00)));  // green
            _legendMaxBrush    = F(new SolidColorBrush(Color.FromRgb(0x00, 0x00, 0xE0)));  // blue
            _legendMeanBrush   = F(new SolidColorBrush(Color.FromRgb(0xFF, 0x8C, 0x00)));  // orange
            _legendP2pBrush    = F(new SolidColorBrush(Color.FromRgb(0xCC, 0x00, 0xCC)));  // magenta
            _legendData1Brush  = F(new SolidColorBrush(Color.FromRgb(0x00, 0xBC, 0xD4)));  // teal
            _legendData2Brush  = F(new SolidColorBrush(Color.FromRgb(0xFF, 0x69, 0xB4)));  // hotpink
            _legendData3Brush  = F(new SolidColorBrush(Color.FromRgb(0xDA, 0xA5, 0x20)));  // goldenrod
            _legendData4Brush  = F(new SolidColorBrush(Color.FromRgb(0x8A, 0x2B, 0xE2)));  // blueviolet

            _energyDotBrush    = F(new SolidColorBrush(Color.FromRgb(0xE0, 0x00, 0x00)));
            _minDotBrush       = F(new SolidColorBrush(Color.FromRgb(0x00, 0xAA, 0x00)));
            _maxDotBrush       = F(new SolidColorBrush(Color.FromRgb(0x00, 0x00, 0xE0)));
            _meanDotBrush      = F(new SolidColorBrush(Color.FromRgb(0xFF, 0x8C, 0x00)));
            _p2pDotBrush       = F(new SolidColorBrush(Color.FromRgb(0xCC, 0x00, 0xCC)));
            _data1DotBrush     = F(new SolidColorBrush(Color.FromRgb(0x00, 0xBC, 0xD4)));
            _data2DotBrush     = F(new SolidColorBrush(Color.FromRgb(0xFF, 0x69, 0xB4)));
            _data3DotBrush     = F(new SolidColorBrush(Color.FromRgb(0xDA, 0xA5, 0x20)));
            _data4DotBrush     = F(new SolidColorBrush(Color.FromRgb(0x8A, 0x2B, 0xE2)));

            _gridPen           = F(new Pen(F(new SolidColorBrush(Color.FromRgb(0xD0,0xD0,0xD0))), 1) { DashStyle = DashStyles.Dot });
            _subplotBorderPen  = F(new Pen(F(new SolidColorBrush(Color.FromRgb(0xA0,0xA0,0xA0))), 1));
            _pcmPen            = F(new Pen(F(new SolidColorBrush(Color.FromRgb(0xC0,0x00,0x10))), 1.0));
            _energyPen         = F(new Pen(F(new SolidColorBrush(Color.FromRgb(0xE0,0x00,0x00))), 1.5));
            _minPen            = F(new Pen(F(new SolidColorBrush(Color.FromRgb(0x00,0xAA,0x00))), 1.2));
            _maxPen            = F(new Pen(F(new SolidColorBrush(Color.FromRgb(0x00,0x00,0xE0))), 1.2));
            _meanPen           = F(new Pen(F(new SolidColorBrush(Color.FromRgb(0xFF,0x8C,0x00))), 1.2));
            _p2pPen            = F(new Pen(F(new SolidColorBrush(Color.FromRgb(0xCC,0x00,0xCC))), 1.2));
            _data1Pen          = F(new Pen(F(new SolidColorBrush(Color.FromRgb(0x00,0xBC,0xD4))), 1.2));
            _data2Pen          = F(new Pen(F(new SolidColorBrush(Color.FromRgb(0xFF,0x69,0xB4))), 1.2));
            _data3Pen          = F(new Pen(F(new SolidColorBrush(Color.FromRgb(0xDA,0xA5,0x20))), 1.2));
            _data4Pen          = F(new Pen(F(new SolidColorBrush(Color.FromRgb(0x8A,0x2B,0xE2))), 1.2));

            _typeface = new Typeface("Consolas");
            ClipToBounds = true;
            Focusable = true;
        }

        private static T F<T>(T o) where T : Freezable { o.Freeze(); return o; }

        // ══════════════════════════════════════════════════════════════
        //  Public API
        // ══════════════════════════════════════════════════════════════

        public void AddFrame(int energy, int min, int max, int mean, int p2p,
            int data1, int data2, int data3, int data4, short[] pcmSamples)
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

            _metricItems.Add((frameStartIndex, energy, min, max, mean, p2p, data1, data2, data3, data4));
            if (_metricItems.Count > MetricMaxLen)
                _metricItems.RemoveAt(0);

            ScheduleRender();
        }

        public void ClearAll()
        {
            _pcmCount = 0;
            _pcmStartIndex = 0;
            _metricItems.Clear();
            _zoomFactor = 1.0;
            _pcmYVisMin = PcmYFullMin;
            _pcmYVisMax = PcmYFullMax;
            _metricYVisMin = MetricYFullMin;
            _metricYVisMax = MetricYFullMax;
            _dataYVisMin = DataYFullMin;
            _dataYVisMax = DataYFullMax;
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

        /// <summary>Determine which subplot the mouse Y position is over: 0=PCM, 1=Metric, 2=Data, -1=none</summary>
        private int HitTestSubplot(double mouseY)
        {
            if (mouseY >= _pcmRect.Y && mouseY <= _pcmRect.Bottom) return 0;
            if (mouseY >= _metricRect.Y && mouseY <= _metricRect.Bottom) return 1;
            if (mouseY >= _dataRect.Y && mouseY <= _dataRect.Bottom) return 2;
            return -1;
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            base.OnMouseWheel(e);

            Point pos = e.GetPosition(this);
            double mouseX = pos.X;
            double mouseY = pos.Y;

            // Y-axis zoom works in BOTH running and paused modes
            if (mouseX < YAxisWidth)
            {
                int subplot = HitTestSubplot(mouseY);
                if (subplot >= 0)
                {
                    ZoomYAxis(subplot, e.Delta > 0, mouseY);
                    InvalidateVisual();
                    e.Handled = true;
                    return;
                }
            }

            // X-axis zoom only in paused mode
            if (_isRunning) return;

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

        private void ZoomYAxis(int subplot, bool zoomIn, double mouseY)
        {
            double visMin, visMax, fullMin, fullMax;
            Rect r;

            switch (subplot)
            {
                case 0:
                    visMin = _pcmYVisMin; visMax = _pcmYVisMax;
                    fullMin = PcmYFullMin; fullMax = PcmYFullMax;
                    r = _pcmRect;
                    break;
                case 1:
                    visMin = _metricYVisMin; visMax = _metricYVisMax;
                    fullMin = MetricYFullMin; fullMax = MetricYFullMax;
                    r = _metricRect;
                    break;
                case 2:
                    visMin = _dataYVisMin; visMax = _dataYVisMax;
                    fullMin = DataYFullMin; fullMax = DataYFullMax;
                    r = _dataRect;
                    break;
                default:
                    return;
            }

            double range = visMax - visMin;

            double mouseRatio = 1.0 - (mouseY - r.Y) / r.Height;
            mouseRatio = Math.Max(0, Math.Min(1, mouseRatio));
            double yMouse = visMin + mouseRatio * range;

            double factor = zoomIn ? 1.0 / ZoomStep : ZoomStep;
            double newRange = range * factor;

            if (newRange < 10) newRange = 10;
            if (newRange > fullMax - fullMin) newRange = fullMax - fullMin;

            visMin = yMouse - mouseRatio * newRange;
            visMax = yMouse + (1 - mouseRatio) * newRange;

            if (visMin < fullMin) { visMax += fullMin - visMin; visMin = fullMin; }
            if (visMax > fullMax) { visMin -= visMax - fullMax; visMax = fullMax; }
            if (visMin < fullMin) visMin = fullMin;

            switch (subplot)
            {
                case 0: _pcmYVisMin = visMin; _pcmYVisMax = visMax; break;
                case 1: _metricYVisMin = visMin; _metricYVisMax = visMax; break;
                case 2: _dataYVisMin = visMin; _dataYVisMax = visMax; break;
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
            double mouseY = pos.Y;
            double mouseX = pos.X;
            if (mouseX > _pcmRect.Right) return;

            int subplot = HitTestSubplot(mouseY);
            if (subplot < 0) return;

            _isDraggingY = true;
            _dragYSubplot = subplot;
            _dragStartMouseY = mouseY;

            switch (subplot)
            {
                case 0:
                    _dragStartYVisMin = _pcmYVisMin;
                    _dragStartYVisMax = _pcmYVisMax;
                    break;
                case 1:
                    _dragStartYVisMin = _metricYVisMin;
                    _dragStartYVisMax = _metricYVisMax;
                    break;
                case 2:
                    _dragStartYVisMin = _dataYVisMin;
                    _dragStartYVisMax = _dataYVisMax;
                    break;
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

                double fullMin, fullMax;
                Rect r;

                switch (_dragYSubplot)
                {
                    case 0:
                        fullMin = PcmYFullMin; fullMax = PcmYFullMax;
                        r = _pcmRect;
                        break;
                    case 1:
                        fullMin = MetricYFullMin; fullMax = MetricYFullMax;
                        r = _metricRect;
                        break;
                    case 2:
                        fullMin = DataYFullMin; fullMax = DataYFullMax;
                        r = _dataRect;
                        break;
                    default:
                        return;
                }

                double range = _dragStartYVisMax - _dragStartYVisMin;
                double dyVal = dy / r.Height * range;

                double newMin = _dragStartYVisMin + dyVal;
                double newMax = _dragStartYVisMax + dyVal;

                if (newMin < fullMin) { newMax += fullMin - newMin; newMin = fullMin; }
                if (newMax > fullMax) { newMin -= newMax - fullMax; newMax = fullMax; }
                if (newMin < fullMin) newMin = fullMin;

                switch (_dragYSubplot)
                {
                    case 0:
                        _pcmYVisMin = newMin;
                        _pcmYVisMax = newMax;
                        break;
                    case 1:
                        _metricYVisMin = newMin;
                        _metricYVisMax = newMax;
                        break;
                    case 2:
                        _dataYVisMin = newMin;
                        _dataYVisMax = newMax;
                        break;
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
            double ah = h - XAxisHeight - 2 * SubplotGap;
            double pcmH = ah * PcmPlotRatio;
            double metH = ah * MetricPlotRatio;
            double datH = ah * DataPlotRatio;

            _pcmRect    = new Rect(YAxisWidth, 0,                           pw, pcmH);
            _metricRect = new Rect(YAxisWidth, pcmH + SubplotGap,           pw, metH);
            _dataRect   = new Rect(YAxisWidth, pcmH + SubplotGap + metH + SubplotGap, pw, datH);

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

            // Metric subplot (5 curves)
            if (_metricItems.Count >= 1)
            {
                DrawBorder(dc, _metricRect);
                DrawYGrid(dc, _metricRect, _metricYVisMin, _metricYVisMax);
                DrawMetrics(dc, xMinSec, xMaxSec);
            }

            // Data subplot (4 curves)
            if (_metricItems.Count >= 1)
            {
                DrawBorder(dc, _dataRect);
                DrawYGrid(dc, _dataRect, _dataYVisMin, _dataYVisMax);
                DrawDataSignals(dc, xMinSec, xMaxSec);
            }

            // Shared X-axis grid
            DrawSharedXGrid(dc, xMinSec, xMaxSec);
            DrawXLabels(dc, _dataRect, xMinSec, xMaxSec);
            DrawLegend(dc, _pcmRect.X + 8, _pcmRect.Y + 4,
                          _metricRect.X + 8, _metricRect.Y + 4,
                          _dataRect.X + 8, _dataRect.Y + 4);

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
            double bottomY = _dataRect.Bottom;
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
        //  Metrics Curves — 5 signals (Energy/Min/Max/Mean/P2P)
        // ══════════════════════════════════════════════════════════════

        private void DrawMetrics(DrawingContext dc, double xMinSec, double xMaxSec)
        {
            Rect r = _metricRect;
            double xRange = xMaxSec - xMinSec;
            if (xRange <= 0) return;

            double yMin = _metricYVisMin, yMax = _metricYVisMax;
            double yRange = yMax - yMin;
            double invRate = 1.0 / SampleRate;

            // Collect visible points
            int startIdx = -1, endIdx = -1;
            for (int i = 0; i < _metricItems.Count; i++)
            {
                double t = _metricItems[i].index * invRate;
                if (t < xMinSec) continue;
                if (t > xMaxSec) { endIdx = i; break; }
                if (startIdx < 0) startIdx = i;
            }
            if (endIdx < 0) endIdx = _metricItems.Count;
            if (startIdx < 0) return;

            // Draw each metric as line + dots
            DrawSignalLine(dc, r, xMinSec, xRange, yMin, yRange, invRate, startIdx, endIdx,
                m => m.energy, _energyPen, _energyDotBrush);
            DrawSignalLine(dc, r, xMinSec, xRange, yMin, yRange, invRate, startIdx, endIdx,
                m => m.min, _minPen, _minDotBrush);
            DrawSignalLine(dc, r, xMinSec, xRange, yMin, yRange, invRate, startIdx, endIdx,
                m => m.max, _maxPen, _maxDotBrush);
            DrawSignalLine(dc, r, xMinSec, xRange, yMin, yRange, invRate, startIdx, endIdx,
                m => m.mean, _meanPen, _meanDotBrush);
            DrawSignalLine(dc, r, xMinSec, xRange, yMin, yRange, invRate, startIdx, endIdx,
                m => m.p2p, _p2pPen, _p2pDotBrush);
        }

        // ══════════════════════════════════════════════════════════════
        //  Data Curves — 4 signals (Data1/Data2/Data3/Data4)
        // ══════════════════════════════════════════════════════════════

        private void DrawDataSignals(DrawingContext dc, double xMinSec, double xMaxSec)
        {
            Rect r = _dataRect;
            double xRange = xMaxSec - xMinSec;
            if (xRange <= 0) return;

            double yMin = _dataYVisMin, yMax = _dataYVisMax;
            double yRange = yMax - yMin;
            double invRate = 1.0 / SampleRate;

            // Collect visible points
            int startIdx = -1, endIdx = -1;
            for (int i = 0; i < _metricItems.Count; i++)
            {
                double t = _metricItems[i].index * invRate;
                if (t < xMinSec) continue;
                if (t > xMaxSec) { endIdx = i; break; }
                if (startIdx < 0) startIdx = i;
            }
            if (endIdx < 0) endIdx = _metricItems.Count;
            if (startIdx < 0) return;

            // Draw each data signal as line + dots
            DrawSignalLine(dc, r, xMinSec, xRange, yMin, yRange, invRate, startIdx, endIdx,
                m => m.data1, _data1Pen, _data1DotBrush);
            DrawSignalLine(dc, r, xMinSec, xRange, yMin, yRange, invRate, startIdx, endIdx,
                m => m.data2, _data2Pen, _data2DotBrush);
            DrawSignalLine(dc, r, xMinSec, xRange, yMin, yRange, invRate, startIdx, endIdx,
                m => m.data3, _data3Pen, _data3DotBrush);
            DrawSignalLine(dc, r, xMinSec, xRange, yMin, yRange, invRate, startIdx, endIdx,
                m => m.data4, _data4Pen, _data4DotBrush);
        }

        // ── Shared signal line renderer ──────────────────────────────

        private void DrawSignalLine(DrawingContext dc, Rect r, double xMinSec, double xRange,
            double yMin, double yRange, double invRate, int startIdx, int endIdx,
            Func<(long index, int energy, int min, int max, int mean, int p2p, int data1, int data2, int data3, int data4), int> selector,
            Pen pen, Brush dotBrush)
        {
            _tmpPts.Clear();
            for (int i = startIdx; i < endIdx; i++)
            {
                var m = _metricItems[i];
                double t = m.index * invRate;
                double px = r.X + (t - xMinSec) / xRange * r.Width;
                double val = selector(m);
                double py = r.Bottom - (val - yMin) / yRange * r.Height;
                py = Math.Max(r.Y, Math.Min(r.Bottom, py));
                _tmpPts.Add(new Point(px, py));
            }

            if (_tmpPts.Count == 0) return;

            // Line
            if (_tmpPts.Count >= 2)
            {
                var lg = new StreamGeometry();
                using (var ctx = lg.Open())
                {
                    ctx.BeginFigure(_tmpPts[0], false, false);
                    for (int i = 1; i < _tmpPts.Count; i++)
                        ctx.LineTo(_tmpPts[i], true, false);
                }
                lg.Freeze();
                dc.DrawGeometry(null, pen, lg);
            }

            // Dots
            for (int i = 0; i < _tmpPts.Count; i++)
                dc.DrawEllipse(dotBrush, null, _tmpPts[i], 2, 2);
        }

        // ══════════════════════════════════════════════════════════════
        //  Legend
        // ══════════════════════════════════════════════════════════════

        private void DrawLegend(DrawingContext dc, double pcmLx, double pcmLy, double metLx, double metLy, double datLx, double datLy)
        {
            // PCM legend in the PCM subplot
            dc.DrawLine(_pcmPen, new Point(pcmLx, pcmLy + 7), new Point(pcmLx + 20, pcmLy + 7));
            dc.DrawText(new FormattedText("PCM Audio", CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, _typeface, 10, _legendPcmBrush, 1.0),
                new Point(pcmLx + 24, pcmLy));

            // Metrics legends in the metric subplot — compact horizontal layout
            double x = metLx;
            double y = metLy;

            DrawLegendItem(dc, ref x, y, _energyPen, _legendEnergyBrush, "Energy");
            DrawLegendItem(dc, ref x, y, _minPen,    _legendMinBrush,    "Min");
            DrawLegendItem(dc, ref x, y, _maxPen,    _legendMaxBrush,    "Max");
            DrawLegendItem(dc, ref x, y, _meanPen,   _legendMeanBrush,   "Mean");
            DrawLegendItem(dc, ref x, y, _p2pPen,    _legendP2pBrush,    "P2P");

            // Data legends in the data subplot — compact horizontal layout
            x = datLx;
            y = datLy;

            DrawLegendItem(dc, ref x, y, _data1Pen, _legendData1Brush, "Data1");
            DrawLegendItem(dc, ref x, y, _data2Pen, _legendData2Brush, "Data2");
            DrawLegendItem(dc, ref x, y, _data3Pen, _legendData3Brush, "Data3");
            DrawLegendItem(dc, ref x, y, _data4Pen, _legendData4Brush, "Data4");
        }

        private void DrawLegendItem(DrawingContext dc, ref double x, double y, Pen pen, Brush textBrush, string label)
        {
            dc.DrawLine(pen, new Point(x, y + 7), new Point(x + 16, y + 7));
            var ft = new FormattedText(label, CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, _typeface, 10, textBrush, 1.0);
            dc.DrawText(ft, new Point(x + 20, y));
            x += 20 + ft.Width + 10;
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