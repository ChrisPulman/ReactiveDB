// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Guides;

namespace ReactiveDB.UI.Tests.Features.Guides;

/// <summary>Answers of tasks over the small shop. Every source that offers the task has to return the same rows.</summary>
internal static class GuideCases
{
    /// <summary>Sources that calculate quantiles between two values.</summary>
    private const SqlFlavor Exact = SqlFlavor.Native | SqlFlavor.PostgreSql;

    /// <summary>Sources that return the value at the position.</summary>
    private const SqlFlavor Placed = SqlFlavor.Sqlite | SqlFlavor.MySql;

    /// <summary>Two added columns.</summary>
    private const int Both = 2;

    /// <summary>Columns that a comparison adds.</summary>
    private const int Compared = 3;

    /// <summary>Gets the cases that read.</summary>
    internal static IReadOnlyList<GuideCase> All { get; } =
    [
        new("pivot: table=sales; across=status; group=city_id; total=Sum; value=amount", "1|20.5|50;2|NULL|5.25"),
        new("pivot: table=sales; across=sold; acrossPeriod=month; group=city_id", "1|2|1|0;2|1|1|1"),
        new("pivot: table=sales; across=status; heads=paid; group=day; period=quarter", "2024-01-01|3;2024-10-01|0"),
        new("unpivot: table=cities; kept=id; parts=name, country", "1|country|Portugal;1|name|Lisbon;2|country|Czechia;2|name|Prague;3|country|NULL;3|name|Oslo"),
        new(
            "unpivot: table=sales; kept=id; parts=quantity, amount",
            "1|amount|10;1|quantity|1;2|amount|20.5;2|quantity|2;3|amount|5.25;3|quantity|4;4|amount|40;4|quantity|1;5|amount|8;5|quantity|3;6|amount|NULL;6|quantity|5"),
        new("subtotals: table=sales; parts=status, city_id", "|2|1;|All|1;All|All|6;open|1|1;open|2|1;open|All|2;paid|1|2;paid|2|1;paid|All|3"),
        new("subtotals: table=sales; parts=status, city_id; levels=For each column alone", "|All|1;All|1|3;All|2|3;All|All|6;open|All|2;paid|All|3"),
        new("subtotals: table=sales; parts=status; total=Sum; value=quantity; levels=For every combination of groups", "|3;All|16;open|7;paid|6"),
        new("histogram: table=sales; value=quantity; parts=2", "1|3|3;3|5|3"),
        new("histogram: table=sales; value=amount; parts=3", "5.25|16.8333|3;16.8333|28.4167|1;28.4167|40|1"),
        new("quantiles: table=sales; value=quantity", "6|1|1.25|2.5|3.75|5|2.6667") { Flavors = Exact },
        new("quantiles: table=sales; value=quantity", "6|1|1|2|4|5|2.6667") { Flavors = Placed },
        new("quantiles: table=sales; value=quantity; group=city_id", "1|3|1|1|1|1.5|2|1.3333;2|3|3|3.5|4|4.5|5|4") { Flavors = Exact },
        new("quantiles: table=sales; value=quantity; group=city_id", "1|3|1|1|1|2|2|1.3333;2|3|3|3|4|5|5|4") { Flavors = Placed },
        new("correlation: table=sales; other=quantity; value=amount", "5|-0.6505|-7.0956|32.3603|0.4232"),
        new("correlation: table=sales; other=quantity; value=amount; group=city_id", "1|3|-0.1707|-4.5|29.5|0.0291;2|2|-1|-2.75|16.25|1"),
        new("running-total: table=sales; value=quantity; order=day; group=city_id", "1|1;2|3;4|4;3|4;5|7;6|12", 1),
        new("running-total: table=sales; value=amount; order=sold", "1|10;2|30.5;3|35.75;4|75.75;5|83.75;6|83.75", 1),
        new("moving-average: table=sales; value=quantity; order=day; count=2", "1|1;2|1.5;3|3;4|2.5;5|2;6|4", 1),
        new("top-per-group: table=sales; group=city_id; count=1; order=amount", "4|1;5|1", 1),
        new("top-per-group: table=sales; group=city_id; count=2; order=sold; direction=Smallest or earliest", "1|1;2|2;3|1;5|2", 1),
        new("rank: table=sales; order=quantity", "6|1;3|2;5|3;2|4;1|5;4|5", 1),
        new("rank: table=sales; order=quantity; ties=get different places: 1, 2, 3; group=city_id; direction=Smallest or earliest", "1|1;4|2;2|3;5|1;3|2;6|3", 1),
        new("rank: table=sales; order=quantity; ties=share a place: 1, 1, 2", "6|1;3|2;5|3;2|4;1|5;4|5", 1),
        new("compare-previous: table=sales; value=quantity; order=sold", "1|NULL|NULL|NULL;2|1|1|100;3|2|2|100;4|4|-3|-75;5|1|2|200;6|3|2|66.6667", Compared),
        new("fill-dates: table=sales; order=day; period=quarter", "2024-01-01|5;2024-04-01|0;2024-07-01|0;2024-10-01|1"),
        new("fill-dates: table=sales; order=sold; period=quarter; total=Average; value=quantity", "2024-01-01|2.2;2024-04-01|NULL;2024-07-01|NULL;2024-10-01|5"),
        new("time-slots: table=sales; order=sold; slot=12 hours; group=city_id", "2024-01-05|1|1;2024-01-20|1|1;2024-01-31 12:00:00|2|1;2024-03-02|1|1;2024-03-02|2|1;2024-12-30 12:00:00|2|1"),
        new(
            "time-slots: table=sales; order=sold; slot=30 minutes; total=Sum; value=quantity",
            "2024-01-05 08:30:00|1;2024-01-20 09:00:00|2;2024-01-31 23:30:00|4;2024-03-02 08:30:00|1;2024-03-02 10:00:00|3;2024-12-30 12:00:00|5"),
        new("nearest-time: table=sales; order=sold; other=sales; otherTime=day; match=city_id; otherMatch=city_id; taken=id", "1|1;2|2;3|3;4|4;5|5;6|6", 1),
        new("search-text: words=FOX; table=notes; parts=title, body", "1|[Fox]es … The quick brown fox jumps over the lazy dog.") { Flavors = Placed },
        new("search-text: words=lazy dog; table=notes; parts=body", "1|The quick brown fox jumps over the [lazy] dog.") { Flavors = Placed },
        new("search-text: words=dogs jump; table=notes; parts=body; order=title", "Foxes|quick brown fox [jumps] over the lazy [dog].|0.0952") { Flavors = SqlFlavor.PostgreSql },
        new("search-text: words=LAZY dog; table=notes; parts=title, body", "1|es … The quick brown fox jumps over the [lazy] dog.|0.72") { Flavors = SqlFlavor.Native },
        new(
            "search-text: words=call fox cat; match=any of the words; table=notes; parts=body",
            "1|The quick brown [fox] jumps over the lazy dog.|1;2|Write to ann@example.org or [call] 555 123.|1") { Flavors = Placed },
        new(
            "search-text: words=write jumping calls; match=any of the words; table=notes; parts=body",
            "2|[Write] to ann@example.org or [call] 555 123.|0.0405;1|quick brown fox [jumps] over the lazy dog.|0.0203") { Flavors = SqlFlavor.PostgreSql },
        new(
            "search-text: words=call fox cat; match=any of the words; table=notes; parts=body",
            "1|The quick brown [fox] jumps over the lazy dog.|0.35;2|Write to ann@example.org or [call] 555 123.|0.35") { Flavors = SqlFlavor.Native },
        new("search-text: words=fox & dog; table=notes; parts=body", "1|The quick brown [fox] jumps over the lazy dog.|0.71") { Flavors = SqlFlavor.Native },
        new("extract-pattern: table=notes; column=body", "2|ann@example.org", 1) { Flavors = SqlFlavor.Native | SqlFlavor.PostgreSql | SqlFlavor.MySql },
        new("extract-pattern: table=notes; column=body; kind=My own pattern; pattern=call ([0-9]+); matching=no", "1|NULL;2|555;3|NULL", 1) { Flavors = Exact },
        new("extract-pattern: table=notes; column=body; kind=Number", "2|555", 1),
        new("split-text: table=notes; column=tags; parts=id", "1|animals;1|\"fast\";2|people"),
        new("split-text: table=notes; column=body; separator=\"; parts=id", "1|The quick brown fox jumps over the lazy dog.;2|Write to ann@example.org or call 555 123."),
        new("combine-text: table=people; column=name; group=(none)", "4|Ann, Bo, Cy, Di"),
        new("combine-text: table=people; column=name; group=boss_id; separator=/", "NULL|1|Ann;1|2|Bo/Cy;2|1|Di") { Flavors = Placed },
        new("combine-text: table=people; column=name; group=boss_id; separator=/", "1|2|Bo/Cy;2|1|Di;NULL|1|Ann") { Flavors = Exact },
        new("flatten-json: table=notes; column=doc; values=name, age, address.city, \"zip code\"", "1|Ann|31|Oslo|NULL;2|Bo|25|NULL|N-0150;3|NULL|NULL|NULL|NULL"),
        new("flatten-json: table=notes; column=doc; list=element of items; values=name; items=sku, n", "1|Ann|a1|2;1|Ann|b2|1.5"),
        new("flatten-json: table=notes; column=doc; list=element of tags; values=", "1|x;1|y"),
        new("nearby-places: table=places; by=name; row=Oslo", "1|0;3|36.0871", 1),
        new("nearby-places: table=places; kind=coordinates; latitude=60; longitude=8; radius=200", "3|126.1459;1|153.4168;2|154.3274", 1),
        new("nearby-places: table=stops; by=name; row=Lisbon; otherRow=Oslo", "1|0;2|36.2013", 1) { Flavors = SqlFlavor.Native },
        new("points-in-area: table=places; areas=zones; areaName=name", "1|South Norway;1|Oslo region;2|South Norway;3|South Norway;3|Oslo region", 1),
        new("points-in-area: table=stops; areas=zones; areaName=name; kind=number of points in each area", "Oslo region|2;South Norway|2;Sea|0"),
        new("points-in-area: table=stops; areas=zones; kind=points outside every area", "3|Lisbon|POINT (-9.1400000000000006 38.719999999999999)"),
        new("along-route: table=routes", "1|POINT (5 0)|0|5;2|POINT (0 4)|4|0", Compared),
        new("along-route: table=routes; kind=a part of the route; share=25; end=50", "1|LINESTRING (2.5 0, 5 0)|2.5;2|LINESTRING (0 2, 0 4)|2", Both),
        new("along-route: table=routes; kind=where a place lies on the route; latitude=1; longitude=5", "1|50|POINT (5 0)|110.5744;2|100|POINT (4 4)|349.8722", Compared),
        new("similar-rows: table=colors; by=name; row=red; count=2", "2|0.0061;3|1", 1),
        new("similar-rows: table=colors; by=id; row=1; kind=distance; count=1", "2|0.1414", 1),
        new("number-gaps: table=tickets; number=number", "3|4|2;7|8|2"),
        new("number-gaps: table=tickets; number=number; kind=unbroken ranges", "1|2|2;5|6|2;9|9|1"),
        new("number-gaps: table=tickets; number=number; group=batch", "a|3|4|2;b|7|8|2"),
        new("hierarchy: table=people; label=name", "Ann|1|Ann|1|NULL;Ann > Bo|2|Bo|2|1;Ann > Bo > Di|3|Di|4|2;Ann > Cy|2|Cy|3|1"),
        new("find-duplicates: table=tickets; same=number, email", "9|y@a.org|2|5|6"),
    ];
}
