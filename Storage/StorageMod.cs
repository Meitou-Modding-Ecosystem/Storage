using GutenStructure.Localisation;
using GutenStructure.WhatsNew;
using Meitou.Data.Fcs;
using Meitou.Modding;
using Meitou.Simulation;
using Storage.Filters;
using Storage.Hauling;
using Storage.Holds;
using Storage.Multiplayer;
using Storage.Network;
using Storage.Records;
using Storage.Ui;

namespace Storage;

/// <summary>
/// The mod's entry, named by "entry" in meitou.json (docs/storage.md): adds the storehouse in the data phase, then registers the settings, the
/// hauler job, the outdoor rule, the system, the panel button and the Manage storehouse window.
/// </summary>
public sealed class StorageMod : IMod, IModDataPhase
{
    /// <summary>
    /// The mod's manifest id.
    /// </summary>
    public const string Id = "storage";

    /// <summary>
    /// The system of the latest world, for the snapshot view.
    /// </summary>
    StorageSystem? _latest;

    /// <summary>
    /// The production holds of the latest world.
    /// </summary>
    HoldSystem? _holds;

    /// <summary>
    /// Adds the storehouse and its unlock to the merged game data.
    /// </summary>
    public void EditData(ModDataContext context) => StorehouseRecords.Apply(context);

    /// <summary>
    /// Registers everything the mod runs.
    /// </summary>
    public void Initialize(ModContext context)
    {
        ModText.Register(context);
        var settings = context.AddSettings(StorageSettings.Current);
        context.AddJobType(HaulerJobs.Type, HaulerJobs.Name);
        if (context.Data.Find(Ids.Storehouse) is not null) context.AddJobOffer(HaulerJobs.Offer());

        context.AddPlacementRule(Placement.Rule);

        var names = context.Data.OfType(FcsRecordType.Building).ToDictionary(b => b.StringId, b => b.Name, StringComparer.Ordinal);
        var data = new ScanData(ItemCatalog.From(context.Data), record => names.GetValueOrDefault(record));
        context.AddSystem("storage", _ => _latest = new StorageSystem(data), SystemAnchor.End);
        context.AddSystem("holds", _ => _holds = new HoldSystem(), SystemAnchor.End);
        var hold = ProductionHook.Find();
        bool hooked = hold is not null;
        if (hold is not null)
            context.AddSystem("hold hook", _ => ProductionHook.Create(hold, (site, item) => _holds?.Holds(site, item) == true), SystemAnchor.End);
        else
            context.Log("This Meitou cannot pause machines: production holds are kept but do nothing until a newer version.");

        var feed = Network(context, data.Catalog);
        var holdWindow = new HoldWindow(() => feed.Current?.Holds, () => hooked);
        var windowSize = settings.Settings.First(s => s.Key == nameof(StorageSettings.WindowSize));
        context.AddUi(new StorageUi(() => feed.Current, context, holdWindow, size => windowSize.Set(size)));
        WhatsNewWindow.Add(context, settings, () => feed.Current?.ReadyFrom is not null, () => PlayedBefore(feed.Current));
        context.AddDebugCommand("Storage: storehouses", _ => Told(context, Summary(feed.Current)));
    }

    /// <summary>
    /// The snapshot extra's name: known everywhere as <c>storage:view</c>.
    /// </summary>
    public const string ViewName = "view";

    /// <summary>
    /// Registers what crosses between machines in multiplayer (docs/storage.md "Multiplayer"): every command, and the windows' view, published by
    /// the server with each snapshot and read by every machine's windows from the feed returned.
    /// </summary>
    StorageFeed Network(ModContext context, ItemCatalog catalog)
    {
        CommandTypes.Register(context);
        context.RegisterSnapshotExtra(ViewName, new SnapshotCodec(catalog));
        context.AddSystem("storage view", _ => new SnapshotSource(() => _latest, () => _holds, catalog), SystemAnchor.End);
        var feed = new StorageFeed();
        context.AddFrame(frame => feed.Take(frame.Snapshot));
        return feed;
    }

    /// <summary>
    /// Whether the world of <paramref name="view"/> came from a save that had the mod's data: the What's new window then shows a player who kept
    /// no seen version the newest releases; anyone else starts from this version.
    /// </summary>
    public static bool PlayedBefore(StorageSnapshot? view) => view is { ReadyFrom: true, PlayedBefore: true };

    /// <summary>
    /// The debug row's answer: each storehouse's nodes, links, items and haulers.
    /// </summary>
    static string Summary(StorageSnapshot? system)
    {
        if (system is null) return "no world yet";
        if (system.Views.Count == 0) return "no storehouse yet";

        return string.Join("; ", system.Views.Values.Select(v =>
            $"{v.Name}: {v.Nodes.Count} nodes, {v.Network.Links.Count} links, {v.Inventory.Sum(l => l.Count)} items, {v.Haulers.Count} haulers"));
    }

    /// <summary>
    /// Logs a debug answer too (the status line shows only its start).
    /// </summary>
    static string Told(ModContext context, string answer)
    {
        context.Log(answer);
        return answer;
    }
}
