// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;

namespace ReactiveDB.Tests;

/// <summary>SQLite fixture with 24 sensors, ten ticks per sensor and 512-byte pages.</summary>
/// <remarks>
/// Generated offline with CREATE TABLE events(sensor INTEGER,tick INTEGER,UNIQUE(sensor,tick DESC)).
/// Insert (i / 10, i % 10) in ascending order for i from 0 through 239.
/// </remarks>
internal static class SqliteConstraintFixture
{
    /// <summary>Catalog name of the implicit composite key.</summary>
    internal const string IndexName = "sqlite_autoindex_events_1";

    /// <summary>Decompresses a fresh immutable snapshot for each caller.</summary>
    /// <returns>SQLite file bytes.</returns>
    internal static byte[] Data()
    {
        const string image =
            "G/8bk+l2F4HzQPQ+J5+JItg4yjD8GuL/ltwcIi0w7XkoOpE4VSVk33J0cBIVc4YvPi8nrlQPBz1VhW4qUf1UpvLyhCEzTb2d+ftx"
            + "2dluhCSzvq/uX8nWtaUkD7jLRvwRoe3JPHTde3Asby0wmxbwzGff2cvogXOukMdepBdfZdCjrZ31ZVgHw7idk3d8QcLDP/fuvvP/"
            + "b01auIZ2Ig8sWrgFEkg44YSLOlhzu6nZz1whNHrBqcJYgVJMzO93yT/Yxv6DY+MChc1As9uSIVZbNFuYuozVBJIWVkzO/XfINjQW"
            + "9h4NbBv3ZqU6jQD459uv1flb3w1z3i7SacFicpndxETwxCGZdrFWTUpmQyVBqWRqhxyB/muZ0p6HRlCaB0YhMXEhJgCPIIW4t6X6"
            + "kp33HFJkBx2Kp4yALWjAkAk2gSZ+56+TN2JfIxOb64U5AmqxI2G8nCdm3u+AsPf6wa2e2qmNafipDKqziiJEgc8iWXWs+mZHQ0+v"
            + "Df7P+KDzC/NfvnkbofW7PBSh0Ov5vcMo+jMb7vl0Nnu/lsnwnnvfX8r/FmK3AA0s937ow3336r21+xU632MyvZZc638RRU6+n++w"
            + "YngeN3tWjc4tr85d7L8XDDRAIWSR+gZQ9V+iSsJjkHGZWMBl0SlEHBreZdZIeXQCCuLdg0s7cwNNo79joFUnFzBJGClhHlY6cgJM"
            + "ALX9QKEfoKpvoKIvIOkTiPoAcr0DGd9I8ZWQXgBTz4ChJ8CqR8CiB0DpHpC6A3TdAhpvSPKaoK6Apy6Bhy6AV52BF52AS0fg1AG4"
            + "aw/cuCOdW8K1AZZaAwutgFUtgRUtgElzYNQMmGsKzDghjWPCODKRHJoIDkxU9k0U9kyIXU+QHU84254wb3mmNz2DDQ8k0wPB8EBl"
            + "9UBh8YAoDzCJgNJ8DMhyI4DibUDh5wAChk8ANT/ohBQ335f9uRK1yRmIZ/u9+vVPZovVZlcfu6uvH8nhYe2UlJaVV1RW1bhQAfPA"
            + "AwArC0D23oGE3joQ0OsNAMwXQzxTnyiP6AHe43fJbi0Ub8Tr7HkF4pJ6QTmjEzzih2R7yHfybbbcgFhTV5QlWsA5Pks2hWwyaeNp"
            + "SSBHiqHqQKUv9cSuvBOtrQ+RaIkZaBYGEIeAMhVm15B1ACUqzK5aFUAahdUViAkIUZjZsBmQ+Nk36wPoLbe2f9DiStQmZxToVgY/"
            + "W/N6r/3K7Ok7kWrTy/l0vLQwNzMNKS5qM/221frDEr+1/Au7vpDsf54DAb0/4M/QQ8SgPhHPtXwJu76Q7E2wfQd+OEOnhHpBXF53"
            + "XkWBEMU4ZGnS6kjZ4BSpGipVKqLkjOYKGcnoRh0vtWLQdk9aNBIOBZMIukwqEYvksaj91RoO5iO3XdiY6NqV2wUmlYhFzvqEAAcD"
            + "RVYYCCIiA39tEDa21SybW2Px68gG2CRsEbfRnWS7PiqdSjpNWd0M4WeROTBPWCAuokvJli1UHFAczNENAT+MjIBRwhhxHJ1INgmF"
            + "NoX2HFwH8J1IF+gm9BB70b5k/RA+Cp8y3GfgvyBfwbcrCN+lbNcX0E9Mu/8/yM1wCDAp8mlmL76ZnXdfxjx7VYgjNsjijuYwqsQc"
            + "Ki4d9TuMKjGH6uc0a2V8BhEF9ubepb2FoZatv02KVa8QqoP1SSFuVvr7thALGX9YKJwCN5wF1/a4ik4u37ZULmiKc5wYzowVp444"
            + "ccCxgSMLDu1xEJ3sv22J7NEEu9gMO8aKbUdsOWDTwIYF6/ZYe9vJKjNZoYZlprRkxaIjFhwwb2DOgll7zEQn08umMuWBYXKZo2EC"
            + "Vow7YswBowZGLBi2x1B0MrhsUQZsNfQvczD0wYpeR/Q4oNtAlwWd9uiITtqXLUibp1z8GsEuYMsiC2bwxgZTHeJDMKlELBI6EXAY"
            + "FAIG4QTg8ZhFRAI9u44C79mgn+7Qy7gu1ESYCPZRJ4KwuaIKsysGUvLdkVRWUp820hy3rEyyzMr9jLKt7DvSftMVHLETe+JYiGsQ"
            + "z4H4jiSwkrAzEm1QrOxJ2XPO3EuCf0V+gz8p/G1ns0i0pKJEnzFi2Kn0QullTt1Vgr9GbsAt4Y54jz4ke+yV7CnZz4k7AP4QOQLH"
            + "hBPiKXo2becqwJ+g17on1zuAIfwqDG4wgwakwM29v+725nmzrhD4853XfMX+1wHgtVUrfRuRao0Wq4mxkUP/DrmRweVkuYFlpcfS"
            + "IWmhNHXSXB1WblSh5UVSRslIgUpOlIwgKZAEkRgvUXWSC8NKEISWJH4UjXiouERxCGIDsRAx8WJUJzk9rAhaaFGiRsGIgopMFIkg"
            + "IhABER4vXHWSY8MKwIQWJHRkRoAKdTLiLyEH/DHw24JXe7xEJ89vWyZPK2iGxxU4NTwYK+4dcfe5Q2IzJmzaTikvNu/crpfH3+06"
            + "KYeMivmsGjGL6DIqBAw8zLs7x2aomOgtQYKNFICTHWDfqsLsajWRR1hdFelzlTyy3X+mnCVfonSlCFKojjULSgVBKm2YTJFOovca"
            + "FEmsdA6TpLAjqT3JPkJIrohumqsgZPPAYrxX3JHwSXaV2nopw17KcFBunTC5LG6bx8vr8Pn4uwpYXUqkLSXSUWr1sCeDhYwGmRzI"
            + "7EgWK1kPMrJVAegjRIr/xctTgHW8zIheEx3VXjUO9N9LQom3CPlP49y4ZsQSDVkNsPpIPahunTTvhDWadmhDauV6myZxahDVWdWw"
            + "qkgVqHKdNC+F1VEMrUuFXGuTJ045oiyrDFYaKQWVrJPmibAakNCaFM/VNjHiFCWKsApjhZCCUIE6ae4Pq8IXWpW8udLGQ5zcRC5W"
            + "TiwHkh3KVifNrWEVWEIri2SOcsn0/JXIrg8q0f1rifPF4Bu8r3unQQ59RydLA3V5CGbkBqdH7rRzyvXXBypyHFK62HN6+DCIEdp3"
            + "9gdS0IFNBVxordvuYqN2eJ9tx5bX5kLbCLKevnCxagV4FR2lcspT9VryWXQseM3b5iyzppk6pvNYYKpHWF9nUkNR64/d63gNVZnt"
            + "EGr1VG3UB9RoLE1b6+A1CqClRSDX6XCxRVeo4zKPBS4m0+YhnOcXm3VGPqeOE6/jYkffrp1xrUseO4aM9l1VAWON2C796GpJJ5j+"
            + "jRuXKz1yq82d5XQjurK6YJ2RTlDHOml+CGs1+9CWtMvNNlvitCFas1phLZEWUPM6aT4La2Ia2pQmudEHgN7ECrv7/iH2j3pUDMTx"
            + "JwlwYOhdfJytDIv/L+StMa5L6Gg9JN09l9Qt0R0W5jX5Xk/fYTcq8GIr7vju3NtYmtgdNLGXeOybDt4hh3K+LvlbumBYO3R1RqWB"
            + "5dLACo12lT9Jaw==";
        using var source = new MemoryStream(Convert.FromBase64String(image));
        using var compressed = new BrotliStream(source, CompressionMode.Decompress);
        using var result = new MemoryStream();
        compressed.CopyTo(result);
        return result.ToArray();
    }
}
