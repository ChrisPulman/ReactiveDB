# Internal spatial join

SpatialJoin.Execute streams probe rows against a SpatialEnvelopeIndex snapshot. Inclusive envelope intersection prunes candidates before the supplied exact predicate runs. The predicate must imply envelope intersection; disjoint predicates cannot use this pruning strategy.

Pairs follow probe enumeration order, then indexed horizontal packing order. Equal horizontal bounds retain snapshot insertion order. Duplicate probes retain their multiplicity. Each enumeration reuses a private list of packed positions, clearing it before every probe. Its capacity grows with the largest candidate set seen so far. Matching pairs stream directly to the caller. Cancellation is checked before probing and on both sides of each callback. Callback exceptions propagate and enumeration disposal releases the probe enumerator.
