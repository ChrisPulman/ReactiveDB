// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State.Code.Functions;

/// <summary>Reads the embedded descriptions of functions.</summary>
internal static class FunctionList
{
    /// <summary>Symbol before the name of a category.</summary>
    private const char Heading = '#';

    /// <summary>Symbol between the parts of a line.</summary>
    private const char Separator = '|';

    /// <summary>Symbols that end the name of a function.</summary>
    private static readonly System.Buffers.SearchValues<char> NameEnds = System.Buffers.SearchValues.Create("( ");

    /// <summary>Returns the described functions of a language.</summary>
    /// <param name="language">Language.</param>
    /// <returns>The functions.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static List<CodeFunction> For(CodeLanguage language) => Read(language switch
    {
        CodeLanguage.Native => $"{NativeFunctions.Text}\n{SearchFunctions.Text}\n{SpatialFunctions.Text}\n{FileFunctions.Text}",
        CodeLanguage.Sqlite => ServerFunctions.Sqlite,
        CodeLanguage.PostgreSql => ServerFunctions.PostgreSql,
        CodeLanguage.MySql => ServerFunctions.MySql,
        CodeLanguage.SqlServer => ServerFunctions.SqlServer,
        _ => string.Empty,
    });

    /// <summary>Reads a list.</summary>
    /// <param name="text">Lines with a signature, a description and an example, below lines with categories.</param>
    /// <returns>The functions.</returns>
    private static List<CodeFunction> Read(string text)
    {
        var functions = new List<CodeFunction>();
        var category = string.Empty;
        foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (line[0] == Heading)
            {
                category = line[1..];
                continue;
            }

            var parts = line.Split(Separator, 1 + 1 + 1);
            var name = parts[0][..parts[0].AsSpan().IndexOfAny(NameEnds)];
            functions.Add(new(name, category, [parts[0]], parts.Length > 1 ? parts[1] : string.Empty, parts.Length > 1 + 1 ? parts[^1] : string.Empty));
        }

        return functions;
    }
}
