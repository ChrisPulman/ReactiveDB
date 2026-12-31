// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Registers a statically rooted asynchronous SQL table function.</summary>
[System.Diagnostics.DebuggerDisplay("{Name}")]
public sealed class ApplicationTableFunction
{
    /// <summary>Row count bound per batch.</summary>
    private const int BatchLimit = 1024;

    /// <summary>Initializes a new instance of the <see cref="ApplicationTableFunction"/> class.</summary>
    /// <param name="name">Simple ASCII function identifier beginning with app_.</param>
    /// <param name="argumentTypes">Exact primitive argument types in SQL call order.</param>
    /// <param name="columns">Nonempty result schema in row order.</param>
    /// <param name="reader">Trusted asynchronous batch reader.</param>
    /// <exception cref="ArgumentException">A name, type or schema is invalid.</exception>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    public ApplicationTableFunction(string name, Type[] argumentTypes, IEnumerable<ApplicationTableColumn> columns, ApplicationTableReader reader)
    {
        ArgumentNullException.ThrowIfNull(argumentTypes);
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentTypes = ValidateSignature(name, argumentTypes);
        Name = name;
        Columns = SnapshotColumns(columns);
        Reader = reader;
    }

    /// <summary>Initializes a new instance of the <see cref="ApplicationTableFunction"/> class whose columns depend on its arguments.</summary>
    /// <param name="name">Simple ASCII function identifier beginning with app_.</param>
    /// <param name="argumentTypes">Exact primitive argument types in SQL call order.</param>
    /// <param name="binder">Validates the literal arguments of a call and returns its schema, estimate and reader.</param>
    /// <exception cref="ArgumentException">A name or type is invalid.</exception>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    public ApplicationTableFunction(string name, Type[] argumentTypes, ApplicationTableBinder binder)
    {
        ArgumentNullException.ThrowIfNull(argumentTypes);
        ArgumentNullException.ThrowIfNull(binder);
        ArgumentTypes = ValidateSignature(name, argumentTypes);
        Name = name;
        Columns = [];
        Reader = static (_, _) => throw new InvalidOperationException("A dynamic application table must be bound before it is read.");
        Binder = binder;
    }

    /// <summary>Initializes a new instance of the <see cref="ApplicationTableFunction"/> class from a validated registration.</summary>
    /// <param name="source">Validated registration.</param>
    /// <param name="columns">Validated schema.</param>
    /// <param name="reader">Batch reader.</param>
    /// <param name="binder">Binder of a dynamic function, or null.</param>
    private ApplicationTableFunction(ApplicationTableFunction source, IReadOnlyList<ApplicationTableColumn> columns, ApplicationTableReader reader, ApplicationTableBinder? binder)
    {
        Name = source.Name;
        ArgumentTypes = source.ArgumentTypes;
        Columns = columns;
        Reader = reader;
        Binder = binder;
        Owner = source.Owner;
        EnablePushdown = source.EnablePushdown;
        EstimatedRows = source.EstimatedRows;
    }

    /// <summary>Gets the maximum number of rows permitted in a reader batch.</summary>
    public static int MaximumBatchSize => BatchLimit;

    /// <summary>Gets the case-insensitive SQL function name.</summary>
    public string Name { get; }

    /// <summary>Gets the immutable declared argument types.</summary>
    public IReadOnlyList<Type> ArgumentTypes { get; }

    /// <summary>Gets the immutable ordered result schema. It is empty when the schema depends on the arguments.</summary>
    public IReadOnlyList<ApplicationTableColumn> Columns { get; }

    /// <summary>Gets a value indicating whether each call determines its own schema.</summary>
    public bool HasDynamicSchema => Binder is not null;

    /// <summary>Gets or initializes whether advisory scan hints are enabled.</summary>
    public bool EnablePushdown { get; init; } = true;

