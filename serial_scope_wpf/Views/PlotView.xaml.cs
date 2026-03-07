using serial_scope_wpf.Controls;
using serial_scope_wpf.ViewModels;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace serial_scope_wpf.Views
{
    public partial class PlotView : UserControl
    {
        private System.ComponentModel.PropertyChangedEventHandler? _propertyChangedHandler;
        private System.Collections.Specialized.NotifyCollectionChangedEventHandler? _collectionChangedHandler;

        public PlotView()
        {
            InitializeComponent();

            // DataContext 设置后，将 ViewModel 的 Action 委托桥接到控件方法
            DataContextChanged += OnDataContextChanged;
            Unloaded += PlotView_Unloaded;
        }

        private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (e.NewValue is PlotViewModel vm)
            {
                // 注入控件操作委托，实现 ViewModel → Control 的方法调用桥接
                vm.ScrollToStartAction = () => PlotControl.ScrollToStart();
                vm.ScrollLeftAction = () => PlotControl.ScrollLeft();
                vm.ScrollRightAction = () => PlotControl.ScrollRight();
                vm.ScrollToEndAction = () => PlotControl.ScrollToEnd();
                vm.AutoFitAction = () => PlotControl.AutoFitAll();
                vm.ToggleMaximizeAction = () => FindParentMdiChildWindow()?.ToggleMaxRestore();

                // 注入清空绘图数据的委托
                vm.ClearPlotAction = () => PlotControl.ClearAll();

                // 注入光标值更新委托
                vm.UpdateCursorValuesAction = time => UpdateCursorValues(time);
                vm.UpdateDiffCursorValuesAction = (timeA, timeB) => UpdateDiffCursorValues(timeA, timeB);

                // 监听CurrentTime变化，同步到Plot控件
                _propertyChangedHandler = (s, args) =>
                {
                    if (args.PropertyName == nameof(PlotViewModel.CurrentTime))
                    {
                        PlotControl.CurrentTime = vm.CurrentTime;
                    }
                };
                vm.PropertyChanged += _propertyChangedHandler;

                // 注入光标居中委托
                vm.CenterCursorAction = () => PlotControl.CenterCursorInView();
                vm.CenterDiffCursorsAction = () => PlotControl.CenterDiffCursorsInView();

                // 监听信号列表变化，自动滚动到新添加的信号
                _collectionChangedHandler = (s, args) =>
                {
                    if (args.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Add && args.NewItems != null)
                    {
                        // 延迟执行，确保UI已更新
                        Dispatcher.InvokeAsync(() =>
                        {
                            SignalListView.ScrollIntoView(args.NewItems[args.NewItems.Count - 1]);
                        }, System.Windows.Threading.DispatcherPriority.Background);
                    }
                };
                vm.Signals.CollectionChanged += _collectionChangedHandler;
            }
        }

        /// <summary>向上查找父级 MdiChildWindow（用于放大/还原操作）</summary>
        private MdiChildWindow? FindParentMdiChildWindow()
        {
            DependencyObject? current = this;
            while (current != null)
            {
                if (current is MdiChildWindow mdi) return mdi;
                current = VisualTreeHelper.GetParent(current);
            }
            return null;
        }

        /// <summary>更新测量光标的值显示</summary>
        private void UpdateCursorValues(double time)
        {
            if (DataContext is PlotViewModel vm && vm.Signals != null)
            {
                if (!vm.IsCursorActive)
                {
                    for (int i = 0; i < vm.Signals.Count; i++)
                    {
                        vm.Signals[i].CursorValue = "--";
                    }
                    vm.CursorTime = "--";
                    return;
                }

                var values = PlotControl.GetSignalValuesAtTime(time);
                for (int i = 0; i < vm.Signals.Count && i < values.Count; i++)
                {
                    if (vm.Signals[i].IsVisible && !double.IsNaN(values[i]))
                    {
                        vm.Signals[i].CursorValue = FormatValue(values[i], vm.Signals[i].Unit);
                    }
                    else
                    {
                        vm.Signals[i].CursorValue = "--";
                    }
                }
            }
        }

        /// <summary>更新差分光标的值显示</summary>
        private void UpdateDiffCursorValues(double timeA, double timeB)
        {
            if (DataContext is PlotViewModel vm && vm.Signals != null)
            {
                if (!vm.IsDiffCursorActive)
                {
                    for (int i = 0; i < vm.Signals.Count; i++)
                    {
                        vm.Signals[i].CursorAValue = "--";
                        vm.Signals[i].CursorBValue = "--";
                        vm.Signals[i].DeltaValue = "--";
                    }
                    vm.DeltaTime = "--";
                    return;
                }

                var valuesA = PlotControl.GetSignalValuesAtTime(timeA);
                var valuesB = PlotControl.GetSignalValuesAtTime(timeB);

                for (int i = 0; i < vm.Signals.Count && i < valuesA.Count && i < valuesB.Count; i++)
                {
                    if (vm.Signals[i].IsVisible)
                    {
                        if (!double.IsNaN(valuesA[i]))
                        {
                            vm.Signals[i].CursorAValue = FormatValue(valuesA[i], vm.Signals[i].Unit);
                        }
                        else
                        {
                            vm.Signals[i].CursorAValue = "--";
                        }

                        if (!double.IsNaN(valuesB[i]))
                        {
                            vm.Signals[i].CursorBValue = FormatValue(valuesB[i], vm.Signals[i].Unit);
                            if (!double.IsNaN(valuesA[i]))
                            {
                                double delta = valuesB[i] - valuesA[i];
                                vm.Signals[i].DeltaValue = FormatValue(delta, vm.Signals[i].Unit);
                            }
                            else
                            {
                                vm.Signals[i].DeltaValue = "--";
                            }
                        }
                        else
                        {
                            vm.Signals[i].CursorBValue = "--";
                            vm.Signals[i].DeltaValue = "--";
                        }
                    }
                }
            }
        }

        /// <summary>格式化数值显示</summary>
        private string FormatValue(double value, string unit)
        {
            // 根据单位进行不同的格式化
            if (unit == "dBm" || unit == "°C")
            {
                return $"{value:F1}";
            }
            else if (unit == "V" || unit == "A")
            {
                return $"{value:F3}";
            }
            else if (unit == "bytes")
            {
                return $"{value:F0}";
            }
            else
            {
                return $"{value:F2}";
            }
        }

        private void PlotView_Unloaded(object sender, RoutedEventArgs e)
        {
            if (DataContext is PlotViewModel vm)
            {
                // 清理事件订阅，防止内存泄漏
                if (_propertyChangedHandler != null)
                {
                    vm.PropertyChanged -= _propertyChangedHandler;
                    _propertyChangedHandler = null;
                }
                if (_collectionChangedHandler != null)
                {
                    vm.Signals.CollectionChanged -= _collectionChangedHandler;
                    _collectionChangedHandler = null;
                }
            }
        }
    }
}
