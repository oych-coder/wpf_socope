using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace serial_scope_wpf.Controls
{
    public sealed class PlotDemoControl : FrameworkElement
    {
        private readonly DispatcherTimer _timer;
        private readonly Brush[] _signalBrushes;
        private readonly Pen _gridPen;
        private readonly Pen _axisPen;
        private readonly Pen _tickPen;
        private readonly Pen[] _signalPens;
        private readonly Typeface _typeface;

        private double _time;

        public PlotDemoControl()
        {
            _signalBrushes = new[]
            {
                Brushes.SteelBlue,
                Brushes.Red,
                Brushes.LimeGreen,
                Brushes.Goldenrod,
                Brushes.DarkCyan,
                Brushes.Black,
                Brushes.OrangeRed,
            };

            _gridPen = new Pen(new SolidColorBrush(Color.FromRgb(0xD0, 0xD6, 0xDE)), 1);
            _gridPen.Freeze();
            _axisPen = new Pen(new SolidColorBrush(Color.FromRgb(0xA8, 0xB1, 0xBD)), 1);
            _axisPen.Freeze();
            _tickPen = new Pen(new SolidColorBrush(Color.FromRgb(0x8F, 0x9A, 0xA8)), 1);
            _tickPen.Freeze();

            _typeface = new Typeface("Segoe UI");

            _signalPens = new Pen[_signalBrushes.Length];
            for (var i = 0; i < _signalBrushes.Length; i++)
            {
                _signalPens[i] = new Pen(_signalBrushes[i], 1.5);
                _signalPens[i].Freeze();
            }

            _timer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(20)
            };
            _timer.Tick += (_, _) =>
            {
                _time += 0.02;
                InvalidateVisual();
            };

            Loaded += (_, _) => _timer.Start();
            Unloaded += (_, _) => _timer.Stop();
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);

            var rect = new Rect(0, 0, ActualWidth, ActualHeight);
            dc.DrawRectangle(Brushes.White, null, rect);

            var plotRect = new Rect(60, 10, Math.Max(0, rect.Width - 70), Math.Max(0, rect.Height - 34));
            DrawGrid(dc, plotRect);
            DrawSignals(dc, plotRect);
            DrawTimeAxis(dc, plotRect);
        }

        private void DrawGrid(DrawingContext dc, Rect rect)
        {
            const int cols = 12;
            const int tracks = 6;

            for (var i = 1; i < cols; i++)
            {
                var x = rect.Left + rect.Width * i / cols;
                dc.DrawLine(_gridPen, new Point(x, rect.Top), new Point(x, rect.Bottom));
            }

            for (var i = 0; i <= tracks; i++)
            {
                var y = rect.Top + rect.Height * i / tracks;
                dc.DrawLine(_gridPen, new Point(rect.Left, y), new Point(rect.Right, y));
            }

            dc.DrawRectangle(null, _axisPen, rect);
        }

        private void DrawSignals(DrawingContext dc, Rect rect)
        {
            const int trackCount = 6;
            var trackHeight = rect.Height / trackCount;
            var samples = Math.Max(80, (int)(rect.Width / 3));
            var timeSpan = 1.2;

            for (var track = 0; track < trackCount; track++)
            {
                var yTop = rect.Top + track * trackHeight;
                var yMid = yTop + trackHeight * 0.5;

                if (track < 3)
                {
                    DrawDigitalTrack(dc, rect, yTop, trackHeight, samples, timeSpan, track);
                    DrawDigitalLabels(dc, yTop, trackHeight, _signalBrushes[track]);
                }
                else
                {
                    DrawAnalogTrack(dc, rect, yTop, trackHeight, samples, timeSpan, track);
                    DrawAnalogLabels(dc, yTop, trackHeight, _signalBrushes[track]);
                }

                dc.DrawLine(_axisPen, new Point(rect.Left, yTop), new Point(rect.Right, yTop));
                dc.DrawLine(_axisPen, new Point(rect.Left, yMid), new Point(rect.Left + 4, yMid));
            }
        }

        private void DrawDigitalTrack(DrawingContext dc, Rect rect, double yTop, double trackHeight, int samples, double timeSpan, int track)
        {
            var highY = yTop + trackHeight * 0.25;
            var lowY = yTop + trackHeight * 0.75;
            var geometry = new StreamGeometry();
            using (var ctx = geometry.Open())
            {
                for (var i = 0; i <= samples; i++)
                {
                    var t = _time + timeSpan * i / samples;
                    var value = DigitalValue(t, track);
                    var y = value > 0.5 ? highY : lowY;
                    var x = rect.Left + rect.Width * (i / (double)samples);
                    if (i == 0)
                    {
                        ctx.BeginFigure(new Point(x, y), false, false);
                    }
                    else
                    {
                        ctx.LineTo(new Point(x, y), true, false);
                    }
                }
            }
            geometry.Freeze();
            dc.DrawGeometry(null, _signalPens[track], geometry);
        }

        private void DrawAnalogTrack(DrawingContext dc, Rect rect, double yTop, double trackHeight, int samples, double timeSpan, int track)
        {
            var min = -200.0;
            var max = 50.0;
            var geometry = new StreamGeometry();
            using (var ctx = geometry.Open())
            {
                for (var i = 0; i <= samples; i++)
                {
                    var t = _time + timeSpan * i / samples;
                    var value = AnalogValue(t, track);
                    var y = Map(value, min, max, yTop + trackHeight * 0.85, yTop + trackHeight * 0.15);
                    var x = rect.Left + rect.Width * (i / (double)samples);
                    if (i == 0)
                    {
                        ctx.BeginFigure(new Point(x, y), false, false);
                    }
                    else
                    {
                        ctx.LineTo(new Point(x, y), true, false);
                    }
                }
            }
            geometry.Freeze();
            dc.DrawGeometry(null, _signalPens[track], geometry);
        }

        private void DrawDigitalLabels(DrawingContext dc, double yTop, double trackHeight, Brush brush)
        {
            var activeText = new FormattedText("active", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _typeface, 11, brush, 1.0);
            var inactiveText = new FormattedText("no active", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _typeface, 11, brush, 1.0);
            dc.DrawText(activeText, new Point(6, yTop + trackHeight * 0.18));
            dc.DrawText(inactiveText, new Point(6, yTop + trackHeight * 0.62));
        }

        private void DrawAnalogLabels(DrawingContext dc, double yTop, double trackHeight, Brush brush)
        {
            DrawTickLabel(dc, "0", new Point(8, yTop + trackHeight * 0.46), brush);
            DrawTickLabel(dc, "-100", new Point(2, yTop + trackHeight * 0.65), brush);
            DrawTickLabel(dc, "-200", new Point(2, yTop + trackHeight * 0.84), brush);
        }

        private void DrawTickLabel(DrawingContext dc, string text, Point position, Brush brush)
        {
            var label = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _typeface, 10, brush, 1.0);
            dc.DrawText(label, position);
        }

        private void DrawTimeAxis(DrawingContext dc, Rect rect)
        {
            const int ticks = 10;
            var baseY = rect.Bottom + 6;
            for (var i = 0; i <= ticks; i++)
            {
                var x = rect.Left + rect.Width * i / ticks;
                dc.DrawLine(_tickPen, new Point(x, rect.Bottom), new Point(x, rect.Bottom + 4));
                var seconds = i * 0.12;
                var label = new FormattedText(seconds.ToString("0.##"), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _typeface, 10, Brushes.Black, 1.0);
                dc.DrawText(label, new Point(x - label.Width / 2, baseY));
            }
        }

        private static double Map(double value, double min, double max, double outMin, double outMax)
        {
            var t = (value - min) / (max - min);
            return outMin + (outMax - outMin) * t;
        }

        private static double DigitalValue(double t, int track)
        {
            var basePhase = track * 0.7;
            var pulse = Math.Sin(t * 3.0 + basePhase) > 0.6 ? 1.0 : 0.0;
            if (track == 1 && (t % 1.5) < 0.12)
            {
                pulse = 0.0;
            }
            if (track == 2)
            {
                pulse = 1.0;
            }
            return pulse;
        }

        private static double AnalogValue(double t, int track)
        {
            var baseValue = -80 + Math.Sin(t * 1.2 + track) * 25;
            baseValue += Math.Cos(t * 0.4 + track * 0.6) * 15;
            if (track == 4)
            {
                baseValue -= (t % 1.0) * 10;
            }
            if (track == 5)
            {
                baseValue += Math.Sin(t * 2.5) * 5;
            }
            return baseValue;
        }
    }
}
