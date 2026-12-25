// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State;

/// <summary>
/// Returns memory to the operating system after large work: opening or closing a large database, an import, or queries that needed much memory.
/// The runtime keeps such memory for a long time otherwise. Unneeded objects are removed while the application keeps running. Compacting the memory
/// returns more of it, but stops the whole application for more than a second for each gigabyte in use. That happens at once when few objects remain,
/// when nobody uses the application for a while with more of them, and never with the largest databases.
/// </summary>
internal sealed class MemoryTrim : IDisposable
{
    /// <summary>Number of stored values from which a clean-up is worthwhile.</summary>
    internal const long ManyValues = 1_000_000;

    /// <summary>Used memory from which a clean-up is worthwhile after a source was opened or closed.</summary>
    internal const long LargeHeap = 128L * 1024 * 1024;

    /// <summary>Growth of the used memory from which a clean-up is worthwhile after queries.</summary>
    internal const long LargeGrowth = 256L * 1024 * 1024;

    /// <summary>Used memory up to which compacting takes so little time that nobody notices.</summary>
    internal const long QuickHeap = 256L * 1024 * 1024;

    /// <summary>Used memory up to which compacting takes about a second, which is short enough for a time without a user.</summary>
    internal const long AwayHeap = 1024L * 1024 * 1024;

    /// <summary>Used memory up to which compacting takes a few seconds, which needs a longer time without a user.</summary>
    internal const long LongAwayHeap = 4 * AwayHeap;

    /// <summary>Checks after which a collection counts as finished, whatever the runtime reports.</summary>
    internal const int LongestCollection = 30;

    /// <summary>
    /// Time after which a large heap is cleaned up again. The runtime keeps the arrays that it lends out, such as the one with the index of a database file,
    /// until they were unused for a minute.
    /// </summary>
    internal static readonly TimeSpan LateInterval = TimeSpan.FromSeconds(70);

    /// <summary>Time without a key or a movement of the pointer after which nobody seems to use the application.</summary>
    internal static readonly TimeSpan AwayTime = TimeSpan.FromSeconds(30);

    /// <summary>Time after which the user has probably left.</summary>
    internal static readonly TimeSpan LongAwayTime = TimeSpan.FromMinutes(5);

    /// <summary>Interval at which a waiting clean-up looks for a quiet moment.</summary>
    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(1);

    /// <summary>Clock of the application.</summary>
    private readonly TimeProvider _time;

    /// <summary>Memory to clean up.</summary>
    private readonly IObjectMemory _memory;

    /// <summary>Protects the state together with the timer.</summary>
    private readonly Lock _gate = new();

    /// <summary>Looks for a quiet moment while a clean-up waits.</summary>
    private readonly ITimer _timer;

    /// <summary>Number of running queries.</summary>
    private int _queries;

    /// <summary>Used memory after the last clean-up.</summary>
    private long _settled;

    /// <summary>Last sign of a user.</summary>
    private long _touched;

    /// <summary>Clean-up that waits.</summary>
    private CleanUp _waiting;

    /// <summary>Clean-up that began last.</summary>
    private CleanUp _current;

    /// <summary>Time without a user that the waiting clean-up needs.</summary>
    private TimeSpan _away;

    /// <summary>Whether unneeded objects are being removed.</summary>
    private bool _isCollecting;

    /// <summary>Last finished collection before the present one.</summary>
    private long _previous;

    /// <summary>Checks since the collection began.</summary>
    private int _checks;

