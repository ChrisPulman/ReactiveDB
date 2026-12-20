// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace ReactiveDB;

/// <summary>ORC stripe boundary metadata.</summary>
/// <param name="Offset">File offset.</param>
/// <param name="IndexLength">Index bytes.</param>
/// <param name="DataLength">Data bytes.</param>
/// <param name="FooterLength">Stripe footer bytes.</param>
/// <param name="RowCount">Stripe rows.</param>
[DebuggerDisplay("{ToString(),nq}")]
public sealed record OrcStripe(ulong Offset, ulong IndexLength, ulong DataLength, ulong FooterLength, ulong RowCount);
