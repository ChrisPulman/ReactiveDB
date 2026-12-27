# Managed proximity graph

The graph takes an owned snapshot of finite input vectors. Each node stores up to the configured degree of nearest neighbors and one link to the next node in insertion order. The last link closes the ring, so all nodes are reachable. The seed selects the entry point. Insertion order breaks distance ties.

Construction compares each pair of vectors. For n vectors of dimension d and degree k, construction takes O(n²d + n² log(k + 1)) time and retains O(nd + nk) memory. Duplicate-key validation and temporary entry storage take O(n) additional space, and the reusable neighbor queue takes O(k). Construction and traversal check cancellation.

The candidateBreadth limit bounds the number of vector evaluations and temporary search storage. A full-corpus budget recovers the exact ranking. A smaller budget may miss neighbors. This single-layer graph has no persistence or SQL integration. SQL vector indexes use a layered graph with a faster construction, see [Persistent indexes](PersistentIndexes.md).

The benchmark fixture uses 256 two-dimensional points, degree 8, seed 0, breadth 64 and a result limit of five. The recall test compares all five keys in order against exact search for query [16, 1].

## Allocation measurements

The graph and exact index share the same input validation and snapshot routine. The graph validates queries directly and bounds initial search capacity by the smaller of the evaluation budget and the corpus size.

The .NET 11 in-process benchmark on the 256-point fixture used two warmups and six 150 ms measurement iterations. Graph search allocations fell from 6,240 B to 3,264 B per query. The revised graph averaged 3.58 µs and the exact search averaged 6.45 µs with 616 B allocated. These results describe one low-dimensional fixture under concurrent build load. The exact search remains the lower-allocation option on this fixture.
