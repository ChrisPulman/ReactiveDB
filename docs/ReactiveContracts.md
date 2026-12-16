# Reactive observation guarantees

Table and database watches yield a consistent snapshot and then wait for a change. Each subscriber enumerates independently. The current snapshot is read when enumeration advances. Slow subscribers can skip intermediate versions and receive the latest available snapshot.

A watch does not allocate a queue containing every commit for each subscriber. Snapshots retained by application code remain live until that code releases them. A slow application can therefore retain data by keeping historical snapshots. Version coalescing does not impose a fixed bound on application-retained memory.

Cancellation ends the affected enumeration with an operation cancellation exception. It does not cancel other subscribers or reverse a published commit. Dispose each enumerator when observation ends. Closing a file-backed database completes its pending watches.

ReactiveContractTests checks a slow table observer across a burst of sixteen commits while another observer sees each commit, historical snapshot stability and cancellation isolation for file-backed observers. Existing DatabaseTests.AtomicTransfer checks catalog notification and multi-table snapshot atomicity. These checks do not establish every signal adapter delivery contract or sustained resource capacity. Those parts of R11 remain open.
