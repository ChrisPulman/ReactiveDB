// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Model;

/// <summary>A column in generated C#.</summary>
/// <param name="Name">Column name in the source.</param>
/// <param name="Property">Name of the property.</param>
/// <param name="Type">C# type without its question mark.</param>
/// <param name="IsOptional">Whether the value can be missing.</param>
/// <param name="IsAutomatic">Whether the source fills the column, so that an insert leaves it out.</param>
internal sealed record CSharpColumn(string Name, string Property, string Type, bool IsOptional, bool IsAutomatic)
{
    /// <summary>Gets the C# type with its question mark.</summary>
    internal string Declared => IsOptional ? $"{Type}?" : Type;
}
