// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;

namespace ReactiveDB.UI.Views;

/// <summary>Row of a list that contains the keyboard.</summary>
/// <typeparam name="T">Type of the entries.</typeparam>
/// <param name="Entry">Entry of the row.</param>
/// <param name="Index">Position of the entry.</param>
/// <param name="Row">Control of the row.</param>
/// <param name="Place">Control inside the row that has the keyboard, or null.</param>
internal sealed record RowPlace<T>(T Entry, int Index, Control Row, NamedPlace? Place)
    where T : class;
