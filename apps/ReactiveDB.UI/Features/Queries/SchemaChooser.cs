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

/// <summary>Selects the schema in which an editor searches names. It follows scripts that select another one.</summary>
/// <param name="view">Editor.</param>
internal sealed class SchemaChooser(QueryView view)
{
    /// <summary>Input, which is hidden until the source has a choice.</summary>
    private readonly ComboBox _input = new() { IsVisible = false, VerticalAlignment = VerticalAlignment.Stretch, PlaceholderText = "Default schema" };

    /// <summary>Offered schemas.</summary>
    private IReadOnlyList<CatalogItem> _schemas = [];

    /// <summary>Texts of the offered schemas.</summary>
    private List<string> _names = [];

    /// <summary>Whether the input only shows what is selected already.</summary>
    private bool _isFollowing;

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
        chooser._input.SelectionChanged += (_, _) => chooser.UseAsync().Watch();
        view.Bar.AddChoice(chooser._input);
        chooser.LoadAsync().Watch();
        return chooser;
    }

    /// <summary>Lists the schemas.</summary>
    /// <returns>Completion of the list.</returns>
    internal async Task LoadAsync()
    {
        var schemas = (await SourceNames.Of(view.Session).ReadAsync()).Schemas;
        if (schemas.SequenceEqual(_schemas))
        {
            return;
        }

        _isFollowing = true;
        _schemas = schemas;
        _names = [];
        foreach (var schema in schemas)
        {
            _names.Add(Describe(schema));
        }

        _input.ItemsSource = _names;
        _input.IsVisible = _schemas.Count > 1;
        _isFollowing = false;
        var selected = await CurrentAsync(false);
        if (selected is null)
        {
            // Another schema can be selected while the server answers.
            var usual = await DefaultAsync();
            selected = view.Schema ?? usual;
        }

        Show(selected);
    }

    /// <summary>Follows a script that can have selected another schema or created one.</summary>
    /// <param name="run">Finished script.</param>
    /// <returns>Completion of the change.</returns>
    internal async Task FollowAsync(QueryRun run)
    {
        var syntax = view.Editor.Syntax;
        if (!await Task.Run(() => EditorScope.Changes(syntax, run.Sql)))
        {
            return;
        }

        await LoadAsync();
        Show(await CurrentAsync(true));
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
        if (view.Channel is NativeChannel { Scope: { } scope })
        {
            return scope.Catalog is null ? scope.Schema : $"{scope.Catalog}.{scope.Schema}";
        }

        if (!connects || EditorScope.Current(view.Editor.Syntax.Language) is not { } sql)
        {
            return view.Schema;
        }

        var answer = await view.AskAsync(sql, true);
        return answer.Problem is null ? answer.Value as string : view.Schema;
    }

    /// <summary>Keeps the schema that belongs to the account, which no statement of an editor changes.</summary>
    /// <returns>Completion of the change.</returns>
    private async Task LearnAsync() => view.Schema = await DefaultAsync();

    /// <summary>Reads the schema in which a new connection searches names.</summary>
    /// <returns>Its name, or null when it is not known.</returns>
    private async Task<string?> DefaultAsync()
    {
        var session = view.Session;
        var sql = EditorScope.Current(view.Editor.Syntax.Language);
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

    /// <summary>Shows a schema that is selected already.</summary>
    /// <param name="name">Its name, or null.</param>
    private void Show(string? name)
    {
        _isFollowing = true;
        _input.SelectedIndex = name is null ? -1 : _names.IndexOf(name);
        view.Schema = _input.SelectedIndex < 0 ? name : _schemas[_input.SelectedIndex].Name;
        _isFollowing = false;
    }

    /// <summary>Selects the schema of the input.</summary>
    /// <returns>Completion of the change.</returns>
    private async Task UseAsync()
    {
        if (_isFollowing || _input.SelectedIndex < 0)
        {
            return;
        }

        var schema = _schemas[_input.SelectedIndex];
        var answer = await view.AskAsync(EditorScope.Use(view.Session, view.Editor.Syntax.Language, schema), true);
        if (answer.Problem is { } problem)
        {
            view.Report(problem);
        }

        Show(await CurrentAsync(true));
    }
}
