// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Immutable by convention, shared across subscribers without duplicating the encoded rows.</summary>
/// <param name="Version">Committed version.</param>
/// <param name="Rows">UTF-8 JSON array.</param>
[System.Diagnostics.DebuggerDisplay("Version = {Version}, Bytes = {Rows.Length}")]
public sealed record DatabaseLinkUpdate(long Version, byte[] Rows);
