# Time with offset

TimeWithOffset stores exact local microseconds and a fixed offset east of UTC. Local values range from midnight through 24:00:00, inclusive; offsets range from -15:59:59 through +15:59:59.

Parse and TryParse accept an invariant clock followed by a signed offset. ToString emits six fractional digits and an offset with seconds. Equality preserves both components. Comparison uses signed UTC-adjusted time without day wrapping and orders larger offsets first when UTC times match.

ComparisonKeyVersion is 1. ComparisonKey packs local microseconds plus (57599 minus offset seconds) times 1000000 above 24 low bits containing 57599 minus offset seconds.
