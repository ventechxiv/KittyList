using System;
using System.Linq;
using System.Text;
using System.Text.Json;
using KittyList.Core;

namespace KittyList.Tests;

public class CoreTests
{
    private static string Read(params string[] lines) => string.Join(" | ", EstateText.Read(lines).Select(e =>
        $"{e.Kind} {e.District} w{e.Ward} {(e.IsApartment ? "a" : "p")}{e.Number}{(e.Subdivision ? " sub" : "")}"));

    [Fact]
    public void ReadsEveryEstateOwnHouseFirst() => Assert.Equal(
        "Private Mist w1 p31 | Apartment LavenderBeds w22 a90 sub | FreeCompany Empyreum w30 p60",
        Read("Free Company Estate", "Plot 60, 30th Ward, Empyreum (Large)", "Private Estate", "Plot 31, 1st Ward, Mist (Medium)", "Apartments", "Lily Hills Wing 2 Room #90, 22nd Ward, The Lavender Beds "));

    [Fact]
    public void ReadsLabelsAndAddressesInSeparateColumns() => Assert.Equal(
        "Private Shirogane w3 p2 | FreeCompany Mist w4 p5",
        Read("Free Company Estate", "Private Estate", "Plot 5, 4th Ward, Mist (Small)", "Plot 2, 3rd Ward, Shirogane (Small)"));

    [Fact]
    public void DoesNotGuessWhoseHouseItIs() => Assert.Equal("Unknown Mist w4 p5", Read("Plot 5, 4th Ward, Mist (Small)"));

    [Theory]
    [InlineData("Retrieving information...")]
    [InlineData("There are no accessible destinations.")]
    [InlineData("Plot 61, 5th Ward, Mist (Small)")]
    [InlineData("Plot 5, 31st Ward, Mist")]
    public void IgnoresEverythingElse(string line) => Assert.Equal("", Read(line));

    [Fact]
    public void FriendsStayFriendsAtTheirFcHouse()
    {
        var card = new KittyCard();
        EstateText.Read(["Free Company Estate", "Plot 60, 30th Ward, Empyreum (Large)"])[0].ApplyTo(card);
        Assert.Equal((CardKind.Friend, District.Empyreum, 30, 60), (card.Kind, card.District, card.Ward, card.Plot));
    }

    [Theory]
    [InlineData(12, 21, "2026-12-21", true)]
    [InlineData(12, 21, "2026-12-22", false)]
    [InlineData(2, 29, "2027-02-28", true)]
    [InlineData(2, 29, "2028-02-28", false)]
    [InlineData(2, 29, "2028-02-29", true)]
    [InlineData(2, 28, "2027-02-28", true)]
    [InlineData(0, 0, "2026-12-21", false)]
    public void BirthdaysAreOnTheRightDay(int month, int day, string today, bool expected) =>
        Assert.Equal(expected, new KittyCard { BirthMonth = month, BirthDay = day }.IsBirthday(DateTime.Parse(today, System.Globalization.CultureInfo.InvariantCulture)));

    [Theory]
    [InlineData(12, 21, "2026-12-21", "2026-12-21")]
    [InlineData(12, 20, "2026-12-21", "2027-12-20")]
    [InlineData(1, 5, "2026-12-21", "2027-01-05")]
    [InlineData(2, 29, "2026-12-21", "2027-02-28")]
    [InlineData(2, 29, "2027-03-01", "2028-02-29")]
    [InlineData(0, 0, "2026-12-21", null)]
    public void FindsTheNextBirthday(int month, int day, string today, string? expected) =>
        Assert.Equal(expected, new KittyCard { BirthMonth = month, BirthDay = day }.NextBirthday(DateTime.Parse(today, System.Globalization.CultureInfo.InvariantCulture))?.ToString("yyyy-MM-dd"));

    [Theory]
    [InlineData(0, Coat.OrangeTabby)]
    [InlineData(7, Coat.Cream)]
    [InlineData(8, Coat.Bunny)]
    [InlineData(9, Coat.Lizard)]
    [InlineData(10, Coat.Chocolate)]
    [InlineData(20, Coat.NightLizard)]
    [InlineData(23, Coat.GalaxyLizard)]
    [InlineData(24, Coat.Matcha)]
    [InlineData(27, Coat.CustomLizard)]
    [InlineData(99, Coat.OrangeTabby)]
    public void SavedLooksKeepTheirNumbers(int saved, Coat expected)
    {
        var card = new KittyCard { Coat = (Coat)saved };
        card.Tidy();
        Assert.Equal(expected, card.Coat);
    }

