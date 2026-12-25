// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Charts;

/// <summary>A value with the number of its rows.</summary>
/// <param name="Text">Display text.</param>
/// <param name="Count">Number of rows.</param>
/// <param name="Value">Original value for a filter, or null for missing values.</param>
internal readonly record struct ValueCount(string Text, long Count, object? Value);
