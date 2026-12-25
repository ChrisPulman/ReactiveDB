// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;
using ReactiveDB.UI.Platform;

namespace ReactiveDB.UI.State.Guides;

/// <summary>Keeps the saved questions in their own file.</summary>
internal sealed class QuestionStore
{
    /// <summary>File name beside the preferences.</summary>
    private const string FileName = "questions.json";

    /// <summary>File, or null to keep the questions in memory.</summary>
    private readonly ProfileFile<SavedQuestion[]>? _file;

    /// <summary>Latest write, chained so that writes never overlap.</summary>
    private Task _saving = Task.CompletedTask;

    /// <summary>Initializes a new instance of the <see cref="QuestionStore"/> class.</summary>
    /// <param name="folder">Folder of the preferences, or null to keep the questions in memory.</param>
    internal QuestionStore(string? folder)
    {
        _file = folder is null
            ? null
            : new(
                Path.Combine(folder, FileName),
                static json => [.. StoredEntries.Complete(
                    JsonSerializer.Deserialize(json, SavedQuestionsJson.Default.SavedQuestionArray),
                    static item => item is { Name.Length: > 0, Source: not null, Location: not null, Question.Tables: not null })],
                static items => JsonSerializer.SerializeToUtf8Bytes(items, SavedQuestionsJson.Default.SavedQuestionArray));
        Items = _file?.TryRead(out var items) is true && items is not null ? items : [];
    }

    /// <summary>Gets the questions in the order of their names.</summary>
    internal SavedQuestion[] Items { get; private set; }

    /// <summary>Finds a question by its name.</summary>
    /// <param name="name">Name.</param>
    /// <returns>The question, or null.</returns>
    internal SavedQuestion? Find(string name)
    {
        foreach (var item in Items)
        {
            if (item.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return item;
            }
        }

        return null;
    }

    /// <summary>Adds a question, or replaces the one with the same name.</summary>
    /// <param name="question">Question.</param>
    /// <returns>Completion of the write.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Task SaveAsync(SavedQuestion question) => StoreAsync(current =>
    {
        var items = Without(current, question.Name);
        items.Add(question);
        items.Sort(static (left, right) => string.Compare(left.Name, right.Name, StringComparison.CurrentCultureIgnoreCase));
        return [.. items];
    });

    /// <summary>Removes a question.</summary>
    /// <param name="name">Name.</param>
    /// <returns>Completion of the write.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Task RemoveAsync(string name) => StoreAsync(items => [.. Without(items, name)]);

    /// <summary>Copies questions without one of them.</summary>
    /// <param name="items">Questions.</param>
    /// <param name="name">Name to leave out.</param>
    /// <returns>The other questions.</returns>
    private static List<SavedQuestion> Without(SavedQuestion[] items, string name)
    {
        var others = new List<SavedQuestion>(items);
        _ = others.RemoveAll(item => item.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        return others;
    }

    /// <summary>Changes the file after the previous write. Questions that another window saved appear here as well.</summary>
    /// <param name="previous">Earlier write. Its caller hears about its failure.</param>
    /// <param name="file">File.</param>
    /// <param name="change">Change.</param>
    /// <param name="items">Questions to store when there is no file yet.</param>
    /// <returns>Completion of the write.</returns>
    private async Task WriteAsync(Task previous, ProfileFile<SavedQuestion[]> file, Func<SavedQuestion[], SavedQuestion[]> change, SavedQuestion[] items)
    {
        await previous.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        Items = await file.ChangeAsync(change, items).ConfigureAwait(false);
    }

    /// <summary>Applies a change at once and writes it in the background.</summary>
    /// <param name="change">Creates the new questions from the present ones, and can run twice.</param>
    /// <returns>Completion of the write.</returns>
    private Task StoreAsync(Func<SavedQuestion[], SavedQuestion[]> change)
    {
        Items = change(Items);
        return _saving = _file is { } file ? WriteAsync(_saving, file, change, Items) : Task.CompletedTask;
    }
}
