// The exact shape Lifestream uses to describe an address. Order and types matter.
global using LifestreamAddress = (string Name, int World, int City, int Ward, int PropertyType, int Plot, int Apartment, bool ApartmentSubdivision, bool AliasEnabled, string Alias);

using System;
using System.Collections.Generic;
using System.Linq;

namespace KittyList.Core;

/// <summary>Numbers match Lifestream's city ids, so don't renumber these.</summary>
public enum District
{
    Mist = 8,
    LavenderBeds = 2,
    Goblet = 9,
    Shirogane = 111,
    Empyreum = 70,
}

public enum CardKind { Friend, FreeCompany, Venue, Mine }

/// <summary>Who is on the card. Saved by number, so add new ones at the end.</summary>
public enum Coat
{
    OrangeTabby, Tuxedo, Calico, Siamese, Grey, Snow, Void, Cream,
    Bunny, Lizard,
    Chocolate, Lilac, Strawberry,
    CocoaBunny, GreyBunny, PinkBunny, NightBunny,
    BlueLizard, PurpleLizard, PinkLizard, NightLizard,
    GalaxyKitty, GalaxyBunny, GalaxyLizard,
    Matcha,
    CustomKitty, CustomBunny, CustomLizard,
}

/// <summary>One is unlocked at each purr level. Saved by number, so add new ones at the end.</summary>
public enum Accessory { None, Bow, BellCollar, Scarf, FlowerCrown, TinyCrown }

