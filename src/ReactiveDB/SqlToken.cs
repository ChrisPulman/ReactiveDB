// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>A token span.</summary>
/// <param name="Start">First character.</param>
/// <param name="Length">Character count.</param>
/// <param name="Kind">Category.</param>
internal readonly record struct SqlToken(int Start, int Length, SqlTokenKind Kind);
