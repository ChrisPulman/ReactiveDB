// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Registers signatures for list and array scalar functions.</summary>
internal static class SqlSignaturesLists
{
    /// <summary>Polymorphic list parameter.</summary>
    private const string List = "list:ANY";

    /// <summary>Polymorphic item parameter.</summary>
    private const string Item = "item:ANY";

    /// <summary>Polymorphic result.</summary>
    private const string Any = "ANY";

    /// <summary>Index parameter.</summary>
    private const string Index = "index:BIGINT";

    /// <summary>Integral result.</summary>
    private const string Integer = "INTEGER";

    /// <summary>Integral sequence result.</summary>
    private const string BigIntList = "BIGINT[]";

    /// <summary>Sort aliases.</summary>
    private const string Sort = "list_sort array_sort";

    /// <summary>Grade aliases.</summary>
    private const string Grade = "list_grade_up array_grade_up grade_up";

    /// <summary>Sequence aliases.</summary>
    private const string Sequence = "range generate_series";

    /// <summary>Ordering parameter.</summary>
    private const string Direction = "direction:VARCHAR";

    /// <summary>Null placement parameter.</summary>
    private const string NullOrder = "null_order:VARCHAR";

    /// <summary>Registers supported list signatures.</summary>
    /// <param name="registry">Destination registry.</param>
    internal static void Register(SqlSignatureRegistry registry)
    {
        Access(registry);
        Collections(registry);
        Ordering(registry);
        Sequences(registry);
    }

    /// <summary>Registers list access and membership functions.</summary>
    /// <param name="registry">Destination registry.</param>
    private static void Access(SqlSignatureRegistry registry)
    {
        registry.Scalar("array_length list_count", Integer, List);
        registry.Scalar("array_length", Integer, List, "dimension:INTEGER");
        registry.Scalar("list_extract list_element array_extract", Any, List, Index);
        registry.Scalar("list_has array_has list_contains array_contains", "BOOLEAN", List, Item);
        registry.Scalar("list_position list_indexof array_position array_indexof", Integer, List, Item);
        registry.Scalar("list_has_any array_has_any list_has_all array_has_all", "BOOLEAN", List, "other:ANY");
        registry.Scalar("list_select array_select", Any, List, "indices:ANY");
        registry.Scalar("list_where array_where", Any, List, "mask:ANY");
    }

    /// <summary>Registers collection manipulation functions.</summary>
    /// <param name="registry">Destination registry.</param>
    private static void Collections(SqlSignatureRegistry registry)
    {
        registry.Scalar("list_reverse array_reverse flatten array_pop_back array_pop_front", Any, List);
        registry.Scalar("list_distinct array_distinct", Any, List);
        registry.Scalar("list_unique array_unique", Integer, List);
        registry.Scalar("list_intersect array_intersect", Any, List, "other:ANY");
        registry.Scalar("list_append array_append array_push_back array_push_front", Any, List, Item);
        registry.Scalar("list_prepend array_prepend", Any, Item, List);
        registry.Scalar("list_resize array_resize", Any, List, "size:BIGINT");
        registry.Scalar("list_resize array_resize", Any, List, "size:BIGINT", "fill:ANY");
        registry.Scalar("list_slice array_slice", Any, List, "begin:BIGINT", "end:BIGINT");
        registry.Scalar("list_slice array_slice", Any, List, "begin:BIGINT", "end:BIGINT", "step:BIGINT");
        registry.Scalar("array_to_string", "VARCHAR", List, "separator:VARCHAR");
        registry.Scalar("array_to_string_comma_default", "VARCHAR", List);
    }

    /// <summary>Registers ordering and grade functions.</summary>
    /// <param name="registry">Destination registry.</param>
    private static void Ordering(SqlSignatureRegistry registry)
    {
        registry.Scalar(Sort, Any, List);
        registry.Scalar(Sort, Any, List, Direction);
        registry.Scalar(Sort, Any, List, Direction, NullOrder);
        registry.Scalar("list_reverse_sort array_reverse_sort", Any, List);
        registry.Scalar("list_reverse_sort array_reverse_sort", Any, List, NullOrder);
        registry.Scalar(Grade, BigIntList, List);
        registry.Scalar(Grade, BigIntList, List, Direction);
        registry.Scalar(Grade, BigIntList, List, Direction, NullOrder);
    }

    /// <summary>Registers integral sequence and range functions.</summary>
    /// <param name="registry">Destination registry.</param>
    private static void Sequences(SqlSignatureRegistry registry)
    {
        const string stop = "stop:BIGINT";
        registry.Scalar(Sequence, BigIntList, stop);
        registry.Scalar(Sequence, BigIntList, "start:BIGINT", stop);
        registry.Scalar(Sequence, BigIntList, "start:BIGINT", stop, "step:BIGINT");
    }
}
