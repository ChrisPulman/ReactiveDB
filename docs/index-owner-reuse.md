# Constant list lookup owners

Nonunique index probes reuse the first matched immutable owner set. Missing keys are ignored; subsequent groups are unioned with that set. Typed probe keys are deduplicated before lookup, so repeated list constants do not repeatedly union a group. Empty matches retain an empty candidate stream. Ordinary predicate evaluation and ordered output remain unchanged.

This avoids copying the first group into a new builder. Comparative allocation measurements are required before drawing performance conclusions.
