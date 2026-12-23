using System;
using System.Collections.Generic;
using Dalamud.Configuration;
using KittyList.Core;

namespace KittyList;

/// <summary>Saved by number, so add new ones at the end.</summary>
public enum ThemeName { StrawberryMilk, MatchaCat, MidnightZoomies, BlueberryCream, LavenderNap, PeachTea, CocoaNight }

[Serializable]
public class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;
    public List<KittyCard> Cards { get; set; } = [];
    public ThemeName Theme { get; set; } = ThemeName.StrawberryMilk;
    public bool ChatMeows { get; set; } = true;

    /// <summary>Ask "are you sure?" before every Pounce. Trips to another data center always ask.</summary>
    public bool ConfirmPounce { get; set; }
    public int TotalPets { get; set; }
    public bool BirthdayAlerts { get; set; } = true;

    /// <summary>The last day the birthday pop-up was shown, so it only appears once a day.</summary>
    public string LastBirthdayAlert { get; set; } = "";
    public string LastSeenChangelog { get; set; } = "";

    public void Save() => Plugin.PluginInterface.SavePluginConfig(this);
}
