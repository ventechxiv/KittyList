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
        var card = new KittyCard { Name = "Miso", Note = "secret", World = 63, Ward = 5, Plot = 32, Visits = 777, BirthMonth = 2, BirthDay = 3, Accessory = Accessory.Scarf };
        var code = AddressText.ToCode(card);
        var json = Encoding.UTF8.GetString(Convert.FromBase64String(code[5..]));
        Assert.DoesNotContain("secret", json);
        Assert.DoesNotContain("777", json);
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
    public void ThisChangelogShips() => Assert.Contains(ReleaseNotes.LoadEmbedded(), e => e.Lines.Count > 0);
}