    /// <summary>Initializes a new instance of the <see cref="MemoryTrim"/> class.</summary>
    /// <param name="time">Clock.</param>
    /// <param name="memory">Memory to clean up.</param>
    internal MemoryTrim(TimeProvider time, IObjectMemory memory)
    {
        _time = time;
        _memory = memory;
        _timer = time.CreateTimer(static state => ((MemoryTrim)state!).Check(), this, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    /// <summary>Gets the instance of the process.</summary>
    internal static MemoryTrim Shared { get; } = new(TimeProvider.System, new ProcessMemory());

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _timer.Dispose();

    /// <summary>Notes that somebody uses the application.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Touch() => Volatile.Write(ref _touched, _time.GetTimestamp());

    /// <summary>Marks a running query. A clean-up waits until every query has ended.</summary>
    /// <returns>A value to dispose when the query has ended.</returns>
    internal IDisposable BeginQuery()
    {
        _ = Interlocked.Increment(ref _queries);
        return new Query(this);
    }

    /// <summary>Requests a clean-up after a source was opened, if it needed much memory.</summary>
    internal void AfterOpening()
    {
        if (_memory.Used - Volatile.Read(ref _settled) > LargeHeap)
        {
            Request();
        }
    }

    /// <summary>Requests a clean-up after many values were imported.</summary>
    /// <param name="rows">Stored rows.</param>
    /// <param name="columns">Values in each row.</param>
    internal void AfterImport(long rows, int columns)
    {
        if (rows * columns > ManyValues)
        {
            Request();
        }
    }

    /// <summary>Requests a clean-up after a source was closed, if there is much to gain.</summary>
    internal void AfterClosing()
    {
        if (_memory.Used > LargeHeap)
        {
            Request();
        }
    }

    /// <summary>Ends a query and requests a clean-up when the last queries needed much memory.</summary>
    private void EndQuery()
    {
        if (Interlocked.Decrement(ref _queries) == 0 && _memory.Used - Volatile.Read(ref _settled) > LargeGrowth)
        {
            Request();
        }
    }

    /// <summary>Cleans up once, a moment later and when no query runs. Requests that arrive while one waits are joined.</summary>
    private void Request()
    {
        lock (_gate)
        {
            _waiting = CleanUp.First;
            if (!_isCollecting)
            {
                // The code that asks still holds what it has just closed or read.
                _ = _timer.Change(CheckInterval, CheckInterval);
            }
        }
    }

    /// <summary>Takes the next step of the waiting clean-up, unless a query runs.</summary>
    private void Check()
    {
        switch (Next())
        {
            case CleanUpStep.Collect:
            {
                _memory.Collect();
                break;
            }

            case CleanUpStep.Compact:
            {
                _memory.Compact();
                Volatile.Write(ref _settled, _memory.Used);
                break;
            }

            case CleanUpStep.Finish:
            {
                Finish();
                break;
            }

            default:
            {
                break;
            }
        }
    }

    /// <summary>Selects the next step.</summary>
    /// <returns>The step, or <see cref="CleanUpStep.None"/> while it has to wait.</returns>
    private CleanUpStep Next()
    {
        lock (_gate)
        {
            if (Volatile.Read(ref _queries) != 0)
            {
                return CleanUpStep.None;
            }

            if (_isCollecting)
            {
                return HasCollected() ? CleanUpStep.Finish : CleanUpStep.None;
            }

            if (_waiting is CleanUp.None || (_waiting is CleanUp.Away && _time.GetElapsedTime(Volatile.Read(ref _touched)) < _away))
            {
                return CleanUpStep.None;
            }

            (_current, _waiting) = (_waiting, CleanUp.None);
            if (_current is CleanUp.Away)
            {
                _ = _timer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
                return CleanUpStep.Compact;
            }

            _isCollecting = true;
            _previous = _memory.Finished;
            _checks = 0;
            return CleanUpStep.Collect;
        }
    }

    /// <summary>Releases the memory that the first collection has emptied, and decides whether another clean-up follows.</summary>
    private void Finish()
    {
        var isSmall = _memory.Used <= QuickHeap;
        if (isSmall)
        {
            _memory.Compact();
        }
        else
        {
            _memory.Collect();
        }

        var used = _memory.Used;
        Volatile.Write(ref _settled, used);
        lock (_gate)
        {
            if (_waiting is not CleanUp.None)
            {
                return;
            }

            _waiting = _current switch
            {
                _ when isSmall => CleanUp.None,
                CleanUp.First => CleanUp.Late,
                _ => used <= LongAwayHeap ? CleanUp.Away : CleanUp.None,
            };
            _away = used <= AwayHeap ? AwayTime : LongAwayTime;
            var (due, period) = _waiting switch
            {
                CleanUp.Late => (LateInterval, CheckInterval),
                CleanUp.Away => (CheckInterval, CheckInterval),
                _ => (Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan),
            };
            _ = _timer.Change(due, period);
        }
    }

    /// <summary>Checks whether the first collection has finished.</summary>
    /// <returns>Whether the clean-up can go on.</returns>
    private bool HasCollected()
    {
        _checks++;
        if (_memory.Finished == _previous && _checks < LongestCollection)
        {
            return false;
        }

        _isCollecting = false;
        return true;
    }

    /// <summary>One running query.</summary>
    /// <param name="owner">Clean-up that waits for it.</param>
    private sealed class Query(MemoryTrim owner) : IDisposable
    {
        /// <summary>Whether the query has ended.</summary>
        private int _hasEnded;

        /// <inheritdoc/>
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _hasEnded, 1) == 0)
            {
                owner.EndQuery();
            }
        }
    }
}
