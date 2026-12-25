// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Native;

/// <summary>A table created by a .NET application, as it was opened.</summary>
/// <param name="Name">Table name.</param>
/// <param name="Key">Field that identifies a row, or null when every distinct row is kept.</param>
internal sealed record ApplicationTable(string Name, string? Key);
