// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks whole-file query overload guards and explicit limits across database surfaces.</summary>
public sealed class WholeFileOverloadTests
{
    /// <summary>Whole-file content column name.</summary>
    private const string ContentColumn = "content";

    /// <summary>Whole-file text projection.</summary>
    private const string Query = "SELECT content FROM read_text('message.txt')";

    /// <summary>Fixture text matching the explicit byte allowance.</summary>
    private const string Content = "hello";

    /// <summary>Exact fixture byte allowance.</summary>
    private const int Limit = 5;

    /// <summary>Every receiver overload rejects null receivers before deferred work begins.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullReceivers()
    {
        var options = new FileQueryOptions(Limit);
        await Assert.That(static () => ((Database)null!).QueryFilesSqlAsync(Query, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => ((Database)null!).QueryFilesSqlAsync(Query, options, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(static () => ((DatabaseFile)null!).QueryFilesSqlAsync(Query, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => ((DatabaseFile)null!).QueryFilesSqlAsync(Query, options, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(static () => ((DatabaseSnapshot)null!).QueryFilesSqlAsync(Query, "root", CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => ((DatabaseSnapshot)null!).QueryFilesSqlAsync(Query, "root", options, CancellationToken.None)).Throws<ArgumentNullException>();
    }

    /// <summary>Explicit options are mandatory on each options overload.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullOptions()
    {
        using var root = new TransferRoot();
        await Assert.That(() => root.Database.QueryFilesSqlAsync(Query, null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => root.Database.Current.QueryFilesSqlAsync(Query, root.Path, null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await using var file = await DatabaseFile.OpenAsync(root.Combine("options.dbrx"), new(), CancellationToken.None);
        file.FileTransferRoot = root.Path;
        await Assert.That(() => file.QueryFilesSqlAsync(Query, null!, CancellationToken.None)).Throws<ArgumentNullException>();
    }

    /// <summary>Explicit allowances work through in-memory, snapshot and durable database APIs.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExplicitLimitsReadAcrossSurfaces()
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("message.txt"), Content);
        var options = new FileQueryOptions(Limit);
        var memory = await root.Database.QueryFilesSqlAsync(Query, options, CancellationToken.None).SingleAsync();
        var snapshot = await root.Database.Current.QueryFilesSqlAsync(Query, root.Path, options, CancellationToken.None).SingleAsync();
        await using var file = await DatabaseFile.OpenAsync(root.Combine("read.dbrx"), new(), CancellationToken.None);
        file.FileTransferRoot = root.Path;
        var durable = await file.QueryFilesSqlAsync(Query, options, CancellationToken.None).SingleAsync();
        await Assert.That(memory[ContentColumn]).IsEqualTo(Content);
        await Assert.That(snapshot[ContentColumn]).IsEqualTo(Content);
        await Assert.That(durable[ContentColumn]).IsEqualTo(Content);
    }

    /// <summary>Whole-file query overloads require a trusted root grant.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MissingGrantIsRejected()
    {
        var database = new Database();
        var options = new FileQueryOptions(Limit);
        await Assert.That(() => database.QueryFilesSqlAsync(Query, CancellationToken.None)).Throws<UnauthorizedAccessException>();
        await Assert.That(() => database.QueryFilesSqlAsync(Query, options, CancellationToken.None)).Throws<UnauthorizedAccessException>();
        await Assert.That(() => database.Current.QueryFilesSqlAsync(Query, null!, options, CancellationToken.None)).Throws<ArgumentNullException>();
        using var root = new TransferRoot();
        await using var file = await DatabaseFile.OpenAsync(root.Combine("missing.dbrx"), new(), CancellationToken.None);
        await Assert.That(() => file.QueryFilesSqlAsync(Query, CancellationToken.None)).Throws<UnauthorizedAccessException>();
        await Assert.That(() => file.QueryFilesSqlAsync(Query, options, CancellationToken.None)).Throws<UnauthorizedAccessException>();
    }
}
