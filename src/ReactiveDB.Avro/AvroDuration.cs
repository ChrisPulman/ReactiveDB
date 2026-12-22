// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Preserves the three independent unsigned components of an Avro duration.</summary>
/// <param name="Months">Calendar month component.</param>
/// <param name="Days">Calendar day component.</param>
/// <param name="Milliseconds">Millisecond component, independent of months and days.</param>
[System.Diagnostics.DebuggerDisplay("{Months} months, {Days} days, {Milliseconds} milliseconds")]
public readonly record struct AvroDuration(uint Months, uint Days, uint Milliseconds);
