using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using System;

namespace AvaloniaApplication2.Services;

/// <summary>
/// Blocks pointer and touch input on screens where user taps must be ignored.
/// </summary>
public static class TouchGuard
{
    private static readonly RoutedEvent[] BlockedEvents =
    {
        InputElement.PointerPressedEvent,
        InputElement.PointerReleasedEvent,
        InputElement.TappedEvent,
        InputElement.DoubleTappedEvent
    };

    /// <summary>
    /// Intercepts and marks all touch/pointer events as handled during tunnel and bubble routing.
    /// When <paramref name="shouldBlock"/> is provided, input is only blocked when it returns true.
    /// </summary>
    public static void BlockTouchInput(Control control, Func<bool>? shouldBlock = null)
    {
        EventHandler<RoutedEventArgs> handler = (_, e) =>
        {
            if (shouldBlock == null || shouldBlock())
            {
                e.Handled = true;
            }
        };

        foreach (RoutedEvent routedEvent in BlockedEvents)
        {
            control.AddHandler(
                routedEvent,
                handler,
                RoutingStrategies.Tunnel | RoutingStrategies.Bubble,
                handledEventsToo: true);
        }
    }
}