    [Theory]
    [InlineData(4, Coat.OrangeTabby)]
    [InlineData(6, Coat.Lizard)]
    [InlineData(7, Coat.OrangeTabby)]
    [InlineData(8, Coat.Bunny)]
    public void AuRaAreLizardsAndVieraAreBunnies(byte race, Coat first) => Assert.Equal(first, Labels.LooksForRace(race)[0]);

    [Fact]
    public void EditorListsEveryLookOnce() => Assert.Equal(Enum.GetValues<Coat>(), Labels.Looks.Order());

    [Fact]
    public void CustomColoursTravelInPawCodesAndStayOutOfOthers()
    {
        var card = new KittyCard { Name = "Miso", Coat = Coat.CustomBunny, Colours = new() { Fur = 0x123456, Eyes = 0xFF00AA, Shimmer = true } };
        Assert.True(AddressText.TryReadCode(AddressText.ToCode(card), out var read));
        Assert.Equal(Coat.CustomBunny, read.Coat);
        Assert.Equal(card.Colours.Pack(), read.Colours.Pack());

        card.Coat = Coat.Snow;
        Assert.True(AddressText.TryReadCode(AddressText.ToCode(card), out read));
        Assert.Equal(new CustomColours().Pack(), read.Colours.Pack());
    }

    [Fact]
    public void CustomColoursHandleOldAndOddBooks()
    {
        var old = JsonSerializer.Deserialize<KittyCard>("""{"Name":"Miso","Colours":null}""")!;
        old.Tidy();
        Assert.Equal(new CustomColours().Pack(), old.Colours.Pack());
        Assert.Equal(new CustomColours().Pack(), CustomColours.Unpack([1, 2]).Pack());
        Assert.Equal(0xFFFFFFu, CustomColours.Unpack([uint.MaxValue, 0, 0, 0, 0, 0]).Fur);
    }

    [Fact]
    public void EditingColoursLeavesTheSavedCardAlone()
    {
        var card = new KittyCard();
        var before = card.Colours.Fur;
        card.Clone().Colours.Fur = 0x010203;
        Assert.Equal(before, card.Colours.Fur);
    }

    [Theory]
    [InlineData(0xFF0000)]
    [InlineData(0x00FF00)]
    [InlineData(0x2040C0)]
    [InlineData(0x808080)]
    [InlineData(0x000000)]
    [InlineData(0xFFFFFF)]
    public void ColoursSurviveTheTripThroughHsv(uint rgb)
    {
        var (h, s, v) = CustomColours.ToHsv(rgb);
        Assert.Equal(rgb, CustomColours.FromHsv(h, s, v));
    }

    [Fact]
    public void GreyFurStillShimmers()
    {
        var c = new CustomColours { Fur = 0x808080 };
        Assert.NotEqual(c.ShimmerAt(0), c.ShimmerAt(0.5));
    }

    private static readonly Estate House = new(EstateKind.Private, District.Goblet, 5, false, 12, false);
    private static readonly Estate Flat = new(EstateKind.Apartment, District.Mist, 5, true, 14, true);
    private static readonly Estate FcHouse = new(EstateKind.FreeCompany, District.Empyreum, 23, false, 29, false);

    [Fact]
    public void NewFriendsGetAllTheirDens()
    {
        var card = new KittyCard();
        Dens.Fill(card, [House, Flat, FcHouse], keepFavourite: false);
        Assert.Equal((EstateKind.Private, 12), (card.FriendEstate, card.Plot));
        Assert.Equal([EstateKind.Apartment, EstateKind.FreeCompany], card.Dens.Select(d => d.Kind));
        Assert.Equal(3, Dens.Places(card).Count());
    }

    [Fact]
    public void SniffingAgainKeepsTheFavouriteAndSharedEstates()
    {
        var card = new KittyCard { Kind = CardKind.FreeCompany, District = District.Empyreum, Ward = 23, Plot = 29 };
        card.Dens.Add(new Den { Kind = EstateKind.Shared, Ward = 9, Owner = "Miso Tanaka" });
        Dens.Fill(card, [House, Flat, FcHouse], keepFavourite: true);
        Dens.Fill(card, [House, Flat, FcHouse], keepFavourite: true);
        Assert.Equal((EstateKind.FreeCompany, 29), (card.FriendEstate, card.Plot));
        Assert.Equal([EstateKind.Private, EstateKind.Apartment, EstateKind.Shared], card.Dens.Select(d => d.Kind));
    }

