// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Files;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.DataFiles;

namespace ReactiveDB.UI.Features.DataFiles;

/// <summary>Asks how a text or JSON file is read.</summary>
internal static class TextOptionsDialog
{
    /// <summary>Field for the arrangement of JSON objects.</summary>
    private const string Layout = "layout";

    /// <summary>Asks and applies the answer.</summary>
    /// <param name="target">Text or JSON file.</param>
    /// <returns>Completion of the update.</returns>
    internal static async Task ShowAsync(CommandTarget target)
    {
        if (FileEntries.Relation(target) is not { } relation)
        {
            return;
        }

        var isDone = relation.Text is null ? await AskJsonAsync(target, relation) : await AskTextAsync(target, relation);
        if (isDone)
        {
            await FileEntries.RestartAsync(target);
        }
    }

    /// <summary>Asks for the options of delimited text.</summary>
    /// <param name="target">Target.</param>
    /// <param name="relation">Text file.</param>
    /// <returns>Whether the options were applied.</returns>
    private static async Task<bool> AskTextAsync(CommandTarget target, FileRelation relation)
    {
        var shell = target.Shell;
        var session = (FileSession)target.Source;
        var (succeeded, text) = await shell.Work.RunAsync($"Reading the first lines of {relation.Name}", token => Task.Run(() => ExamineAsync(relation.Text!, token), token));
        if (!succeeded || text is null)
        {
            return false;
        }

        using var view = TextOptionsView.Create(text, shell.Files);
        view.Corrected = shell.Dialogs.ClearFailure;
        var options = new DialogOptions { IsWide = true, Start = view.FocusFirst, Extra = [Build.Action("Use detected options", "Set every option to what was found in the file", view.Reset)] };
        return await shell.Dialogs.ShowAsync(
            $"Text options of {relation.Name}",
            view,
            "Apply",
            (_, _) =>
            {
                session.SetTextOptions(target.Relation!, view.Read());
                return Task.CompletedTask;
            },
            options);
    }

    /// <summary>Detects the options of a file that was only listed until now, and the types of its columns.</summary>
    /// <param name="text">File.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The file with detected options.</returns>
    private static async Task<TextFile> ExamineAsync(TextFile text, CancellationToken cancellationToken)
    {
        if (text.IsExamined)
        {
            return text;
        }

        var detected = (await TextSniffer.DetectAsync(text.File, cancellationToken).ConfigureAwait(false)).Options;
        return text with { Detected = detected, Options = detected, IsExamined = true };
    }

    /// <summary>Asks how the objects of a JSON file become rows.</summary>
    /// <param name="target">Target.</param>
    /// <param name="relation">JSON file.</param>
    /// <returns>Whether the answer was applied.</returns>
    private static async Task<bool> AskJsonAsync(CommandTarget target, FileRelation relation)
    {
        var session = (FileSession)target.Source;
        FormChoice[] choices =
        [
            new("One column for each member", JsonLayout.Members, "Nested objects and lists stay together in one value"),
            new("One column for each member, also of late objects", JsonLayout.AllMembers, "Reads a large file completely before the first row appears"),
            new("One column with the whole object", JsonLayout.Whole, "For objects that are all different, or for JSON functions in SQL"),
        ];
        var spec = new FormSpec($"JSON options of {relation.Name}", "Apply", [FormField.Choice(Layout, "Read each object as", choices) with { Default = relation.Origin.Json }])
        {
            Text = "A file can hold a list of objects, one object, or one object in each line. ReactiveDB recognizes this by itself.",
        };
        if (await FormDialog.ShowAsync(target.Shell, spec) is not { } values)
        {
            return false;
        }

        session.SetJson(target.Relation!, values.Choice<JsonLayout>(Layout));
        return true;
    }
}
