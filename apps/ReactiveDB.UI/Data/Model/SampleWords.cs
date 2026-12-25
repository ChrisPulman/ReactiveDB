// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Model;

/// <summary>Invented people, places and texts.</summary>
internal static class SampleWords
{
    /// <summary>Gets first names.</summary>
    internal static IReadOnlyList<string> First { get; } =
    [
        "Ada", "Aiko", "Amir", "Ana", "Anton", "Bela", "Ben", "Carla", "Chen", "Clara", "Dario", "Dina", "Elif", "Emil", "Emma", "Farid", "Freya", "Grace", "Hana", "Hugo",
        "Ines", "Ivan", "Jan", "Jonas", "Kira", "Lars", "Lena", "Leo", "Lucia", "Maja", "Marco", "Maya", "Milan", "Nadia", "Nils", "Noor", "Olga", "Omar", "Paula", "Pedro",
        "Priya", "Rafael", "Rosa", "Sami", "Sofia", "Tariq", "Tessa", "Tom", "Vera", "Yuki",
    ];

    /// <summary>Gets family names.</summary>
    internal static IReadOnlyList<string> Last { get; } =
    [
        "Almeida", "Andersen", "Bauer", "Becker", "Bianchi", "Brown", "Castro", "Costa", "Dubois", "Eriksen", "Evans", "Ferrari", "Fischer", "Garcia", "Haas", "Hansen",
        "Ito", "Ivanova", "Jansen", "Kaya", "Keller", "Khan", "Kim", "Kowalski", "Larsen", "Lopez", "Martin", "Meyer", "Miller", "Moreau", "Nakamura", "Novak", "Okafor",
        "Olsen", "Patel", "Pereira", "Rossi", "Santos", "Sato", "Schmidt", "Silva", "Singh", "Smith", "Tanaka", "Taylor", "Virtanen", "Weber", "Wilson", "Wong", "Zhang",
    ];

    /// <summary>Gets cities with their countries.</summary>
    internal static IReadOnlyList<(string City, string Country)> Places { get; } =
    [
        ("Amsterdam", "Netherlands"), ("Athens", "Greece"), ("Bangkok", "Thailand"), ("Barcelona", "Spain"), ("Berlin", "Germany"), ("Bern", "Switzerland"), ("Bogota", "Colombia"),
        ("Boston", "United States"), ("Brisbane", "Australia"), ("Brussels", "Belgium"), ("Cairo", "Egypt"), ("Cape Town", "South Africa"), ("Chicago", "United States"),
        ("Copenhagen", "Denmark"), ("Dublin", "Ireland"), ("Hamburg", "Germany"), ("Hanoi", "Vietnam"), ("Helsinki", "Finland"), ("Istanbul", "Turkey"), ("Lagos", "Nigeria"),
        ("Lima", "Peru"), ("Lisbon", "Portugal"), ("London", "United Kingdom"), ("Lyon", "France"), ("Milan", "Italy"), ("Montreal", "Canada"), ("Mumbai", "India"),
        ("Nairobi", "Kenya"), ("Osaka", "Japan"), ("Oslo", "Norway"), ("Paris", "France"), ("Porto", "Portugal"), ("Prague", "Czechia"), ("Rome", "Italy"),
        ("Santiago", "Chile"), ("Seoul", "South Korea"), ("Singapore", "Singapore"), ("Stockholm", "Sweden"), ("Sydney", "Australia"), ("Tokyo", "Japan"), ("Toronto", "Canada"),
        ("Vienna", "Austria"), ("Warsaw", "Poland"), ("Zagreb", "Croatia"),
    ];

    /// <summary>Gets names of streets.</summary>
    internal static IReadOnlyList<string> Streets { get; } =
    [
        "Bridge Street", "Castle Road", "Church Lane", "Garden Street", "Harbor Road", "High Street", "Hill Road", "Lake Avenue", "Market Square", "Mill Lane", "Park Avenue",
        "River Road", "School Street", "Station Road", "Sunny Lane", "West Street",
    ];

    /// <summary>Gets second parts of company names.</summary>
    internal static IReadOnlyList<string> Companies { get; } = ["Bakery", "Consulting", "Design", "Electronics", "Foods", "Group", "Logistics", "Media", "Partners", "Systems", "Tools", "Travel"];

    /// <summary>Gets words for names of things and short texts.</summary>
    internal static IReadOnlyList<string> Words { get; } =
    [
        "amber", "autumn", "blue", "bright", "calm", "cedar", "clear", "cloud", "copper", "coral", "crisp", "early", "field", "forest", "garden", "gentle", "golden", "green",
        "harbor", "island", "ivory", "lake", "light", "maple", "meadow", "morning", "mountain", "north", "ocean", "olive", "paper", "pearl", "quiet", "river", "silver",
        "simple", "small", "snow", "spring", "stone", "summer", "sunny", "swift", "velvet", "warm", "willow", "winter", "wooden",
    ];
}
