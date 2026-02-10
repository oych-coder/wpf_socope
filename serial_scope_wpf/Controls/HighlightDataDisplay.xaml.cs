using System;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace serial_scope_wpf.Controls
{
    /// <summary>
    /// 高亮数据显示控件
    /// 显示字节数据，支持变化字节的高亮和褪色效果
    /// </summary>
    public partial class HighlightDataDisplay : UserControl
    {
        public static readonly DependencyProperty RawDataProperty =
            DependencyProperty.Register(nameof(RawData), typeof(byte[]), typeof(HighlightDataDisplay),
                new PropertyMetadata(null, OnRawDataChanged));

        public static readonly DependencyProperty HighlightMaskProperty =
            DependencyProperty.Register(nameof(HighlightMask), typeof(bool[]), typeof(HighlightDataDisplay),
                new PropertyMetadata(null, OnHighlightChanged));

        public static readonly DependencyProperty HighlightOpacityProperty =
            DependencyProperty.Register(nameof(HighlightOpacity), typeof(double[]), typeof(HighlightDataDisplay),
                new PropertyMetadata(null, OnHighlightChanged));

        public byte[]? RawData
        {
            get => (byte[])GetValue(RawDataProperty);
            set => SetValue(RawDataProperty, value);
        }

        public bool[]? HighlightMask
        {
            get => (bool[])GetValue(HighlightMaskProperty);
            set => SetValue(HighlightMaskProperty, value);
        }

        public double[]? HighlightOpacity
        {
            get => (double[])GetValue(HighlightOpacityProperty);
            set => SetValue(HighlightOpacityProperty, value);
        }

        public HighlightDataDisplay()
        {
            InitializeComponent();
            UpdateDisplay();
        }

        private static void OnRawDataChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var control = (HighlightDataDisplay)d;
            control.UpdateDisplay();
        }

        private static void OnHighlightChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var control = (HighlightDataDisplay)d;
            control.UpdateDisplay();
        }

        private void UpdateDisplay()
        {
            var bytesControl = (ItemsControl)FindName("bytesControl");
            if (bytesControl == null) return;

            if (RawData == null)
            {
                bytesControl.ItemsSource = null;
                return;
            }

            // 创建字节显示项的集合
            var byteItems = new ObservableCollection<ByteDisplayItem>();
            for (int i = 0; i < RawData.Length; i++)
            {
                var item = new ByteDisplayItem
                {
                    Value = RawData[i],
                    IsHighlighted = HighlightMask != null && i < HighlightMask.Length && HighlightMask[i],
                    Opacity = HighlightOpacity != null && i < HighlightOpacity.Length ? HighlightOpacity[i] : 0.0
                };
                byteItems.Add(item);
            }

            bytesControl.ItemsSource = byteItems;

            // 更新每个字节的高亮效果
            UpdateHighlightEffects(byteItems);
        }

        private void UpdateHighlightEffects(ObservableCollection<ByteDisplayItem> byteItems)
        {
            // 延迟到UI更新后再设置高亮效果
            Dispatcher.BeginInvoke(new Action(() =>
            {
                var bytesControl = (ItemsControl)FindName("bytesControl");
                if (bytesControl == null) return;

                for (int i = 0; i < byteItems.Count; i++)
                {
                    var container = bytesControl.ItemContainerGenerator.ContainerFromIndex(i) as ContentPresenter;
                    if (container == null) continue;

                    var border = FindVisualChild<Border>(container);
                    if (border == null) continue;

                    var backgroundBrush = border.Background as SolidColorBrush;
                    if (backgroundBrush != null && byteItems[i].IsHighlighted)
                    {
                        backgroundBrush.Opacity = byteItems[i].Opacity;
                    }
                    else if (backgroundBrush != null)
                    {
                        backgroundBrush.Opacity = 0;
                    }
                }
            }));
        }

        private static T FindVisualChild<T>(DependencyObject parent) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is T t)
                    return t;

                var result = FindVisualChild<T>(child);
                if (result != null)
                    return result;
            }
            return null!;
        }

        public class ByteDisplayItem
        {
            public byte Value { get; set; }
            public bool IsHighlighted { get; set; }
            public double Opacity { get; set; }
        }
    }
}