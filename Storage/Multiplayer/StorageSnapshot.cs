using Storage.Filters;
using Storage.Holds;

namespace Storage.Multiplayer;

/// <summary>
/// What the mod's windows show (docs/storage.md "Multiplayer"), published with each world snapshot so a joined player's machine, which runs no
/// mod system, sees the same as the server's: every played faction's storehouse views, the production holds, and whether the world is ready and
/// came from a save that had the mod's data. Never changes once published.
/// </summary>
public sealed class StorageSnapshot(IReadOnlyDictionary<string, StorehouseView> views, HoldsView holds, bool? readyFrom, bool playedBefore,
    ItemCatalog catalog)
{
    /// <summary>
    /// The storehouse views by site id.
    /// </summary>
    public IReadOnlyDictionary<string, StorehouseView> Views => views;

    /// <summary>
    /// The production holds.
    /// </summary>
    public HoldsView Holds => holds;

    /// <summary>
    /// Null until the world is ready, then whether it came from a save.
    /// </summary>
    public bool? ReadyFrom => readyFrom;

    /// <summary>
    /// Whether the loaded save had the mod's data.
    /// </summary>
    public bool PlayedBefore => playedBefore;

    /// <summary>
    /// The item catalog of the merged data (each machine builds its own; it never crosses the wire).
    /// </summary>
    public ItemCatalog Catalog => catalog;
}

/// <summary>
/// Turns the snapshots the game hands the mod's frame into the windows' view (docs/storage.md "Multiplayer"): the same on the server and on a
/// joined player's machine.
/// </summary>
public sealed class StorageFeed
{
    /// <summary>
    /// The view of the newest snapshot; null before a world publishes one.
    /// </summary>
    volatile StorageSnapshot? _current;

    /// <summary>
    /// The view of the newest snapshot; null before a world publishes one.
    /// </summary>
    public StorageSnapshot? Current => _current;

    /// <summary>
    /// Takes the view of <paramref name="snapshot"/> (none: no world).
    /// </summary>
    public void Take(Meitou.Simulation.WorldSnapshot? snapshot) => _current = snapshot?.Extra<StorageSnapshot>();
}
