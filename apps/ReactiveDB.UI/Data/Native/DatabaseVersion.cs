// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Native;

/// <summary>A committed state that can still be restored from the files of a database.</summary>
/// <param name="Version">Commit number.</param>
/// <param name="Saved">Time at which it was written.</param>
/// <param name="Bytes">Size of the change, or of the whole file for the oldest version.</param>
/// <param name="IsBase">Whether it is the database file itself, before the changes in the log.</param>
internal sealed record DatabaseVersion(long Version, DateTimeOffset Saved, long Bytes, bool IsBase);
