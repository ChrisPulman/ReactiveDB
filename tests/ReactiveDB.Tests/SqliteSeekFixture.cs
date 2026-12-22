// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;

namespace ReactiveDB.Tests;

/// <summary>SQLite reference images generated offline with 512-byte UTF-8 pages.</summary>
internal static class SqliteSeekFixture
{
    /// <summary>Returns 240 events with ten descending text keys per signed integer prefix.</summary>
    /// <returns>Independent snapshot bytes.</returns>
    internal static byte[] Data()
    {
        const string encoded =
            "G/8do5ExbBwAve3TRiJswh40CfhPx40x5BHMvqidwSBIgj4zRNtse+BqU+nxnavTFxshLvZgyVcEQaa6VP8LX1WNQkP20HnBj4fS"
            + "wv/3l577f6edpZ1YuAIvaCpHi2WeQUxiFrBWiE52FNuHkGnRVN772TxALrnV5+RwvFcYmOcUaiB4DMxzIcVXlSB780XrNp/7E/zE"
            + "U9/eIodFKJQBCRkIRyNLUhQD9xJBcthGN5H0hou2e9WW/rGqDMUro+nsA1LC/3/3vnrWu8d+6swO2KCH/L35v1Na106xWMhDULoG"
            + "JODxuGdFSAP/9Ec/PXPn2pvzF2v7/5clnEDE22pN1IRZmMZ5qCnkMa0W8R8X0/ObN3MzfxYPHx4ABVpSBZhFmQeAuecN04uaFL8p"
            + "DSC5WM7rh/D+gd7x0Uj0QzXwqZkHuSUC5m4I2HueWfYyAHDqA5z+QyDw5saRugfC8sqcHN6vTnE9uTPK2xju3thmnXqgbjX/vOSP"
            + "jtWZXs6uts2+Oteq1+dea7bu47h9364Hlj2w7mldt7pchUa797k6WOPm4c6PCDq4s+erWmFiP54ysW+rvQHk2zb4IywEBKIuAUDR"
            + "1/fAGewxq4QMPMyFfUsDdTlRHmYqQgwFvkrYm+mqwP3sOimHjKIbm4PgKQ48Is4rsw8gNsgKWFIxlxfHxDIyDDQ9ocO0iAZSA6pU"
            + "lOXZUbDkDBlNSkgwMSKChIAgFX55cngsLoNDYxMsjIkwIDpAS4VaHh0Ki8wg0YgEAcP/A+JHYHOkYF5AajAyQKqnH6lyMBCyBJVe"
            + "dk2DUxwHDgQHIRQAv6ZgM734dCaQNWaMaENigPWRHtQFOqm0y4fTYjUZDVqdqGFVpAKVgVIqxfLuFFh5Ro6WJTJYGklBSSCRSry8"
            + "OTFWlBGhhYkQFkQCkB/wpeItr46H5Wa4aM5J4CouQ/5aOFoaaipCfawaMYuIcLRDkoKRESoHBgZJDqIUBDHwQuBUQlV0AbSB7E/5"
            + "T3KXfznlb3b5k1V+Z5ZfGeVhr9yjix/nDrFuGTc0SFxjV8gldAGcp3JWvp1T1gnjmHZEHGIHyD60B+ymslO+nG3WFmNDWxMrbIks"
            + "oDkwmxRcmYck7xlB4A920IIYmN5D39nbedPXfsUXB173KQEfUAX/pdO5rrLPvmYln4pm9rZIYDHyGgEOzDOktluxS7ZTskO0XbBN"
            + "1ViX8PBs0dqssUlto2KDbL1knWitYI2qUS/h4FmltVJjhdpyxTLZUskS0WLBIlUjXELhWaA1X2Oe2lzFHNlsySzRTCEYbQISPapo"
            + "UUVVHY0KyqzjgMj2ez6ko7muMtRrVvKpaNCRtaG6rDAnPSk2Ij9l2xprygOdeimbCOeCPeYZi3KTjrPTk2Dh/JSXclNOyk5ZKZNu"
            + "eoiMKt0ZGV47bNtMW3SbpA3cOmoNtgpaoVKekeC1xLbItEA3T5rDzaJmYNOgKSrJGRFeE2zjTGN0o6QR3DBqCDYIGqDinxHg1Xe1"
            + "cWB/OhX+DyLBAczFjAbv5hyzPWN6SveE9Bj3CPUQ9gB0n8rejAqvu2x3mG7T3SLd4K5RV7BL0MVtIdE2YM7vNbpaFloI8FEWtYhJ"
            + "gLt0YGWoIS/Gy0JNhKnIT4ODuZ4qwt+hl3EpaG44AbsoQa27ZsiyslecVXdt3PriRY2IUTmmxvWEmbSnnGl3Ztzs4ll1iW7Zo3p1"
            + "n+m3B5xBd2jc8OJJNYhG2aSadYtptducdrdjfp0uKPDkXG0+QuUOQpop76BU65wAaRqzQ7QNsdZIDvU5RNiA7NeLL/voI/Wn+t5L"
            + "9W2AvWh/YXHgYEBWqWpdY4rNqXXrHq6e2gb8kuyNeskCHj/VBSwuykvqsr5irtrXnOvujXE3Fx/qmDguT6iT+pQ5bZ9xzrrnxp1f"
            + "vKs9Yq/cp/brA+agfcg57B4Zd3TxpjbEptyituptZru9w9np7hq3e/Gq5sS8XBhafPpyj//4VePAZ8711eXBXnNqgZofHSjcARwe"
            + "CZ+OgImQjeipi3iQ0gJYP0gPP4H81dNvoP/M5e9S//t1q53RERvG2u3CPKoFP+pd8D78EH2MPyWf018yX7Pf1vu+f6snwdPwWfQ8"
            + "fpG8TL/KvM6+We/t/qVuBbfDO9Hd+F5yP/3gPA/P7dcTjXwAGAEHeDpOFnoqMB+LSkDDuHFsY6QhJ8LFQIaDxF8LOxMtBZDLIOOQ"
            + "EFyyz+IVKJFuJztUghICYRQhURYTcS1hJK3UnHTxigM4kYu4mUd4NZ/htwJzgsUpOqBHBmJkJmHWLIbVss2xF1UkQIpkRM4UQqmp"
            + "DLWluR9tHHgrLKq8Dfhb7KKqJ49xHrIuc66lKCMwRhMyZTMx1xbG0lrNWZesNEATtUibdURX6xl9azBnWJKSA3lUIEVWEmWtYlSt"
            + "sbW51Eu0SgYCYiAKzEEkqA72OsEBqa84LvksrVq3Af/xLzid9yfNKrchyB3zoDw5L8lb52PytfnN5V+qVTaQLWZH2XMO1+QI";
        return Decode(encoded);
    }