    [Fact]
    public void SniffingKeepsAFavouriteSharedEstate()
    {
        var card = new KittyCard { District = District.Shirogane, Ward = 2, Plot = 3, FriendEstate = EstateKind.Shared, DenOwner = "Miso Tanaka" };
        Assert.False(Dens.Fill(card, [House], keepFavourite: true));
        Assert.Equal((EstateKind.Shared, District.Shirogane, 3, "Miso Tanaka"), (card.FriendEstate, card.District, card.Plot, card.DenOwner));
        Assert.Equal(EstateKind.Private, Assert.Single(card.Dens).Kind);
    }

    [Fact]
    public void SniffingReplacesABlankAddress()
    {
        var card = new KittyCard { Name = "Miso Tanaka" };
        Assert.True(Dens.Fill(card, [House, FcHouse], keepFavourite: true));
        Assert.Equal((EstateKind.Private, District.Goblet, 5, 12), (card.FriendEstate, card.District, card.Ward, card.Plot));
        Assert.Equal(EstateKind.FreeCompany, Assert.Single(card.Dens).Kind);
    }

    [Theory]
    [InlineData(EstateKind.Private, 12)]
    [InlineData(EstateKind.FreeCompany, 29)]
    [InlineData(EstateKind.Unknown, 12)]
    public void SniffingFollowsAFriendWhoMoved(EstateKind kind, int newPlot)
    {
        var card = new KittyCard { District = District.Mist, Ward = 3, Plot = 7, FriendEstate = kind };
        Assert.True(Dens.Fill(card, [House, Flat, FcHouse], keepFavourite: true));
        Assert.Equal(newPlot, card.Plot);
        Assert.DoesNotContain(Dens.Places(card), p => p.Plot == 7 || p.FriendEstate == EstateKind.Shared);
        Assert.False(Dens.Fill(card, [House, Flat, FcHouse], keepFavourite: true));
    }

    [Fact]
    public void RenamedFriendsAreFoundByEitherName()
    {
        var card = new KittyCard { Name = "Miso Tanaka", FriendName = "Miso Oldname", World = 63 };
        Assert.Equal("f Miso Tanaka", FriendTeleport.CommandFor(card, Friends));
        card = new KittyCard { Name = "Bestie", FriendName = "Miso Tanaka", World = 63 };
        Assert.Equal("f Miso Tanaka", FriendTeleport.CommandFor(card, Friends));
        Assert.True(FriendTeleport.SamePerson(card, new KittyCard { Name = "miso tanaka" }));
        Assert.False(FriendTeleport.SamePerson(card, new KittyCard { Name = "Kit Tan" }));
        Assert.False(FriendTeleport.SamePerson(new KittyCard(), new KittyCard()));
    }

    [Fact]
    public void PawCodesForNicknamedFriendsStillPounce()
    {
        var card = new KittyCard { Name = "Bestie", FriendName = "Miso Tanaka", World = 63 };
        Assert.True(AddressText.TryReadCode(AddressText.ToCode(card), out var read));
        Assert.Equal(("Bestie", "f Miso Tanaka"), (read.Name, FriendTeleport.CommandFor(read, Friends)));
        card.Kind = CardKind.Mine;
        AddressText.TryReadCode(AddressText.ToCode(card), out read);
        Assert.Equal("", read.FriendName);
    }

    [Fact]
    public void ChangingTheAddressChangesWhereToPounce()
    {
        var worlds = new[] { new WorldInfo(63, "Gilgamesh", 1, "Aether") };
        var card = new KittyCard { Name = "Miso Tanaka", World = 63, FriendEstate = EstateKind.Private };
        AddressText.ReadInto(card, "Gilgamesh Mist w5 apt 14", worlds);
        Assert.Equal("fa Miso Tanaka", FriendTeleport.CommandFor(card, Friends));
        AddressText.ReadInto(card, "Gilgamesh Mist w5 p14", worlds);
        Assert.Equal("f Miso Tanaka", FriendTeleport.CommandFor(card, Friends));

        // Cards saved by older versions are put right when the book loads.
        card = new KittyCard { Name = "Miso Tanaka", World = 63, FriendEstate = EstateKind.FreeCompany, IsApartment = true };
        card.Tidy();
        Assert.Equal(EstateKind.Apartment, card.FriendEstate);
    }

