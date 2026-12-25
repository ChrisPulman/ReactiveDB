// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Model;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Features.Transfer;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Views.Model;

namespace ReactiveDB.UI.Features.Model;

/// <summary>Asks for a file and writes a description of the tables into it.</summary>
internal static class DictionaryForm
{
    /// <summary>Field of the file.</summary>
    private const string FileField = "file";

    /// <summary>Field of the diagram.</summary>
    private const string DiagramField = "diagram";

    /// <summary>Extension of Markdown files.</summary>
    private const string Markdown = ".md";

    /// <summary>Extensions of web pages.</summary>
    private static readonly string[] WebPage = [".html", ".htm"];

    /// <summary>Writes a data dictionary.</summary>
    /// <param name="target">Source and entry.</param>
    /// <returns>Completion of the dialog.</returns>
    internal static async Task ShowAsync(CommandTarget target)
    {
        var (shell, session) = (target.Shell, target.Source);
        var item = target.Item is { Kind: CatalogKind.Source } ? null : target.Item;
        var name = item?.Name ?? session.Name;
        var fonts = DiagramFonts.Create();
        var summary = string.Empty;
        var form = new FormSpec(
            $"Describe {name}",
            "Write description",
            [
            FormField.SaveFile(FileField, "File", ("Web page", WebPage), ("Markdown", [Markdown])) with
            {
                IsRequired = true,
                Validate = static values => ExportForm.CheckPath(values.Text(FileField)) ?? CheckEnding(values),
                Help = "The name ends in .html for a web page or in .md for Markdown.",
            },
            FormField.Check(DiagramField, "Add a diagram", true) with { Help = "Web pages show the tables and their relations as an image.", IsVisible = static values => !IsMarkdown(values) },
            ])
        {
            Loss = WorkRequest.Repeat,
            Text = "Writes a data dictionary: the tables with their columns, types, keys, relations, comments and row counts.",
            Submit = async (values, progress, token) =>
            {
                progress.Report(new("Reading the definitions"));
                var contents = await ModelContents.ReadAsync(session.Catalog!, item, null, token).ConfigureAwait(false);
                contents = await contents.AddOthersAsync(session.Catalog!, item, token).ConfigureAwait(false);
                contents = contents with { Tables = await RowCounts.AddAsync(session, contents.Tables, progress, token).ConfigureAwait(false) };
                var comments = await ColumnComments.ReadAsync(session, token).ConfigureAwait(false);
                progress.Report(new("Writing the description"));
                var hasDiagram = !IsMarkdown(values) && values.Flag(DiagramField);
                var text = IsMarkdown(values) ? Write(name, contents, comments) : Write(name, contents, comments, hasDiagram ? fonts : null, token);
                await TextFile.WriteAsync(values.Text(FileField), writer => writer.WriteAsync(text), token).ConfigureAwait(false);
                summary = contents.Describe();
            },
        };
        if (await FormDialog.ShowAsync(shell, form) is { } chosen)
        {
            shell.Work.Report($"Described {summary} in {chosen.Text(FileField)}");
        }
    }

    /// <summary>Writes Markdown.</summary>
    /// <param name="name">Name of the source, schema or table.</param>
    /// <param name="contents">Definitions.</param>
    /// <param name="comments">Comments of the columns.</param>
    /// <returns>The document.</returns>
    internal static string Write(string name, ModelContents contents, IReadOnlyDictionary<(string Schema, string Table, string Column), string> comments)
    {
        var document = new MarkdownDocument();
        var dictionary = new DataDictionary(contents, comments, document);
        dictionary.WriteOverview(name);
        dictionary.WriteDetails();
        return document.Finish();
    }

    /// <summary>Writes a web page.</summary>
    /// <param name="name">Name of the source, schema or table.</param>
    /// <param name="contents">Definitions.</param>
    /// <param name="comments">Comments of the columns.</param>
    /// <param name="fonts">Fonts of the diagram, or null for a page without one.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>The document.</returns>
    internal static string Write(
        string name,
        ModelContents contents,
        IReadOnlyDictionary<(string Schema, string Table, string Column), string> comments,
        DiagramFonts? fonts,
        CancellationToken cancellationToken)
    {
        var document = new HtmlDocument(name);
        var dictionary = new DataDictionary(contents, comments, document);
        dictionary.WriteOverview(name);
        if (fonts is not null)
        {
            WriteDiagram(document, name, contents, fonts, cancellationToken);
        }

        dictionary.WriteDetails();
        return document.Finish();
    }

    /// <summary>Rejects a name that does not say what the file becomes.</summary>
    /// <param name="values">Answers.</param>
    /// <returns>The problem, or null.</returns>
    private static string? CheckEnding(FormValues values) =>
        IsMarkdown(values) || SqlList.Contains(WebPage, Path.GetExtension(values.Text(FileField)), StringComparer.OrdinalIgnoreCase) ? null : "End the name in .html or .md.";

    /// <summary>Reports whether the chosen file is Markdown.</summary>
    /// <param name="values">Answers.</param>
    /// <returns>Whether its name ends in .md.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool IsMarkdown(FormValues values) => values.Text(FileField).EndsWith(Markdown, StringComparison.OrdinalIgnoreCase);

    /// <summary>Draws the tables, or a single table with those around it. A diagram of very many tables would not be readable, so it has those with the most relations.</summary>
    /// <param name="document">Page.</param>
    /// <param name="name">Name of the source, schema or table.</param>
    /// <param name="contents">Definitions.</param>
    /// <param name="fonts">Fonts.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    private static void WriteDiagram(HtmlDocument document, string name, ModelContents contents, DiagramFonts fonts, CancellationToken cancellationToken)
    {
        const int section = 2;
        var isSingle = contents is { Tables.Count: 1, Others.Count: > 0 };
        var graph = ModelGraph.Create(isSingle ? [.. contents.Tables, .. contents.Others] : contents.Tables);
        var chosen = isSingle ? graph.Around(0) : graph.Choose(DiagramPane.FirstTables);
        var total = isSingle ? chosen.Count : graph.Choose(int.MaxValue).Count;
        while (chosen.Count > DiagramPane.FirstTables)
        {
            _ = chosen.Remove(chosen.Max);
        }

        if (chosen.Count == 0)
        {
            return;
        }

        document.Heading(section, "Diagram");
        if (chosen.Count < total)
        {
            document.Paragraph(isSingle
                ? $"The first {StatusText.Count(chosen.Count, "table")} around it, out of {total:N0}."
                : $"The {StatusText.Count(chosen.Count, "table")} with the most relations, out of {total:N0}.");
        }

        var scene = DiagramScene.Create(graph, chosen, false, fonts, new Dictionary<int, Avalonia.Point>(), cancellationToken);
        document.Image(DiagramSvg.Write(scene, fonts, DiagramSvg.PageStyle, $"Tables of {name}"));
    }
}
