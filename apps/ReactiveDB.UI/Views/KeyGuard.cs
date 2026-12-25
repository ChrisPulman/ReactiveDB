// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Views;

/// <summary>Ignores Enter and space for a moment after the button that had the keyboard has disappeared or got another meaning.</summary>
/// <remarks>The key was meant for that button, wherever the keyboard is now. In an editor it would replace the selected text, and on another button it would start something else.</remarks>
internal sealed class KeyGuard
{
    /// <summary>Window whose keys are watched, or null while the area is in no window.</summary>
    private TopLevel? _window;

    /// <summary>Time of the latest change, or zero.</summary>
    private long _changed;

    /// <summary>Key that is held down, or none.</summary>
    private Key _held;

    /// <summary>Key whose release is ignored because it was pressed for something else, or none.</summary>
    private Key _ignored;

    /// <summary>Gets or sets the time that people need to notice a change.</summary>
    internal TimeSpan ReactionTime { get; set; } = AimGuard.UsualReaction;

    /// <summary>Creates the guard of an area. It lives as long as the area.</summary>
    /// <param name="area">Area with buttons that disappear or get another meaning now and then.</param>
    /// <returns>The guard.</returns>
    internal static KeyGuard Create(Control area)
    {
        var guard = new KeyGuard();
        area.AttachedToVisualTree += (_, _) => guard.Watch(TopLevel.GetTopLevel(area));
        area.DetachedFromVisualTree += (_, _) => guard.Watch(null);

        // The keys of an open list do not always pass the window on their way.
        area.AddHandler(InputElement.KeyDownEvent, guard.OnPressed, RoutingStrategies.Tunnel);
        area.AddHandler(InputElement.KeyUpEvent, guard.OnReleased, RoutingStrategies.Tunnel, true);
        return guard;
    }

    /// <summary>Notices that a part of the area is about to disappear or to get another meaning. Whoever is not there does not press a key for it.</summary>
    /// <param name="part">Part that changes.</param>
    internal void Renew(Control part)
    {
        if (FocusFinder.IsWithin(part))
        {
            Renew();
        }
    }

    /// <summary>Notices that the control with the keyboard has disappeared or got another meaning.</summary>
    internal void Renew()
    {
        _changed = Stopwatch.GetTimestamp();
        IgnoreHeld();
    }

    /// <summary>Ignores a key that is still held down until it is released. It repeats itself, and belongs to what had the keyboard before.</summary>
    internal void IgnoreHeld() => _ignored = _held;

    /// <summary>Looks at the keys of another window.</summary>
    /// <param name="window">Window, or null for none.</param>
    private void Watch(TopLevel? window)
    {
        _window?.RemoveHandler(InputElement.KeyDownEvent, OnPressed);
        _window?.RemoveHandler(InputElement.KeyUpEvent, OnReleased);
        (_window as WindowBase)?.Activated -= OnActivated;
        window?.AddHandler(InputElement.KeyDownEvent, OnPressed, RoutingStrategies.Tunnel);

        // Another guard can have used the release, and the key is not held any more all the same.
        window?.AddHandler(InputElement.KeyUpEvent, OnReleased, RoutingStrategies.Tunnel, true);
        (window as WindowBase)?.Activated += OnActivated;
        (_window, _held, _ignored) = (window, Key.None, Key.None);
    }

    /// <summary>Forgets a held key when the user returns from another window, such as one that chooses a file. Its release went there.</summary>
    /// <param name="sender">Window.</param>
    /// <param name="e">Not used.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void OnActivated(object? sender, EventArgs e) => (_held, _ignored) = (Key.None, Key.None);

    /// <summary>Ignores a key that comes too early to be meant for what has the keyboard now.</summary>
    /// <param name="sender">Window.</param>
    /// <param name="e">Key details.</param>
    private void OnPressed(object? sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Space) || Gestures.IsCommand(e.KeyModifiers))
        {
            return;
        }

        var isEarly = e.Key == _ignored || (_changed != 0 && Stopwatch.GetElapsedTime(_changed) < ReactionTime);
        (_held, _ignored) = (e.Key, isEarly ? e.Key : Key.None);
        e.Handled |= isEarly;
    }

    /// <summary>Ignores the release of a key that was pressed for something else. A button would start its action.</summary>
    /// <param name="sender">Window.</param>
    /// <param name="e">Key details.</param>
    private void OnReleased(object? sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Space))
        {
            return;
        }

        e.Handled |= e.Key == _ignored;
        (_held, _ignored) = (Key.None, Key.None);
    }
}
