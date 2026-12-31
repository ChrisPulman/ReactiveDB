// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks explicit registration, activation under a host policy and the extension catalog.</summary>
public sealed class ExtensionManifestTests
{
    /// <summary>Extension under test.</summary>
    private const string Alpha = "alpha";

    /// <summary>Function of the extension under test.</summary>
    private const string Function = "app_alpha";

    /// <summary>Scalar bundle.</summary>
    private const string Scalars = "scalars";

    /// <summary>Capability of the policy tests.</summary>
    private const string Network = "network";

    /// <summary>Catalog state after a failed activation.</summary>
    private const string Failed = "False,ActivationFailed";

    /// <summary>Second extension.</summary>
    private const string Beta = "beta";

    /// <summary>Activates the extension under test.</summary>
    private const string Load = "LOAD alpha";

    /// <summary>Calls the function of the extension under test.</summary>
    private const string Call = "SELECT app_alpha() AS value";

    /// <summary>Reads the state of the extension under test.</summary>
    private const string State = "SELECT loaded, failure_code FROM information_schema.extensions WHERE extension_name = 'alpha'";

    /// <summary>Capability of the experimental extension.</summary>
    private const string Preview = "preview-feature";

    /// <summary>Dependencies activate first and every bundle type can be registered.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RegistersAndOrdersExtensions()
    {
        var order = new List<string>();
        var aggregate = ApplicationAggregateFunction.Create(
            "app_total",
            ([typeof(int)], typeof(int)),
            static () => new Total(),
            static (state, values, _) => state.Value += (int)values[0]!,
            static (left, right, _) => left.Value += right.Value,
            static (state, _) => state.Value,
            (ScalarNullHandling.Strict, ScalarVolatility.Immutable));
        var table = new ApplicationTableFunction("app_rows", [typeof(int)], [new("id", typeof(int))], static (_, _) => Array.Empty<IReadOnlyList<object?[]>>().ToAsyncEnumerable());
        var manifest = new ApplicationExtensionManifest()
            .Register(new ApplicationExtension(Alpha, ExtensionFixture.Version, [Function], (_, _) => Activate(Alpha)) { Dependencies = [Beta], Capabilities = ["demo"] })
            .Register(new ApplicationExtension(Beta, ExtensionFixture.Version, ["app_beta"], (_, _) => Activate(Beta)))
            .Register(new ApplicationScalarExtension(Scalars, ExtensionFixture.Version, [ExtensionFixture.Scalar("app_one")]))
            .Register(new ApplicationTableExtension("tables", ExtensionFixture.Version, [table]))
            .Register(new ApplicationAggregateExtension("aggregates", ExtensionFixture.Version, [aggregate]));
        await Assert.That(string.Join(',', manifest.ResolveActivationOrder())).IsEqualTo("aggregates,beta,alpha,icu,scalars,spatial,tables");
        await Assert.That(manifest.Policy).IsNull();
        await Assert.That(order).IsEmpty();
        var database = Database.Create(manifest);
        _ = await database.ExecuteSqlAsync(Load, CancellationToken.None);
        await Assert.That(string.Join(',', order)).IsEqualTo("beta,alpha");
        await Assert.That(await ExtensionFixture.TextAsync(database.Current, "SELECT app_alpha() + app_beta() AS value")).IsEqualTo("2");
        foreach (var name in new[] { Scalars, "tables", "aggregates" })
        {
            _ = await database.ExecuteSqlAsync($"LOAD {name}", CancellationToken.None);
        }

        const string functions = "SELECT function_name, function_type, return_type FROM reactivedb_functions() WHERE starts_with(function_name, 'app_') ORDER BY function_name";
        await Assert.That(await ExtensionFixture.TextAsync(database.Current, functions))
            .IsEqualTo("app_alpha,scalar,INTEGER;app_beta,scalar,INTEGER;app_one,scalar,INTEGER;app_rows,table,TABLE;app_total,aggregate,INTEGER");
        const string metadata = "SELECT parameters[1] AS name, parameter_types[1] AS type FROM reactivedb_functions() WHERE function_name = 'app_rows'";
        await Assert.That(await ExtensionFixture.TextAsync(database.Current, metadata)).IsEqualTo("arg1,INTEGER");

        ValueTask<ApplicationExtensionServices> Activate(string name)
        {
            order.Add(name);
            return ValueTask.FromResult(ExtensionFixture.Services(name));
        }
    }

