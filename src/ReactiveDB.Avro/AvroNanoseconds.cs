// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>A signed Avro timestamp count in nanoseconds from the Unix epoch.</summary>
/// <param name="Value">Signed nanosecond count; the logical schema determines whether it is local or UTC.</param>
[System.Diagnostics.DebuggerDisplay("{Value} ns")]
public readonly record struct AvroNanoseconds(long Value);