    /// <summary>Gets or initializes the optional nonnegative estimated result cardinality.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The estimate is negative.</exception>
    public long? EstimatedRows
    {
        get;
        init
        {
            if (value < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(value), "Estimated rows must be nonnegative.");
            }

            field = value;
        }
    }

    /// <summary>Gets the statically rooted batch reader.</summary>
    internal ApplicationTableReader Reader { get; }

    /// <summary>Gets the binder of a dynamic function.</summary>
    private ApplicationTableBinder? Binder { get; }

    /// <summary>Gets the owning extension for error reports, or null for a function bundle.</summary>
    private string? Owner { get; init; }

    /// <summary>Copies and validates an ordered result schema.</summary>
    /// <param name="columns">Caller-owned schema.</param>
    /// <returns>An immutable schema snapshot.</returns>
    /// <exception cref="ArgumentException">The schema is empty or invalid.</exception>
    internal static System.Collections.ObjectModel.ReadOnlyCollection<ApplicationTableColumn> SnapshotColumns(IEnumerable<ApplicationTableColumn> columns)
    {
        var result = new List<ApplicationTableColumn>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var column in columns)
        {
            ArgumentNullException.ThrowIfNull(column);
            ValidateName(column.Name);
            ValidateType(column.Type);
            if (!names.Add(column.Name))
            {
                throw new ArgumentException("Application table columns require unique names.", nameof(columns));
            }

            result.Add(new(column.Name, column.Type));
        }

        if (result.Count == 0)
        {
            throw new ArgumentException("Application table functions require at least one column.", nameof(columns));
        }

        return result.AsReadOnly();
    }

    /// <summary>Determines the schema of one call.</summary>
    /// <param name="arguments">Validated literal arguments.</param>
    /// <param name="token">Binding cancellation.</param>
    /// <returns>This function, or a copy with the schema and reader of the call.</returns>
    /// <exception cref="FormatException">The binder rejected the arguments.</exception>
    /// <exception cref="ExtensionException">The binder failed.</exception>
    internal ApplicationTableFunction Bind(object?[] arguments, CancellationToken token)
    {
        if (Binder is not { } binder)
        {
            return this;
        }

        token.ThrowIfCancellationRequested();
        ApplicationTableBinding? binding;
        try
        {
            binding = binder(Array.AsReadOnly((object?[])arguments.Clone()), token);
        }
        catch (Exception error) when (error is not FormatException)
        {
            token.ThrowIfCancellationRequested();
            throw ExtensionException.Sanitize(error, Owner, ExtensionPhase.Binding);
        }

        token.ThrowIfCancellationRequested();
        return binding is null
            ? throw new ExtensionException(ExtensionErrorCode.ExecutionFailed, Owner, ExtensionPhase.Binding, $"The table function '{Name}' returned no binding.")
            : new(this, binding.Columns, binding.Reader, null) { EnablePushdown = EnablePushdown && binding.EnablePushdown, EstimatedRows = binding.EstimatedRows ?? EstimatedRows };
    }

    /// <summary>Copies the registration so that its scans count against the host policy and report the extension on failure.</summary>
    /// <param name="context">Active extension.</param>
    /// <returns>Owned registration.</returns>
    internal ApplicationTableFunction WithOwner(ExtensionActivationContext context)
    {
        ApplicationTableBinder? binder = Binder is { } bind
            ? (arguments, token) => bind(arguments, token) is { } binding
                ? new(binding.Columns, ExtensionTableGuard.Create(binding.Reader, context)) { EnablePushdown = binding.EnablePushdown, EstimatedRows = binding.EstimatedRows }
                : null!
            : null;
        return new(this, Columns, ExtensionTableGuard.Create(Reader, context), binder) { Owner = context.ExtensionName };
    }

    /// <summary>Checks a function name and copies its argument types.</summary>
    /// <param name="name">SQL function name.</param>
    /// <param name="argumentTypes">Declared types.</param>
    /// <returns>Immutable argument types.</returns>
    /// <exception cref="ArgumentException">The name or a type is invalid.</exception>
    private static System.Collections.ObjectModel.ReadOnlyCollection<Type> ValidateSignature(string name, Type[] argumentTypes)
    {
        ValidateName(name);
        const int prefixLength = 4;
        if (!name.StartsWith("app_", StringComparison.OrdinalIgnoreCase) || name.Length == prefixLength)
        {
            throw new ArgumentException("Application table function names require the app_ prefix.", nameof(name));
        }

        var arguments = (Type[])argumentTypes.Clone();
        foreach (var type in arguments)
        {
            ValidateType(type);
        }

        return Array.AsReadOnly(arguments);
    }

    /// <summary>Validates a simple portable SQL identifier.</summary>
    /// <param name="name">Identifier text.</param>
    /// <exception cref="ArgumentException">The name is invalid.</exception>
    private static void ValidateName(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (!char.IsAsciiLetter(name[0]) && name[0] != '_')
        {
            throw new ArgumentException("Identifiers must begin with an ASCII letter or underscore.", nameof(name));
        }

        foreach (var character in name)
        {
            if (!char.IsAsciiLetterOrDigit(character) && character != '_')
            {
                throw new ArgumentException("Identifiers require ASCII letters, digits or underscores.", nameof(name));
            }
        }
    }

    /// <summary>Validates an exact portable SQL primitive type.</summary>
    /// <param name="type">Declared non-null CLR type.</param>
    /// <exception cref="ArgumentException">The type is unsupported.</exception>
    private static void ValidateType(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        if (type != typeof(int) && type != typeof(long) && type != typeof(double) && type != typeof(decimal)
            && type != typeof(bool) && type != typeof(string))
        {
            throw new ArgumentException("Application tables support int, long, double, decimal, bool and string.", nameof(type));
        }
    }
}
