// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB;

/// <summary>An immutable SQL statement template, validated independently of its execution plan.</summary>
[System.Diagnostics.DebuggerDisplay("{_sql}")]
public sealed class SqlParameterTemplate
{
    /// <summary>Original source for diagnostics.</summary>
    private readonly string _source;

    /// <summary>Canonical SQL.</summary>
    private readonly string _sql;

    /// <summary>Source parameter names in occurrence order.</summary>
    private readonly string[] _names;

    /// <summary>Whether the template uses names.</summary>
    private readonly bool _named;

    /// <summary>Initializes a new instance of the <see cref="SqlParameterTemplate"/> class.</summary>
    /// <param name="sql">Statement template.</param>
    internal SqlParameterTemplate(string sql)
    {
        var original = sql;
        try
        {
            sql = SqlComments.Prepare(sql, CancellationToken.None);
            ArgumentException.ThrowIfNullOrWhiteSpace(sql);
            var lexer = new SqlParameterLexer(sql);
            _source = original;
            _sql = lexer.Read();
            _names = lexer.GetNames();
            _named = lexer.Named;
        }
        catch (Exception error)
        {
            SqlDiagnostic.Attach(error, original);
            throw;
        }
    }

    /// <summary>Gets a value indicating whether named arguments are required.</summary>
    internal bool Named => _named;

    /// <summary>Gets the number of distinct input parameters.</summary>
    internal int ParameterCount => _names.Length;

    /// <summary>Binds exactly the positional values, retaining their CLR types.</summary>
    /// <param name="values">Values in one based index order.</param>
    /// <returns>An immutable execution binding.</returns>
    /// <exception cref="ArgumentException">Incorrect binding style or count.</exception>
    public BoundSqlParameters Bind(params object?[] values)
    {
        ArgumentNullException.ThrowIfNull(values);
        Validate(false, values.Length, nameof(values));
        var ordered = new object?[_names.Length];
        for (var i = 0; i < ordered.Length; i++)
        {
            ordered[i] = values[int.Parse(_names[i], CultureInfo.InvariantCulture) - 1];
        }

        return Create(ordered);
    }

    /// <summary>Binds exactly the case sensitive names, without dollar prefixes.</summary>
    /// <param name="values">Complete named bindings.</param>
    /// <returns>An immutable execution binding.</returns>
    /// <exception cref="ArgumentException">Incorrect binding style, count or missing name.</exception>
    public BoundSqlParameters BindNamed(IReadOnlyDictionary<string, object?> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        Validate(true, values.Count, nameof(values));
        var exact = new Dictionary<string, object?>(values, StringComparer.Ordinal);
        var ordered = new object?[_names.Length];
        for (var i = 0; i < ordered.Length; i++)
        {
            if (!exact.TryGetValue(_names[i], out ordered[i]))
            {
                throw new ArgumentException("Missing named parameter.", nameof(values));
            }
        }

        return Create(ordered);
    }

    /// <summary>Binds session-owned arguments after conversion to the declared SQL storage types.</summary>
    /// <param name="values">Evaluated positional arguments.</param>
    /// <param name="types">One validated converter per positional argument, or none for ordinary scalar binding.</param>
    /// <returns>Execution-owned values in lexer order.</returns>
    internal BoundSqlParameters BindPrepared(object?[] values, SqlPreparedType[] types)
    {
        if (types.Length == 0)
        {
            return Bind(values);
        }

        var ordered = new object?[_names.Length];
        for (var index = 0; index < ordered.Length; index++)
        {
            var position = int.Parse(_names[index], CultureInfo.InvariantCulture) - 1;
            ordered[index] = values[position] is { } value ? types[position].Convert(value) : null;
        }

        return new(_source, _sql, ordered);
    }

    /// <summary>Checks binding count and style.</summary>
    /// <param name="named">Requested style.</param>
    /// <param name="count">Supplied value count.</param>
    /// <param name="parameterName">Public argument that supplied the bindings.</param>
    /// <exception cref="ArgumentException">Incorrect binding shape.</exception>
    private void Validate(bool named, int count, string parameterName)
    {
        if (_named != named || count != _names.Length)
        {
            throw new ArgumentException("Binding style or value count does not match the template.", parameterName);
        }
    }

    /// <summary>Validates immutable SQL scalar values.</summary>
    /// <param name="values">Owned scalar array.</param>
    /// <returns>Bound execution.</returns>
    /// <exception cref="ArgumentException">A value is mutable or unsupported.</exception>
    private BoundSqlParameters Create(object?[] values)
    {
        foreach (var value in values)
        {
            if (value is not null && (value is byte[] || !SqlInferredType.IsScalar(value)))
            {
                throw new ArgumentException("Only immutable SQL scalar values can be bound.", nameof(values));
            }
        }

        return new(_source, _sql, values);
    }
}
