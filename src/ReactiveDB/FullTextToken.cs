// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>A normalized term with original UTF-16 bounds and zero-based word position.</summary>
/// <param name="Text">Normalized term.</param>
/// <param name="Offset">Source offset.</param>
/// <param name="Length">Source length.</param>
/// <param name="Position">Word position before stopword filtering.</param>
internal readonly record struct FullTextToken(string Text, int Offset, int Length, int Position);