    [Fact]
    public void TheWardOptionNamesTheDenWhenThereAreSeveral()
    {
        var card = new KittyCard();
        Dens.Fill(card, [House], keepFavourite: false);
        Assert.Equal("Go through the ward", Labels.WardOption(card));
        Dens.Fill(card, [House, Flat], keepFavourite: false);
        Assert.Equal(["Go through the ward to their cozy cottage", "Go through the ward to their cardboard box"], Dens.Places(card).Select(Labels.WardOption));
    }

    [Fact]
    public void ChangingTheFavouriteSwapsAndLosesNothing()
    {
        var card = new KittyCard();
        Dens.Fill(card, [House, Flat], keepFavourite: false);
        var copy = card.Clone();
        Dens.MakeFavourite(copy, copy.Dens[0]);
        Assert.True(copy.IsApartment);
        Assert.Equal((14, true), (copy.Apartment, copy.Subdivision));
        Assert.Equal((EstateKind.Private, 12), (copy.Dens[0].Kind, copy.Dens[0].Plot));
        Assert.Equal(EstateKind.Apartment, card.Dens[0].Kind); // the original card is untouched
    }

    [Theory]
    [InlineData("Miso Tanaka", "fh Miso Tanaka")]
    [InlineData("Stranger", null)]
    [InlineData("", null)]
    public void SharedEstatesGoThroughTheOwner(string owner, string? command) =>
        Assert.Equal(command, FriendTeleport.CommandFor(new KittyCard { Name = "Kit Tan", FriendEstate = EstateKind.Shared, DenOwner = owner, World = 63 }, Friends));

    [Fact]
    public void DensSurviveSavingAndOldCardsHaveNone()
    {
        var card = new KittyCard { Name = "Miso" };
        Dens.Fill(card, [House, Flat], keepFavourite: false);
        var loaded = JsonSerializer.Deserialize<KittyCard>(JsonSerializer.Serialize(card))!;
        loaded.Tidy();
        Assert.Equal(EstateKind.Apartment, Assert.Single(loaded.Dens).Kind);
        var old = JsonSerializer.Deserialize<KittyCard>("""{"Name":"Miso","Dens":null}""")!;
        old.Tidy();
        Assert.Empty(old.Dens);
    }

    private static readonly FriendEntry[] Friends =
        [new("Miso Tan", 63), new("Miso Tanaka", 63), new("Luna Moon", 63), new("Mochi Bean", 40), new("Mochi Bean", 63), new("Kit Tan", 63), new("Kit Ta", 63)];

    [Theory]
    [InlineData("Miso Tanaka", "", EstateKind.Private, CardKind.Friend, false, "fh Miso Tanaka")]
    [InlineData("Bestie", "Miso Tanaka", EstateKind.FreeCompany, CardKind.Friend, false, "ff Miso Tanaka")]
    [InlineData("miso tan", "", EstateKind.Unknown, CardKind.Friend, false, "f Miso Tan")]
    [InlineData("Miso Tan", "", EstateKind.Unknown, CardKind.Friend, true, "fa Miso Tan")]
    [InlineData("Miso Tan", "", EstateKind.Unknown, CardKind.FreeCompany, false, "ff Miso Tan")]
    [InlineData("Mochi Bean", "", EstateKind.Private, CardKind.Friend, false, "fh Mochi Bean")]
    [InlineData("Luna Moon", "", EstateKind.Private, CardKind.Friend, false, "fh Luna Moo")]
    [InlineData("Kit Ta", "", EstateKind.Private, CardKind.Friend, false, null)] // Lifestream would pick Kit Tan
    [InlineData("Stranger", "", EstateKind.Private, CardKind.Friend, false, null)]
    [InlineData("Miso Tan", "", EstateKind.Private, CardKind.Venue, false, null)]
    [InlineData("Miso Tan", "", EstateKind.Private, CardKind.Mine, false, null)]
    public void PounceAsksForTheRightFriend(string name, string friendName, EstateKind estate, CardKind kind, bool apartment, string? command) =>
        Assert.Equal(command, FriendTeleport.CommandFor(new KittyCard { Name = name, FriendName = friendName, FriendEstate = estate, Kind = kind, IsApartment = apartment, World = 63 }, Friends));

