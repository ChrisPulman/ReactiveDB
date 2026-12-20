// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB;

/// <summary>Resolves grouping terms against input columns and projected expressions.</summary>
/// <param name="names">Expanded projection.</param>
/// <param name="hasColumn">Checks the input scope.</param>
internal sealed class SqlGroupAlias(string[] names, Func<string, bool> hasColumn)
{
    /// <summary>Resolves one complete grouping expression.</summary>
    /// <param name="term">Grouping term.</param>
    /// <returns>Input expression.</returns>
    internal string Resolve(string term)
    {
        if (hasColumn(term))
        {
            return term;
        }

        var digits = term.AsSpan();
        if (!digits.IsEmpty && digits[0] is '+' or '-')
        {
            digits = digits[1..];
        }

        return !digits.IsEmpty && digits.IndexOfAnyExceptInRange('0', '9') < 0 ? Ordinal(term) : Alias(term);
    }

    /// <summary>Rejects grouping by aggregate projections.</summary>
    /// <param name="name">Possibly aliased projection.</param>
    /// <returns>Unaliased expression.</returns>
    /// <exception cref="FormatException">The projection is an aggregate.</exception>
    private static string Projection(string name)
    {
        var alias = SqlGrammar.ColumnAlias.Match(name);
        var expression = alias.Success ? alias.Groups["input"].Value : name;
        return SqlGrammar.HasReduction(expression) ? throw new FormatException("GROUP BY cannot reference an aggregate.") : expression;
    }

    /// <summary>Resolves and validates a select-list position.</summary>
    /// <param name="term">Ordinal text.</param>
    /// <returns>Input expression.</returns>
    /// <exception cref="FormatException">The ordinal is invalid.</exception>
    private string Ordinal(string term)
    {
        if (!int.TryParse(term, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var ordinal) || ordinal < 1 || ordinal > names.Length)
        {
            throw new FormatException("GROUP BY ordinal is outside the select list.");
        }

        return Projection(names[ordinal - 1]);
    }

    /// <summary>Resolves an unqualified output alias.</summary>
    /// <param name="term">Grouping term.</param>
    /// <returns>Input expression or unchanged term.</returns>
    /// <exception cref="FormatException">The alias is ambiguous.</exception>
    private string Alias(string term)
    {
        string? found = null;
        foreach (var name in names)
        {
            var alias = SqlGrammar.ColumnAlias.Match(name);
            if (!alias.Success || !SqlIdentifier.Decode(alias.Groups["output"].Value).Equals(SqlIdentifier.Decode(term), StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (found is not null)
            {
                throw new FormatException("Ambiguous GROUP BY alias.");
            }

            found = alias.Groups["input"].Value;
        }

        return found is null ? term : Projection(found);
    }
}
