// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Native;

namespace ReactiveDB.UI.State.Code;

/// <summary>Functions of a source, found by name without regard to case.</summary>
internal sealed class CodeFunctions
{
    /// <summary>Functions by name.</summary>
    private readonly Dictionary<string, CodeFunction> _byName = NativeWords.Map<CodeFunction>();

    /// <summary>Initializes a new instance of the <see cref="CodeFunctions"/> class.</summary>
    /// <param name="functions">Functions. Forms with the same name are joined, and the first description is kept.</param>
    internal CodeFunctions(IEnumerable<CodeFunction> functions)
    {
        foreach (var function in functions)
        {
            _byName[function.Name] = _byName.TryGetValue(function.Name, out var known) ? Join(known, function) : function;
        }

        CodeFunction[] items = [.. _byName.Values];
        ExplainSpellings(items);
        Array.Sort(items, static (left, right) => StringComparer.OrdinalIgnoreCase.Compare(left.Name, right.Name));
        Items = items;
    }

    /// <summary>Gets the functions in alphabetical order.</summary>
    internal IReadOnlyList<CodeFunction> Items { get; }

    /// <summary>Finds a function.</summary>
    /// <param name="name">Name.</param>
    /// <returns>The function, or null.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal CodeFunction? Find(string name) => _byName.GetValueOrDefault(name);

    /// <summary>Joins two entries for one function.</summary>
    /// <param name="first">First entry.</param>
    /// <param name="second">Second entry.</param>
    /// <returns>An entry with every form.</returns>
    private static CodeFunction Join(CodeFunction first, CodeFunction second)
    {
        var signatures = new List<string>(first.Signatures);
        foreach (var signature in second.Signatures)
        {
            if (!signatures.Exists(known => Arguments(known) == Arguments(signature)))
            {
                signatures.Add(signature);
            }
        }

        return first with
        {
            Signatures = signatures,
            Description = first.Description.Length == 0 ? second.Description : first.Description,
            Example = first.Example.Length == 0 ? second.Example : first.Example,
        };

        // Lists that name the same number of arguments describe the same form with other words.
        static int Arguments(string signature) => signature.AsSpan().Count(',') + (signature.Contains("()", StringComparison.Ordinal) ? 0 : 1);
    }

    /// <summary>Removes the difference between names such as date_diff and datediff, or list_sort and array_sort.</summary>
    /// <param name="name">Name.</param>
    /// <returns>The name without underscores, in which a list is not called an array.</returns>
    private static string Plain(string name)
    {
        const string array = "array_";
        var common = name.StartsWith(array, StringComparison.OrdinalIgnoreCase) ? $"list_{name.AsSpan(array.Length)}" : name;
        return common.Replace("_", string.Empty, StringComparison.Ordinal);
    }

    /// <summary>Explains functions that have the same meaning as an explained one and a different spelling.</summary>
    /// <param name="items">Functions, which are replaced in place.</param>
    private void ExplainSpellings(CodeFunction[] items)
    {
        var explained = NativeWords.Map<CodeFunction>();
        foreach (var item in items)
        {
            if (item.Description.Length != 0)
            {
                _ = explained.TryAdd(Plain(item.Name), item);
            }
        }

        for (var index = 0; index < items.Length; index++)
        {
            var item = items[index];
            if (item.Description.Length != 0 || !explained.TryGetValue(Plain(item.Name), out var same))
            {
                continue;
            }

            items[index] = item with { Category = same.Category, Description = same.Description, Example = same.Example.Replace(same.Name, item.Name, StringComparison.OrdinalIgnoreCase) };
            _byName[item.Name] = items[index];
        }
    }
}
