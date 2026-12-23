using System;
using System.Collections.Generic;
using System.Linq;

namespace KittyList.Core;

/// <summary>An extra place on somebody's card. Their favourite place is the address on the card itself.</summary>
[Serializable]
public class Den
{
    public EstateKind Kind { get; set; } = EstateKind.Unknown;
    public District District { get; set; } = District.Mist;
    public int Ward { get; set; } = 1;
    public bool IsApartment { get; set; }
    public int Plot { get; set; } = 1;
    public int Apartment { get; set; } = 1;
    public bool Subdivision { get; set; }

    /// <summary>Who owns a shared estate. If they're on your friend list, Pounce can teleport right to it.</summary>
    public string Owner { get; set; } = "";

    public Den Clone() => (Den)this.MemberwiseClone();
}

/// <summary>Working with all the places on a card.</summary>
public static class Dens
{
    public const int Most = 7;

    public static Den Favourite(KittyCard c) => new()
    {
        Kind = c.FriendEstate, District = c.District, Ward = c.Ward, IsApartment = c.IsApartment, Plot = c.Plot,
        Apartment = c.Apartment, Subdivision = c.Subdivision, Owner = c.DenOwner,
    };

    /// <summary>A copy of the card with this den as its address, ready to travel to.</summary>
    public static KittyCard At(KittyCard c, Den den)
    {
        var copy = c.Clone();
        Put(copy, den);
        return copy;
    }

    /// <summary>Every place on the card, with the favourite first.</summary>
    public static IEnumerable<KittyCard> Places(KittyCard c) => c.Dens.Select(d => At(c, d)).Prepend(c);

    /// <summary>Swaps this den with the card's address.</summary>
    public static void MakeFavourite(KittyCard c, Den den)
    {
        var index = c.Dens.IndexOf(den);
        if (index < 0) return;
        c.Dens[index] = Favourite(c);
        Put(c, den);
    }

    /// <summary>What sort of den this is, guessing when the card doesn't say.</summary>
    public static EstateKind KindOf(KittyCard c) =>
        c.FriendEstate != EstateKind.Unknown ? c.FriendEstate
        : c.IsApartment ? EstateKind.Apartment
        : c.Kind == CardKind.FreeCompany ? EstateKind.FreeCompany
        : EstateKind.Private;

    /// <summary>Fills in the places the game listed for a friend, and keeps any shared estates added by hand.</summary>
    /// <param name="keepFavourite">True for a card that already had an address, so the favourite doesn't change.</param>
    public static void Fill(KittyCard c, IReadOnlyList<Estate> found, bool keepFavourite)
    {
        if (found.Count == 0) return;
        var shared = c.Dens.Where(d => d.Kind == EstateKind.Shared).ToList();
        var favourite = keepFavourite ? found.FirstOrDefault(e => Matches(e, c)) : found[0];
        if (favourite != null)
        {
            favourite.ApplyTo(c);
        }
        else
        {
            // The game doesn't list shared estates, so an address it didn't mention is probably one of those.
            c.Kind = CardKind.Friend;
            c.FriendEstate = EstateKind.Shared;
        }

        c.Dens = found.Where(e => e != favourite && e.Kind != EstateKind.Unknown).Select(ToDen).Concat(shared).ToList();
    }

    private static bool Matches(Estate e, KittyCard c)
    {
        var copy = c.Clone();
        e.ApplyTo(copy);
        return copy.SameAddress(c);
    }

    private static Den ToDen(Estate e)
    {
        var card = new KittyCard();
        e.ApplyTo(card);
        return Favourite(card);
    }

    private static void Put(KittyCard c, Den den)
    {
        c.FriendEstate = den.Kind;
        c.District = den.District;
        c.Ward = den.Ward;
        c.IsApartment = den.IsApartment;
        c.Plot = den.Plot;
        c.Apartment = den.Apartment;
        c.Subdivision = den.Subdivision;
        c.DenOwner = den.Owner;
    }
}
