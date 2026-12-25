// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Model;

/// <summary>Text in a table of a document.</summary>
/// <param name="Text">Text.</param>
/// <param name="Anchor">Heading that the text refers to, or null.</param>
/// <param name="IsNumber">Whether the text is a number, which is aligned to the right.</param>
/// <param name="IsCode">Whether the text is SQL.</param>
internal readonly record struct DocumentCell(string Text, string? Anchor = null, bool IsNumber = false, bool IsCode = false);