    /// <summary>Returns a heterogeneous column sorted by SQLite storage class.</summary>
    /// <returns>Independent snapshot bytes.</returns>
    internal static byte[] Values()
    {
        const string encoded =
            "G/8FAC4PuJOmjmblnmK5i8BvxRciY8H3sXRv919rLvZ80mldqDqeiUQYBgfGZbAohfA42yi6tXOOSP/eNs95Lo8IgiCIQ0+v02x0"
            + "gyjJ3+HbYAEkSgdcdODLhhSnqZv6K5HQEw98bVoTcA7AEP+yQDkRTTDdJvMSRhBmednV1y6Pf4FQfECg7TVIXDfmZkABj4EEjuIp"
            + "WHwEAGuXb75gLE6dTfpu+x0/vz5dIQFmiDwsCMEpb8fj7SozFy9N1QONo46fnLEgBIlc8H2nBRp95sd4jmVoySluokTj7n/1wBJU"
            + "I0XpfhtF0L6pcmdv//bbmIszRgJUpc6vLgAnLqpw/rUAQGVn7wWAZSqg0S4/8l3bVIIRBK/AfRqd/h8xIOqEqypie23L3k3RRKbu"
            + "68dM6CqDl4u1NIlCSVYeepxXWEVQAg==";
        return Decode(encoded);
    }

