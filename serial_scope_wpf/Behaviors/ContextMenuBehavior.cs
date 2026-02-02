using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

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
                }
                else
                {
                    button.Click -= OnButtonClick;
                }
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
