# Median absolute deviation

Use MAD(value) for a numeric aggregate or window expression. LIST_MAD(values) and LIST_AGGREGATE(values, 'mad') evaluate the same statistic on one list. Null observations are ignored. Empty or all-null inputs return null. A singleton returns zero.

The statistic is the median of the absolute distance of each observation from the median of the original observations. Decimal inputs retain decimal arithmetic. Other numeric inputs produce double precision values. The current implementation retains observations in memory and does not support temporal operands.