    /// <summary>A database without loaded application functions lists none.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task UnloadedFunctionsAreNotListed()
    {
        var database = Database.Create(new ApplicationExtensionManifest().Register(ExtensionFixture.Constant(Alpha)));
        await Assert.That(await ExtensionFixture.TextAsync(database.Current, "SELECT function_name FROM reactivedb_functions() WHERE starts_with(function_name, 'app_')")).IsEmpty();
    }

    /// <summary>Repeated identities, repeated exports, missing dependencies, cycles and contracts fail before activation.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task InvalidManifestsFailBeforeActivation()
    {
        var empty = new ApplicationExtensionManifest();
        var alpha = ExtensionFixture.Constant(Alpha);
        ApplicationExtensionManifest[] invalid =
        [
            empty.Register(alpha).Register(alpha),
            empty.Register(alpha).Register(new ApplicationExtension(Beta, ExtensionFixture.Version, [Function], Unused)),
            empty.Register(new ApplicationExtension(Alpha, ExtensionFixture.Version, [], Unused) { Dependencies = ["missing"] }),
            empty.Register(new ApplicationExtension(Alpha, ExtensionFixture.Version, [], Unused) { Dependencies = [Beta] })
                .Register(new ApplicationExtension(Beta, ExtensionFixture.Version, [], Unused) { Dependencies = [Alpha] }),
            empty.Register(new ApplicationExtension(Alpha, ExtensionFixture.Version, [], Unused) { MinimumEngineVersion = "2.0.0", MaximumEngineVersion = "3.0.0" }),
        ];
        foreach (var manifest in invalid)
        {
            await Assert.That(manifest.ResolveActivationOrder).Throws<InvalidOperationException>();
            await Assert.That(() => Database.Create(manifest)).Throws<InvalidOperationException>();
        }

        await Assert.That(static () => new ApplicationExtension(Alpha, ExtensionFixture.Version, ["other"], Unused)).Throws<ArgumentException>();
        await Assert.That(static () => new ApplicationExtension(Alpha, ExtensionFixture.Version, [], Unused) { StorageVersion = -1 }).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => new ApplicationExtension(Alpha, ExtensionFixture.Version, [], Unused) { ActivationMemoryBytes = -1 }).Throws<ArgumentOutOfRangeException>();
        await Assert.That(ApplicationExtension.EngineContractVersion).IsEqualTo("1.0.0");

