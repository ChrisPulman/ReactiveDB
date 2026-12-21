// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;

namespace ReactiveDB.Tests;

/// <summary>Provides portable SQLite images with relational constraints.</summary>
/// <remarks>Generated offline with Windows SQLite and 512-byte pages. Children precede parents in the catalog.
/// Parents contain (1,'alpha','eu',10) and (2,'beta','eu',11), with unique code and (region,serial) keys.
/// Children contain (1,1,'one'), (2,1,'two') and (3,NULL,NULL), with a nullable parent reference and unique note.
/// The orphan image changes the first parent reference to 99.</remarks>
internal static class SqliteRelationalFixture
{
    /// <summary>Compressed valid database image.</summary>
    private const string Valid =
        "G/8NQB6FTdkzlk7bBMlqr/Ad/H/d67lvN6UVkB/ATAAbcAjWKaK1U+mCiErmA/OcGJKjFBLTFsoSgH/+L6c3yY/sUMcYdjQ2nd1u"
        + "TAvkxALpnRXFlsIHSzQwaRi7jeTFejHLpvfugT7hY0hMhjLggQSZbqg4ywTd38Mz2gEYAAkVWLPG60XijYADUbbb53rqCKXQLxZF"
        + "L8yfX3jAxViEUMDdNTRgSjSEnkKhuILKCoUGvY5h9sVrCuihMrX/DKhwE851muSGzO5FQWDj7XPynNLUFfV4MeZtjnBvgPheqm3x"
        + "RiSIXOCbKgXwezCQBMgBTmf01TMDk91z7zyQME+q8v4PXHV07B1lAqD7j/Kuvz7eYwDvkEu4ChhbUBwkkwGRBUw7+dMAyKKZtRi1"
        + "NM+Xdx+dExxqsPNLUfdR6VB9TgHAZCKEEUlXMwkSBHQbpCHgMugl/0ags2z7EqjlR1sCCKVeUTn9wBSNwRXT+XPSWAk5l2hwHYVr"
        + "npifb+UB18gcMY98WMEsomzN5nJXM2U+Yxx7koCgWinrBjFNiTQD/6tV1SUA";

    /// <summary>Compressed orphan database image.</summary>
    private const string Orphan =
        "G/8NQB4FbnuBnmw5atQXnIP//y6978+klAa4AcwJYAMOwTpFtJTeBRGVzAfmOTEkRykkpjkuiReGLqc/yZ/sUcfa9N+aNqcF8mKB"
        + "PUZZiikcWKABSsPY1SCT+uM62z+qB/qEjyHRl2XAAzES3abiVBPAv4enuwMwAGLKMWMGWAhEawEHctnu309dRyjt/WKn6O3z57fe"
        + "YGUsQFbA3To0xBSrCR2F7cUVrqyQaZBxDLMGrylMz5V9cjOggiKc+2nSGPJ2r9oFtkyfk98pvbqi8hdjTHOEMwHiR6m2RWuRcOTC"
        + "vqlcGH4NBuIAGcBpiz46J0Cyed87D8TMkyh9/ndCHpXG+22mAKcT8U9Sf90fAOExmEQu5kpgYkHRIZksiCxgWsr3CkBm02mLUElo"
        + "vvb8pTMah2oseqmYv1TShy7S1weQcAemcVd5EnpQ3NXIh4Dzoav880FnPusLoCZf2mKDUOIZldEPDAD1wCkD9Dlp1IQZF6txLYVP"
        + "NDGPbuUHbhEUMT/5uIzBouwgcznZTBlrjGMFCQj6y8q6sZimBJox/6tVVRwA";

    /// <summary>Opens an independent, writable fixture stream at its beginning.</summary>
    /// <param name="orphan">Whether the first child references a missing parent.</param>
    /// <returns>The decompressed SQLite database image.</returns>
    internal static MemoryStream Open(bool orphan = false)
    {
        using var source = new MemoryStream(Convert.FromBase64String(orphan ? Orphan : Valid));
        using var decompressor = new BrotliStream(source, CompressionMode.Decompress);
        var result = new MemoryStream();
        decompressor.CopyTo(result);
        result.Position = 0;
        return result;
    }
}
