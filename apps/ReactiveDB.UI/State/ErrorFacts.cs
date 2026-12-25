// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State;

/// <summary>Facts read from a failure before it is explained.</summary>
/// <param name="Rules">Advice for the messages of the source.</param>
/// <param name="Text">Message of the source.</param>
/// <param name="Code">Provider code, or null.</param>
/// <param name="Hint">Advice given by the source, or null.</param>
/// <param name="Position">One-based character in the statement, or zero.</param>
/// <param name="Line">One-based line in the statement, or zero.</param>
internal readonly record struct ErrorFacts(ErrorRule[] Rules, string Text, string? Code = null, string? Hint = null, int Position = 0, int Line = 0);