[Serializable]
public class KittyCard
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string Note { get; set; } = "";
    public CardKind Kind { get; set; } = CardKind.Friend;
    public Coat Coat { get; set; } = Coat.OrangeTabby;

    /// <summary>Only used when the look is one of the custom ones.</summary>
    public CustomColours Colours { get; set; } = new();
    public Accessory Accessory { get; set; } = Accessory.None;
    public bool Favourite { get; set; }

    /// <summary>The friend's full character name, so Pounce still works after the card is renamed. Empty if unknown.</summary>
    public string FriendName { get; set; } = "";
    public EstateKind FriendEstate { get; set; } = EstateKind.Unknown;

    /// <summary>Who owns the address on this card, when it's a shared estate.</summary>
    public string DenOwner { get; set; } = "";

    /// <summary>Their other places. The card's own address is the favourite.</summary>
    public List<Den> Dens { get; set; } = [];

    /// <summary>Their room inside the FC house, or 0 if unknown.</summary>
    public int FcRoom { get; set; }

    public uint World { get; set; }
    public District District { get; set; } = District.Mist;
    public int Ward { get; set; } = 1;
    public bool IsApartment { get; set; }
    public int Plot { get; set; } = 1;
    public int Apartment { get; set; } = 1;
    public bool Subdivision { get; set; }

    public int Visits { get; set; }
    public DateTime? LastVisitUtc { get; set; }
    public int BirthMonth { get; set; }
    public int BirthDay { get; set; }

    public KittyCard Clone()
    {
        var copy = (KittyCard)this.MemberwiseClone();
        copy.Colours = this.Colours.Clone();
        copy.Dens = this.Dens.ConvertAll(d => d.Clone());
        return copy;
    }

    /// <summary>Keeps the kind of den in step with the address, so Pounce goes where the card says.</summary>
    public void MatchKindToAddress()
    {
        if (this.IsApartment && this.FriendEstate is EstateKind.Private or EstateKind.FreeCompany or EstateKind.Shared) this.FriendEstate = EstateKind.Apartment;
        else if (!this.IsApartment && this.FriendEstate == EstateKind.Apartment) this.FriendEstate = EstateKind.Unknown;
    }

    /// <summary>True when the card doesn't say whose house the address is. Pounce then tries their own house first.</summary>
    public bool IsDenAGuess() => this.Kind == CardKind.Friend && this.FriendEstate == EstateKind.Unknown && !this.IsApartment;

    public bool SameAddress(KittyCard o) =>
        this.World == o.World && this.District == o.District && this.Ward == o.Ward && this.IsApartment == o.IsApartment
        && (this.IsApartment ? this.Apartment == o.Apartment && this.Subdivision == o.Subdivision : this.Plot == o.Plot);

    /// <summary>Kitties born on February 29 celebrate on the 28th in shorter years.</summary>
    public bool IsBirthday(DateTime today) =>
        this.BirthMonth == today.Month && Math.Min(this.BirthDay, DateTime.DaysInMonth(today.Year, today.Month)) == today.Day;

    /// <summary>Their next birthday, counting today. Null if no birthday is set.</summary>
    public DateTime? NextBirthday(DateTime today)
    {
        if (this.BirthMonth == 0) return null;
        var date = InYear(today.Year);
        return date >= today.Date ? date : InYear(today.Year + 1);

        DateTime InYear(int year) => new(year, this.BirthMonth, Math.Min(this.BirthDay, DateTime.DaysInMonth(year, this.BirthMonth)));
    }

    public const int NameLetters = 40;
    public const int NoteLetters = 200;

    /// <summary>True when <see cref="Tidy"/> would cut text in a box the editor is showing.</summary>
    public bool HasTooLongText()
    {
        if (TooLong(this.Name, NameLetters) || TooLong(this.Note, NoteLetters)) return true;
        if (this.Kind is not (CardKind.Friend or CardKind.FreeCompany)) return false;
        return TooLong(this.FriendName, NameLetters)
            || (this.FriendEstate == EstateKind.Shared && TooLong(this.DenOwner, NameLetters))
            || this.Dens.Any(d => d.Kind == EstateKind.Shared && TooLong(d.Owner, NameLetters));
    }

    private static bool TooLong(string text, int letters) => text.Trim().Length > letters;

    /// <summary>Forces every number into the range the game allows.</summary>
    public void Tidy()
    {
        this.Name = Limit(this.Name, NameLetters);
        this.Note = Limit(this.Note, NoteLetters);
        this.FriendName = Limit(this.FriendName, NameLetters);
        if (!Enum.IsDefined(this.FriendEstate)) this.FriendEstate = EstateKind.Unknown;
        this.MatchKindToAddress();
        this.DenOwner = this.FriendEstate == EstateKind.Shared ? Limit(this.DenOwner, NameLetters) : "";
        this.FcRoom = Math.Clamp(this.FcRoom, 0, 512);
        this.Dens = (this.Dens ?? []).Where(d => d != null).Take(Core.Dens.Most).ToList();
        foreach (var den in this.Dens)
        {
            if (!Enum.IsDefined(den.Kind)) den.Kind = EstateKind.Unknown;
            if (!Enum.IsDefined(den.District)) den.District = District.Mist;
            den.Owner = den.Kind == EstateKind.Shared ? Limit(den.Owner, NameLetters) : "";
            den.Ward = Math.Clamp(den.Ward, 1, 30);
            den.Plot = Math.Clamp(den.Plot, 1, 60);
            den.Apartment = Math.Clamp(den.Apartment, 1, 90);
        }

        this.Ward = Math.Clamp(this.Ward, 1, 30);
        this.Plot = Math.Clamp(this.Plot, 1, 60);
        this.Apartment = Math.Clamp(this.Apartment, 1, 90);
        if (!Enum.IsDefined(this.District)) this.District = District.Mist;
        if (!Enum.IsDefined(this.Kind)) this.Kind = CardKind.Friend;
        if (!Enum.IsDefined(this.Coat)) this.Coat = Coat.OrangeTabby;
        this.Colours ??= new();
        this.Colours.Tidy();
        if (!Enum.IsDefined(this.Accessory) || !Labels.IsUnlocked(this.Accessory, this.Visits)) this.Accessory = Accessory.None;
        this.BirthMonth = Math.Clamp(this.BirthMonth, 0, 12);
        this.BirthDay = this.BirthMonth == 0 ? 0 : Math.Clamp(this.BirthDay, 1, DateTime.DaysInMonth(2024, this.BirthMonth));
    }

    public LifestreamAddress ToLifestream() =>
        (this.Name, (int)this.World, (int)this.District, this.Ward, this.IsApartment ? 1 : 0, this.Plot, this.Apartment, this.Subdivision, false, "");

    public static KittyCard FromLifestream(LifestreamAddress a)
    {
        var card = new KittyCard
        {
            Name = a.Name ?? "",
            World = (uint)Math.Max(0, a.World),
            District = (District)a.City,
            Ward = a.Ward,
            IsApartment = a.PropertyType == 1,
            Plot = a.Plot,
            Apartment = a.Apartment,
            Subdivision = a.ApartmentSubdivision,
        };
        card.Tidy();
        return card;
    }

    private static string Limit(string? s, int max)
    {
        s = string.Concat((s ?? "").Where(c => !char.IsControl(c))).Trim(); // A paw code could have hidden ones, and chat can't show them.
        return s.Length <= max ? s : s[..max];
    }
}

