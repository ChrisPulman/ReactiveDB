// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Owns the serialized random stream for a single database connection.</summary>
internal sealed class SqlConnectionRandom
{
    /// <summary>Unforgeable binding label.</summary>
    internal const string Key = "\0connection-random";

    /// <summary>Allocated only for connections that use the random stream.</summary>
    private StreamState? _stream;

    /// <summary>Name resolution settings, created on first use.</summary>
    private SqlSession? _session;

    /// <summary>Whether the catalog came from encrypted storage.</summary>
    private bool _encrypted;

    /// <summary>Whether temporary files of this connection's queries must be encrypted.</summary>
    private bool _protectTemporary;

    /// <summary>Gets or sets the database whose budget applies here too, or null.</summary>
    internal SqlConnectionRandom? MemoryOwner { get; set; }

    /// <summary>Gets or sets the budget for statements that start later, or null.</summary>
    internal MemoryBudget? MemoryBudget
    {
        get => MemoryOwner is { } owner ? owner.MemoryBudget : Volatile.Read(ref field);
        set => Volatile.Write(ref field, value);
    }

    /// <summary>Gets a value indicating whether the catalog came from encrypted storage, so plaintext copies need an explicit export.</summary>
    internal bool Encrypted => Volatile.Read(ref _encrypted);

    /// <summary>Gets a value indicating whether temporary files must not hold plaintext.</summary>
    internal bool ProtectTemporary => Volatile.Read(ref _protectTemporary);

    /// <summary>Gets the connection's name resolution settings, created on first use.</summary>
    internal SqlSession Session => Volatile.Read(ref _session) ?? LazyInitializer.EnsureInitialized(ref _session, CreateSession);

    /// <summary>Gets the statement limits without creating session settings.</summary>
    internal SqlStatementLimits? Limits
    {
        get
        {
            var limits = Volatile.Read(ref _session)?.Limits?.Begin();
            if (MemoryBudget is { } shared)
            {
                limits ??= SqlStatementLimits.Default;
                limits = limits with { SharedBudget = shared, QueryMemoryBytes = Math.Min(limits.QueryMemoryBytes, shared.StatementBytes) };
            }

            return limits is not null && ProtectTemporary ? limits with { ProtectSpill = true } : limits;
        }
    }

    /// <summary>Gets the extension types of the handle without creating settings.</summary>
    internal SqlExtensionTypes? Types => Volatile.Read(ref _session)?.Limits?.Types;

    /// <summary>Gets the connection's search path without creating settings.</summary>
    internal string[] SearchPath => SqlSession.PathOf(Volatile.Read(ref _session));

    /// <summary>Gets the enabled diagnostic store without initializing session state.</summary>
    internal SqlDiagnosticLog? ActiveLog => Volatile.Read(ref _session)?.Log is { Settings.Enabled: true } log ? log : null;

    /// <summary>Binds an authenticated connection scalar.</summary>
    /// <typeparam name="T">Input type.</typeparam>
    /// <param name="name">Function name.</param>
    /// <param name="args">Operands.</param>
    /// <param name="columns">Statement bindings.</param>
    /// <returns>A scalar or null.</returns>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args, Dictionary<string, Func<T, object?>> columns) =>
        !columns.TryGetValue(Key, out var owner) || owner.Target is not SqlConnectionRandom state ? null : (name, args.Count) switch
        {
            ("CURRENT_SETTING", 1) => row => SqlInformation.CurrentSetting(state.Session, args[0](row)),
            ("GETVARIABLE", 1) => row => state.Session.Variable(args[0](row)),
            ("RANDOM", 0) => _ => state.Next(),
            ("SETSEED", 1) => row => state.Seed(args[0](row)),
            _ => null,
        };

    /// <summary>Records that the catalog came from encrypted storage.</summary>
    internal void MarkEncrypted()
    {
        Volatile.Write(ref _encrypted, true);
        MarkProtected();
    }

    /// <summary>Records that queries can read encrypted storage, for example through an attachment.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void MarkProtected() => Volatile.Write(ref _protectTemporary, true);

    /// <summary>Returns the connection owner to a bound scalar.</summary>
    /// <typeparam name="T">Input type.</typeparam>
    /// <param name="row">Ignored row.</param>
    /// <returns>This owner.</returns>
    internal object Read<T>(T row)
    {
        _ = row;
        return this;
    }

    /// <summary>Draws the next value.</summary>
    /// <returns>A real in the half-open unit interval.</returns>
    internal double Next()
    {
        var stream = LazyInitializer.EnsureInitialized(ref _stream, static () => new StreamState());
        lock (stream.Gate)
        {
            return stream.Next();
        }
    }

    /// <summary>Resets the stream from a finite seed in the closed unit interval.</summary>
    /// <param name="value">Seed, or null to leave the stream unchanged.</param>
    /// <returns>SQL null.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Seed is outside the supported range.</exception>
    internal object? Seed(object? value)
    {
        if (value is null)
        {
            return null;
        }

        var seed = SqlTrigonometry.Number(value);
        if (!double.IsFinite(seed) || seed < -1D || seed > 1D)
        {
            throw new ArgumentOutOfRangeException(nameof(value));
        }

        var stream = LazyInitializer.EnsureInitialized(ref _stream, static () => new StreamState());
        lock (stream.Gate)
        {
            stream.Reset(BitConverter.DoubleToInt64Bits(seed == 0D ? 0D : seed));
        }

        return null;
    }

    /// <summary>Creates session state for this connection.</summary>
    /// <returns>The new settings.</returns>
    private SqlSession CreateSession() => new(this);

    /// <summary>Serializes seed changes and draws on one connection.</summary>
    private sealed class StreamState
    {
        /// <summary>Current generator.</summary>
        private SqlSampleRandom _random = new(null);

        /// <summary>Gets the stream lock.</summary>
        internal Lock Gate { get; } = new();

        /// <summary>Draws under the stream lock.</summary>
        /// <returns>The next sample.</returns>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        internal double Next() => _random.NextDouble();

        /// <summary>Resets under the stream lock.</summary>
        /// <param name="seed">Seed bits.</param>
        internal void Reset(long seed) => _random = new(seed);
    }
}
