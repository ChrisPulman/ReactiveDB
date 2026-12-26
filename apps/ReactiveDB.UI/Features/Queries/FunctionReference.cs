// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Media;
using ReactiveDB.UI.State.Code;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Features.Queries;

/// <summary>Searches the functions of a source and explains the selected one.</summary>
internal static class FunctionReference
{
    /// <summary>Creates the reference.</summary>
    /// <param name="functions">Every function.</param>
    /// <param name="first">Function that is explained first, or null.</param>
    /// <returns>The view.</returns>
    internal static SearchView<CodeFunction> Create(CodeFunctions functions, CodeFunction? first)
    {
        var view = SearchView<CodeFunction>.Create(
            new("Search functions", "Name or description", "Functions", "function", "No function matches the search."),
            static function => function,
            Rate,
            static function => SearchRow.Create(function.Name, function.Category, true),
            Explain);
        view.Show(functions.Items, first?.Name ?? string.Empty);
        return view;
    }

    /// <summary>Rates how a function matches a search.</summary>
    /// <param name="function">Function.</param>
    /// <param name="text">Searched text.</param>
    /// <returns>0 for the name, 1 for its start, 2 for a part, 3 for the description and 4 for no match.</returns>
    private static int Rate(CodeFunction function, string text)
    {
        if (function.Name.Equals(text, StringComparison.OrdinalIgnoreCase))
        {
            return 0;
        }

        if (function.Name.StartsWith(text, StringComparison.OrdinalIgnoreCase))
        {
            return 1;
        }

        if (function.Name.Contains(text, StringComparison.OrdinalIgnoreCase))
        {
            return 1 + 1;
        }

        var isDescribed = function.Description.Contains(text, StringComparison.OrdinalIgnoreCase) || function.Category.Contains(text, StringComparison.OrdinalIgnoreCase);
        return isDescribed ? SearchView<CodeFunction>.NoMatch - 1 : SearchView<CodeFunction>.NoMatch;
    }

    /// <summary>Explains a function.</summary>
    /// <param name="function">Function.</param>
    /// <returns>The texts.</returns>
    private static List<Control> Explain(CodeFunction function)
    {
        var title = Build.Label(function.Name);
        title.FontWeight = FontWeight.SemiBold;
        List<Control> details = [title];
        foreach (var signature in function.Signatures)
        {
            details.Add(CodeSample.Create(signature));
        }

        details.Add(Build.Text(function.Description.Length == 0 ? "The source gives no description." : function.Description));
        if (function.Example.Length != 0)
        {
            details.AddRange([Build.Label("Example", Palette.Muted), CodeSample.Create(function.Example)]);
        }

        return details;
    }
}