public static class Labels
{
    public static readonly District[] Districts = [District.Mist, District.LavenderBeds, District.Goblet, District.Shirogane, District.Empyreum];

    public static string Of(District d) => d switch
    {
        District.LavenderBeds => "The Lavender Beds",
        District.Goblet => "The Goblet",
        _ => d.ToString(),
    };

    public static string Of(CardKind k) => k switch
    {
        CardKind.FreeCompany => "FC house",
        CardKind.Mine => "My place",
        _ => k.ToString(),
    };

    public static readonly Coat[] Kitties = [Coat.OrangeTabby, Coat.Tuxedo, Coat.Calico, Coat.Siamese, Coat.Grey, Coat.Snow, Coat.Void, Coat.Cream, Coat.Chocolate, Coat.Lilac, Coat.Strawberry, Coat.Matcha, Coat.GalaxyKitty];
    public static readonly Coat[] Bunnies = [Coat.Bunny, Coat.CocoaBunny, Coat.GreyBunny, Coat.PinkBunny, Coat.NightBunny, Coat.GalaxyBunny];
    public static readonly Coat[] Lizards = [Coat.Lizard, Coat.BlueLizard, Coat.PurpleLizard, Coat.PinkLizard, Coat.NightLizard, Coat.GalaxyLizard];

    /// <summary>Every look, in the order the editor lists them.</summary>
    public static readonly Coat[] Looks = [.. Kitties, .. Bunnies, .. Lizards, Coat.CustomKitty, Coat.CustomBunny, Coat.CustomLizard];

    public static bool IsBunny(Coat c) => c == Coat.CustomBunny || Array.IndexOf(Bunnies, c) >= 0;

    public static bool IsLizard(Coat c) => c == Coat.CustomLizard || Array.IndexOf(Lizards, c) >= 0;

    public static bool IsCustom(Coat c) => c is Coat.CustomKitty or Coat.CustomBunny or Coat.CustomLizard;

    /// <summary>The looks that suit a race, using the game's race numbers.</summary>
    public static Coat[] LooksForRace(byte race) => race switch
    {
        6 => Lizards, // Au Ra
        8 => Bunnies, // Viera
        _ => Kitties,
    };

    public static string Of(Coat c) => c switch
    {
        Coat.OrangeTabby => "Orange tabby",
        Coat.Void => "Void kitty",
        Coat.Matcha => "Matcha green",
        Coat.CustomKitty => "Custom kitty",
        Coat.CustomBunny => "Custom bunny",
        Coat.CustomLizard => "Custom lizard",
        Coat.Bunny => "Cream bunny",
        Coat.CocoaBunny => "Cocoa bunny",
        Coat.GreyBunny => "Grey bunny",
        Coat.PinkBunny => "Pink bunny",
        Coat.NightBunny => "Night bunny",
        Coat.Lizard => "Mint lizard",
        Coat.BlueLizard => "Blue lizard",
        Coat.PurpleLizard => "Purple lizard",
        Coat.PinkLizard => "Pink lizard",
        Coat.NightLizard => "Night lizard",
        Coat.GalaxyKitty => "Galaxy kitty",
        Coat.GalaxyBunny => "Galaxy bunny",
        Coat.GalaxyLizard => "Galaxy lizard",
        _ => c.ToString(),
    };

