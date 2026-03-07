using System.Windows;
using System.Windows.Controls;

namespace serial_scope_wpf.Behaviors
{
    public static class ContextMenuBehavior
    {
        public static readonly DependencyProperty OpenOnLeftClickProperty =
            DependencyProperty.RegisterAttached(
                "OpenOnLeftClick",
                typeof(bool),
                typeof(ContextMenuBehavior),
                new PropertyMetadata(false, OnOpenOnLeftClickChanged));

        public static void SetOpenOnLeftClick(DependencyObject element, bool value)
        {
            element.SetValue(OpenOnLeftClickProperty, value);
        }

        public static bool GetOpenOnLeftClick(DependencyObject element)
        {
            return (bool)element.GetValue(OpenOnLeftClickProperty);
        }

        private static void OnOpenOnLeftClickChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is Button button)
            {
                if ((bool)e.NewValue)
                {
                    button.Click += OnButtonClick;
                    button.Unloaded += OnButtonUnloaded; // 添加 Unloaded 事件处理器
                }
                else
                {
                    button.Click -= OnButtonClick;
                    button.Unloaded -= OnButtonUnloaded; // 移除 Unloaded 事件处理器
                }
            }
        }

        private static void OnButtonUnloaded(object sender, RoutedEventArgs e)
        {
            if (sender is Button button)
            {
                button.Click -= OnButtonClick; // 确保事件处理器被移除
                button.Unloaded -= OnButtonUnloaded; // 移除自身
            }
        }

        private static void OnButtonClick(object sender, RoutedEventArgs e)
        {
            if (sender is Button button && button.ContextMenu != null)
            {
                button.ContextMenu.PlacementTarget = button;
                button.ContextMenu.IsOpen = true;
                e.Handled = true;
            }
        }
    }
}
