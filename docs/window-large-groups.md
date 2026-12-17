# Large GROUPS offsets

GROUPS frames count peer groups. Nonnegative integer offsets through Int64.MaxValue are accepted and clipped to the partition edges. Equal ordering keys belong to the same group. Values larger than the maximum partition size are normalized before frame evaluation to prevent arithmetic overflow.
