// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Text.RegularExpressions;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Binds a persisted SQL table declaration to a reflection-free index and row factory.</summary>
internal sealed class SqlLayout
{
    /// <summary>Beginning of an inline or table-level check.</summary>
    private static readonly Regex Check = new(
        @"\A\s*CHECK\s*\(",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Table-level key declaration.</summary>
    private static readonly Regex KeyClause = new(
        @"\A(?:CONSTRAINT\s+(?<identifier>\w+)\s+)?(?:PRIMARY\s+KEY|(?<unique>UNIQUE))\s*\(\s*(?<names>\w+(?:\s*,\s*\w+)*)\s*\)\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Resolved checks evaluated against converted values.</summary>
    private readonly Func<SqlRecord, bool?>[] _checks;

    /// <summary>Index components in declaration order.</summary>
    private readonly int[] _keys;

    /// <summary>Virtual fields in dependency order.</summary>
    private readonly (int Position, Func<SqlRecord, object?> Evaluate)[] _generation;

    /// <summary>Sequence shared across forks so concurrent candidates never reuse a hidden identity.</summary>
    private long _identity;

    /// <summary>Initializes a new instance of the <see cref="SqlLayout"/> class.</summary>
    /// <param name="declaration">Column definitions and constraints.</param>
    /// <exception cref="FormatException">Missing columns or invalid key declaration.</exception>
    internal SqlLayout(string declaration)
        : this(declaration, true)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="SqlLayout"/> class.</summary>
    /// <param name="declaration">Column definitions and constraints.</param>
    /// <param name="bindGenerated">Whether macros and catalog types are available.</param>
    /// <exception cref="FormatException">Repeated primary key.</exception>
    internal SqlLayout(string declaration, bool bindGenerated)
    {
        using var schema = SqlStatementLimits.EnterSchema();
        declaration = SqlQuotedNames.Lower(declaration);
        Declaration = declaration;
        var columns = new List<SqlColumn>();
        var keys = new List<string>();
        var checks = new List<string>();
        var unique = new List<string[]>();
        var references = new List<SqlReference>();
        foreach (var field in SqlGrammar.Split(declaration))
        {
            if (SqlReference.TryTable(field, references) || TableConstraint(field, checks, keys, unique))
            {
                continue;
            }

            var column = SqlColumn.TableField(field, checks, references);
            if (column.Unique)
            {
                unique.Add([column.Name]);
            }

            if (column.Primary)
            {
                DeclareKey(keys, [column.Name]);
            }

            columns.Add(column);
        }

        References = references.ToArray();
        Columns = columns.ToArray();
        _generation = bindGenerated && columns.Exists(static column => column.GeneratedExpression is not null) ? SqlGeneration.Bind(Columns) : [];
        foreach (var item in _generation)
        {
            GeneratedNames = GeneratedNames.Add(Columns[item.Position].Name);
        }

        KeyColumns = ImmutableHashSet.CreateRange(StringComparer.OrdinalIgnoreCase, keys);
        if (KeyColumns.Count != keys.Count)
        {
            throw new FormatException("Repeated primary key column.");
        }

        _keys = Bind(keys);
        EmptyIndexes = unique.ConvertAll(names => new SqlUniqueIndex(names, this)).ToArray();
        CheckExpressions = checks.ToArray();
        _checks = BindChecks(checks);
    }

    /// <summary>Gets explicit key labels by unique index position, using minus one for the primary key.</summary>
    internal Dictionary<int, string> KeyNames { get; } = [];

    /// <summary>Gets the original check expressions for schema changes.</summary>
    internal string[] CheckExpressions { get; }

    /// <summary>Gets the foreign keys to bind against a complete catalog.</summary>
    internal SqlReference[] References { get; }

    /// <summary>Gets primary key positions in physical index order.</summary>
    internal int[] Positions => _keys;

    /// <summary>Gets empty index definitions shared by new snapshots.</summary>
    internal SqlUniqueIndex[] EmptyIndexes { get; }

    /// <summary>Gets the schema persisted with a newly created table.</summary>
    internal string Declaration { get; }

    /// <summary>Gets columns in storage order.</summary>
    internal SqlColumn[] Columns { get; }

    /// <summary>Gets the number of cells persisted for each row.</summary>
    internal int StoredWidth => Columns.Length - _generation.Length;

    /// <summary>Gets the set of computed names for assignment binding.</summary>
    internal ImmutableHashSet<string> GeneratedNames { get; } = ImmutableHashSet.Create<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Gets a value indicating whether the logical row includes virtual fields.</summary>
    internal bool HasGenerated => _generation.Length != 0;

    /// <summary>Gets a value indicating whether a generated value of this table was found to depend on time zone rules.</summary>
    internal bool Zoned { get; private set; }

    /// <summary>Gets a value indicating whether the primary key includes a generated column.</summary>
    internal bool HasGeneratedKey => Array.Exists(_keys, position => Columns[position].GeneratedExpression is not null);

    /// <summary>Gets the names accepted by ON CONFLICT.</summary>
    internal ImmutableHashSet<string> KeyColumns { get; }

    /// <summary>Gets visible query accessors.</summary>
    internal OrderedDictionary<string, Func<SqlRecord, object?>> Selectors { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Gets unchecked accessors for columns that can hold a value whose codec is unavailable, or null without such columns.</summary>
    internal Dictionary<string, Func<SqlRecord, object?>>? Stored { get; private set; }

    /// <summary>Gets missing-column defaults in SQL insert order.</summary>
    internal Dictionary<string, object?> Defaults { get; } = [];

    /// <summary>Consumes one balanced CHECK and leaves following column constraints intact.</summary>
    /// <param name="text">Remaining constraint text.</param>
    /// <param name="checks">Unbound predicates.</param>
    /// <returns>Whether a check was consumed.</returns>
    internal static bool TakeCheck(ref string text, List<string> checks)
    {
        var start = Check.Match(text);
        if (!start.Success)
        {
            return false;
        }

        var close = SqlNesting.Close(text, start.Length);
        checks.Add(text[start.Length..close]);
        text = text[(close + 1)..];
        return true;
    }

    /// <summary>Restricts physical indexes to columns with scalar key semantics.</summary>
    /// <param name="positions">Resolved key ordinals.</param>
    /// <exception cref="FormatException">A key includes a list or an extension type.</exception>
    internal void ValidateIndex(int[] positions)
    {
        foreach (var position in positions)
        {
            if (Columns[position].TypeName.EndsWith(']'))
            {
                throw new FormatException("List columns cannot be indexed.");
            }

            if (Columns[position].Coded && !SqlExtensionTypes.Recovering)
            {
                throw new FormatException("Columns that use an extension type cannot be keys or index columns.");
            }
        }
    }

    /// <summary>Preserves the identity sequence and the time zone dependence when sharing unchanged rows.</summary>
    /// <param name="source">Original layout.</param>
    internal void ContinueSequence(SqlLayout source)
    {
        Volatile.Write(ref _identity, Volatile.Read(ref source._identity));
        Zoned |= source.Zoned;
    }

    /// <summary>Converts an insert or replacement into an owned row.</summary>
    /// <param name="input">Named scalar values.</param>
    /// <param name="transaction">Source for generated defaults.</param>
    /// <param name="csvRecord">Logical CSV record number, or zero outside COPY CSV.</param>
    /// <returns>A validated record.</returns>
    internal SqlRecord Create(Row input, DatabaseTransaction transaction, long csvRecord = 0)
    {
        var values = new object?[Columns.Length];
        for (var index = 0; index < values.Length; index++)
        {
            var column = Columns[index];
            if (column.GeneratedExpression is not null)
            {
                continue;
            }

            var field = input[column.Name];
            values[index] = SqlSequenceCall.Resolve(ReferenceEquals(field, SqlWriteValue.Default) ? column.DefaultValue : field, transaction);
        }

        return Build(values, null, csvRecord);
    }

    /// <summary>Converts values and assigns an explicit key or a private identity for duplicate rows.</summary>
    /// <param name="values">Owned storage in column order.</param>
    /// <param name="identity">Recovered identity of a keyless row.</param>
    /// <param name="csvRecord">Logical CSV record number, or zero outside COPY CSV.</param>
    /// <param name="recovering">Whether the values come from a checkpoint or journal, where checks already passed.</param>
    /// <returns>Indexed record.</returns>
    /// <exception cref="FormatException">CSV conversion failed.</exception>
    /// <exception cref="InvalidOperationException">Null in a required column.</exception>
    internal SqlRecord Build(object?[] values, long? identity, long csvRecord = 0, bool recovering = false)
    {
        Convert(values, csvRecord);
        return Complete(values, identity, recovering);
    }

    /// <summary>Converts the ordinary cells and leaves generated cells unchanged.</summary>
    /// <param name="values">Owned storage in column order.</param>
    /// <param name="csvRecord">Logical CSV record number, or zero outside COPY CSV.</param>
    internal void Convert(object?[] values, long csvRecord = 0)
    {
        for (var index = 0; index < Columns.Length; index++)
        {
            var column = Columns[index];
            if (column.GeneratedExpression is not null)
            {
                continue;
            }

            values[index] = csvRecord == 0 ? column.ConvertValue(values[index]) : ConvertCsv(column, values[index], csvRecord);
            ValidateNull(column, values[index]);
        }
    }

    /// <summary>Computes the generated cells and the key from converted ordinary cells.</summary>
    /// <param name="values">Owned storage in column order.</param>
    /// <param name="identity">Recovered identity of a keyless row.</param>
    /// <param name="recovering">Whether checks already passed when the row was written.</param>
    /// <returns>Indexed record.</returns>
    internal SqlRecord Complete(object?[] values, long? identity, bool recovering)
    {
        if (HasGenerated)
        {
            Generate(values, recovering);
        }

        var record = new SqlRecord(_keys.Length == 0 ? Identity(identity) : Key(values), values);
        if (_checks.Length != 0)
        {
            Validate(record, recovering);
        }

        return record;
    }

    /// <summary>Computes the primary key of a row when every IANA release gives the same result.</summary>
    /// <param name="values">Converted ordinary cells, which stay unchanged.</param>
    /// <returns>Primary key, or null when it depends on time zone rules.</returns>
    internal object? StableKey(object?[] values)
    {
        var lookups = SqlZoneRules.Lookups;
        try
        {
            var copy = (object?[])values.Clone();
            Generate(copy, true);
            return SqlZoneRules.Lookups != lookups ? null : Key(copy);
        }
        catch (Exception error) when (SqlZoneRules.Lookups != lookups && RecoveryContent.IsMalformed(error))
        {
            return null;
        }
    }

    /// <summary>Reads the declared primary key.</summary>
    /// <param name="values">Complete row.</param>
    /// <returns>Single value or composite key.</returns>
    internal object Key(object?[] values) => _keys.Length == 1 ? values[_keys[0]]! : Composite(values);

    /// <summary>Reports a conversion failure without exposing the input field.</summary>
    /// <param name="column">Destination column.</param>
    /// <param name="value">Raw scalar.</param>
    /// <param name="csvRecord">One-based logical record.</param>
    /// <returns>Converted value.</returns>
    /// <exception cref="FormatException">CSV conversion failed.</exception>
    private static object? ConvertCsv(SqlColumn column, object? value, long csvRecord)
    {
        try
        {
            return column.ConvertValue(value);
        }
        catch (Exception error) when (error is FormatException or OverflowException or InvalidCastException or ArgumentException)
        {
            throw new FormatException($"CSV record {csvRecord}, column '{SqlQuotedNames.Decode(column.Name)}' cannot be converted to its declared type.");
        }
    }

    /// <summary>Validates a primary key declaration.</summary>
    /// <param name="keys">Columns already declared.</param>
    /// <param name="names">Proposed key.</param>
    /// <exception cref="FormatException">Multiple primary key declarations.</exception>
    private static void DeclareKey(List<string> keys, ReadOnlySpan<string> names)
    {
        if (keys.Count != 0)
        {
            throw new FormatException("A table can have only one primary key.");
        }

        keys.AddRange(names);
    }

    /// <summary>Registers constraints that do not declare a column.</summary>
    /// <param name="field">One declaration.</param>
    /// <param name="checks">Predicates to resolve.</param>
    /// <param name="keys">Primary key components.</param>
    /// <param name="unique">Independent unique keys.</param>
    /// <returns>Whether a table constraint was found.</returns>
    /// <exception cref="FormatException">Extraneous text follows a check.</exception>
    private bool TableConstraint(string field, List<string> checks, List<string> keys, List<string[]> unique)
    {
        if (TakeCheck(ref field, checks))
        {
            return field.Length == 0 ? true : throw new FormatException("Unexpected text after CHECK.");
        }

        var match = KeyClause.Match(field);
        if (!match.Success)
        {
            return false;
        }

        var label = match.Groups["identifier"];
        if (label.Success)
        {
            foreach (var existing in KeyNames.Values)
            {
                if (existing.Equals(label.Value, StringComparison.OrdinalIgnoreCase))
                {
                    throw new FormatException("Repeated constraint name.");
                }
            }

            var position = match.Groups[nameof(unique)].Success ? unique.Count : -1;
            KeyNames[position] = label.Value;
        }

        var names = match.Groups["names"].Value.Split(',', StringSplitOptions.TrimEntries);
        if (match.Groups[nameof(unique)].Success)
        {
            unique.Add(names);
        }
        else
        {
            DeclareKey(keys, names);
        }

        return true;
    }

    /// <summary>Resolves predicates after all columns have been declared.</summary>
    /// <param name="checks">Constraint expressions.</param>
    /// <returns>Three-valued row predicates.</returns>
    private Func<SqlRecord, bool?>[] BindChecks(List<string> checks)
    {
        if (checks.Count == 0)
        {
            return [];
        }

        var bindings = new Dictionary<string, Func<SqlRecord, object?>>(Selectors, StringComparer.OrdinalIgnoreCase);
        return checks.ConvertAll(text => new SqlPredicate<SqlRecord>(text, bindings, SqlComparison.Values).Bind()).ToArray();
    }

    /// <summary>Allocates new identities atomically or advances the sequence during single-threaded recovery.</summary>
    /// <param name="recovered">Optional stored key.</param>
    /// <returns>The row identity.</returns>
    private long Identity(long? recovered)
    {
        if (recovered is not long stored)
        {
            return Interlocked.Increment(ref _identity);
        }

        Volatile.Write(ref _identity, Math.Max(Volatile.Read(ref _identity), stored));
        return stored;
    }

    /// <summary>Evaluates the virtual fields in dependency order and records whether they used time zone rules.</summary>
    /// <param name="values">Converted ordinary cells and destination.</param>
    /// <param name="recovering">Whether to keep a value whose codec is unavailable.</param>
    private void Generate(object?[] values, bool recovering)
    {
        using var schema = SqlStatementLimits.EnterSchema();
        var lookups = SqlZoneRules.Lookups;
        var input = new SqlRecord(this, values);
        try
        {
            foreach (var (position, evaluate) in _generation)
            {
                var column = Columns[position];
                try
                {
                    values[position] = column.ConvertValue(evaluate(input));
                }
                catch (ExtensionCodecUnavailableException error) when (recovering || !column.Required)
                {
                    values[position] = SqlUnavailableValue.From(error);
                }

                ValidateNull(column, values[position]);
            }
        }
        finally
        {
            if (SqlZoneRules.Lookups != lookups)
            {
                Zoned = true;
            }
        }
    }

    /// <summary>Copies only the components of a multi-column key.</summary>
    /// <param name="values">Converted values in declaration order.</param>
    /// <returns>Comparable key.</returns>
    private SqlCompositeKey Composite(object?[] values)
    {
        var parts = new object?[_keys.Length];
        for (var index = 0; index < parts.Length; index++)
        {
            parts[index] = values[_keys[index]];
        }

        return new(parts);
    }

    /// <summary>Resolves key components and column accessors once.</summary>
    /// <param name="keys">Key columns in declaration order.</param>
    /// <returns>Key positions.</returns>
    /// <exception cref="FormatException">Invalid column names.</exception>
    private int[] Bind(List<string> keys)
    {
        for (var index = 0; index < Columns.Length; index++)
        {
            var offset = index;
            var name = Columns[index].Name;
            if (SqlQuotedNames.TryFind(Selectors, name, out _))
            {
                throw new FormatException($"Repeated column '{SqlQuotedNames.Decode(name)}'.");
            }

            Selectors.Add(name, Columns[index].BindField(row => row.Values[offset]));

            if (Columns[index].Guarded)
            {
                Stored ??= CreateReaders();
                Stored.Add(name, row => row.Values[offset]);
            }

            Defaults.Add(name, Columns[index].DefaultValue);
        }

        var positions = Array.ConvertAll(keys.ToArray(), Selectors.IndexOf);
        if (Columns.Length == 0 || Array.IndexOf(positions, -1) >= 0)
        {
            throw new FormatException("Expected table columns and a valid primary key.");
        }

        ValidateIndex(positions);
        return positions;

        static Dictionary<string, Func<SqlRecord, object?>> CreateReaders() =>
#if NET11_0_OR_GREATER
            [with(StringComparer.OrdinalIgnoreCase)];
#else
            new(StringComparer.OrdinalIgnoreCase);
#endif
    }

    /// <summary>Enforces nullability on the final converted value.</summary>
    /// <param name="column">Destination column.</param>
    /// <param name="value">Converted value.</param>
    private void ValidateNull(SqlColumn column, object? value)
    {
        if (value is null && (column.Required || KeyColumns.Contains(column.Name)))
        {
            throw SqlDiagnostic.Constraint($"Column '{SqlQuotedNames.Decode(column.Name)}' cannot be null.");
        }
    }

    /// <summary>Evaluates the checks independently of the session time zone.</summary>
    /// <param name="record">Converted row.</param>
    /// <param name="recovering">Whether to skip a check that needs an unavailable codec, or whose result can differ with another IANA release.</param>
    /// <exception cref="InvalidOperationException">The row violates a check.</exception>
    private void Validate(SqlRecord record, bool recovering)
    {
        using var schema = SqlStatementLimits.EnterSchema();
        var lookups = SqlZoneRules.Lookups;
        foreach (var check in _checks)
        {
            if (Test(check) == false && !Skips())
            {
                throw SqlDiagnostic.Constraint("Row violates a CHECK constraint.");
            }
        }

        bool? Test(Func<SqlRecord, bool?> check)
        {
            try
            {
                return check(record);
            }
            catch (Exception error) when (recovering && (error is ExtensionCodecUnavailableException || Skips()))
            {
                return null;
            }
        }

        bool Skips() => recovering && (Zoned || SqlZoneRules.Lookups != lookups);
    }
}
