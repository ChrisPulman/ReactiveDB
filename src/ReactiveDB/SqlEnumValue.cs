// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>An immutable SQL enumeration value retaining its domain for nulls.</summary>
[System.Diagnostics.DebuggerDisplay("{Label} ({Domain.Name})")]
public sealed class SqlEnumValue
{
    /// <summary>Initializes a new instance of the <see cref="SqlEnumValue"/> class.</summary>
    /// <param name="domain">Domain.</param>
    /// <param name="label">Label.</param>
    /// <param name="code">Code.</param>
    internal SqlEnumValue(SqlEnumDomain domain, string? label, int? code)
    {
        Domain = domain;
        Label = label;
        Code = code;
    }

    /// <summary>Gets the declared domain.</summary>
    public SqlEnumDomain Domain { get; }

    /// <summary>Gets the label, or null.</summary>
    public string? Label { get; }

    /// <summary>Gets the zero-based declaration code, or null.</summary>
    public int? Code { get; }

    /// <summary>Returns the label.</summary>
    /// <returns>The label, or an empty text for a typed null.</returns>
    public override string ToString() => Label ?? string.Empty;
}
