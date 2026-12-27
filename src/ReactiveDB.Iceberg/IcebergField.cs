// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>One schema field with its stable identifier.</summary>
/// <param name="Id">Identifier used in data files.</param>
/// <param name="Name">Logical name.</param>
/// <param name="IsRequired">Whether null values are forbidden.</param>
/// <param name="Type">Logical type.</param>
/// <param name="Default">Typed value for files written before the field, or null. A record has a marker and takes the defaults of its own fields.</param>
internal sealed record IcebergField(int Id, string Name, bool IsRequired, IcebergType Type, object? Default);
