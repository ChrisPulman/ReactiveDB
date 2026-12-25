// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State.Code;

/// <summary>Place of a statement in a script.</summary>
/// <param name="Start">Offset of its first word.</param>
/// <param name="End">Offset after its semicolon, or after its last word when there is none.</param>
internal readonly record struct CodeStatement(int Start, int End);
