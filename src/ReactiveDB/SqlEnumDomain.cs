// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>An immutable, qualified SQL enumeration declaration.</summary>
[System.Diagnostics.DebuggerDisplay("{Catalog}.{Schema}.{Name}")]
public sealed class SqlEnumDomain
{
    /// <summary>Owned declaration labels.</summary>
    private readonly string[] _labels;

    /// <summary>One canonical value per label for hash keys in the same snapshot.</summary>
    private readonly Dictionary<string, SqlEnumValue> _values = [];

    /// <summary>Initializes a new instance of the <see cref="SqlEnumDomain"/> class.</summary>
    /// <param name="catalog">Catalog identity.</param>
    /// <param name="schema">Schema identity.</param>
    /// <param name="name">Type identity.</param>
    /// <param name="labels">Unique, non-null labels.</param>
    /// <exception cref="ArgumentException">Invalid identity or labels.</exception>
    public SqlEnumDomain(string catalog, string schema, string name, IEnumerable<string> labels)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(catalog);
        ArgumentException.ThrowIfNullOrWhiteSpace(schema);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(labels);
        Catalog = catalog;
        Schema = schema;
        Name = name;
        _labels = new List<string>(labels).ToArray();
        if (_labels.Length == 0)
        {
            throw new ArgumentException("An enum requires labels.", nameof(labels));
        }

        var unique = new HashSet<string>(StringComparer.Ordinal);
        foreach (var label in _labels)
        {
            ArgumentNullException.ThrowIfNull(label);
            if (!unique.Add(label))
            {
                throw new ArgumentException("Duplicate enum label.", nameof(labels));
            }
        }

        Labels = Array.AsReadOnly(_labels);
    }

    /// <summary>Gets the catalog identity.</summary>
    public string Catalog { get; }

    /// <summary>Gets the schema identity.</summary>
    public string Schema { get; }

    /// <summary>Gets the type identity.</summary>
    public string Name { get; }

    /// <summary>Gets the labels in stable declaration order.</summary>
    public IReadOnlyList<string> Labels { get; }

    /// <summary>Gets the persistent identity for catalog domains.</summary>
    internal Guid Identity { get; init; }

    /// <summary>Creates a label value or a typed null.</summary>
    /// <param name="label">Label, or null.</param>
    /// <returns>The typed value.</returns>
    /// <exception cref="ArgumentException">Unknown label.</exception>
    public SqlEnumValue CreateValue(string? label)
    {
        if (label is null)
        {
            return new(this, null, null);
        }

        var code = Array.IndexOf(_labels, label);
        if (code < 0)
        {
            throw new ArgumentException("Unknown enum label.", nameof(label));
        }

        return new(this, label, code);
    }

    /// <summary>Returns an inclusive range; typed nulls provide open bounds.</summary>
    /// <param name="lower">Lower bound.</param>
    /// <param name="upper">Upper bound.</param>
    /// <returns>Labels in declaration order, or an empty reversed range.</returns>
    public IReadOnlyList<string> Range(SqlEnumValue lower, SqlEnumValue upper)
    {
        ArgumentNullException.ThrowIfNull(lower);
        ArgumentNullException.ThrowIfNull(upper);
        Validate(lower.Domain);
        Validate(upper.Domain);
        var start = lower.Code ?? 0;
        var end = upper.Code ?? (_labels.Length - 1);
        return start > end ? Array.Empty<string>() : Array.AsReadOnly(_labels[start..(end + 1)]);
    }

    /// <summary>Creates a domain with shared keys for one catalog snapshot.</summary>
    /// <param name="schema">Owning schema.</param>
    /// <param name="name">Local name.</param>
    /// <param name="labels">Validated labels.</param>
    /// <param name="identity">Persistent identity.</param>
    /// <returns>Bound domain.</returns>
    internal static SqlEnumDomain Bind(string schema, string name, string[] labels, Guid identity)
    {
        var domain = new SqlEnumDomain(SqlInformation.Catalog, schema, name, labels) { Identity = identity };
        foreach (var label in labels)
        {
            domain._values.Add(label, new(domain, label, domain._values.Count));
        }

        return domain;
    }

    /// <summary>Converts a matching value or a label into this domain.</summary>
    /// <param name="value">Input value.</param>
    /// <returns>Bound value or null for failed conversion.</returns>
    internal object? Convert(object value) => value switch
    {
        SqlEnumValue item when item.Domain.Identity == Identity => item,
        string label => _values.GetValueOrDefault(label),
        _ => null,
    };

    /// <summary>Checks domain compatibility.</summary>
    /// <param name="other">Other domain.</param>
    /// <exception cref="ArgumentException">Mismatched domain.</exception>
    private void Validate(SqlEnumDomain other)
    {
        if (Identity != other.Identity || Catalog != other.Catalog || Schema != other.Schema || Name != other.Name || !_labels.SequenceEqual(other._labels))
        {
            throw new ArgumentException("Enum domains must match.");
        }
    }
}
