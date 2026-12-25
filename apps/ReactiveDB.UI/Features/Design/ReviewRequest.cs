// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Features.Design;

/// <summary>Statements that a person checks before they run.</summary>
/// <param name="Session">Source.</param>
/// <param name="Title">Title of the dialog.</param>
/// <param name="Action">Text of the button that runs the statements.</param>
/// <param name="Steps">Ordered steps.</param>
internal sealed record ReviewRequest(IDataSession Session, string Title, string Action, IReadOnlyList<DesignStep> Steps)
{
    /// <summary>Gets an explanation above the steps.</summary>
    internal string Text { get; init; } = string.Empty;

    /// <summary>Gets a warning above the steps.</summary>
    internal string Warning { get; init; } = string.Empty;

    /// <summary>Gets the name to type before data is deleted, or null when nothing is lost.</summary>
    internal string? TypeToConfirm { get; init; }

    /// <summary>Gets a value indicating whether the button looks dangerous. It always does when a name has to be typed.</summary>
    internal bool IsDanger { get; init; }

    /// <summary>Gets the text of a choice for other steps, or an empty text when there is no choice.</summary>
    internal string OtherText { get; init; } = string.Empty;

    /// <summary>Gets the steps that run when the choice is made.</summary>
    internal IReadOnlyList<DesignStep> OtherSteps { get; init; } = [];

    /// <summary>Gets the function that runs the steps, or null for the usual way.</summary>
    internal Func<IReadOnlyList<DesignStep>, IProgress<WorkProgress>, CancellationToken, Task>? Run { get; init; }

    /// <summary>Gets the last question before the dialog opens, such as what happens to unsaved work, or null. Nothing can be entered between its answer and the dialog.</summary>
    internal Func<Task<bool>>? Question { get; init; }

    /// <summary>Gets the function that shows the source again after a failed script left some of its steps, or null when the explorer is enough.</summary>
    internal Func<Task>? Reload { get; init; }
}
