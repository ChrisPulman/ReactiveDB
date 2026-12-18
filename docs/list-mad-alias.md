# Median absolute deviation

LIST_MAD and ARRAY_MAD compute the median of absolute distances from the continuous median. Null children are ignored; empty, null and all-null lists return null. ARRAY_AGGREGATE and ARRAY_AGGR accept 'mad' with the same behavior. Grouped MAD and reductions of LIST(x) agree.

Integral distances are computed before conversion to double; decimal inputs preserve decimal results. DATE, TIME and TIMESTAMP inputs produce a nonnegative interval.
