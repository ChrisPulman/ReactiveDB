// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using ReactiveDB.UI.State;
using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Disposables;

namespace ReactiveDB.UI.Views;

/// <summary>Begins a course of events with each key and click in a window, and ends it after everything that the key or the click has caused.</summary>
internal sealed class StepWatch : IDisposable
{
    /// <summary>Events that a person causes, in the window and in its menus.</summary>
    private static readonly RoutedEvent[] Events =
    [
        InputElement.KeyDownEvent,
        InputElement.KeyUpEvent,
        InputElement.TextInputEvent,
        InputElement.PointerPressedEvent,
        InputElement.PointerReleasedEvent,
    ];

    /// <summary>Keys that do nothing in the application. They are pressed for the next key, to change to another application, or for the computer.</summary>
    private static readonly HashSet<Key> Silent =
    [
        Key.LeftShift,
        Key.RightShift,
        Key.LeftCtrl,
        Key.RightCtrl,
        Key.LeftAlt,
        Key.RightAlt,
        Key.LWin,
        Key.RWin,
        Key.CapsLock,
        Key.NumLock,
        Key.Scroll,
        Key.VolumeMute,
        Key.VolumeDown,
        Key.VolumeUp,
        Key.MediaNextTrack,
        Key.MediaPreviousTrack,
        Key.MediaStop,
        Key.MediaPlayPause,
    ];

    /// <summary>Watched window.</summary>
    private readonly TopLevel _window;

    /// <summary>Receives the steps.</summary>
    private readonly UserSteps _steps;

    /// <summary>Begins a course of events.</summary>
    private readonly EventHandler<RoutedEventArgs> _first;

    /// <summary>Waits for the end of the events.</summary>
    private readonly MultipleDisposable _ends = [];

    /// <summary>Key or click whose handlers run, or null.</summary>
    private RoutedEventArgs? _current;

    /// <summary>Key that is held down.</summary>
    private Key _held;

    /// <summary>Initializes a new instance of the <see cref="StepWatch"/> class.</summary>
    /// <param name="window">Window.</param>
    /// <param name="steps">Receives the steps.</param>
    private StepWatch(TopLevel window, UserSteps steps) => (_window, _steps, _first) = (window, steps, OnFirst);

    /// <inheritdoc/>
    public void Dispose()
    {
        _ends.Dispose();
        foreach (var input in Events)
        {
            _window.RemoveHandler(input, _first);
        }

        (_window as WindowBase)?.Deactivated -= OnDeactivated;
    }

    /// <summary>Watches a window. A window calls its latest handler first, so the other handlers for all keys are added before.</summary>
    /// <param name="window">Window.</param>
    /// <param name="steps">Receives the steps.</param>
    /// <returns>The watcher, which ends when it is disposed.</returns>
    internal static StepWatch Start(TopLevel window, UserSteps steps)
    {
        var watch = new StepWatch(window, steps);
        foreach (var input in Events)
        {
            window.AddHandler(input, watch._first, RoutingStrategies.Tunnel, true);

            // The window is not the last one: its default button and the double-click come after its handlers.
            _ = input.RouteFinished.Subscribe(watch.OnEnd).DisposeWith(watch._ends);
        }

        (window as WindowBase)?.Deactivated += watch.OnDeactivated;
        return watch;
    }

    /// <summary>Begins a course of events. A key that a handler passes on is a part of the key or the click that it handles.</summary>
    /// <param name="sender">Window.</param>
    /// <param name="e">Key or click.</param>
    private void OnFirst(object? sender, RoutedEventArgs e)
    {
        if (_current is null && IsStep(e))
        {
            _steps.Count();
        }

        _current = e;
        _steps.Enter();
    }

    /// <summary>Ends the course of a key or a click. Otherwise, whatever runs next on this thread would belong to it.</summary>
    /// <param name="e">Any event of the application that all handlers have seen.</param>
    private void OnEnd(RoutedEventArgs e)
    {
        if (e.Route is not RoutingStrategies.Bubble || !ReferenceEquals(e, _current))
        {
            return;
        }

        _current = null;
        _steps.Leave();
    }

    /// <summary>Forgets a held key, because its release goes to another window.</summary>
    /// <param name="sender">Window.</param>
    /// <param name="e">Not used.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void OnDeactivated(object? sender, EventArgs e) => _held = Key.None;

    /// <summary>Tells whether the user does something new.</summary>
    /// <param name="e">Key or click.</param>
    /// <returns>Whether it is a step of its own.</returns>
    private bool IsStep(RoutedEventArgs e)
    {
        switch (e)
        {
            // The second click of a double click belongs to the first one, which can have opened something already.
            case PointerPressedEventArgs { ClickCount: > 1 } or PointerReleasedEventArgs:
            {
                return false;
            }

            // The text of a key follows the key, which can have started something already.
            case TextInputEventArgs:
            {
                return _held is Key.None;
            }

            case KeyEventArgs key:
            {
                return IsNew(key);
            }

            default:
            {
                _held = Key.None;
                return true;
            }
        }
    }

    /// <summary>Tells whether a key does something new.</summary>
    /// <param name="e">Key that is pressed or released.</param>
    /// <returns>Whether it is a step of its own.</returns>
    private bool IsNew(KeyEventArgs e)
    {
        if (Silent.Contains(e.Key))
        {
            return false;
        }

        // A key that is held down repeats itself. It still belongs to the command that it has started.
        var isHeld = e.Key == _held;
        if (e.RoutedEvent == InputElement.KeyDownEvent)
        {
            _held = e.Key;
            return !isHeld;
        }

        _held = isHeld ? Key.None : _held;
        return false;
    }
}