    [Theory]
    [InlineData(Accessory.Bow, 1)]
    [InlineData(Accessory.BellCollar, 5)]
    [InlineData(Accessory.Scarf, 15)]
    [InlineData(Accessory.FlowerCrown, 30)]
    [InlineData(Accessory.TinyCrown, 50)]
    public void AccessoriesUnlockAtTheirPurrLevel(Accessory accessory, int visits)
    {
        Assert.False(Labels.IsUnlocked(accessory, visits - 1));
        Assert.True(Labels.IsUnlocked(accessory, visits));
        Assert.Equal(accessory, Labels.UnlockedAt(visits));
    }

    [Fact]
    public void OldCardsStillLoad()
    {
        var card = JsonSerializer.Deserialize<KittyCard>("""{"Name":"Miso","Coat":3,"District":9,"Ward":5,"Plot":32,"Visits":16}""")!;
        card.Tidy();
        Assert.Equal(("Miso", 32, 16, Accessory.None), (card.Name, card.Plot, card.Visits, card.Accessory));
    }

    [Fact]
    public void PawCodesKeepPrivateThingsPrivate()
    {
        var card = new KittyCard { Name = "Miso", Note = "secret", World = 63, Ward = 5, Plot = 32, Visits = 777, BirthMonth = 2, BirthDay = 3, Accessory = Accessory.Scarf, FriendName = "Real Name", FcRoom = 7, Dens = [new Den { Kind = EstateKind.Shared, Owner = "Secret Owner" }] };
        var code = AddressText.ToCode(card);
        var json = Encoding.UTF8.GetString(Convert.FromBase64String(code[5..]));
        Assert.DoesNotContain("secret", json);
        Assert.DoesNotContain("777", json);
        Assert.DoesNotContain("Secret Owner", json);
        Assert.True(AddressText.TryReadCode(code, out var copy));
        Assert.True(copy.SameAddress(card));
        Assert.Equal((0, 0, "", Accessory.None), (copy.Visits, copy.BirthMonth, copy.Note, copy.Accessory));
    }

    [Theory]
    [InlineData("Gilgamesh LB w5 p32", 5, 32, false)]
    [InlineData("gilgamesh, Lavender Beds 5-32", 5, 32, false)]
    [InlineData("Gilgamesh lav ward 5 apt 12 sub", 5, 12, true)]
    public void QuickFillReadsAddresses(string text, int ward, int number, bool apartment)
    {
        var card = new KittyCard();
        Assert.Empty(AddressText.ReadInto(card, text, [new WorldInfo(63, "Gilgamesh", 4, "Aether")]));
        Assert.Equal((63u, District.LavenderBeds, ward, apartment, number), (card.World, card.District, card.Ward, card.IsApartment, apartment ? card.Apartment : card.Plot));
    }

    [Theory]
    [InlineData("Goblin Shirogane w5 p32", District.Shirogane)]
    [InlineData("Goblin Empyreum w5 p32", District.Empyreum)]
    [InlineData("Goblin Goblet w5 p32", District.Goblet)]
    [InlineData("Goblin gob w5 p32", District.Goblet)]
    public void TheWorldGoblinIsNotTheGoblet(string text, District district)
    {
        var card = new KittyCard();
        Assert.Empty(AddressText.ReadInto(card, text, [new WorldInfo(81, "Goblin", 8, "Crystal")]));
        Assert.Equal((81u, district), (card.World, card.District));
        Assert.Contains("district", AddressText.ReadInto(card, "Goblin w5 p32", [new WorldInfo(81, "Goblin", 8, "Crystal")]));
    }

    [Theory]
    [InlineData("Gilgamesh Mist ward 5 wing 2 room 12", true)]
    [InlineData("Gilgamesh Mist ward 5 wing 1 room 12", false)]
    public void WingTwoIsTheSubdivision(string text, bool subdivision)
    {
        var card = new KittyCard();
        Assert.Empty(AddressText.ReadInto(card, text, [new WorldInfo(63, "Gilgamesh", 4, "Aether")]));
        Assert.Equal((true, 12, subdivision), (card.IsApartment, card.Apartment, card.Subdivision));
    }

