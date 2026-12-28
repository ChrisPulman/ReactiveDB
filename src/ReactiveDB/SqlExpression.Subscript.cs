// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Distinguishes element access from inclusive slicing after an opening bracket.</summary>
internal sealed partial class SqlExpression<T>
{
    /// <summary>Binds one index or a range without evaluating input readers.</summary>
    /// <param name="source">Collection or text reader.</param>
    /// <returns>Bound access expression.</returns>
    private Func<T, object?> Subscript(Func<T, object?> source)
    {
        if (_current == "::")
        {
            Advance();
            var step = Value();
            Require("]");
            return SqlSlice.Bind(source, null, null, step);
        }

        var first = _current == ":" ? null : Value();
        if (first is not null && _current == "]")
        {
            Advance();
            var type = SqlCollectionDeclaration.ExtractDeclaration(source);
            var read = SqlDeclaredReader<T>.Bind(row => SqlMap.Index(source(row), first(row)), type);
            return type is null ? SqlStaticType.Attach(read, SqlMap.IndexedType(source, first)) : read;
        }

        Require(":");
        var last = OmittedEnd() ? null : Value();
        Func<T, object?>? stride = null;
        if (_current == ":")
        {
            Advance();
            stride = Value();
        }

        Require("]");
        return SqlSlice.Bind(source, first, last, stride);
    }

    /// <summary>Recognizes an omitted end and the dash placeholder before an explicit stride.</summary>
    /// <returns>Whether the endpoint defaults to the edge of the source.</returns>
    private bool OmittedEnd()
    {
        if (_current == "-" && text.AsSpan(_offset).TrimStart().StartsWith(":", StringComparison.Ordinal))
        {
            Advance();
            return true;
        }

        return _current == "]";
    }
}
