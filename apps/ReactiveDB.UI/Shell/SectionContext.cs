// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.Shell;

/// <summary>What a section shows, and how it reaches the page around it.</summary>
/// <param name="Shell">Application.</param>
/// <param name="Session">Data source.</param>
/// <param name="Item">Table or view, or null when the page is about the whole source.</param>
/// <param name="Go">Shows another section of the same page by its identity. Nothing happens when the page does not have it.</param>
/// <param name="Update">Reads <see cref="ISection.IsChanged"/> again.</param>
internal sealed record SectionContext(AppShell Shell, IDataSession Session, CatalogItem? Item, Action<string> Go, Action Update);
