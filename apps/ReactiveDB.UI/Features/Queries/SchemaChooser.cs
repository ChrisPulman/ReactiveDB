// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Code;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Features.Queries;

/// <summary>Selects the schema in which an editor searches names. It follows scripts that select another one. An answer about an earlier choice never replaces a later one.</summary>
internal sealed class SchemaChooser
{
    /// <summary>Editor whose names are searched.</summary>
    private readonly QueryView _view;

    /// <summary>Input, which is hidden until the source has a choice.</summary>
    private readonly ComboBox _input = new() { IsVisible = false, VerticalAlignment = VerticalAlignment.Stretch, PlaceholderText = "Default schema" };

    /// <summary>Texts of the offered schemas. They stay as they are while the list is open.</summary>
    private readonly EntryList<string> _names;

    /// <summary>Offered schemas.</summary>
    private IReadOnlyList<CatalogItem> _schemas = [];

    /// <summary>Text of the schema that the input shows, or null.</summary>
    private string? _shown;

    /// <summary>Number of choices of the user.</summary>
    private int _choices;

    /// <summary>Number of these choices that the source has not answered yet.</summary>
    private int _unanswered;

    /// <summary>Initializes a new instance of the <see cref="SchemaChooser"/> class.</summary>
    /// <param name="view">Editor.</param>
    private SchemaChooser(QueryView view)
    {
        _view = view;
        _names = EntryList<string>.Create(_input, static name => name, () => UseAsync().Watch(), OnFilled);
    }

    /// <summary>Adds the input to an editor whose source keeps a schema for each connection. An editor of another server only learns the schema of the account.</summary>
    /// <param name="view">Editor.</param>
    /// <returns>The input, or null.</returns>
    internal static SchemaChooser? Add(QueryView view)
    {
        if (view.Session is FileSession)
        {
            return null;
        }

        var chooser = new SchemaChooser(view);
        if (!EditorScope.IsSupported(view.Editor.Syntax.Language))
        {
            chooser.LearnAsync().Watch();
            return null;
        }

        AutomationProperties.SetName(chooser._input, "Schema");
        ToolTip.SetTip(chooser._input, "Names without a schema are searched here by this editor");
        view.Bar.AddChoice(chooser._input);
        chooser.LoadAsync().Watch();
        return chooser;
    }

    /// <summary>Lists the schemas.</summary>
    /// <returns>Completion of the list.</returns>
    internal async Task LoadAsync()
    {
        var choice = _choices;
        var schemas = (await SourceNames.Of(_view.Session).ReadAsync()).Schemas;
        if (schemas.SequenceEqual(_schemas))
        {
            return;
        }

        _schemas = schemas;
        Fill();
        var selected = await CurrentAsync(false);
        if (selected is null)
        {
            // Another schema can be selected while the server answers.
            var usual = await DefaultAsync();
            selected = _view.Schema ?? usual;
        }

        ShowUnlessChosen(selected, choice);
    }

    /// <summary>Follows a script that can have selected another schema or created one.</summary>
    /// <param name="run">Finished script.</param>
    /// <returns>Completion of the change.</returns>
    internal async Task FollowAsync(QueryRun run)
    {
        var syntax = _view.Editor.Syntax;
        if (!await Task.Run(() => EditorScope.Changes(syntax, run.Sql)))
        {
            return;
        }

        await LoadAsync();
        var choice = _choices;
        ShowUnlessChosen(await CurrentAsync(true), choice);
    }

    /// <summary>Describes a schema.</summary>
    /// <param name="schema">Schema.</param>
    /// <returns>Its name, after the name of an attached database.</returns>
    private static string Describe(CatalogItem schema) => schema.Database is { } database ? $"{database}.{schema.Name}" : schema.Name;

    /// <summary>Reads the selected schema.</summary>
    /// <param name="connects">Whether the server can be asked. A new editor waits with its connection until it runs something.</param>
    /// <returns>Its name, or null when it is not known.</returns>
    private async Task<string?> CurrentAsync(bool connects)
    {
        if (_view.Channel is NativeChannel { Scope: { } scope })
        {
            return scope.Catalog is null ? scope.Schema : $"{scope.Catalog}.{scope.Schema}";
        }

        if (!connects || EditorScope.Current(_view.Editor.Syntax.Language) is not { } sql)
        {
            return _view.Schema;
        }

        var answer = await _view.AskAsync(sql, true);
        return answer.Problem is null ? answer.Value as string : _view.Schema;
    }

    /// <summary>Keeps the schema that belongs to the account, which no statement of an editor changes.</summary>
    /// <returns>Completion of the change.</returns>
    private async Task LearnAsync() => _view.Schema = await DefaultAsync();

    /// <summary>Reads the schema in which a new connection searches names.</summary>
    /// <returns>Its name, or null when it is not known.</returns>
    private async Task<string?> DefaultAsync()
    {
        var session = _view.Session;
        var sql = EditorScope.Current(_view.Editor.Syntax.Language);
        return sql is null ? null : await Task.Run(ReadAsync);

        // The own connection of the editor opens with its first script.
        async Task<string?> ReadAsync()
        {
            var channel = session.OpenChannel();
            await using var owned = channel.ConfigureAwait(false);
            var answer = await QueryAnswer.ReadAsync(channel, sql, CancellationToken.None).ConfigureAwait(false);
            return answer.Value as string;
        }
    }

    /// <summary>Finds an offered schema.</summary>
    /// <param name="name">Its text, or null.</param>
    /// <returns>The schema, or null.</returns>
    private CatalogItem? Find(string? name)
    {
        foreach (var schema in _schemas)
        {
            if (Describe(schema) == name)
            {
                return schema;
            }
        }

        return null;
    }

    /// <summary>Lists the offered schemas, as soon as the list is closed.</summary>
    private void Fill()
    {
        var names = new List<string>(_schemas.Count);
        foreach (var schema in _schemas)
        {
            names.Add(Describe(schema));
        }

        _names.Fill(names);
    }

    /// <summary>Shows the present schema in the list, which has just been filled.</summary>
    private void OnFilled()
    {
        _input.IsVisible = _names.Entries.Count > 1;
        _names.Select(_names.IndexOf(_shown));
    }

    /// <summary>Shows a schema that is selected already, unless the source still selects the one that the user has chosen. Its answer follows.</summary>
    /// <param name="name">Its name, or null.</param>
    /// <param name="choice">Choice to which it belongs.</param>
    private void ShowUnlessChosen(string? name, int choice)
    {
        if (_unanswered == 0)
        {
            Show(name, choice);
        }
    }

    /// <summary>Shows a schema that is selected already, unless the user has chosen another one since then.</summary>
    /// <param name="name">Its name, or null.</param>
    /// <param name="choice">Choice to which it belongs.</param>
    private void Show(string? name, int choice)
    {
        if (choice != _choices)
        {
            return;
        }

        _shown = name;
        _view.Schema = Find(name)?.Name ?? name;
        Fill();
    }

    /// <summary>Selects the schema of the input.</summary>
    /// <returns>Completion of the change.</returns>
    private async Task UseAsync()
    {
        if (Find(_names.Chosen) is not { } schema)
        {
            return;
        }

        _choices++;
        _unanswered++;
        var choice = _choices;
        _shown = _names.Chosen;
        try
        {
            var answer = await _view.AskAsync(EditorScope.Use(_view.Session, _view.Editor.Syntax.Language, schema), true);
            if (answer.Problem is { } problem)
            {
                _view.Report(problem);
            }
        }
        finally
        {
            _unanswered--;
        }

        if (choice == _choices)
        {
            Show(await CurrentAsync(true), choice);
        }
    }
}
