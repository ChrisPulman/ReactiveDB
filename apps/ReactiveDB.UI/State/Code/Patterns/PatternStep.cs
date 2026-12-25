// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State.Code.Patterns;

/// <summary>One step of a compiled regular expression. Places are relative, so that a repeated part can be copied.</summary>
/// <param name="Operation">What to do.</param>
/// <param name="First">Distance to the preferred next step, or the number of a saved offset.</param>
/// <param name="Second">Distance to the other next step.</param>
/// <param name="Set">Characters to read, or null.</param>
internal readonly record struct PatternStep(PatternOperation Operation, int First = 1, int Second = 1, PatternSet? Set = null);
