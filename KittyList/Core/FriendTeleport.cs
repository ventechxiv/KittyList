using System;
using System.Collections.Generic;
using System.Linq;

namespace KittyList.Core;

public sealed record FriendEntry(string Name, uint HomeWorld);

/// <summary>
/// Works out the Lifestream command that uses the friend list's Estate Teleportation, like "fh Miso Tanaka".
/// Lifestream does the actual teleport.
/// </summary>
public static class FriendTeleport
{
    // Lifestream treats these as extra commands when they're the last word, so a friend called "Luna Moon" needs care.
    private static readonly string[] LifestreamWords =
    [
        "auto", "home", "house", "private", "fc", "free", "company", "apartment", "apt", "shared", "inn", "hinn", "gc", "gcc", "hc", "hcc",
        "fcgc", "gcfc", "mb", "market", "island", "is", "sanctuary", "cosmic", "ardorum", "moon", "tp",
    ];

    /// <summary>The names this friend could have on the friend list: their character name first, then the name on the card.</summary>
    public static List<string> NamesOf(KittyCard card) =>
        new[] { card.FriendName, card.Name }.Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>True when two cards are for the same friend, even if one uses a nickname.</summary>
    public static bool SamePerson(KittyCard a, KittyCard b) => NamesOf(a).Intersect(NamesOf(b), StringComparer.OrdinalIgnoreCase).Any();

    /// <summary>Null when this card isn't for somebody on the friend list, or Lifestream could mix them up with somebody else.</summary>
    /// <param name="friends">The friend list, in the game's order.</param>
    public static string? CommandFor(KittyCard card, IReadOnlyList<FriendEntry> friends)
    {
        if (card.Kind is not (CardKind.Friend or CardKind.FreeCompany)) return null;
        // A shared estate isn't on the friend's own list, but it is on the owner's.
        var names = card.FriendEstate == EstateKind.Shared ? [card.DenOwner] : NamesOf(card);
        var friend = names.Select(n => friends.FirstOrDefault(f => f.HomeWorld == card.World && f.Name.Equals(n, StringComparison.OrdinalIgnoreCase))).FirstOrDefault(f => f != null);
        if (friend == null) return null;

        // Lifestream accepts part of a name, so leaving off the last letter avoids its own command words.
        var search = LifestreamWords.Contains(friend.Name.Split(' ')[^1], StringComparer.OrdinalIgnoreCase) ? friend.Name[..^1] : friend.Name;

        // Lifestream takes the first friend on this world whose name starts with the text.
        var picked = friends.First(f => f.HomeWorld == card.World && f.Name.StartsWith(search, StringComparison.OrdinalIgnoreCase));
        return picked == friend ? $"{HouseCommand(card)} {search}" : null;
    }

    // "f" lets Lifestream choose: their own house, then an apartment, then the FC house.
    private static string HouseCommand(KittyCard card) => card.FriendEstate switch
    {
        EstateKind.Private or EstateKind.Shared => "fh",
        EstateKind.Apartment => "fa",
        EstateKind.FreeCompany => "ff",
        _ => card.IsApartment ? "fa" : card.Kind == CardKind.FreeCompany ? "ff" : "f",
    };
}
