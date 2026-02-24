using serial_scope_wpf.ViewModels;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace serial_scope_wpf.Controls
{
    /// <summary>
    /// 用 Run 渲染逐字节文本，支持透明度与TextTrimming
    /// </summary>
    public sealed class ByteRunTextBlock : TextBlock
    {
        public static readonly DependencyProperty ItemsSourceProperty =
            DependencyProperty.Register(nameof(ItemsSource), typeof(IEnumerable<TraceByteViewModel>), typeof(ByteRunTextBlock),
                new PropertyMetadata(null, OnItemsSourceChanged));

        private readonly Dictionary<TraceByteViewModel, Run> _runMap = new();

        public IEnumerable<TraceByteViewModel>? ItemsSource
        {
            get => (IEnumerable<TraceByteViewModel>?)GetValue(ItemsSourceProperty);
            set => SetValue(ItemsSourceProperty, value);
        }

        private static void OnItemsSourceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is ByteRunTextBlock tb)
            {
                tb.UnhookCollection(e.OldValue as IEnumerable<TraceByteViewModel>);
                tb.HookCollection(e.NewValue as IEnumerable<TraceByteViewModel>);
                tb.RefreshInlines();
            }
        }

        private void HookCollection(IEnumerable<TraceByteViewModel>? items)
        {
            if (items is INotifyCollectionChanged ncc)
            {
                ncc.CollectionChanged += OnCollectionChanged;
            }

            if (items != null)
            {
                foreach (var item in items)
                {
                    item.PropertyChanged += OnItemPropertyChanged;
                }
            }
        }

        private void UnhookCollection(IEnumerable<TraceByteViewModel>? items)
        {
            if (items is INotifyCollectionChanged ncc)
            {
                ncc.CollectionChanged -= OnCollectionChanged;
            }

            if (items != null)
            {
                foreach (var item in items)
                {
                    item.PropertyChanged -= OnItemPropertyChanged;
                }
            }

            _runMap.Clear();
        }

        private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.OldItems != null)
            {
                foreach (TraceByteViewModel item in e.OldItems)
                {
                    item.PropertyChanged -= OnItemPropertyChanged;
                }
            }

            if (e.NewItems != null)
            {
                foreach (TraceByteViewModel item in e.NewItems)
                {
                    item.PropertyChanged += OnItemPropertyChanged;
                }
            }

            RefreshInlines();
        }

        private void OnItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (sender is TraceByteViewModel item && _runMap.TryGetValue(item, out var run))
            {
                if (e.PropertyName == nameof(TraceByteViewModel.Text))
                {
                    run.Text = item.Text + " ";
                }
                else if (e.PropertyName == nameof(TraceByteViewModel.Opacity))
                {
                    run.Foreground = CreateBrushWithOpacity(item.Opacity);
                }
            }
        }

        private void RefreshInlines()
        {
            Inlines.Clear();
            _runMap.Clear();

            if (ItemsSource == null)
            {
                return;
            }

            foreach (var item in ItemsSource)
            {
                var run = new Run(item.Text + " ")
                {
                    Foreground = CreateBrushWithOpacity(item.Opacity)
                };
                Inlines.Add(run);
                _runMap[item] = run;
            }
        }

        private Brush CreateBrushWithOpacity(double opacity)
        {
            var baseBrush = Foreground as SolidColorBrush;
            var color = baseBrush?.Color ?? Colors.Black;
            var alpha = (byte)Math.Clamp(opacity * 255, 0, 255);
            return new SolidColorBrush(Color.FromArgb(alpha, color.R, color.G, color.B));
        }
    }
}
