// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>A text replacement.</summary>
/// <param name="Start">First replaced character.</param>
/// <param name="Length">Replaced character count.</param>
/// <param name="Text">Replacement text.</param>
internal readonly record struct SqlEdit(int Start, int Length, string Text);
