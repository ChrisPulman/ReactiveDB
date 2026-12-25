// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State.Code;

/// <summary>Lines replaced by a change.</summary>
/// <param name="Line">First changed line.</param>
/// <param name="Removed">Lines before the change, from the first changed one.</param>
/// <param name="Added">Lines after the change, from the first changed one.</param>
internal readonly record struct CodeSplice(int Line, int Removed, int Added);
