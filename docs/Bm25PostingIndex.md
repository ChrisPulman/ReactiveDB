# Positional ranked snapshots

The internal posting index copies keyed token sequences and rejects duplicate document keys. Empty documents participate in corpus counts and average length. Terms use ordinal comparison; callers supply normalized tokens.

Search accepts terms as singleton phrases and phrases as adjacent token sequences, with conjunctive or disjunctive matching. Scores are positive and sort descending, with insertion order breaking ties. Each phrase contributes log10(1 + (N - df + 0.5)/(df + 0.5)) times tf*(k1+1)/(tf+k1*(1-b+b*length/averageLength)). Defaults belong to callers; all calls explicitly supply cancellation, k1 and b.
