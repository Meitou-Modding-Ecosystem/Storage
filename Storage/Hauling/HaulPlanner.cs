using System.Numerics;
using Meitou.Data.Fcs;
using Meitou.Simulation.Items;
using Storage.Filters;
using Storage.Network;

namespace Storage.Hauling;

/// <summary>
/// Everything a plan reads: the storehouse's network and nodes, its filters, the units other haulers have claimed, what lies around to gather, and
/// how far from a Pick up node a loose item may lie (world units).
/// </summary>
public sealed record PlanInput(HaulingNetwork Network, IReadOnlyDictionary<string, NodeView> Nodes, StorehouseFilter Filter, ItemCatalog Catalog,
    IReadOnlyDictionary<(string Place, string Record), int> Claimed, IReadOnlyList<GatherSource> Gather,
    float LooseReach = StorageSettings.DefaultLooseReachMetres * 10f);

/// <summary>
/// Chooses a storehouse hauler's next trip (docs/storage.md "Haulers"). Network links come first, the link whose target ranks highest (a link
/// into the storehouse ranks by its filter tier, any other link as Normal); ties go to the next card in the grid's reading order after the one
/// last served, round to the top again (<see cref="HaulingNetwork.SendingOrder"/>, <see cref="HaulingNetwork.Cursor"/>); then gathering what the filters allow
/// into the storehouse and loose items to the nodes ticked to pick them up, the highest tier first, then the nearest to the hauler. A pure read: the
/// same input gives the same trip.
/// </summary>
public static class HaulPlanner
{
    /// <summary>
    /// The most units one trip carries.
    /// </summary>
    public const int MaxUnits = 20;

    /// <summary>
    /// The next trip for a hauler standing at <paramref name="at"/> who can carry <paramref name="carry"/> units; null when there is no work.
    /// </summary>
    public static Trip? Plan(PlanInput input, Vector3 at, int carry)
    {
        int budget = Math.Min(carry, MaxUnits);
        if (budget <= 0 || !input.Nodes.ContainsKey(input.Network.Storehouse)) return null;

        return LinkTrip(input, at, budget) ?? GatherTrip(input, at, budget);
    }

    #region Links

    /// <summary>
    /// Whether <paramref name="trip"/> (the planner's answer) ends a round of the grid, when a hauler flushes its inventory first: the grid has no
    /// link trip (none, or gathering), or, working the whole grid in turn, the trip goes back to a card at or before the one last served, so every
    /// card had its turn. Working from the top left first, a round ends only when the grid has nothing to carry.
    /// </summary>
    public static bool EndsRound(PlanInput input, Trip? trip)
    {
        if (trip is not { Step: >= 0 } link) return true;

        return input.Network.Order != FlowOrder.TopLeftFirst && input.Network.Cursor >= 0 && link.Step <= input.Network.Cursor;
    }

    /// <summary>
    /// The next trip down the network's links; null for none. The cards are tried from the one after the last served, in reading order and round
    /// again, and the first card with something to carry goes, so every card has its turn before any comes up again and a node with several
    /// cards (copies) linked to different targets sends to each in turn: the grid's A, B, C. With <see cref="FlowOrder.TopLeftFirst"/> they are
    /// tried from the top left every time instead. Within a card the stock with the highest storehouse filter tier goes first. A node that picks
    /// up loose items has a step of its own card too: when that card sends nothing now, it gathers a loose item into the node (<see cref="LooseTrip"/>).
    /// </summary>
    static Trip? LinkTrip(PlanInput input, Vector3 at, int budget)
    {
        var order = input.Network.SendingOrder();
        if (order.Count == 0) return null;

        int start = input.Network.Order == FlowOrder.TopLeftFirst ? 0 : Math.Max(0, order.FindIndex(c => c.Position > input.Network.Cursor));
        for (int k = 0; k < order.Count; k++)
        {
            var (from, card, position) = order[(start + k) % order.Count];
            // A source whose Take priority is Forbidden gives nothing; its card still has its turn.
            if (!input.Nodes.TryGetValue(from, out var source) || source.TakeForbidden) continue;

            if (BestOfCard(input, source, card, position, budget) is { } trip) return trip;
            if (card == 0 && input.Network.PicksUp(from) && LooseTrip(input, source, position, at, budget) is { } loose) return loose;
        }

        return null;
    }

