// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Input;
using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.Views;

/// <summary>Describes explorer entries that are dragged to an editor or diagram.</summary>
internal static class CatalogDrag
{
    /// <summary>Gets the format that carries the entry itself. The drag also contains its SQL name as text.</summary>
    internal static DataFormat<CatalogItem> Format { get; } = DataFormat.CreateInProcessFormat<CatalogItem>("ReactiveDB.CatalogItem");
}
