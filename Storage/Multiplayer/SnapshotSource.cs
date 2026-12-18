using Meitou.Simulation;
using Storage.Filters;
using Storage.Holds;

namespace Storage.Multiplayer;

/// <summary>
/// Publishes the windows' view with each world snapshot (docs/storage.md "Multiplayer"), from the storage and hold systems' published views. The
/// same object goes out again while none of its parts changed, so the codec writes it once.
/// </summary>
public sealed class SnapshotSource(Func<StorageSystem?> storage, Func<HoldSystem?> holds, ItemCatalog catalog) : ISnapshotSource
{
    /// <summary>
    /// The views before the storage system is made.
    /// </summary>
    static readonly IReadOnlyDictionary<string, StorehouseView> NoViews = new Dictionary<string, StorehouseView>();

    /// <summary>
    /// The view last published.
    /// </summary>
    StorageSnapshot? _last;

    public object? Publish(World world)
    {
        var system = storage();
        var views = system?.Views ?? NoViews;
        var held = holds()?.Published ?? HoldsView.Empty;
        bool? ready = system?.ReadyFrom;
        bool played = system?.PlayedBefore ?? false;

        if (_last is { } last && ReferenceEquals(last.Views, views) && ReferenceEquals(last.Holds, held) && last.ReadyFrom == ready
            && last.PlayedBefore == played)
            return last;

        return _last = new StorageSnapshot(views, held, ready, played, catalog);
    }
}