    /// <summary>Returns 60 records with 704-byte text keys and overflow chains.</summary>
    /// <returns>Independent snapshot bytes.</returns>
    internal static byte[] Wide()
    {
        const string encoded =
            "W/+1AcRxYDdzbfABs7FbOIECcGg6mpeMgW0jupWOMc2x3OrY0BjZ4+Sm1d/3r86t239eNGDBT3Jiw8GIb7t/yk4BW1ePYMQDACFL"
            + "+bJ3dQ+ceiApjwXEggHUEKSO3f+gbDYulMG0YmMYyN+s/n38e9w90FtGDJDI8/MDDC33d1gMFqMdQhX4B7EhMXO3WAMGmouuai7b"
            + "LSkGJq6ezio/3nv/Pr95eiTONSzx8NEycB7ftef3ftWx+VKvPFpHhvPZ3NE+scHgaAVYj/c9UgzW9+Y5CnirM0B9/dcvfdUHvdYz"
            + "PdQdXdclndUJHdY+7dQWrdcqLdUCzdY0TdQYDdcg9VUPdabtHlkIGY63jps5vwCuGY0sBD/PwcZ/qhaAOgdQc3tQbXlQeXpQYXhQ"
            + "tntQ0gCFFZAXAWSHARkhQGoQkBQAxPsBMT5ApBcQ5gEEuwEBLoCvE+DlALjbAS42gKMVYGcBWJsBFiaAqRFgYgDQJ77qngFHV2f7"
            + "aHGIEmjxGbYC+KTnLwCAISDsLcwAs5cGwTiAsW9hCZR9NAjmvwAg2K+wAc5+NAhWVmr2KGEPkv1pEGyBYU/htNKzBzQIDsCxt3AF"
            + "y14aBGcQ2LfwAM8+GgQ3kNiv8IbIfjQInlZl9izhB5n9aRB8QGNPEbiqsyc0CP5gsLcIgc5eGoQgsNi3CIfJPhqEUHDYr4iCzX40"
            + "CBFWb/YqEQuX/WkQoiFgT5Gw+rMXNAhxELG3SEbIXhqEREjYt0hDzD4ahBTI2K/IRMp+NAjp1vvsXSIHN/anQciCgj1F/prP3tAg"
            + "5ELF3qIIJXtpEAqgYd+iFDX7aBCKoWO/ohxa9qNBKGMdZp8SFdGzPw1CeZjYU1RZx9kHGoRKsLC3qI6ZvTQIVWFj36IWVvbRINSA"
            + "g/2KutjZjwahtvWafZdogJP9kW49C/TONZYlwFVd1iJ1VJYsmUN7cr7bB4qR8dYawg0AunQv1m06De6mw+Bs2r2iX+f27X7SP6vv"
            + "AuAisPyQUS97ckJRWpZmzyK5jMseRWDptq1t3KcFwI3UBRDb2qZ9BMCN0AV0BvCW5nQB85aWdIHwltZ0gfKWtnSB8Zb2dIHzlo50"
            + "QfCWznRB8paudEHxlu5EQTtr8f7XVg66rlXqqwqgL984eQX4o7tv2gxm02rQmxaD2jQb5P4mI4sW80FcaDQDHvF4Tboeo8xRo8gR"
            + "o8hho8gho8hBo8gBo8h+o8g+o7jYa1gG8UftGKB3nxYAN0IUzAog2Nb27ZMBcCN1wZ4BvKU/XXC8ZSBd8LxlMF0IvGUoXYi8ZThd"
            + "SLxlJF3IvGU0XSi8ZSxdqLxlPFFoPoArwItCLiyqcn6Rl3OL3Jxd5OTMIjunF5mcWqRzcpHKiUVxWewtk+hC5y1T6MLgLdPowuQt"
            + "M+jC4i2z6MLmLXPowuEt8+jC5S0L6MLjLYvowuctS+gi4C3LSCtUNHNH0chtRVduKepyU1GbG4qaXFdU55qikquKcq4oWssub1lJ"
            + "FxFvWU0XMW9ZSxcJb1lPFylv2UgXGW/ZTBc33rKVLu68ZTtd5LxlJ10UvGU3XZS8ZS9VVA6vrmNejPJ8McyzxSBPF1N5sujL40Vv"
            + "Hi168nDRnQeLzhvbD0Tfxbq3HAhd1LzlEF00vOUIXbS85RhddLzlBF30vOUUXQy85QxdjLzlHF1MvOUCXcy85RJdLLzlClWsdgEm"
            + "fHv++vPzpZ3IYlfeK+byTjGbt4qZvFFMX7zWfTC/t1wGrocuNt5yky523nKbLg7ecpcuTt5ynygu";
        return Decode(encoded);
    }

    /// <summary>Inflates a reference image.</summary>
    /// <param name="encoded">Brotli-compressed image.</param>
    /// <returns>SQLite database file bytes.</returns>
    private static byte[] Decode(string encoded)
    {
        using var source = new MemoryStream(Convert.FromBase64String(encoded));
        using var compressed = new BrotliStream(source, CompressionMode.Decompress);
        using var output = new MemoryStream();
        compressed.CopyTo(output);
        return output.ToArray();
    }
}
