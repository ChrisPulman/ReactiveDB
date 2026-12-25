// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Links;

/// <summary>The complete answer of an operation.</summary>
/// <param name="Data">JSON rows, or the number of changed rows.</param>
/// <param name="Rows">Returned or changed rows.</param>
/// <param name="IsLimited">Whether the row limit left out further rows.</param>
internal sealed record LinkAnswer(ReadOnlyMemory<byte> Data, long Rows, bool IsLimited);
