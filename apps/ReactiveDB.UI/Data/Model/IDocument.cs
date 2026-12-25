// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Model;

/// <summary>A document that is written from top to bottom.</summary>
internal interface IDocument
{
    /// <summary>Writes a heading.</summary>
    /// <param name="level">One for the title, two for a section, three for a part of it.</param>
    /// <param name="text">Text.</param>
    /// <param name="anchor">Name to which cells can refer, or null.</param>
    void Heading(int level, string text, string? anchor = null);

    /// <summary>Writes a paragraph.</summary>
    /// <param name="text">Text.</param>
    void Paragraph(string text);

    /// <summary>Writes a table.</summary>
    /// <param name="header">Column titles.</param>
    /// <param name="rows">Cells of each row.</param>
    void Table(IReadOnlyList<string> header, IReadOnlyList<IReadOnlyList<DocumentCell>> rows);

    /// <summary>Writes SQL text with its line breaks.</summary>
    /// <param name="text">Text.</param>
    void Code(string text);

    /// <summary>Finishes the document.</summary>
    /// <returns>The complete text.</returns>
    string Finish();
}
