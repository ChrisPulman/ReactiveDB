// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Shell;

/// <summary>Describes a dialog that collects values and acts on them.</summary>
/// <param name="Title">Title that names the target.</param>
/// <param name="Action">Verb on the primary button.</param>
/// <param name="Fields">Fields in display order.</param>
internal sealed record FormSpec(string Title, string Action, IReadOnlyList<FormField> Fields)
{
    /// <summary>Gets a short introduction.</summary>
    internal string Text { get; init; } = string.Empty;

    /// <summary>Gets a value indicating whether the dialog uses more of the window.</summary>
    internal bool IsWide { get; init; }

    /// <summary>Gets a value indicating whether the action destroys something.</summary>
    internal bool IsDanger { get; init; }

    /// <summary>Gets a sentence that tells what is lost when the running action stops, or null when it only reads.</summary>
    internal string? Loss { get; init; }

    /// <summary>Gets the field that has the keyboard first, or an empty string for the first field.</summary>
    internal string Start { get; init; } = string.Empty;

    /// <summary>Gets a function that returns a problem with the combination of values, or null.</summary>
    internal Func<FormValues, string?>? Validate { get; init; }

    /// <summary>Gets a function that writes the SQL of the current values for a live preview, or null. An exception message is shown as a hint.</summary>
    internal Func<FormValues, string>? Sql { get; init; }

    /// <summary>Gets the source whose editor can take over the previewed SQL, or null.</summary>
    internal IDataSession? Session { get; init; }

    /// <summary>Gets the source that the action needs for itself, or null. The form stays open while other work has reserved it, so that nobody enters the values again.</summary>
    internal IDataSession? Reserves { get; init; }

    /// <summary>Gets an action that receives the values when the form opens and after every change, or null.</summary>
    internal Action<FormValues>? Changed { get; init; }

    /// <summary>Gets the primary action, which runs on a worker thread, or null when the caller acts on the returned values.</summary>
    internal Func<FormValues, IProgress<WorkProgress>, CancellationToken, Task>? Submit { get; init; }
}
