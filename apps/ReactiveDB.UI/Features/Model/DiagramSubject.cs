// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Model;

namespace ReactiveDB.UI.Features.Model;

/// <summary>What a diagram is about.</summary>
/// <param name="Shell">Application.</param>
/// <param name="Session">Source.</param>
/// <param name="Item">Schema or attached database, table whose relations are shown, or null for the whole source.</param>
/// <param name="Memory">What the user arranged before.</param>
internal sealed record DiagramSubject(AppShell Shell, IDataSession Session, CatalogItem? Item, DiagramMemory Memory)
{
    /// <summary>Gets the identity of the diagram inside its source.</summary>
    internal string Key => PageKey.Of("diagram", Session, Item);

    /// <summary>Gets the database that contains the tables, or null for the primary one.</summary>
    internal CatalogItem? Database => Item?.Database is { } database ? new(CatalogKind.Database, database, null, null, database) : null;

    /// <summary>Gets a file name for the image.</summary>
    internal string FileName => $"{Item?.Name ?? Path.GetFileNameWithoutExtension(Session.Name)}-diagram";
}
