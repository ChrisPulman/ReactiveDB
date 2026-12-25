// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Native;

/// <summary>A table that a .NET application created. The file stores its rows but not which field identifies them.</summary>
/// <param name="Name">Table name.</param>
/// <param name="Fields">Fields found in its rows.</param>
/// <param name="Suggested">Field that probably identifies a row, or null.</param>
/// <param name="Sample">First rows as JSON text.</param>
/// <param name="Problem">Reason why an earlier answer could not be used, or null.</param>
internal sealed record UnknownTable(string Name, IReadOnlyList<string> Fields, string? Suggested, IReadOnlyList<string> Sample, string? Problem);
