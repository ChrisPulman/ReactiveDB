// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State.Code;

/// <summary>One replacement that can be made and taken back.</summary>
/// <param name="Start">First replaced place.</param>
/// <param name="Removed">Text before the change.</param>
/// <param name="Inserted">Text after the change.</param>
internal readonly record struct CodeEdit(CodePosition Start, string Removed, string Inserted)
{
    /// <summary>Gets the number of characters needed to remember the change.</summary>
    internal long Size => (long)Removed.Length + Inserted.Length;
}
