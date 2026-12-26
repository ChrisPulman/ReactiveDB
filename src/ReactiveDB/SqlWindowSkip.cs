// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace ReactiveDB;

/// <summary>Binds a value function to a shared non-null index for each execution.</summary>
/// <typeparam name="T">Source row.</typeparam>
internal sealed class SqlWindowSkip<T>
{
    /// <summary>Output label.</summary>
    private readonly string _name;

    /// <summary>Expression text and promoted type used to share the same index across calls.</summary>
    private readonly string _argument;

    /// <summary>Value selector.</summary>
    private readonly Func<T, object?> _read;

    /// <summary>Offset fallback.</summary>
    private readonly Func<T, object?>? _fallback;

    /// <summary>Signed lag or lead distance.</summary>
    private readonly Func<T, object?>? _offset;

    /// <summary>Direction of the row-dependent offset.</summary>
    private readonly int _direction;

    /// <summary>One-based frame ordinal, or zero for the last non-null value.</summary>
    private readonly int _ordinal;

    /// <summary>Current-row ordinal selector for NTH_VALUE.</summary>
    private readonly Func<T, int>? _ordinalReader;

    /// <summary>Initializes a new instance of the <see cref="SqlWindowSkip{T}"/> class.</summary>
    /// <param name="name">Output label.</param>
    /// <param name="kind">Normalized function.</param>
    /// <param name="arguments">Arguments before the modifier.</param>
    /// <param name="columns">Input bindings.</param>
    /// <param name="outer">Enclosing lexical scope.</param>
    /// <exception cref="FormatException">Wrong arity.</exception>
    internal SqlWindowSkip(string name, string kind, string arguments, Dictionary<string, Func<T, object?>> columns, SqlCorrelation? outer)
    {
        const int ordinalArguments = 2;
        const int maxArguments = 3;
        var args = SqlGrammar.Split(arguments);
        _name = name;
        _argument = args[0];
        _read = new SqlExpression<T>(_argument, columns) { Outer = outer }.Bind();
        if (kind is "LAG" or "LEAD" && args.Length <= maxArguments)
        {
            _offset = args.Length == 1 ? new SqlLiteralReader<T>(1).Read : new SqlExpression<T>(args[1], columns) { Outer = outer }.Bind();
            _direction = kind == "LAG" ? -1 : 1;
            _fallback = args.Length == maxArguments ? new SqlExpression<T>(args[^1], columns) { Outer = outer }.Bind() : null;
            var original = _read;
            Declaration = SqlNavigationDefault<T>.Bind(ref _read, ref _fallback);
            _argument = Key(_argument, ReferenceEquals(original, _read), Declaration);
            return;
        }

        Declaration = SqlCastReader<T>.TypeOf(_read.Target);
        if (kind == "NTH_VALUE" && args.Length == ordinalArguments)
        {
            _ordinalReader = SqlWindowOrdinal.Bind(args[1], columns, outer);
            return;
        }

        _ordinal = (kind, args.Length) switch
        {
            ("FIRST_VALUE", 1) => 1,
            ("LAST_VALUE", 1) => 0,
            _ => throw new FormatException("Invalid arguments for IGNORE NULLS."),
        };
    }

    /// <summary>Gets the result declaration shared by the value and its default.</summary>
    internal string? Declaration { get; }

    /// <summary>Builds an evaluator using enumeration-local buffers.</summary>
    /// <param name="cache">Non-null values indexed by argument.</param>
    /// <param name="rows">Source rows.</param>
    /// <param name="indices">Sorted indices.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>Evaluator with constant time lookups.</returns>
    internal SqlWindowCall<T> Prepare(Dictionary<string, SqlNonNulls<T>> cache, List<T> rows, int[] indices, CancellationToken token)
    {
        ref var entry = ref CollectionsMarshal.GetValueRefOrAddDefault(cache, _argument, out _);
        var values = entry ??= new(rows, indices, _read, token);
        return _offset is not null
            ? new(_name, frame =>
            {
                var distance = SqlWindowOffset.Read(_offset(frame.At(frame.Position)));
                return distance == 0 ? _read(frame.At(frame.Position)) : values.Offset(frame, _direction * distance, _fallback);
            })
            : new(_name, frame => values.Value(frame, _ordinalReader is null ? _ordinal : _ordinalReader(frame.At(frame.Position))));
    }

    /// <summary>Separates promoted values from calls that read the same expression unchanged.</summary>
    /// <param name="argument">Expression text.</param>
    /// <param name="unchanged">Whether the values keep their own type.</param>
    /// <param name="type">Shared result declaration.</param>
    /// <returns>Index cache key.</returns>
    private static string Key(string argument, bool unchanged, string? type) => unchanged ? argument : $"{argument} AS {type}";
}
