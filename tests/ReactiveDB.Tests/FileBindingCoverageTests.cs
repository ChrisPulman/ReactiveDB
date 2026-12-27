// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.Tests;

/// <summary>Checks file binding capability boundaries and conservative partition analysis.</summary>
public sealed class FileBindingCoverageTests
{
    /// <summary>Common options retain their independent values and reject invalid limits.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task CommonOptionsPreserveValuesAndRejectInvalidLimits()
    {
        const long maximum = 17;
        var options = SqlFileOptions.Parse("'data.csv', compression='gzip', max_decoded_bytes=17, filename='origin', hive_partitioning=true, union_by_name=true, encryption_config='profile'");
        await Assert.That(options.Compression).IsEqualTo("gzip");
        await Assert.That(options.MaxDecodedBytes).IsEqualTo(maximum);
        await Assert.That(options.Filename).IsEqualTo("origin");
        await Assert.That(options.HivePartitioning).IsTrue();
        await Assert.That(options.UnionByName).IsTrue();
        await Assert.That(options.EncryptionConfig).IsEqualTo("profile");
        await Assert.That(static () => SqlFileOptions.Parse("'data.csv', max_decoded_bytes=0")).Throws<FormatException>();
        await Assert.That(static () => SqlFileOptions.Parse("'data.csv', encryption_config=profile")).Throws<FormatException>();
    }

    /// <summary>Near misses must not select a similarly named file option.</summary>
    /// <param name="name">Misspelled option.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("encryption_configs")]
    [Arguments("partition_columns")]
    [Arguments("encryption_confix")]
    [Arguments("compressing")]
    [Arguments("max_decoded_byted")]
    [Arguments("filenamd")]
    [Arguments("hive_partitioninx")]
    [Arguments("hive_typet")]
    [Arguments("union_by_namd")]
    public async Task RejectsMisspelledOptions(string name) =>
        await Assert.That(() => SqlFileOptions.Parse($"'data.csv', {name}='unknown'")).Throws<FormatException>();

    /// <summary>A registered decoder receives the local grant, and cannot bind without it.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ManagedReaderRequiresLocalGrant()
    {
        using var root = new TransferRoot();
        const string readerName = "read_avro";
        var calls = 0;
        var limits = new FileQueryOptions(0)
        {
            Readers = new Dictionary<string, SqlFileReader>(StringComparer.Ordinal)
            {
                [readerName] = (_, _) =>
                {
                    calls++;
                    return ValueTask.FromResult(new SqlFileTable(["id"], ["INTEGER"], new[] { new object?[] { 1 } }.ToAsyncEnumerable()));
                },
            },
        };
        var options = SqlFileOptions.Parse("'data.avro'");
        var accepted = new SqlFileScan(SqlFileAccess.Grant(root.Path), readerName, options, limits);
        var data = await accepted.BindAsync(CancellationToken.None);
        var rows = await data.Rows.ToArrayAsync();
        await Assert.That(data.Names[0]).IsEqualTo("id");
        await Assert.That(rows[0][0]).IsEqualTo(1);
        var denied = new SqlFileScan(null, readerName, options, limits);
        await Assert.That(async () => await denied.BindAsync(CancellationToken.None)).Throws<UnauthorizedAccessException>();
        await Assert.That(calls).IsEqualTo(1);
    }

    /// <summary>A remote capability leaves local paths under the local grant.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RemoteRegistrationDoesNotReplaceLocalGrant()
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("data.csv"), "id\n1\n");
        var remote = new RemoteAccess();
        var options = SqlFileOptions.Parse("'data.csv'");
        var accepted = new SqlFileScan(SqlFileAccess.Grant(root.Path), "read_csv", options, FileQueryOptions.Default, remote: remote);
        var data = await accepted.BindAsync(CancellationToken.None);
        var rows = await data.Rows.ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0][0]).IsEqualTo(1L);
        var denied = new SqlFileScan(null, "read_csv", options, FileQueryOptions.Default, remote: remote);
        await Assert.That(async () => await denied.BindAsync(CancellationToken.None)).Throws<UnauthorizedAccessException>();
        await Assert.That(remote.Opens).IsEqualTo(0);
    }

    /// <summary>An unsupported punctuation token cannot cause partition pruning.</summary>
    /// <param name="condition">Predicate text.</param>
    /// <param name="expected">Conservative result.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("\"year\" = 2026", true)]
    [Arguments("\"missing\" = 2026", null)]
    [Arguments("year = 2026", true)]
    [Arguments("year = 2025", false)]
    [Arguments(". = 2026", null)]
    public async Task UnsupportedTokensKeepPartitions(string condition, bool? expected)
    {
        const int year = 2026;
        var tokens = SqlTokens.Tokenize(condition);
        var columns = new Dictionary<string, Func<Dictionary<string, object?>, object?>>(StringComparer.OrdinalIgnoreCase) { ["year"] = static row => row["year"] };
        var predicate = new SqlPartitionPredicate(condition, tokens, columns).Bind(0, tokens.Count - 1);
        var truth = expected switch
        {
            true => SqlPartitionPredicate.Truth.True,
            false => SqlPartitionPredicate.Truth.False,
            null => SqlPartitionPredicate.Truth.Unknown,
        };
        await Assert.That(predicate(new Dictionary<string, object?> { ["year"] = year })).IsEqualTo(truth);
    }

    /// <summary>Records unexpected remote reads while returning a valid CSV fixture.</summary>
    private sealed class RemoteAccess : ISqlRemoteFileAccess, ISqlRemoteFile
    {
        /// <inheritdoc/>
        public long MaxPublicationBytes => long.MaxValue;

        /// <summary>Gets the number of remote open attempts.</summary>
        internal int Opens { get; private set; }

        /// <inheritdoc/>
        public ValueTask<ISqlRemoteFile> OpenAsync(string location, CancellationToken cancellationToken)
        {
            Opens++;
            return ValueTask.FromResult<ISqlRemoteFile>(this);
        }

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Stream OpenRead() => new MemoryStream("id\n1\n"u8.ToArray(), writable: false);

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public ValueTask PublishAsync(string location, Stream source, long length, CancellationToken cancellationToken) => ValueTask.FromException(new NotSupportedException("Read-only fixture."));
    }
}
