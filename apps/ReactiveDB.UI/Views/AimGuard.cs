// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace ReactiveDB.UI.Views;

/// <summary>Ignores a click that was meant for what an area showed a moment before, such as Cancel for an operation that has just ended.</summary>
/// <remarks>Whoever clicks so early has aimed before the change, also when the pointer was still on its way.</remarks>
internal sealed class AimGuard
{
    /// <summary>Milliseconds that people need to notice a change.</summary>
    private const int Reaction = 300;

    /// <summary>Time of the latest change, or zero.</summary>
    private long _changed;

    /// <summary>Whether the latest press was ignored.</summary>
    private bool _isIgnored;

    /// <summary>Initializes a new instance of the <see cref="AimGuard"/> class.</summary>
    private AimGuard()
    {
    }

    /// <summary>Gets or sets the time that people usually need to notice a change. New guards start with it.</summary>
    internal static TimeSpan UsualReaction { get; set; } = TimeSpan.FromMilliseconds(Reaction);

    /// <summary>Gets or sets the time that people need to notice a change.</summary>
    internal TimeSpan ReactionTime { get; set; } = UsualReaction;

    /// <summary>Creates the guard of an area. It lives as long as the area.</summary>
    /// <param name="area">Area whose buttons or rows get another meaning or another place now and then.</param>
    /// <returns>The guard.</returns>
    internal static AimGuard Create(Control area)
    {
        var guard = new AimGuard();
        area.AddHandler(InputElement.PointerPressedEvent, guard.OnPressed, RoutingStrategies.Tunnel);
        area.AddHandler(InputElement.TappedEvent, guard.OnTapped);
        area.AddHandler(InputElement.DoubleTappedEvent, guard.OnTapped);
        return guard;
    }

    /// <summary>Notices that something in the area is about to get another meaning or another place.</summary>
    internal void Renew() => _changed = Stopwatch.GetTimestamp();

    /// <summary>Ignores a click that comes too early to be meant for what is shown now.</summary>
    /// <param name="sender">Area.</param>
    /// <param name="e">Pointer details.</param>
    private void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        _isIgnored = _changed != 0 && Stopwatch.GetElapsedTime(_changed) < ReactionTime;
        e.Handled |= _isIgnored;
    }

    /// <summary>Ignores the tap that follows an ignored press. It is reported although nothing has received the press.</summary>
    /// <param name="sender">Area.</param>
    /// <param name="e">Pointer details.</param>
    private void OnTapped(object? sender, TappedEventArgs e) => e.Handled |= _isIgnored;
}
