// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Views;

/// <summary>A sort mark in a column header.</summary>
/// <param name="Column">Column of the result.</param>
/// <param name="Descending">Whether the largest value comes first.</param>
/// <param name="Order">Place among several sorted columns, starting with one.</param>
internal readonly record struct GridSort(int Column, bool Descending, int Order = 1);
