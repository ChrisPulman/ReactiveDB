// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Shell;

/// <summary>Describes a section that features add to the page of a table or of a source.</summary>
/// <param name="Id">Identity, such as <c>data</c>.</param>
/// <param name="Title">Short name on the switch.</param>
/// <param name="Order">Position on the switch, lowest first. The first section that applies is shown when the page opens.</param>
/// <param name="Applies">Tells whether a source or table has this section.</param>
/// <param name="Create">Creates the section when it is shown for the first time. The page disposes it.</param>
internal sealed record PageSection(string Id, string Title, int Order, Func<CommandTarget, bool> Applies, Func<SectionContext, ISection> Create);
