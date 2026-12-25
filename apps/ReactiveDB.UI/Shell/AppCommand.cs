// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Input;
using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.Shell;

/// <summary>An action that menus, shortcuts and the command palette offer.</summary>
/// <param name="Id">Stable identifier, such as <c>new-query</c>. <see cref="CommandIds"/> lists those that other parts call.</param>
/// <param name="Title">Name that starts with a verb. An ellipsis tells that the command asks for more.</param>
/// <param name="Group">Menu section.</param>
/// <param name="Run">Action. Failures are published in the status bar.</param>
internal sealed record AppCommand(string Id, string Title, CommandGroup Group, Func<CommandTarget, Task> Run)
{
    /// <summary>Initializes a new instance of the <see cref="AppCommand"/> class for an action that finishes at once.</summary>
    /// <param name="id">Stable identifier.</param>
    /// <param name="title">Name.</param>
    /// <param name="group">Menu section.</param>
    /// <param name="run">Action.</param>
    internal AppCommand(string id, string title, CommandGroup group, Action<CommandTarget> run)
        : this(id, title, group, target =>
        {
            run(target);
            return Task.CompletedTask;
        })
    {
    }

    /// <summary>Gets the position inside the group.</summary>
    internal int Order { get; init; }

    /// <summary>Gets the menus that offer the command.</summary>
    internal CommandPlaces Places { get; init; }

    /// <summary>Gets a value indicating whether the command stays visible when a long menu moves its group into a submenu.</summary>
    internal bool IsMain { get; init; }

    /// <summary>Gets one sentence about the effect.</summary>
    internal string Tip { get; init => field = Gestures.Local(value); } = string.Empty;

    /// <summary>Gets the shortcut. Control stands for Command on macOS.</summary>
    internal KeyGesture? Gesture { get; init; }

    /// <summary>Gets another shortcut, or null.</summary>
    internal KeyGesture? OtherGesture { get; init; }

    /// <summary>Gets a value indicating whether the shortcut works even when the focused control uses the same keys.</summary>
    internal bool IsGlobal { get; init; }

    /// <summary>Gets a function that names the target in the title, or null.</summary>
    internal Func<CommandTarget, string>? TitleFor { get; init; }

    /// <summary>Gets a value indicating whether the command needs an open source. Without one, the user is asked to choose.</summary>
    internal bool NeedsSource { get; init; }

    /// <summary>Gets a function that tells whether a source is suitable.</summary>
    internal Func<IDataSession, bool> Accepts { get; init; } = static _ => true;

    /// <summary>Gets a function that tells whether the command makes sense for a target, apart from its source.</summary>
    internal Func<CommandTarget, bool> Applies { get; init; } = static _ => true;

    /// <summary>Gets the explanation shown when the command does not apply, such as "Select a table first.". Without one, menus leave the command out.</summary>
    internal string? Requirement { get; init; }

    /// <summary>Gets the sections of the start page that offer the command.</summary>
    internal StartRoles Roles { get; init; }

    /// <summary>Gets the shortcuts as text, or an empty string.</summary>
    internal string Keys => (Gesture, OtherGesture) switch
    {
        ({ } first, { } second) => $"{Gestures.Text(first)} or {Gestures.Text(second)}",
        ({ } first, null) => Gestures.Text(first),
        _ => string.Empty,
    };

    /// <summary>Compares pressed keys with the shortcuts.</summary>
    /// <param name="key">Pressed key.</param>
    /// <param name="modifiers">Held modifiers.</param>
    /// <returns>Whether they belong to the command.</returns>
    internal bool Matches(Key key, KeyModifiers modifiers) =>
        (Gesture is { } first && Gestures.Matches(first, key, modifiers)) || (OtherGesture is { } second && Gestures.Matches(second, key, modifiers));

    /// <summary>Selects the title for a target.</summary>
    /// <param name="target">Target.</param>
    /// <returns>Display text.</returns>
    internal string TitleOf(CommandTarget target) => TitleFor?.Invoke(target) ?? Title;

    /// <summary>Tells whether the command can run without asking for another source.</summary>
    /// <param name="target">Target.</param>
    /// <returns>Whether it applies.</returns>
    internal bool IsReady(CommandTarget target) => (!NeedsSource || (target.Session is { } session && Accepts(session))) && Applies(target);
}
