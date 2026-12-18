# Internal spatial join

SpatialJoin.Execute streams probe rows against a SpatialEnvelopeIndex snapshot. Inclusive envelope intersection prunes candidates before the supplied exact predicate runs. The predicate must imply envelope intersection; disjoint predicates cannot use this pruning strategy.

Pairs follow probe enumeration order, then indexed horizontal packing order. Equal horizontal bounds retain snapshot insertion order. Duplicate probes retain their multiplicity. The full output is never buffered; each probe search buffers only candidate keys. Cancellation is checked before probing and on both sides of each callback. Callback exceptions propagate and enumeration disposal releases the probe enumerator.
