using Meitou.Content;

namespace Storage;

/// <summary>
/// One release's changes as players see them in the What's new window (docs/storage.md "What's new").
/// </summary>
public sealed record Change(string Version, IReadOnlyList<string> Lines);

/// <summary>
/// The mod's changes by version, newest first: add an entry with each version bump that changes what players get.
/// </summary>
public static class Changes
{
    /// <summary>
    /// The most releases the window lists for a player whose last version is not known (a save that had the mod before the window existed).
    /// </summary>
    public const int UnknownShows = 5;

    /// <summary>
    /// Every release, newest first.
    /// </summary>
    public static readonly IReadOnlyList<Change> All =
    [
        new("0.1.24", ["Works with Meitou 0.27.0 and newer (it needs that version now)."]),
        new("0.1.23", ["The storehouse reaches its own outpost (plus 30 m), not 1.5 km: storages, machines and loose items in nearby towns are left alone."]),
        new("0.1.22", [
            "Haulers gather loose items only within 100 m of the storage with Pick up ticked (setting Loose item reach), not the whole 1500 m range.",
            "The end-of-round flush puts things only into the network's storages, never a storage elsewhere in range.",
        ]),
        new("0.1.21", ["This window: what changed since the version you last played."]),
        new("0.1.20", [
            "Haulers keep what they pick up from farms and the ground (it was lost, and outputs were copied).",
            "A card with Pick up ticked is a step of the grid even without wires: on its turn haulers bring it a loose item.",
        ]),
        new("0.1.19", ["Haulers empty their own resources and spare food into storage at the end of each round of the grid."]),
        new("0.1.18", ["Works with Meitou 0.24.5 and newer."]),
        new("0.1.17", ["The flow grid's card details show a short step line and the wire numbers; wire labels have more room."]),
        new("0.1.16", ["New storehouse model: the same A-frame, roofed in salvaged metal plates."]),
        new("0.1.15", [
            "Haulers never fill a storage whose Put priority is Forbidden.",
            "The storehouse stacks items 10 times larger (was 4).",
        ]),
        new("0.1.14", ["Haulers no longer get stuck carrying leftovers: they go to the storehouse, the nearest storage, or the ground."]),
        new("0.1.13", ["Shift + right-click on the storehouse gives the selected people the hauler job."]),
        new("0.1.12", ["Flow grid highlights: show unlinked cards, full storages (red) and senders with nothing to send (amber)."]),
        new("0.1.11", ["An Order toggle on the flow grid: work the whole grid in turn, or always start from the top left."]),
        new("0.1.10", ["Cards that pick up loose items have a red line along their bottom."]),
        new("0.1.9", ["The flow grid grows a row whenever a card reaches its bottom row."]),
        new("0.1.8", [
            "Haulers work the flow grid like a page: left to right, top to bottom, then round again.",
            "Copies of a card, each linked somewhere else, share its goods in turn. A Help button explains it.",
        ]),
        new("0.1.6", ["The hauling network is shown only as the flow grid; the list view is gone."]),
        new("0.1.5", ["A Pick up box on each card: haulers bring it loose items it takes."]),
        new("0.1.4", ["Copies of a card on the flow grid, so wires can meet a storage nearby."]),
        new("0.1.3", ["The Manage storehouse key (N, rebindable) opens the selected storehouse's window."]),
        new("0.1.1", ["Manage storehouse is the panel's only button, so other mods' lines cannot hide it."]),
    ];

    /// <summary>
    /// The releases after <paramref name="seen"/> up to <paramref name="current"/>, newest first; with no <paramref name="seen"/>, the newest
    /// <see cref="UnknownShows"/>.
    /// </summary>
    public static List<Change> Since(CodeModVersion? seen, CodeModVersion current)
    {
        var shown = All.Where(c => CodeModVersion.TryParse(c.Version, out var v) && v.CompareTo(current) <= 0
            && (seen is not { } s || v.CompareTo(s) > 0));
        return seen is null ? [.. shown.Take(UnknownShows)] : [.. shown];
    }

    /// <summary>
    /// Whether the window shows: <paramref name="current"/> is newer than <paramref name="seen"/> (the version last shown, empty for none), or,
    /// with none, the player has the mod's data in the save they loaded (they played an older version before the window existed).
    /// </summary>
    public static bool Shows(string seen, CodeModVersion current, bool playedBefore)
    {
        if (CodeModVersion.TryParse(seen, out var last)) return current.CompareTo(last) > 0;

        return playedBefore;
    }
}
