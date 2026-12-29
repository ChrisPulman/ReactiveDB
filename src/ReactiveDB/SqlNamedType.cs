// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>A persistent identity and its bound conversion.</summary>
/// <param name="Name">Catalog key.</param>
/// <param name="Id">Persistent identity.</param>
/// <param name="Definition">Declaration after AS.</param>
/// <param name="Labels">Ordered enum labels.</param>
/// <param name="Dependencies">Direct type references.</param>
internal sealed record SqlNamedType(string Name, Guid Id, string Definition, string[] Labels, string[] Dependencies)
{
    /// <summary>Catalog available to the current binder.</summary>
    private static readonly AsyncLocal<Binding?> Current = new();

    /// <summary>Matches a complete enumeration.</summary>
    private static readonly Regex Enumeration = new(
        @"\AENUM\s*\((?<items>[\s\S]*)\)\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Validates one label.</summary>
    private static readonly Regex Literal = new(@"\A" + SqlStringLiteral.Pattern + @"\z", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Type position in a declaration, where a named type ends the field or has list dimensions.</summary>
    private static readonly Regex Mention = new(
        @"\b(?<type>\w+(?:\.\w+)?)\s*(?:[\[,)]|\z)",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Gets a value indicating whether parsing must defer catalog-dependent expressions.</summary>
    internal static bool Active => Current.Value is not null;

    /// <summary>Gets the physical declaration used for transfer.</summary>
    internal required string Underlying { get; init; }

    /// <summary>Gets the bound conversion.</summary>
    internal required Func<object, object?> Convert { get; init; }

    /// <summary>Gets whether values depend on an application codec at any depth.</summary>
    internal bool Coded { get; init; }

    /// <summary>Gets whether a stored value can lack its codec at any depth.</summary>
    internal bool Guarded { get; init; }

    /// <summary>Captures type bindings for this operation.</summary>
    /// <param name="definitions">Catalog snapshot.</param>
    /// <returns>Restoration scope.</returns>
    internal static Scope Enter(SqlDefinitions definitions) => new(definitions, null);

    /// <summary>Resolves a catalog name and records direct dependencies during creation.</summary>
    /// <param name="name">SQL type name.</param>
    /// <returns>Matching declaration, if any.</returns>
    internal static SqlNamedType? Find(string name)
    {
        var scope = Current.Value;
        if (scope is null)
        {
            return null;
        }

        if (!scope.Definitions.Types.TryGetValue(Key(name), out var type))
        {
            return null;
        }

        scope.Dependencies?.Add(type.Name);
        return type;
    }

    /// <summary>Combines the codec requirements of all named types in a declaration.</summary>
    /// <param name="declaration">Validated type declaration.</param>
    /// <returns>Whether values depend on a codec, and whether a stored value can lack one.</returns>
    internal static (bool Coded, bool Guarded) CodecNeeds(string declaration)
    {
        if (!Active)
        {
            return default;
        }

        var coded = false;
        var guarded = false;
        for (var match = Mention.Match(declaration); match.Success; match = match.NextMatch())
        {
            if (Find(match.Groups["type"].Value) is not { } type)
            {
                continue;
            }

            coded |= type.Coded;
            guarded |= type.Guarded;
        }

        return (coded, guarded);
    }

    /// <summary>Encodes a qualified declaration for catalog lookup.</summary>
    /// <param name="name">Declared type name.</param>
    /// <returns>Catalog key.</returns>
    internal static string Key(string name)
    {
        var dot = name.IndexOf('.');
        return dot < 0 ? name : SqlSchemaNames.Key(name[..dot], name[(dot + 1)..]);
    }

    /// <summary>Resolves aliases before choosing a transfer codec.</summary>
    /// <param name="type">Declared name.</param>
    /// <returns>Physical representation.</returns>
    internal static string Physical(string type) => Find(type)?.Underlying ?? type;

    /// <summary>Resolves the aliases at every depth of a declaration.</summary>
    /// <param name="declaration">Validated type declaration.</param>
    /// <returns>Physical representation.</returns>
    internal static string Expand(string declaration) => Active
        ? Mention.Replace(declaration, static match =>
        {
            var name = match.Groups["type"];
            return string.Concat(Physical(name.Value), match.ValueSpan[name.Length..]);
        })
        : declaration;

    /// <summary>Binds a type against earlier declarations only.</summary>
    /// <param name="name">Catalog key.</param>
    /// <param name="id">Persistent identity.</param>
    /// <param name="definition">SQL declaration.</param>
    /// <param name="definitions">Visible catalog.</param>
    /// <returns>Bound definition.</returns>
    /// <exception cref="FormatException">Invalid declaration or name.</exception>
    internal static SqlNamedType Create(string name, Guid id, string definition, SqlDefinitions definitions)
    {
        using var schema = SqlStatementLimits.EnterSchema();
        var dependencies = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var scope = new Scope(definitions, dependencies);
        var (owner, leaf) = SqlSchemaNames.Split(name);
        if (Reserved(leaf))
        {
            throw new FormatException("A built-in type cannot be redefined.");
        }

        var enumeration = Enumeration.Match(definition);
        if (enumeration.Success)
        {
            var labels = SqlGrammar.Split(enumeration.Groups["items"].Value);
            var unique = new HashSet<string>(StringComparer.Ordinal);
            for (var index = 0; index < labels.Length; index++)
            {
                var token = labels[index];
                if (!Literal.IsMatch(token) || !unique.Add(labels[index] = SqlStringLiteral.Read(token)))
                {
                    throw new FormatException("Expected distinct string labels for ENUM.");
                }
            }

            var domain = SqlEnumDomain.Bind(owner, leaf, labels, id);
            return new(name, id, definition, labels, []) { Underlying = "VARCHAR", Convert = domain.Convert };
        }

        var column = new SqlColumn($"value {definition}", [], []);
        if (column.TypeName != definition)
        {
            throw new FormatException("A named type requires an unconstrained declaration.");
        }

        var underlying = Find(definition)?.Underlying ?? SqlTypeInfo.Describe(definition).Name!;
        return new(name, id, definition, [], [.. dependencies]) { Underlying = underlying, Convert = column.Conversion, Coded = column.Coded, Guarded = column.Guarded };
    }

    /// <summary>Tests built-in type names.</summary>
    /// <param name="name">Unqualified identifier.</param>
    /// <returns>Whether the name is reserved.</returns>
    private static bool Reserved(string name) =>
        SqlInformation.NativeTypeId(name).HasValue || name.Equals("ENUM", StringComparison.OrdinalIgnoreCase);

    /// <summary>Restores the caller's catalog after binding a statement or a stored declaration.</summary>
    internal readonly record struct Scope : IDisposable
    {
        /// <summary>Outer statement binding.</summary>
        private readonly Binding? _previous;

        /// <summary>Whether this scope changed the binding.</summary>
        private readonly bool _entered;

        /// <summary>Initializes a new instance of the <see cref="Scope"/> struct.</summary>
        /// <param name="definitions">Visible catalog.</param>
        /// <param name="dependencies">Optional references to collect.</param>
        internal Scope(SqlDefinitions definitions, HashSet<string>? dependencies)
        {
            _previous = Current.Value;
            if (_previous is null && definitions.Types.IsEmpty)
            {
                return;
            }

            _entered = true;
            Current.Value = definitions.Types.IsEmpty ? null : new(definitions, dependencies);
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            if (_entered)
            {
                Current.Value = _previous;
            }
        }
    }

    /// <summary>Catalog captured during binding.</summary>
    /// <param name="Definitions">Current snapshot.</param>
    /// <param name="Dependencies">Optional reference collector.</param>
    private sealed record Binding(SqlDefinitions Definitions, HashSet<string>? Dependencies);
}
