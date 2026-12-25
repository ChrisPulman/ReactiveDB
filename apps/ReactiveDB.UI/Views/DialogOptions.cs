// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;

namespace ReactiveDB.UI.Views;

/// <summary>Appearance and extra parts of a dialog.</summary>
internal sealed record DialogOptions
{
    /// <summary>Gets the options of an ordinary dialog.</summary>
    internal static DialogOptions Default { get; } = new();

    /// <summary>Gets a value indicating whether the dialog uses more of the window.</summary>
    internal bool IsWide { get; init; }

    /// <summary>Gets a value indicating whether the primary action destroys something.</summary>
    internal bool IsDanger { get; init; }

    /// <summary>Gets an action that moves the keyboard to the first input, or null for the first control.</summary>
    internal Action? Start { get; init; }

    /// <summary>Gets a value indicating whether the keyboard starts on the button that changes nothing.</summary>
    internal bool StartsOnClose { get; init; }

    /// <summary>Gets a value indicating whether the dialog follows work in the background. A key that was meant for something else then answers nothing.</summary>
    internal bool IsLate { get; init; }

    /// <summary>Gets a sentence that tells what is lost when the running action stops, or null when it only reads. The application asks before it closes during the others.</summary>
    internal string? Loss { get; init; }

    /// <summary>Gets a signal that tells when the primary action is available, or null when it always is.</summary>
    internal IObservable<bool>? Ready { get; init; }

    /// <summary>Gets additional buttons on the left side.</summary>
    internal IReadOnlyList<Control> Extra { get; init; } = [];
}
