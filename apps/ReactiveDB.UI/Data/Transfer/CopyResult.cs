// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>Outcome of a copy of several tables.</summary>
/// <param name="Tables">Copied tables.</param>
/// <param name="Rows">Copied rows.</param>
/// <param name="Rejected">Rows that were left out.</param>
/// <param name="Problems">First problems.</param>
/// <param name="Notes">What differs from the source.</param>
internal sealed record CopyResult(int Tables, long Rows, long Rejected, IReadOnlyList<string> Problems, IReadOnlyList<string> Notes);
