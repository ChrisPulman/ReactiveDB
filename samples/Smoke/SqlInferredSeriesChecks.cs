// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB;

namespace Smoke;

/// <summary>Exercises inferred temporal series and multiline string literals in the published application.</summary>
internal static class SqlInferredSeriesChecks
{
    /// <summary>First source row identifier.</summary>
    private const int FirstInput = 1;

    /// <summary>Second source row identifier.</summary>
    private const int SecondInput = 2;

    /// <summary>First series ordinal.</summary>
    private const long FirstOrdinal = 1L;

    /// <summary>Second series ordinal.</summary>
    private const long SecondOrdinal = 2L;

    /// <summary>Third series ordinal.</summary>
    private const long ThirdOrdinal = 3L;

    /// <summary>Checks a lateral series whose bounds and step come from a VALUES relation.</summary>
    /// <param name="snapshot">Catalog used for the queries.</param>
    /// <returns>The verification task.</returns>
    /// <exception cref="InvalidOperationException">A query returned an unexpected result.</exception>
    internal static async Task VerifyAsync(DatabaseSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        const string seriesSql = "SELECT t.n, g.i, g.p FROM (VALUES "
            + "(1, DATE '2024-01-01', DATE '2024-01-03', INTERVAL '1 day'), "
            + "(2, DATE '2024-02-03', DATE '2024-02-01', INTERVAL '-2 days')) t(n,a,b,s) "
            + "CROSS JOIN LATERAL generate_series(t.a,t.b,t.s) WITH ORDINALITY g(i,p) ORDER BY t.n,g.p";
        var rows = await snapshot.QuerySql(seriesSql, CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
        (int Input, long Ordinal, string Date)[] expected =
        [
            (FirstInput, FirstOrdinal, "2024-01-01"),
            (FirstInput, SecondOrdinal, "2024-01-02"),
            (FirstInput, ThirdOrdinal, "2024-01-03"),
            (SecondInput, FirstOrdinal, "2024-02-03"),
            (SecondInput, SecondOrdinal, "2024-02-01"),
        ];
        if (rows.Length != expected.Length)
        {
            throw new InvalidOperationException("The inferred temporal series returned an unexpected row count.");
        }

        for (var index = 0; index < expected.Length; index++)
        {
            var item = expected[index];
            if (!Equals(rows[index]["n"], item.Input) || !Equals(rows[index]["p"], item.Ordinal)
                || !Equals(rows[index]["i"], DateTime.Parse(item.Date, CultureInfo.InvariantCulture)))
            {
                throw new InvalidOperationException("The inferred temporal series returned an unexpected row.");
            }
        }

        const string copies = "SELECT r.v, r.p FROM (VALUES ('x',2)) t(k,n), repeat(t.k,t.n) WITH ORDINALITY r(v,p) ORDER BY r.p";
        var repeated = await snapshot.QuerySql(copies, CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
        if (repeated.Length != SecondInput || repeated[1]["v"] is not "x" || !Equals(repeated[1]["p"], SecondOrdinal))
        {
            throw new InvalidOperationException("The lateral repeat source returned unexpected values or ordinals.");
        }

        const string literalSql = "SELECT 'hello'\n ' world' AS value";
        var literal = await snapshot.QuerySql(literalSql, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        if (literal["value"] is not "hello world")
        {
            throw new InvalidOperationException("Multiline adjacent SQL literals returned an unexpected value.");
        }
    }
}