    /// <summary>
    /// The card's trip of the stock with the highest storehouse filter tier; null when it has nothing to carry now.
    /// </summary>
    static Trip? BestOfCard(PlanInput input, NodeView source, int card, int position, int budget)
    {
        Trip? best = null;
        var bestRank = StoragePriority.Forbidden;
        foreach (var stock in source.Holds)
        {
            if (CardTrip(input, source, card, position, stock, budget) is not { } trip) continue;

            var rank = Rank(input, trip);
            if (best is not null && rank <= bestRank) continue;

            best = trip;
            bestRank = rank;
        }

        return best;
    }

    /// <summary>
    /// A trip of one stock down one card's links, filling the first target with room, then the next; null when none of them takes any now. The
    /// targets take turns: the trip starts at the one after the target the card last delivered to (<see cref="HaulingNetwork.LastTarget"/>), so a
    /// source with too little for every target still feeds each in turn.
    /// </summary>
    static Trip? CardTrip(PlanInput input, NodeView source, int card, int position, Stock stock, int budget)
    {
        int units = Math.Min(stock.Count - input.Claimed.GetValueOrDefault((source.Site, stock.Record)), budget);
        if (units <= 0) return null;

        var drops = new List<Drop>();
        int left = units;
        foreach (var target in Targets(input, source, card, stock))
        {
            int room = Room(input, target, stock);
            if (room <= 0) continue;

            int count = Math.Min(left, room);
            drops.Add(new Drop(target.Site, count));
            left -= count;
            if (left == 0) break;
        }

        var place = new PickPlace(PickKind.Node, source.Site, 0, source.Position);
        return drops.Count == 0 ? null : new Trip(place, stock.Record, stock.Type, units - left, drops, position, card);
    }

    /// <summary>
    /// A card's link targets that can ever take the stock (the storehouse only while its filters allow it), in link order from the one after the
    /// target the card last delivered to, round to the first.
    /// </summary>
    static IEnumerable<NodeView> Targets(PlanInput input, NodeView source, int card, Stock stock)
    {
        foreach (var link in InTurn(input.Network.OutOf(source.Site, card).ToList(), input.Network.LastTarget(source.Site, card)))
        {
            if (!input.Nodes.TryGetValue(link.To, out var target) || !target.Takes.Contains(stock.Record, stock.Type)) continue;
            if (target.Site == input.Network.Storehouse && !input.Filter.Allows(stock.Record, input.Catalog)) continue;

            yield return target;
        }
    }

    /// <summary>
    /// <paramref name="links"/> from the one after the link to <paramref name="last"/>, round to the first; as they are when none leads there.
    /// </summary>
    public static IEnumerable<NetworkLink> InTurn(List<NetworkLink> links, string? last)
    {
        int start = last is null ? 0 : links.FindIndex(l => l.To == last) + 1;
        for (int k = 0; k < links.Count; k++) yield return links[(start + k) % links.Count];
    }

    /// <summary>
    /// How many units of the stock a target takes now.
    /// </summary>
    static int Room(PlanInput input, NodeView target, Stock stock) => target.RoomFor(stock.Record, stock.Type);

    /// <summary>
    /// A link trip's rank: its best target's (the storehouse's filter tier, Normal for any other).
    /// </summary>
    static StoragePriority Rank(PlanInput input, Trip trip) =>
        trip.Drops.Max(d => d.Target == input.Network.Storehouse ? input.Filter.Level(trip.Record, input.Catalog) : StoragePriority.Normal);

