// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;

namespace ReactiveDB.Tests;

/// <summary>SQLite fixture with 24 sensors, ten ticks per sensor and 512-byte pages.</summary>
/// <remarks>
/// Generated with Microsoft.Data.Sqlite 11.0.1.
/// PRAGMA page_size=512;
/// CREATE TABLE events(sensor INTEGER, tick INTEGER);
/// WITH RECURSIVE seq(i) AS (VALUES(0) UNION ALL SELECT i+1 FROM seq WHERE i&lt;239)
/// INSERT INTO events SELECT i/10,i%10 FROM seq;
/// CREATE UNIQUE INDEX by_magnitude ON events(abs(sensor),abs(tick) DESC);
/// </remarks>
internal static class SqliteMagnitudeFixture
{
    /// <summary>Expression index used for magnitude lookup.</summary>
    internal const string IndexName = "by_magnitude";

    /// <summary>Decompresses a fresh immutable snapshot for each caller.</summary>
    /// <returns>SQLite file bytes.</returns>
    internal static byte[] Data()
    {
        const string image =
            "G/8ZRiGwceSxzWuIT8MbM6x/CM4uMuO2OFf1+n6Y9ZlDJSo+QpJOHoK537vt9l0RlRKpVDIhb2ic3RbDQl4MUgKkBxAheID95X/n"
            + "gTjZAxhXw2pdxcA8r57f8ggfg/NWapQPUucWk6X28089siFm+vv3LWtXli5hiPGFkOYURZOqSJ18bICAjMqQW4LeJ1EtlL3sJTrZ"
            + "vcKUJFao3qJwh+e/+6YzAb13W3UwnMBTWTfdF8o6nz5j2EMNSCMLqtr7SluDVLUD7isefBCLIH3AlNCTwCrkU6YhOiUCzYzoZ44E"
            + "mhoZmpojA2ri8y/UTRbwjcgxHtgmV1ygfsGm8QpbmW64TvDYs21v4KwYnHykwqjHz2cuX14+0AczqAAhwW8dUIrr5+ALlzn4qMat"
            + "FGAfh/N/KZgY37x3SP6VfPxf9UJlWh999mvfRvkeKD6g4cbvNrX+WW6mrrlYz+d+mcmTw6Or3/Njd/+k1CTWmqKe8rN4TSqTyMa/"
            + "9V9JG1k0nIEoF/WPerOeuhVO838KWAurlWKqlFZXkl/f2OR/zWhQSXgUyp+DiYaMAAsFDgLQk2snumryEkI8vHLHOQesmdAVpD8j"
            + "0W3Ryvgk7GvVyQVMElrMyq0QOrcohIWbwbgJciPgBpTrJWOdHcRahZNrFILgag/nKgpXYlwBuRxwGcqlkrHEDmCxwsFFCtHgQsG5"
            + "gML5GOdBzgWcg3K2ZMyyQzFT4coZCsnB6YJzGoVTMU6BnAw4CeVYMkadmBs6Lx+oLYG+Onpa0FVDR4m2Ai1VNCVr40NoXcNRU5dA"
            + "iDpcC4oaTAhGggQ0vtpafe1LvkxL9/f8jaXy/yAfWy0wASqJQkuSNT+Firojnyiv/8r22e1aihh7/2NnpCLGQbWA+/AYn+qpK0gG"
            + "Ny/cxodsmNIThs8iXnVyARU+Fm1lyCJjoP5lVyffeICvUb6SjJd21PEivM7nIbXgM8H5lMInGB9DPgJ8iPKBZNy3o4Z74TXeDYng"
            + "HcF5m8JbGG9C3gC8jvKanXE1InAlPHg5JHMJ50UKL2A8D3kO8CzKM5Jx+haOU2XoT+5K8AQ4Jyg8jvEY5FHAIygPS8ahWxQcLK/+"
            + "wM6C+8G5j8K9GPdA7gbchXKnZOy4hWG7brLbZgujmYAXRPx71AJI1wLjo1ZaUjx0eLv77t65vi21+F8McvLIJYc2akxbJH0psjdn"
            + "tZhBKvzdlEvFWnsltIReUkhnqmrPpbVLtIO1jbRVX1abGZ2x0Xkn9fqetIPWcK1StIJpGWoJaBHVQs2o5jPamOu8zWp2T1pBM7im"
            + "KZrCNAk1ATSOaqxmVKMZLYx03mI1vCfNoCFcgxQNYFJAyYFkqKQ1o5JkNCHuvMlKtCeNIHAJYFb4A4zfIb8BfkX5RTI+29HAp/AG"
            + "P4bUgx8E53sK373ZWy1QnuFG/bFwmVT2pIa5mBr/30eBAfHixomOiqwYH2/cccYeCwZi6d8wOAwKAQk6TSoRi4QCedrQLjLcvuUy"
            + "atJqENWxakjV+rKqZAxHOX0YpSKD64vKqsAoTytHlMXKIKXryyqVMYhk+iASRfrXx5VVjFGUVoQojBVCCtaXVSCjH/70fviK9K73"
            + "KisPIzctF5ETy4Fkry8rW0YvrOm9sBTpXm9WViZGRloGIj2WDklbX1aajG6oO++mVu1J50j50vYTMO+3Fpg7cc6a5N94pwU8FBlf"
            + "fx+xumN0S+uG6BrrCumyvqwuMsbjPH0cZ0VG158qqxNGx7SOiA6xDpD69WXVyxhFN33UWGcwvOJPTn4O0Oc3mGVyAY3xZ2egJMJG"
            + "gQX36dGlQ01FSUFOnrjmmC1TuqLpW5HHqpVymJ9VK+XR8XDvBDQlIsKyRe1bS2zrMxcsVmJ8ySBbeSnWZcZyc4Vtpcsq++rNWBNg"
            + "6MzQWU3zbKxzjLnmPNt8lwX2hZuxiMjDyKOW8xjrJGOyOcU21WWaffoLMSMZLnWrIQ27EMnNRWgr0A52wrpReuH9z8TA6R6Eh2SD"
            + "fDsBPQVE8uAsAd3k2mYyD3TkndTwaKvtuNI2fz7xitwL8J9u1dUCq+qFIsCghZUoHh4ZNWsgWvhDOHr/PmB4hIUEPTwjwsPr8D/t"
            + "+Oc7DArhbv6a/lazJ67LU/uzzXjepEVcibjaIl/Det24Yd603XK5bb+zGXcDDD8Vfrp5PoP1rHHOPG+74HLRfmkzLhPlYJRDreTD"
            + "WI8YR81jtuMuE/YTm3GSsO1hO5rlnVh3GbvNPba9Lvvs+zfjAMG1wXWNeT3WDcbG4Ka/oMbHLwAP0L2AH8tQLf8fp4S5eOSCfRb0"
            + "BfbiZVTwcfv2ohazSUiAewIrraRmyeJPlWSd8mSrkez9oudWkvRLIh6XDtJyklGhSQ5JgUnJkkpJap40J5I26DQTK83EruZyoIkL"
            + "iYeJz5JASUKeRCeSuNwzovEpGp9bI39xrV+Nb+b3gf24y9woia5TnhiHkZhhRv1F1F+2en6l1tfGG/Ot7Z3Le/uHzfh4iNq9qN1v"
            + "tfyAn6APn7+3IPDjtWgkDMzJQI6H2vP3a68daSqI8/HKDSfsMKUjkj5cn1UjYRGXUcGnYSFe3ORXlp9qkH7V0q969bfhkyZribbW"
            + "MbpW75x+0OlVJr3KVm9zkDwriKJWMspWZXQ13QqlW+HqbgQSZTER1xJG0kqNTqdTjnTKWZ11QdzMI7yaz/BbgdHBtJMu7aSv9hqg"
            + "yfiJZHLT7k+o/XYu4P5bE9zXIgo6sKfG/4f7YzaMaV9jGnL+1+lV/2RcdxnXfY33wSeP7Ek8ay/Gq/U2+j2jOsmoTmu0Z5BzdiEu"
            + "tSvj2roZfZthrTKsdQ13A9myndhrB8ahdTT6OIMaZFDDGuwIMmYTMdVmxvy9Fg==";
        using var source = new MemoryStream(Convert.FromBase64String(image));
        using var compressed = new BrotliStream(source, CompressionMode.Decompress);
        using var result = new MemoryStream();
        compressed.CopyTo(result);
        return result.ToArray();
    }
}
