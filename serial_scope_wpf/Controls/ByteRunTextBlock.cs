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
    /// 用 Run 渲染逐字节文本，支持透明度与TextTrimming。
    /// Fix 6：
    ///   - 预建并 Freeze 4 档不透明度 Brush，消除每帧 new SolidColorBrush
    ///   - RefreshInlines 改为原地复用 Run，不再全量重建
    ///   - _runMap 改为 List&lt;Run&gt;（按索引访问），避免 Dict 哈希开销
    /// </summary>
    public sealed class ByteRunTextBlock : TextBlock
    {
        public static readonly DependencyProperty ItemsSourceProperty =
            DependencyProperty.Register(nameof(ItemsSource), typeof(IEnumerable<TraceByteViewModel>), typeof(ByteRunTextBlock),
                new PropertyMetadata(null, OnItemsSourceChanged));

        // Fix 6：按索引存储 Run，避免 Dictionary<VM, Run> 的 Dict 分配和哈希
        private readonly List<Run> _runs = new();

        // Fix 6：4 档预建 Frozen Brush（对应 FadeLevelOpacity = 1.0, 0.75, 0.5, 0.2）
        // Frozen Brush 不触发 WPF 变更通知，GC 可以正确回收
        private SolidColorBrush[]? _fadeBrushes;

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
                ncc.CollectionChanged += OnCollectionChanged;

            if (items != null)
                foreach (var item in items)
                    item.PropertyChanged += OnItemPropertyChanged;
        }

        private void UnhookCollection(IEnumerable<TraceByteViewModel>? items)
        {
            if (items is INotifyCollectionChanged ncc)
                ncc.CollectionChanged -= OnCollectionChanged;

            if (items != null)
                foreach (var item in items)
                    item.PropertyChanged -= OnItemPropertyChanged;

            _runs.Clear();
        }

        private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            // 仅处理单项 Add/Remove，其余触发全量刷新
            if (e.Action == NotifyCollectionChangedAction.Add && e.NewItems != null)
            {
                foreach (TraceByteViewModel item in e.NewItems)
                    item.PropertyChanged += OnItemPropertyChanged;
            }
            if (e.Action == NotifyCollectionChangedAction.Remove && e.OldItems != null)
            {
                foreach (TraceByteViewModel item in e.OldItems)
                    item.PropertyChanged -= OnItemPropertyChanged;
            }
            RefreshInlines();
        }

        private void OnItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            // Fix 6：通过 sender 在 ItemsSource 中的索引定位 Run，原地更新
            if (sender is not TraceByteViewModel item || ItemsSource == null) return;

            int idx = 0;
            foreach (var vm in ItemsSource)
            {
                if (ReferenceEquals(vm, item)) break;
                idx++;
            }
            if (idx >= _runs.Count) return;
            var run = _runs[idx];

            if (e.PropertyName == nameof(TraceByteViewModel.Text))
                run.Text = item.Text + " ";
            else if (e.PropertyName == nameof(TraceByteViewModel.Opacity))
                run.Foreground = GetFadeBrush(item.Opacity);
        }

        /// <summary>
        /// Fix 6：原地复用 Run。
        /// - 数量相同：直接更新 Text / Foreground，不 new Run
        /// - 数量增加：补充新 Run 追加到 Inlines
        /// - 数量减少：移除多余 Run
        /// </summary>
        private void RefreshInlines()
        {
            if (ItemsSource == null)
            {
                Inlines.Clear();
                _runs.Clear();
                return;
            }

            var items = ItemsSource.ToList(); // 快照，避免多次枚举
            int newCount = items.Count;
            int oldCount = _runs.Count;

            // 原地更新已有 Run
            int updateCount = Math.Min(newCount, oldCount);
            for (int i = 0; i < updateCount; i++)
            {
                _runs[i].Text       = items[i].Text + " ";
                _runs[i].Foreground = GetFadeBrush(items[i].Opacity);
            }

            // 追加新 Run
            for (int i = oldCount; i < newCount; i++)
            {
                var run = new Run(items[i].Text + " ")
                {
                    Foreground = GetFadeBrush(items[i].Opacity)
                };
                Inlines.Add(run);
                _runs.Add(run);
            }

            // 移除多余 Run（从尾部逐个删）
            for (int i = oldCount - 1; i >= newCount; i--)
            {
                Inlines.Remove(_runs[i]);
                _runs.RemoveAt(i);
            }
        }

        /// <summary>
        /// Fix 6：从预建的 4 档 Frozen Brush 中选取，避免每次 new SolidColorBrush。
        /// 透明度档位：1.0 → idx 0, 0.75 → idx 1, 0.5 → idx 2, 0.2/0 → idx 3
        /// </summary>
        private SolidColorBrush GetFadeBrush(double opacity)
        {
            EnsureFadeBrushes();
            int idx = opacity >= 1.0 ? 0
                    : opacity >= 0.75 ? 1
                    : opacity >= 0.5  ? 2
                    : 3;
            return _fadeBrushes![idx];
        }

        private void EnsureFadeBrushes()
        {
            if (_fadeBrushes != null) return;

            // 以当前 Foreground 颜色为基色构建 4 档 Frozen Brush
            var baseColor = (Foreground as SolidColorBrush)?.Color ?? Colors.White;
            _fadeBrushes = new SolidColorBrush[4];
            double[] opacities = { 1.0, 0.75, 0.5, 0.2 };
            for (int i = 0; i < 4; i++)
            {
                var alpha = (byte)Math.Clamp(opacities[i] * 255, 0, 255);
                var brush = new SolidColorBrush(Color.FromArgb(alpha, baseColor.R, baseColor.G, baseColor.B));
                brush.Freeze(); // Freeze 后 WPF 内部不再持有变更注册，GC 可正常回收
                _fadeBrushes[i] = brush;
            }
        }
    }
}