    /// <summary>
    /// A pick-up step's trip: the loose item nearest the hauler that the node takes and has room for (into the storehouse only what its filters
    /// allow); null for none.
    /// </summary>
    static Trip? LooseTrip(PlanInput input, NodeView node, int position, Vector3 at, int budget)
    {
        bool house = node.Site == input.Network.Storehouse;
        var best = input.Gather
            .Where(g => g.Place.Kind == PickKind.Ground && InReach(input, g, node))
            .Where(g => !house || input.Filter.Allows(g.Record, input.Catalog))
            .Select(g => (Source: g, Units: Math.Min(Math.Min(Free(input, g), budget), node.RoomFor(g.Record, g.Type))))
            .Where(c => c.Units > 0)
            .OrderBy(c => Vector3.DistanceSquared(Flat(c.Source.Place.Position), Flat(at)))
            .ThenBy(c => c.Source.Place.Key, StringComparer.Ordinal)
            .FirstOrDefault();
        if (best.Source is null) return null;

        return new Trip(best.Source.Place, best.Source.Record, best.Source.Type, best.Units, [new Drop(node.Site, best.Units)], position);
    }

    #endregion

    #region Gathering

    /// <summary>
    /// The best gathering trip: a finished machine output into the storehouse, or a loose item to a node whose Pick up loose items box is ticked
    /// and that takes it (the storehouse only what its filters allow). The highest tier first (the storehouse's filter tier, Normal for any other
    /// node), then the source nearest the hauler, then the target nearest the source, then the lower keys; null for none.
    /// </summary>
    static Trip? GatherTrip(PlanInput input, Vector3 at, int budget)
    {
        var pickUp = input.Network.PickUpNodes.Select(s => input.Nodes.GetValueOrDefault(s)).OfType<NodeView>().ToList();
        var best = input.Gather
            .Select(g => (Source: g, Free: Free(input, g)))
            .Where(c => c.Free > 0)
            .SelectMany(c => TargetsOf(input, c.Source, pickUp).Select(t => (c.Source, c.Free, Target: t, Level: Level(input, t, c.Source))))
            .Where(c => c.Level != StoragePriority.Forbidden)
            .OrderByDescending(c => c.Level)
            .ThenBy(c => Vector3.DistanceSquared(Flat(c.Source.Place.Position), Flat(at)))
            .ThenBy(c => Vector3.DistanceSquared(Flat(c.Target.Position), Flat(c.Source.Place.Position)))
            .ThenBy(c => c.Source.Place.Key, StringComparer.Ordinal)
            .ThenBy(c => c.Target.Site, StringComparer.Ordinal)
            .Select(c => (c.Source, c.Target, Units: Math.Min(Math.Min(c.Free, budget), c.Target.RoomFor(c.Source.Record, c.Source.Type))))
            .FirstOrDefault(c => c.Units > 0);
        if (best.Source is null) return null;

        var drop = new Drop(best.Target.Site, best.Units);
        return new Trip(best.Source.Place, best.Source.Record, best.Source.Type, best.Units, [drop]);
    }

    /// <summary>
    /// Where a gather source may go: a machine's output to the storehouse; a loose item to each node that picks up loose items.
    /// </summary>
    static IEnumerable<NodeView> TargetsOf(PlanInput input, GatherSource source, List<NodeView> pickUp) =>
        source.Place.Kind == PickKind.Ground
            ? pickUp.Where(n => InReach(input, source, n))
            : input.Nodes.TryGetValue(input.Network.Storehouse, out var house) ? [house] : [];

    /// <summary>
    /// Whether a loose item lies within the loose item reach of a node that picks up (ground plane).
    /// </summary>
    static bool InReach(PlanInput input, GatherSource source, NodeView node) =>
        Vector3.DistanceSquared(Flat(source.Place.Position), Flat(node.Position)) <= input.LooseReach * input.LooseReach;

    /// <summary>
    /// A gathering trip's tier: the storehouse's filter tier for the item, Normal for any other node.
    /// </summary>
    static StoragePriority Level(PlanInput input, NodeView target, GatherSource source) =>
        target.Site == input.Network.Storehouse ? input.Filter.Level(source.Record, input.Catalog) : StoragePriority.Normal;

    /// <summary>
    /// The units of a gather source no other hauler has claimed.
    /// </summary>
    static int Free(PlanInput input, GatherSource source) => source.Count - input.Claimed.GetValueOrDefault((source.Place.Key, source.Record));

    /// <summary>
    /// A point on the ground plane.
    /// </summary>
    static Vector3 Flat(Vector3 p) => new(p.X, 0, p.Z);

    #endregion
}
