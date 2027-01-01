using System;
using System.Collections.Generic;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Services;

namespace KittyList.Core;

/// <summary>
/// Everything that moves your character goes through the Lifestream plugin's public IPC.
/// Every call is guarded: if Lifestream is missing or updating, calls fail politely instead of crashing.
/// </summary>
public sealed class Lifestream
{
    private readonly IPluginLog log;
    private readonly ICallGateSubscriber<LifestreamAddress, object> goTo;
    private readonly ICallGateSubscriber<LifestreamAddress, bool> isHere;
    private readonly ICallGateSubscriber<string, object> command;
    private readonly ICallGateSubscriber<uint, bool> changeWorld;
    private readonly ICallGateSubscriber<string, bool> canVisitNear;
    private readonly ICallGateSubscriber<string, bool> canVisitFar;
    private readonly ICallGateSubscriber<bool> isBusy;
    private readonly ICallGateSubscriber<object> abort;
    private readonly ICallGateSubscriber<bool> home;
    private readonly ICallGateSubscriber<bool> freeCompany;
    private readonly ICallGateSubscriber<bool> apartment;
    private readonly ICallGateSubscriber<bool?> hasShared;
    private readonly ICallGateSubscriber<(int Kind, int Ward, int Plot)?> currentPlot;
    private readonly ICallGateSubscriber<List<LifestreamAddress>> addressBook;

    public Lifestream(IDalamudPluginInterface pi, IPluginLog log)
    {
        this.log = log;
        this.goTo = pi.GetIpcSubscriber<LifestreamAddress, object>("Lifestream.GoToHousingAddress");
        this.isHere = pi.GetIpcSubscriber<LifestreamAddress, bool>("Lifestream.IsHere");
        this.command = pi.GetIpcSubscriber<string, object>("Lifestream.ExecuteCommand");
        this.changeWorld = pi.GetIpcSubscriber<uint, bool>("Lifestream.ChangeWorldById");
        this.canVisitNear = pi.GetIpcSubscriber<string, bool>("Lifestream.CanVisitSameDC");
        this.canVisitFar = pi.GetIpcSubscriber<string, bool>("Lifestream.CanVisitCrossDC");
        this.isBusy = pi.GetIpcSubscriber<bool>("Lifestream.IsBusy");
        this.abort = pi.GetIpcSubscriber<object>("Lifestream.Abort");
        this.home = pi.GetIpcSubscriber<bool>("Lifestream.TeleportToHome");
        this.freeCompany = pi.GetIpcSubscriber<bool>("Lifestream.TeleportToFC");
        this.apartment = pi.GetIpcSubscriber<bool>("Lifestream.TeleportToApartment");
        this.hasShared = pi.GetIpcSubscriber<bool?>("Lifestream.HasSharedEstate");
        this.currentPlot = pi.GetIpcSubscriber<(int Kind, int Ward, int Plot)?>("Lifestream.GetCurrentPlotInfo");
        this.addressBook = pi.GetIpcSubscriber<List<LifestreamAddress>>("Lifestream.GetAddressBookEntries");
    }

    public bool Available => this.goTo.HasAction;

    public bool GoTo(KittyCard card) => this.Try(() => { this.goTo.InvokeAction(card.ToLifestream()); return true; });

    /// <summary>Runs a Lifestream command, the same as typing it after /li.</summary>
    public bool Command(string text) => this.Try(() => { this.command.InvokeAction(text); return true; });

    public bool ChangeWorld(uint world) => this.Try(() => this.changeWorld.InvokeFunc(world));

    /// <summary>False for a world the game doesn't let you visit, like one in Japan from North America. Null when Lifestream can't tell.</summary>
    public bool? CanVisit(string world) => this.Try<bool?>(() => this.canVisitNear.InvokeFunc(world) || this.canVisitFar.InvokeFunc(world));

    /// <summary>Lifestream's check ignores the world, so callers must compare that themselves.</summary>
    public bool IsHere(KittyCard card) => this.Try(() => this.isHere.InvokeFunc(card.ToLifestream()));

    public bool IsBusy() => this.Try(() => this.isBusy.InvokeFunc());

    public void Stop() => this.Try(() => { this.abort.InvokeAction(); return true; });

    public bool GoHome() => this.Try(() => this.home.InvokeFunc());

    public bool GoToFreeCompany() => this.Try(() => this.freeCompany.InvokeFunc());

    public bool GoToApartment() => this.Try(() => this.apartment.InvokeFunc());

    /// <summary>A house you're a tenant of. With more than one, Lifestream goes to the one you prefer in its settings.</summary>
    public bool GoToShared() => this.Command("shared");

    /// <summary>Null when Lifestream can't tell.</summary>
    public bool? HasShared() => this.Try(() => this.hasShared.InvokeFunc());

    /// <summary>The plot you're standing on, or null. Lifestream counts wards and plots from 0; we count from 1.</summary>
    public (District District, int Ward, int Plot)? CurrentPlot()
    {
        var p = this.Try(() => this.currentPlot.InvokeFunc());
        return p is { } v && Enum.IsDefined((District)v.Kind) ? ((District)v.Kind, v.Ward + 1, v.Plot + 1) : null;
    }

    public List<LifestreamAddress> AddressBook() => this.Try(() => this.addressBook.InvokeFunc()) ?? [];

    private T? Try<T>(Func<T> call)
    {
        if (!this.Available) return default;
        try
        {
            return call();
        }
        catch (Exception e)
        {
            this.log.Warning(e, "Lifestream call failed");
            return default;
        }
    }
}
