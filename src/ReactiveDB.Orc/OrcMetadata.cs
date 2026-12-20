// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace ReactiveDB;

/// <summary>Validated ORC file footer.</summary>
/// <param name="RowCount">Total rows.</param>
/// <param name="Stripes">Stripe boundaries.</param>
/// <param name="Types">Preorder schema types.</param>
[DebuggerDisplay("{ToString(),nq}")]
public sealed record OrcMetadata(ulong RowCount, IReadOnlyList<OrcStripe> Stripes, IReadOnlyList<OrcType> Types);
