using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace KittyList.Core;

/// <summary>Saved by number, so add new ones at the end.</summary>
public enum EstateKind { Unknown, Private, Apartment, FreeCompany, Shared }

public sealed record Estate(EstateKind Kind, District District, int Ward, bool IsApartment, int Number, bool Subdivision)
{
    public void ApplyTo(KittyCard card)
    {
        // Still a friend's card, even when the address is their FC house.
        card.Kind = CardKind.Friend;
        card.FriendEstate = this.Kind;
        card.DenOwner = "";
        card.District = this.District;
        card.Ward = this.Ward;
        card.IsApartment = this.IsApartment;
        card.Subdivision = this.IsApartment && this.Subdivision;
        if (this.IsApartment) card.Apartment = this.Number;
        else card.Plot = this.Number;
    }

    public string Label => this.Kind switch
    {
        EstateKind.Private => "Their house",
        EstateKind.Apartment => "Their apartment",
        EstateKind.FreeCompany => "Their FC house",
        _ => $"Ward {this.Ward}, plot {this.Number}",
    };
}

/// <summary>
/// Reads the lines shown in the game's Estate Teleportation window (English client), for example:
/// "Plot 12, 5th Ward, The Goblet (Small)" or "The Topmast Wing 2 Room #14, 5th Ward, Mist".
/// </summary>
public static partial class EstateText
{
    [GeneratedRegex(@"\bPlot\s+(\d{1,2}),\s*(\d{1,2})(?:st|nd|rd|th)\s+Ward,\s*(.+)", RegexOptions.IgnoreCase)]
    private static partial Regex HouseRegex();

    [GeneratedRegex(@"\bWing\s+([12])\s*Room\s*#\s*(\d{1,2}),\s*(\d{1,2})(?:st|nd|rd|th)\s+Ward,\s*(.+)", RegexOptions.IgnoreCase)]
    private static partial Regex ApartmentRegex();

    /// <summary>Everything found, best guess first: their own house, then an apartment, then the FC house.</summary>
    public static List<Estate> Read(IEnumerable<string> lines)
    {
        var labels = new List<EstateKind>();
        var found = new List<Estate>();
        foreach (var line in lines)
        {
            if (LabelOf(line.Trim()) is { } label) labels.Add(label);
            else if (ReadAddress(line) is { } estate) found.Add(estate);
        }

        // Each address has its own label, in the same order. If they don't line up, don't guess whose house it is.
        if (labels.Count == found.Count)
            found = found.Select((e, i) => e.IsApartment == (labels[i] == EstateKind.Apartment) ? e with { Kind = labels[i] } : e).ToList();

        return found.Distinct().OrderBy(e => e.Kind == EstateKind.Unknown ? 99 : (int)e.Kind).ToList();
    }

    private static EstateKind? LabelOf(string line) => line.ToLowerInvariant() switch
    {
        "private estate" => EstateKind.Private,
        "apartment" or "apartments" => EstateKind.Apartment,
        "free company estate" => EstateKind.FreeCompany,
        _ => null,
    };

    private static Estate? ReadAddress(string line)
    {
        if (ApartmentRegex().Match(line) is { Success: true } a)
            return Make(EstateKind.Apartment, a.Groups[4].Value, a.Groups[3].Value, true, a.Groups[2].Value, 90, a.Groups[1].Value == "2");
        if (HouseRegex().Match(line) is { Success: true } h)
            return Make(EstateKind.Unknown, h.Groups[3].Value, h.Groups[2].Value, false, h.Groups[1].Value, 60, false);
        return null;
    }

    private static Estate? Make(EstateKind kind, string place, string ward, bool apartment, string number, int max, bool subdivision)
    {
        var w = int.Parse(ward);
        var n = int.Parse(number);
        return AddressText.FindDistrict(place) is { } district && w is >= 1 and <= 30 && n >= 1 && n <= max
            ? new Estate(kind, district, w, apartment, n, subdivision)
            : null;
    }
}
