using GutenStructure.Localisation;

namespace Storage.Network;

/// <summary>
/// What may be wrong with a node of the hauling network, as the flow grid highlights it (docs/storage.md "Flow grid").
/// </summary>
public enum GridProblem : byte
{
    /// <summary>
    /// Nothing found.
    /// </summary>
    None,

    /// <summary>
    /// No link goes in or out and its Pick up box is not ticked: it is on the grid but nothing moves for it.
    /// </summary>
    Unlinked,

    /// <summary>
    /// Links bring it things, but it has no room for any of what its sources hold now: those links are stuck.
    /// </summary>
    Full,

    /// <summary>
    /// Links or its Pick up box would bring it things, but its Put priority is Forbidden, so haulers put nothing into it.
    /// </summary>
    PutForbidden,

    /// <summary>
    /// It sends down links and holds things, but none of them is taken by any of its targets: those links have nothing to carry. (Holding
    /// nothing right now is no problem.)
    /// </summary>
    NothingToSend,
}

/// <summary>
/// Finds what may be wrong with the network's nodes: a pure read of the network and the last scan's nodes, for the grid's highlights.
/// </summary>
public static class GridProblems
{
    /// <summary>
    /// The problem of node <paramref name="site"/>, most serious first (full, then nothing to send, then unlinked); <see cref="GridProblem.None"/>
    /// for the storehouse, a node out of the network, or one that is fine.
    /// </summary>
    public static GridProblem Of(HaulingNetwork network, IReadOnlyDictionary<string, NodeView> nodes, string site)
    {
        if (site == network.Storehouse || !network.IsActive(site) || !nodes.TryGetValue(site, out var node)) return GridProblem.None;

        var into = network.ActiveLinks.Where(l => l.To == site).ToList();
        var outOf = network.ActiveLinks.Where(l => l.From == site).ToList();
        if (node.PutForbidden && (into.Count > 0 || network.PicksUp(site))) return GridProblem.PutForbidden;
        if (into.Count > 0 && IsFull(node, into, nodes)) return GridProblem.Full;
        if (outOf.Count > 0 && !HasWork(node, outOf, nodes)) return GridProblem.NothingToSend;
        if (into.Count == 0 && outOf.Count == 0 && !network.PicksUp(site)) return GridProblem.Unlinked;

        return GridProblem.None;
    }

    /// <summary>
    /// Whether no link goes in or out of <paramref name="site"/> (its Pick up box aside): the Highlight unlinked toggle's test.
    /// </summary>
    public static bool IsUnlinked(HaulingNetwork network, string site) =>
        site != network.Storehouse && !network.ActiveLinks.Any(l => l.From == site || l.To == site);

    /// <summary>
    /// Whether the target takes some of what its link sources hold, but has room for none of it.
    /// </summary>
    static bool IsFull(NodeView target, List<NetworkLink> into, IReadOnlyDictionary<string, NodeView> nodes)
    {
        bool wanted = false;
        foreach (var link in into)
        {
            if (!nodes.TryGetValue(link.From, out var source)) continue;

            foreach (var stock in source.Holds.Where(s => target.Takes.Contains(s.Record, s.Type)))
            {
                wanted = true;
                if (target.RoomFor(stock.Record, stock.Type) > 0) return false;
            }
        }

        return wanted;
    }

    /// <summary>
    /// Whether the source holds something one of its targets takes.
    /// </summary>
    static bool HasWork(NodeView source, List<NetworkLink> outOf, IReadOnlyDictionary<string, NodeView> nodes)
    {
        // Empty now is no problem: a machine's output, a mine's ore or a storage's stock comes and goes, and the links carry it when it is there.
        var held = source.Holds.Where(s => s.Count > 0).ToList();
        return held.Count == 0 || outOf.Any(l => nodes.TryGetValue(l.To, out var target) && held.Any(s => target.Takes.Contains(s.Record, s.Type)));
    }

    /// <summary>
    /// What the grid says about a problem, for the card's details.
    /// </summary>
    public static string Describe(GridProblem problem) => problem switch
    {
        GridProblem.Full => ModText.Get("Full: no room for what its links bring."),
        GridProblem.PutForbidden => ModText.Get("Put priority Forbidden: haulers put nothing here."),
        GridProblem.NothingToSend => ModText.Get("Nothing to send: none of what it holds is taken by its links' targets."),
        GridProblem.Unlinked => ModText.Get("Unlinked: no wire in or out, and Pick up is off."),
        _ => "",
    };
}