    [Fact]
    public void ARoomInAnFcHouseIsNotAnApartment()
    {
        var card = new KittyCard();
        AddressText.ReadInto(card, "Gilgamesh Mist w5 p32 room 12", [new WorldInfo(63, "Gilgamesh", 4, "Aether")]);
        Assert.Equal((false, 32), (card.IsApartment, card.Plot));
    }

    [Fact]
    public void NoticesTextThatSavingWouldCut()
    {
        var card = new KittyCard { Name = new string('a', 40), Note = new string('猫', 200), DenOwner = new string('a', 41) };
        Assert.False(card.HasTooLongText()); // the owner only counts for shared estates
        card.FriendEstate = EstateKind.Shared;
        Assert.True(card.HasTooLongText());
        card.Kind = CardKind.Venue; // the editor hides owners here, so they mustn't block Save
        Assert.False(card.HasTooLongText());
        card.Kind = CardKind.Friend;
        card.Tidy();
        Assert.False(card.HasTooLongText());
        card.Name += "b";
        Assert.True(card.HasTooLongText());
    }

    [Theory]
    [InlineData(1, 23, 0, 30, "Visited yesterday")] // an hour and a half ago, but last night
    [InlineData(2, 1, 0, 30, "Visited today")]
    [InlineData(2, 0, 23, 30, "Visited today")]
    public void LastSeenCountsCalendarDays(int day, int hour, int nowHour, int nowMinute, string expected)
    {
        var now = new DateTime(2026, 6, 2, nowHour, nowMinute, 0, DateTimeKind.Local).ToUniversalTime();
        var card = new KittyCard { LastVisitUtc = new DateTime(2026, 6, day, hour, 0, 0, DateTimeKind.Local).ToUniversalTime() };
        Assert.Equal(expected, Labels.LastSeen(card, now));
        Assert.Equal("Not visited yet", Labels.LastSeen(new KittyCard(), now));
    }

    [Fact]
    public void ChangelogShowsOnlyWhatIsNew()
    {
        var all = ReleaseNotes.Parse("# Changelog\n\n## 1.2.0.0 — Unreleased\n- hidden\n\n## 1.1.0.0 — May\n- **b**\n  more\n\n## 1.0.0.0\n- a\n");
        Assert.Equal(["1.1.0.0", "1.0.0.0"], all.Select(e => e.Version.ToString()));
        Assert.Equal(["- b more"], all[0].Lines);
        Assert.Equal("1.1.0.0", Assert.Single(ReleaseNotes.NewSince(all, null, new Version(1, 1))).Version.ToString());
        Assert.Equal("1.1.0.0", Assert.Single(ReleaseNotes.NewSince(all, new Version(1, 0, 0, 0), new Version(1, 1, 0, 0))).Version.ToString());
        Assert.Empty(ReleaseNotes.NewSince(all, new Version(1, 1, 0, 0), new Version(1, 1, 0, 0)));
    }

    [Fact]
    public void HiddenCharactersInNamesAreDropped()
    {
        Assert.True(AddressText.TryReadCode(AddressText.ToCode(new KittyCard { Name = "\u0002Mi\nso\0 ", FriendName = "Miso\tTanaka", World = 1 }), out var read));
        Assert.Equal("Miso", read.Name);
        Assert.Equal("MisoTanaka", read.FriendName);
    }

    [Fact]
    public void OnlyAFriendsUnsortedHouseIsAGuess()
    {
        Assert.True(new KittyCard().IsDenAGuess());
        Assert.False(new KittyCard { FriendEstate = EstateKind.Private }.IsDenAGuess());
        Assert.False(new KittyCard { IsApartment = true }.IsDenAGuess());
        Assert.False(new KittyCard { Kind = CardKind.FreeCompany }.IsDenAGuess());
    }

    [Fact]
    public void AnUnsortedApartmentIsNotCalledACottageInTheDenList()
    {
        var card = new KittyCard { Name = "Luna", World = 1, IsApartment = true, Apartment = 12, Dens = [new Den { Kind = EstateKind.Shared }] };
        Dens.MakeFavourite(card, card.Dens[0]);
        Assert.Equal(EstateKind.Apartment, Dens.KindOf(Dens.At(card, card.Dens[0])));
    }

    [Fact]
    public void ThisChangelogShips() => Assert.Contains(ReleaseNotes.LoadEmbedded(), e => e.Lines.Count > 0);
}
