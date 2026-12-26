// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Amount in minor units used by the extension codec tests.</summary>
/// <param name="Cents">Minor units.</param>
/// <param name="Currency">Three-letter currency code.</param>
[System.Diagnostics.DebuggerDisplay("{Currency} {Cents}")]
public sealed record CodecMoney(long Cents, string Currency);
