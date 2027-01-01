using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace KittyList.Core;

/// <param name="DataCenterId">Worlds with the same number can be visited without logging out.</param>
/// <param name="DataCenter">The name players use, which can differ within the same number.</param>
public sealed record WorldInfo(uint Id, string Name, uint DataCenterId, string DataCenter);

/// <summary>Reads addresses people type ("Gilgamesh LB w5 p32") and paw codes shared between users.</summary>
public static partial class AddressText
{
    private const string Prefix = "PAW1.";
    private const int MaxCodeLength = 2048;

    [GeneratedRegex(@"(?<![a-z])w(?:ard)?\s*[.:#]?\s*(\d{1,2})(?!\d)", RegexOptions.IgnoreCase)]
    private static partial Regex WardRegex();

    [GeneratedRegex(@"(?<![a-z])p(?:lot)?\s*[.:#]?\s*(\d{1,2})(?!\d)", RegexOptions.IgnoreCase)]
    private static partial Regex PlotRegex();

    [GeneratedRegex(@"(?<![a-z])(?:apartment|apt|room|a)\s*[.:#]?\s*(\d{1,2})(?!\d)", RegexOptions.IgnoreCase)]
    private static partial Regex ApartmentRegex();

    [GeneratedRegex(@"(?<!\d)(\d{1,2})\s*[-/]\s*(\d{1,2})(?!\d)")]
    private static partial Regex DashRegex();

    /// <summary>Copies whatever it can find in <paramref name="text"/> into the card and returns what's still missing.</summary>
    public static List<string> ReadInto(KittyCard card, string text, IEnumerable<WorldInfo> worlds)
    {
        var missing = new List<string>();

        var world = worlds.OrderByDescending(w => w.Name.Length)
                          .FirstOrDefault(w => Regex.IsMatch(text, $@"(?<!\w){Regex.Escape(w.Name)}(?!\w)", RegexOptions.IgnoreCase));
        if (world != null) card.World = world.Id;
        else missing.Add("world");

        var district = FindDistrict(text);
        if (district is { } d) card.District = d;
        else missing.Add("district");

        var ward = Number(WardRegex(), text);
        var plot = Number(PlotRegex(), text);
        var apartment = Number(ApartmentRegex(), text);
        if (ward == null && plot == null && apartment == null && DashRegex().Match(text) is { Success: true } dash)
        {
            ward = int.Parse(dash.Groups[1].Value);
            plot = int.Parse(dash.Groups[2].Value);
        }

        if (ward is >= 1 and <= 30) card.Ward = ward.Value;
        else missing.Add("ward");

        // Plot first, because "plot 32 room 12" is a room in an FC house.
        if (plot is >= 1 and <= 60)
        {
            card.IsApartment = false;
            card.Plot = plot.Value;
        }
        else if (apartment is >= 1 and <= 90)
        {
            card.IsApartment = true;
            card.Apartment = apartment.Value;
            card.Subdivision = Regex.IsMatch(text, @"(?<![a-z])(?:sub|wing\s*2(?!\d))", RegexOptions.IgnoreCase);
        }
        else
        {
            missing.Add("plot or apartment");
        }

        card.MatchKindToAddress();
        return missing;
    }

    internal static District? FindDistrict(string text)
    {
        (string Pattern, District District)[] names =
        [
            (@"\bmist\b", District.Mist),
            (@"\blavender|\blav(?:\b|\s*beds)|\blb\b", District.LavenderBeds),
            (@"\bgob(?!lin)", District.Goblet), // Goblin is a world
            (@"\bshiro", District.Shirogane),
            (@"\bempy|\bemp\b", District.Empyreum),
        ];
        foreach (var (pattern, district) in names)
            if (Regex.IsMatch(text, pattern, RegexOptions.IgnoreCase)) return district;
        return null;
    }

    private static int? Number(Regex regex, string text) =>
        regex.Match(text) is { Success: true } m ? int.Parse(m.Groups[1].Value) : null;

    // ---- paw codes ---------------------------------------------------------------------------------

    private sealed record Shared(string N, int K, int C, uint W, int D, int R, bool A, int P, bool S, int E = 0, uint[]? X = null, string? F = null);

    /// <summary>Notes, birthdays, visit counts, other dens and the owner of a shared estate are private, so they never go into a code.</summary>
    public static string ToCode(KittyCard c)
    {
        var shared = new Shared(c.Name, (int)c.Kind, (int)c.Coat, c.World, (int)c.District, c.Ward, c.IsApartment, c.IsApartment ? c.Apartment : c.Plot, c.Subdivision, (int)c.FriendEstate, Labels.IsCustom(c.Coat) ? c.Colours.Pack() : null, c.Kind is CardKind.Friend or CardKind.FreeCompany && c.FriendName.Length > 0 ? c.FriendName : null);
        return Prefix + Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(shared));
    }

    public static bool TryReadCode(string? text, out KittyCard card)
    {
        card = new KittyCard();
        text = (text ?? "").Trim();
        if (!text.StartsWith(Prefix, StringComparison.Ordinal) || text.Length > MaxCodeLength) return false;
        try
        {
            var s = JsonSerializer.Deserialize<Shared>(Encoding.UTF8.GetString(Convert.FromBase64String(text[Prefix.Length..])));
            if (s == null) return false;
            card = new KittyCard
            {
                Name = s.N, Kind = (CardKind)s.K, Coat = (Coat)s.C, World = s.W, District = (District)s.D, Ward = s.R,
                IsApartment = s.A, Subdivision = s.S, Plot = s.A ? 1 : s.P, Apartment = s.A ? s.P : 1,
                FriendEstate = (EstateKind)s.E,
                Colours = CustomColours.Unpack(s.X),
                FriendName = s.F ?? "",
            };
            card.Tidy();
            if (card.Kind == CardKind.Mine) card.Kind = CardKind.Friend; // "my place" is your friend's place once shared
            return true;
        }
        catch (Exception e) when (e is FormatException or JsonException)
        {
            return false;
        }
    }
}
