// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Guides;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Features.Guides;

/// <summary>A task that needs no SQL knowledge.</summary>
/// <param name="Id">Identity.</param>
/// <param name="Title">What it does.</param>
/// <param name="Description">When it helps, in one sentence.</param>
/// <param name="Topic">Section of the catalog.</param>
/// <param name="Fields">Describes the choices.</param>
/// <param name="Write">Writes the SQL of the choices. An <see cref="ArgumentException"/> tells what is missing.</param>
internal sealed record GuideTask(
    string Id,
    string Title,
    string Description,
    GuideTopic Topic,
    Func<GuideForm, IReadOnlyList<FormField>> Fields,
    Func<GuideForm, FormValues, GuideScript> Write)
{
    /// <summary>Gets the sources that can perform the task.</summary>
    internal SqlFlavor Flavors { get; init; } = SqlFlavor.All;

    /// <summary>Gets other words for the task, which the search finds.</summary>
    internal string Words { get; init; } = string.Empty;

    /// <summary>Gets a value indicating whether the task changes rows or the structure.</summary>
    internal bool Changes { get; init; }

    /// <summary>Reports whether a source can perform the task.</summary>
    /// <param name="source">Source.</param>
    /// <returns>Whether to offer it.</returns>
    internal bool Suits(GuideSource source) => (Flavors & source.Flavor) != 0 && (!Changes || source.CanWrite);
}
