// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Files.Lake;

/// <summary>One version of a Delta Lake table.</summary>
/// <param name="Number">Version number.</param>
/// <param name="Time">Time of the change, or null when the log does not tell.</param>
/// <param name="Operation">Kind of change, or an empty string.</param>
/// <param name="Details">Parameters of the change.</param>
/// <param name="Added">Files added.</param>
/// <param name="Removed">Files removed.</param>
internal sealed record DeltaVersion(long Number, DateTimeOffset? Time, string Operation, string Details, int Added, int Removed);