    public static string Address(KittyCard c, string world) => $"{world}, {Place(c)}";

    /// <summary>The address without the world.</summary>
    public static string Place(KittyCard c)
    {
        var place = c.IsApartment
            ? $"{(c.Subdivision ? "subdivision, " : "")}apartment {c.Apartment}"
            : $"plot {c.Plot}";
        return $"{Of(c.District)}, ward {c.Ward}, {place}";
    }

    public static string Of(EstateKind k) => k switch
    {
        EstateKind.Private => "House",
        EstateKind.FreeCompany => "FC house",
        EstateKind.Shared => "Shared estate",
        EstateKind.Unknown => "Not sure",
        _ => k.ToString(),
    };

    public static string Hideout(EstateKind k) => k switch
    {
        EstateKind.Apartment => "Cardboard box",
        EstateKind.FreeCompany => "Cat tower",
        EstateKind.Shared => "Blanket fort",
        _ => "Cozy cottage",
    };

    /// <summary>The right-click option for walking to a den. It only names the den when there's more than one.</summary>
    public static string WardOption(KittyCard c) =>
        c.Dens.Count == 0 ? "Go through the ward" : $"Go through the ward to their {Hideout(Dens.KindOf(c)).ToLowerInvariant()}";

    public static string Of(Accessory a) => a switch
    {
        Accessory.BellCollar => "Bell collar",
        Accessory.FlowerCrown => "Flower crown",
        Accessory.TinyCrown => "Tiny crown",
        _ => a.ToString(),
    };

    /// <summary>Visits needed for each purr level, and the accessory it unlocks.</summary>
    private static readonly (int Visits, string Name, Accessory Unlocks)[] PurrLevels =
    [
        (0, "New kitty", Accessory.None),
        (1, "Curious sniff", Accessory.Bow),
        (5, "Head boops", Accessory.BellCollar),
        (15, "Lap cat", Accessory.Scarf),
        (30, "Cuddle buddy", Accessory.FlowerCrown),
        (50, "Purrfect bestie", Accessory.TinyCrown),
    ];

    public static string PurrLevel(int visits) => LevelAt(visits).Name;

    /// <summary>The accessory that comes with the purr level reached at this many visits.</summary>
    public static Accessory UnlockedAt(int visits) => LevelAt(visits).Unlocks;

    public static bool IsUnlocked(Accessory a, int visits) => visits >= LevelFor(a).Visits;

    /// <summary>What a locked accessory needs, like "Lap cat, 15 visits".</summary>
    public static string Needs(Accessory a)
    {
        var level = LevelFor(a);
        return $"{level.Name}, {level.Visits} {(level.Visits == 1 ? "visit" : "visits")}";
    }

    private static (int Visits, string Name, Accessory Unlocks) LevelAt(int visits) => Array.FindLast(PurrLevels, l => visits >= l.Visits) is { Name: not null } level ? level : PurrLevels[0];

    private static (int Visits, string Name, Accessory Unlocks) LevelFor(Accessory a) => Array.Find(PurrLevels, l => l.Unlocks == a);

    /// <summary>Counts calendar days, so last night is yesterday even if it was only 10 hours ago.</summary>
    public static int? DaysSinceVisit(KittyCard c, DateTime nowUtc) =>
        c.LastVisitUtc is { } last ? Math.Max(0, (nowUtc.ToLocalTime().Date - last.ToLocalTime().Date).Days) : null;

    public static string LastSeen(KittyCard c, DateTime nowUtc)
    {
        if (DaysSinceVisit(c, nowUtc) is not { } days) return "Not visited yet";
        return days switch { 0 => "Visited today", 1 => "Visited yesterday", < 14 => $"Visited {days} days ago", _ => $"Misses you! ({days} days)" };
    }
}
