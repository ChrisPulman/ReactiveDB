// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data.Guides;

namespace ReactiveDB.UI.Tests.Features.Guides;

/// <summary>A task that writes, and the state that it has to leave behind.</summary>
/// <param name="Text">Identity of the task, a colon and the changed choices.</param>
/// <param name="Read">Query for the state.</param>
/// <param name="Expected">Number of changed rows, a colon and the rows after the change, separated by semicolons.</param>
internal sealed record ChangeCase(string Text, string Read, string Expected)
{
    /// <summary>Gets the case without the state.</summary>
    internal GuideCase Case => new(Text, After);

    /// <summary>Gets the number of changed rows.</summary>
    internal int Count => int.Parse(Expected.AsSpan(0, Expected.IndexOf(':', StringComparison.Ordinal)), CultureInfo.InvariantCulture);

    /// <summary>Gets the rows after the change.</summary>
    internal string After => Expected[(Expected.IndexOf(':', StringComparison.Ordinal) + 1)..].TrimStart();

    /// <summary>Gets the sources for which the case applies.</summary>
    internal SqlFlavor Flavors { get; init; } = SqlFlavor.All;

    /// <summary>Gets a value indicating whether the change can be undone in ReactiveDB.</summary>
    internal bool IsUndone { get; init; } = true;
}
