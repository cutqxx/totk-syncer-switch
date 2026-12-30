using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace TotkSync.App.Controls;

/// <summary>
/// Lets the page scroll while the mouse is over a table. A ListView keeps a ScrollViewer of its own that takes
/// every wheel turn even when it has nothing to scroll; with this set, the turn goes on to the page instead.
/// </summary>
public static class WheelScroll
{
    public static readonly DependencyProperty PassToParentProperty = DependencyProperty.RegisterAttached(
        "PassToParent", typeof(bool), typeof(WheelScroll), new PropertyMetadata(false, OnPassToParentChanged));

    public static bool GetPassToParent(DependencyObject element) => (bool)element.GetValue(PassToParentProperty);

    public static void SetPassToParent(DependencyObject element, bool value) => element.SetValue(PassToParentProperty, value);

    private static void OnPassToParentChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is not UIElement target)
        {
            return;
        }
        target.PreviewMouseWheel -= PassOn;
        if ((bool)e.NewValue)
        {
            target.PreviewMouseWheel += PassOn;
        }
    }

    private static void PassOn(object sender, MouseWheelEventArgs e)
    {
        if (e.Handled || VisualTreeHelper.GetParent((DependencyObject)sender) is not UIElement parent)
        {
            return;
        }
        e.Handled = true;
        parent.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
        {
            RoutedEvent = UIElement.MouseWheelEvent,
            Source = sender,
        });
    }
}
