// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Charts;

/// <summary>A column to summarize.</summary>
/// <param name="Name">Column name.</param>
/// <param name="Type">Data type, or empty when a query returned the column.</param>
internal sealed record ProfileColumn(string Name, string Type)
{
    /// <summary>Gets the family of the data type.</summary>
    internal TypeFamily Family { get; } = Type.Length == 0 ? TypeFamily.Other : TypeShape.Of(TypeText.Parse(Type, FrozenDictionary<string, string>.Empty)).Family;
}