        static ValueTask<ApplicationExtensionServices> Unused(ExtensionActivationContext context, CancellationToken token) => token.IsCancellationRequested || context.Configuration.Count != 0
            ? throw new InvalidOperationException()
            : ValueTask.FromResult(new ApplicationExtensionServices());
    }

    /// <summary>The catalog keeps a safe code for a failed activation until the extension loads.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task FailedActivationIsReported()
    {
        var fail = true;
        var resource = new Resource();
        var extension = new ApplicationExtension(Alpha, ExtensionFixture.Version, [Function], (_, _) =>
            fail
                ? throw new InvalidOperationException(ExtensionFixture.Secret)
                : ValueTask.FromResult(new ApplicationExtensionServices { Scalars = [ExtensionFixture.Scalar(Function)], Resource = resource }));
        var database = Database.Create(new ApplicationExtensionManifest().Register(extension));
        await Assert.That(await ExtensionFixture.TextAsync(database.Current, State)).IsEqualTo("False,None");
        var error = await Assert.That(async () => await database.ExecuteSqlAsync(Load, CancellationToken.None)).Throws<ExtensionException>();
        await Assert.That(error!.Code).IsEqualTo(ExtensionErrorCode.ActivationFailed);
        await Assert.That(error.DiagnosticCode).IsEqualTo("ExtensionActivationFailed");
        await Assert.That(error.ExtensionName).IsEqualTo(Alpha);
        await Assert.That(error.Phase).IsEqualTo(ExtensionPhase.Activation);
        await Assert.That(error.ToString()).DoesNotContain(ExtensionFixture.Secret);
        await Assert.That(SqlDiagnostic.Get(error)!.Code).IsEqualTo("SQL_EXTENSION");
        await Assert.That(await ExtensionFixture.TextAsync(database.Current, State)).IsEqualTo(Failed);
        _ = await database.ExecuteSqlAsync("INSTALL alpha", CancellationToken.None);
        await Assert.That(await ExtensionFixture.TextAsync(database.Current, State)).IsEqualTo(Failed);
        fail = false;
        _ = await database.ExecuteSqlAsync(Load, CancellationToken.None);
        await Assert.That(await ExtensionFixture.TextAsync(database.Current, State)).IsEqualTo("True,None");
        await Assert.That(await ExtensionFixture.TextAsync(database.Current, Call)).IsEqualTo("1");
        await database.ReleaseExtensionsAsync();
        await database.ReleaseExtensionsAsync();
        await Assert.That(resource.Disposals).IsEqualTo(1);
        await Assert.That(async () => await database.ExecuteSqlAsync(Load, CancellationToken.None)).Throws<ObjectDisposedException>();
    }

    /// <summary>A requested cancellation is not an activation failure.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task CancellationIsNotReported()
    {
        using var source = new CancellationTokenSource();
        var extension = new ApplicationExtension(Alpha, ExtensionFixture.Version, [Function], async (_, token) =>
        {
            await source.CancelAsync();
            token.ThrowIfCancellationRequested();
            return ExtensionFixture.Services(Alpha);
        });
        var database = Database.Create(new ApplicationExtensionManifest().Register(extension));
        await Assert.That(async () => await database.ExecuteSqlAsync(Load, source.Token)).Throws<OperationCanceledException>();
        await Assert.That(await ExtensionFixture.TextAsync(database.Current, State)).IsEqualTo("False,None");
        using var other = new CancellationTokenSource();
        await other.CancelAsync();
        var foreign = new ApplicationExtension(Alpha, ExtensionFixture.Version, [], (_, _) => ValueTask.FromCanceled<ApplicationExtensionServices>(other.Token));
        database = Database.Create(new ApplicationExtensionManifest().Register(foreign));
        await Assert.That(async () => await database.ExecuteSqlAsync(Load, CancellationToken.None)).Throws<ExtensionException>();
        await Assert.That(await ExtensionFixture.TextAsync(database.Current, State)).IsEqualTo(Failed);
    }

    /// <summary>A cancellation that the engine itself receives from a dispatcher callback is reported unless the caller requested it.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ForeignCancellationIsReported()
    {
        await using var lifecycle = new StaticExtensionLifecycle<string, object>(
            [Alpha],
            static name => name,
            static _ => [],
            static (_, _) => throw new OperationCanceledException(),
            static _ => ValueTask.CompletedTask);
        await Assert.That(async () => await lifecycle.ExecuteAsync(Alpha, false, true, CancellationToken.None)).Throws<OperationCanceledException>();
        await Assert.That(lifecycle.CaptureSnapshot().Failures[Alpha]).IsEqualTo(ExtensionCatalogFailure.ActivationFailed);
    }

    /// <summary>Activated functions must equal the declared exports, and a refused activation releases its resource.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ExportsMustMatch()
    {
        ApplicationExtensionServices?[] results =
        [
            null,
            new() { Resource = new Resource() },
            new() { Scalars = [ExtensionFixture.Scalar(Function), ExtensionFixture.Scalar("app_other")], Resource = new Resource { Fails = true } },
        ];
        ExtensionErrorCode[] codes = [ExtensionErrorCode.ActivationFailed, ExtensionErrorCode.ExportMismatch, ExtensionErrorCode.ExportMismatch];
        for (var index = 0; index < results.Length; index++)
        {
            var services = results[index];
            var extension = new ApplicationExtension(Alpha, ExtensionFixture.Version, [Function], (_, _) => ValueTask.FromResult(services!));
            var database = Database.Create(new ApplicationExtensionManifest().Register(extension));
            var error = await Assert.That(async () => await database.ExecuteSqlAsync(Load, CancellationToken.None)).Throws<ExtensionException>();
            await Assert.That(error!.Code).IsEqualTo(codes[index]);
            if (services is not null)
            {
                await Assert.That(((Resource)services.Resource!).Disposals).IsEqualTo(1);
            }
        }
    }

    /// <summary>Missing grants and exhausted limits refuse the activation with their own catalog codes.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task PolicyControlsActivation()
    {
        const int limit = 100;
        var calls = 0;
        var extension = new ApplicationExtension(Alpha, ExtensionFixture.Version, [Function], Activate)
        {
            RequiredCapabilities = [Network], ConfigurationKeys = ["mode", "absent"], ActivationMemoryBytes = limit,
        };
        var manifest = new ApplicationExtensionManifest().Register(extension);
        await RefusedAsync(manifest, ExtensionErrorCode.CapabilityDenied, "PolicyDenied");
        var settings = new Dictionary<string, string> { ["mode"] = "fast", ["other"] = ExtensionFixture.Secret };
        var error = await RefusedAsync(manifest.WithPolicy(new([Network], settings, limit - 1, 1)), ExtensionErrorCode.ResourceLimit, "ResourceLimit");
        await Assert.That(SqlDiagnostic.Get(error)!.Category).IsEqualTo(SqlDiagnosticCategory.ResourceLimit);
        _ = await RefusedAsync(manifest.WithPolicy(new([Network], settings, limit, 0)), ExtensionErrorCode.ResourceLimit, "ResourceLimit");
        await Assert.That(calls).IsEqualTo(0);
        var policy = new ExtensionHostPolicy([Network], settings, limit, 1);
        var database = Database.Create(manifest.WithPolicy(policy));
        _ = await database.ExecuteSqlAsync(Load, CancellationToken.None);
        await Assert.That(calls).IsEqualTo(1);
        await Assert.That(policy.Budget.Usage).IsEqualTo((0L, 0));

        ValueTask<ApplicationExtensionServices> Activate(ExtensionActivationContext context, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            calls++;
            return context.Configuration.Count == 1 && context.Configuration["mode"] == "fast"
                ? ValueTask.FromResult(ExtensionFixture.Services(Alpha))
                : throw new InvalidOperationException();
        }

        static async Task<ExtensionException> RefusedAsync(ApplicationExtensionManifest manifest, ExtensionErrorCode code, string failure)
        {
            var database = Database.Create(manifest);
            var error = await Assert.That(async () => await database.ExecuteSqlAsync(Load, CancellationToken.None)).Throws<ExtensionException>();
            await Assert.That(error!.Code).IsEqualTo(code);
            await Assert.That(error.ExtensionName).IsEqualTo(Alpha);
            await Assert.That(await ExtensionFixture.TextAsync(database.Current, State)).IsEqualTo($"False,{failure}");
            return error;
        }
    }

    /// <summary>Failures of scalars, aggregates and tables name the extension and hide the callback message.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ExecutionFailuresNameTheExtension()
    {
        var services = new ApplicationExtensionServices
        {
            Scalars = [ApplicationScalarFunction.Create("app_fail", [], typeof(int), static (_, _) => throw new InvalidOperationException(ExtensionFixture.Secret))],
            Aggregates = [FailingAggregate()],
            Tables =
            [
                new("app_start", [], [new("id", typeof(int))], static (_, _) => throw new InvalidOperationException(ExtensionFixture.Secret)),
                new("app_read", [], [new("id", typeof(int))], static (_, _) => FailAsync(false)),
                new("app_close", [], [new("id", typeof(int))], static (_, _) => FailAsync(true)),
            ],
        };
        var extension = new ApplicationExtension(Alpha, ExtensionFixture.Version, ["app_fail", "app_sum", "app_start", "app_read", "app_close"], (_, _) => ValueTask.FromResult(services));
        var database = Database.Create(new ApplicationExtensionManifest().Register(extension));
        _ = await database.ExecuteSqlAsync(Load, CancellationToken.None);
        string[] statements =
        [
            "SELECT app_fail() AS value",
            "SELECT app_sum(1) AS value",
            "SELECT * FROM app_start()",
            "SELECT * FROM app_read()",
            "SELECT * FROM app_close()",
            "SELECT * FROM app_close() LIMIT 1",
        ];
        foreach (var sql in statements)
        {
            var error = await Assert.That(async () => await ExtensionFixture.TextAsync(database.Current, sql)).Throws<ExtensionException>();
            await Assert.That(error!.Code).IsEqualTo(ExtensionErrorCode.ExecutionFailed);
            await Assert.That(error.ExtensionName).IsEqualTo(Alpha);
            await Assert.That(error.Phase).IsEqualTo(ExtensionPhase.Execution);
            await Assert.That(error.ToString()).DoesNotContain(ExtensionFixture.Secret);
        }

        static async IAsyncEnumerable<IReadOnlyList<object?[]>> FailAsync(bool late)
        {
            try
            {
                await Task.Yield();
                if (!late)
                {
                    throw new InvalidOperationException(ExtensionFixture.Secret);
                }

                yield return [[1]];
            }
            finally
            {
                if (late)
                {
                    await Task.FromException(new InvalidOperationException(ExtensionFixture.Secret));
                }
            }
        }
    }

    /// <summary>Table scans of an extension count against the concurrency limit until they end.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task TableScansUseTheConcurrencyLimit()
    {
        var policy = new ExtensionHostPolicy([], new Dictionary<string, string>(), 0, 1);
        IReadOnlyList<object?[]>[] batches = [[["a"], ["b"]]];
        var table = new ApplicationTableFunction(Function, [], [new("id", typeof(string))], (_, _) => batches.ToAsyncEnumerable());
        var extension = new ApplicationExtension(Alpha, ExtensionFixture.Version, [Function], (_, _) => ValueTask.FromResult(new ApplicationExtensionServices { Tables = [table] }));
        var database = Database.Create(new ApplicationExtensionManifest().Register(extension).WithPolicy(policy));
        _ = await database.ExecuteSqlAsync(Load, CancellationToken.None);
        const string sql = "SELECT id FROM app_alpha()";
        await using (var held = database.Current.QuerySql(sql, CancellationToken.None).GetAsyncEnumerator())
        {
            await Assert.That(await held.MoveNextAsync()).IsTrue();
            var error = await Assert.That(async () => await ExtensionFixture.TextAsync(database.Current, sql)).Throws<ExtensionException>();
            await Assert.That(error!.Code).IsEqualTo(ExtensionErrorCode.ResourceLimit);
        }

        await Assert.That(await ExtensionFixture.TextAsync(database.Current, sql)).IsEqualTo("a;b");
        await Assert.That(policy.Budget.Usage).IsEqualTo((0L, 0));
    }

    /// <summary>A scan stops for the token of its statement and for the token of its enumerator.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task TableScansObserveBothTokens()
    {
        ExtensionActivationContext? context = null;
        var database = Database.Create(new ApplicationExtensionManifest().Register(ExtensionFixture.Constant(Alpha, value => context = value)));
        _ = await database.ExecuteSqlAsync(Load, CancellationToken.None);
        using var statement = new CancellationTokenSource();
        using var enumerator = new CancellationTokenSource();
        var table = new ApplicationTableFunction("app_wait", [], [new("id", typeof(int))], static (_, token) => WaitAsync(token)).WithOwner(context!);
        await using var cursor = table.Reader(new([], [0], [], null), statement.Token).GetAsyncEnumerator(enumerator.Token);
        var pending = cursor.MoveNextAsync();
        await enumerator.CancelAsync();
        await Assert.That(async () => await pending).Throws<OperationCanceledException>();

        using var other = new CancellationTokenSource();
        var empty = new ApplicationTableFunction("app_empty", [], [new("id", typeof(int))], static (_, _) => AsyncEnumerable.Empty<IReadOnlyList<object?[]>>()).WithOwner(context!);
        await using var complete = empty.Reader(new([], [0], [], null), statement.Token).GetAsyncEnumerator(other.Token);
        await Assert.That(await complete.MoveNextAsync()).IsFalse();

        static async IAsyncEnumerable<IReadOnlyList<object?[]>> WaitAsync([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken token)
        {
            await Task.Delay(Timeout.Infinite, token);
            yield return [];
        }
    }

    /// <summary>The catalog shows experimental extensions, and a host can disable them at startup.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ExperimentalFeaturesCanBeDisabled()
    {
        var experimental = new ApplicationExtension(Alpha, ExtensionFixture.Version, [Function], static (_, _) => ValueTask.FromResult(ExtensionFixture.Services(Alpha)))
        {
            ExperimentalCapability = Preview, Capabilities = ["demo"],
        };
        var manifest = new ApplicationExtensionManifest().Register(experimental).Register(ExtensionFixture.Constant(Beta))
            .Register(new ApplicationScalarExtension(Scalars, ExtensionFixture.Version, [ExtensionFixture.Scalar("app_one")]));
        const string catalog = "SELECT extension_name, loaded, experimental FROM information_schema.extensions WHERE extension_name IN ('alpha', 'beta') ORDER BY extension_name";
        var allowed = Database.Create(manifest.WithPolicy(ExtensionFixture.Policy()));
        await Assert.That(await ExtensionFixture.TextAsync(allowed.Current, catalog)).IsEqualTo("alpha,False,True;beta,False,False");
        _ = await allowed.ExecuteSqlAsync(Load, CancellationToken.None);
        await Assert.That(await ExtensionFixture.TextAsync(allowed.Current, Call)).IsEqualTo("1");
        var disabled = Database.Create(manifest.WithPolicy(new([], new Dictionary<string, string>(), long.MaxValue, int.MaxValue) { AllowExperimental = false }));
        await Assert.That(await ExtensionFixture.TextAsync(disabled.Current, catalog)).IsEqualTo("alpha,False,True;beta,False,False");
        await RefusedAsync(async () => await disabled.ExecuteSqlAsync(Load, CancellationToken.None), ExtensionPhase.Activation);
        await Assert.That(await ExtensionFixture.TextAsync(disabled.Current, State)).IsEqualTo("False,PolicyDenied");
        await RefusedAsync(async () => await ExtensionFixture.TextAsync(disabled.Current, Call), ExtensionPhase.Binding);
        await RefusedAsync(async () => await ExtensionFixture.TextAsync(disabled.Current, "SELECT * FROM app_alpha()"), ExtensionPhase.Binding);
        _ = await disabled.ExecuteSqlAsync("LOAD beta", CancellationToken.None);
        await Assert.That(await ExtensionFixture.TextAsync(disabled.Current, "SELECT app_beta() AS value, 'app_alpha()' AS text")).IsEqualTo("1,app_alpha()");
        await RefusedAsync(async () => await ExtensionFixture.TextAsync(disabled.Current, "SELECT app_beta() + app_alpha() AS value"), ExtensionPhase.Binding);

        static async Task RefusedAsync(Func<Task> run, ExtensionPhase phase)
        {
            var error = await Assert.That(run).Throws<ExtensionException>();
            await Assert.That(error!.Code).IsEqualTo(ExtensionErrorCode.ExperimentalDisabled);
            await Assert.That(error.Phase).IsEqualTo(phase);
            await Assert.That(error.Message).Contains(Preview).And.Contains("AllowExperimental");
        }
    }

    /// <summary>Public exception constructors carry no identity, and such an error from a callback is not trusted.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ExceptionConstructors()
    {
        var inner = new InvalidOperationException();
        await Assert.That(new ExtensionException().Code).IsEqualTo(ExtensionErrorCode.Unspecified);
        await Assert.That(new ExtensionException("text").Message).IsEqualTo("text");
        await Assert.That(new ExtensionException("text", inner).InnerException).IsSameReferenceAs(inner);
        var sanitized = ExtensionException.Sanitize(new ExtensionException(ExtensionFixture.Secret), Alpha, ExtensionPhase.Execution);
        await Assert.That(sanitized.Message).DoesNotContain(ExtensionFixture.Secret);
        await Assert.That(ExtensionException.Sanitize(sanitized, Beta, ExtensionPhase.Execution)).IsSameReferenceAs(sanitized);
        var plain = new ExtensionException(ExtensionFixture.Secret);
        SqlDiagnostic.Attach(plain, "SELECT 1");
        await Assert.That(SqlDiagnostic.Get(plain)!.Message).DoesNotContain(ExtensionFixture.Secret);
    }

    /// <summary>Creates an aggregate whose accumulation fails.</summary>
    /// <returns>Aggregate registration.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static ApplicationAggregateFunction FailingAggregate() => ApplicationAggregateFunction.Create<Total>(
        "app_sum",
        ([typeof(int)], typeof(int)),
        static () => new(),
        static (_, _, _) => throw new InvalidOperationException(ExtensionFixture.Secret),
        static (left, _, _) => left.Value++,
        static (_, _) => null,
        (ScalarNullHandling.Strict, ScalarVolatility.Immutable));

    /// <summary>Mutable aggregate state.</summary>
    private sealed class Total : IDisposable
    {
        /// <summary>Gets or sets the sum.</summary>
        internal int Value { get; set; }

        /// <inheritdoc/>
        public void Dispose() => Value = 0;
    }

    /// <summary>Counts disposals.</summary>
    private sealed class Resource : IAsyncDisposable
    {
        /// <summary>Gets a value indicating whether disposal fails.</summary>
        internal bool Fails { get; init; }

        /// <summary>Gets the number of disposals.</summary>
        internal int Disposals { get; private set; }

        /// <inheritdoc/>
        public ValueTask DisposeAsync()
        {
            Disposals++;
            return Fails ? ValueTask.FromException(new InvalidOperationException(ExtensionFixture.Secret)) : ValueTask.CompletedTask;
        }
    }
}
