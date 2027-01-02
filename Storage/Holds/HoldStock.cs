using System.Numerics;
using System.Reflection;
using Meitou.Simulation;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Production;

namespace Storage.Holds;

/// <summary>
/// What a production hold counts (docs/storage.md "Production holds"): the items a machine makes and the stock of each in its outpost.
/// </summary>
public static class HoldStock
{
    /// <summary>
    /// The engine's crafting bill type (Meitou 0.53.0), by name.
    /// </summary>
    public const string CraftBill = "Meitou.Simulation.Production.CraftBill";

    /// <summary>
    /// Whether the running engine has crafting bills, which hold a bench's crafts themselves, so benches take no hold of the mod's.
    /// </summary>
    public static bool BenchesUseBills { get; } = HasBills(typeof(World).Assembly);

    /// <summary>
    /// Whether <paramref name="engine"/> has the crafting bill type.
    /// </summary>
    public static bool HasBills(Assembly engine) => engine.GetType(CraftBill) is not null;

    /// <summary>
    /// Whether <paramref name="m"/> takes a hold on the running engine (<see cref="CanHold(Machine, bool)"/>).
    /// </summary>
    public static bool CanHold(Machine m) => CanHold(m, BenchesUseBills);

    /// <summary>
    /// Whether <paramref name="m"/> takes a hold: it makes an item (a production machine's or farm's output, or a crafting bench's queue where
    /// there are no crafting bills, <paramref name="bills"/> false) and is not a storage.
    /// </summary>
    public static bool CanHold(Machine m, bool bills) => !m.Data.IsStorage && (m.Output is not null || !bills && m.Craft is not null);

    /// <summary>
    /// The items <paramref name="m"/> makes on the running engine (<see cref="ItemsOf(Machine, bool)"/>).
    /// </summary>
    public static List<string> ItemsOf(Machine m) => ItemsOf(m, BenchesUseBills);

    /// <summary>
    /// The items <paramref name="m"/> makes, the one it works first leading: its output's, or (without crafting bills, <paramref name="bills"/>
    /// false) a bench's queued crafts' items in queue order, each once.
    /// </summary>
    public static List<string> ItemsOf(Machine m, bool bills)
    {
        var items = new List<string>();
        if (m.Output is { } output) items.Add(output.Recipe.Item);
        if (!bills && m.Craft is { } craft)
        {
            foreach (var job in craft.Queue)
                if (!items.Contains(job.Option.Item)) items.Add(job.Option.Item);
        }

        return items;
    }

    /// <summary>
    /// The stock of <paramref name="item"/> for <paramref name="m"/>'s hold: in an outpost of its owner, every complete, standing machine of that
    /// owner in the outpost (counted once a tick in <paramref name="counted"/> for all its machines); outside one, the machine itself and every
    /// complete storage of the same owner within <see cref="ConstructionSystem.SourceRangeSquared"/> (the range its operators fetch from).
    /// </summary>
    public static int Stock(World world, Machine m, BuildSite site, string item, Dictionary<(int Town, string Item), int> counted)
    {
        if (OutpostOf(world, site) is not { } town) return Count(m, item) + NearbyStock(world, m, site, item);
        if (counted.TryGetValue((town, item), out int known)) return known;

        int stock = 0;
        foreach (var other in world.Machines.All)
            if (world.Buildings.Find(other.Site) is { } at && InOutpost(at, town, site.Owner)) stock += Count(other, item);

        counted[(town, item)] = stock;
        return stock;
    }

    /// <summary>
    /// The units of <paramref name="item"/> one machine holds: its storage grid's stacks, its output and a bench's finished items. Inputs are left
    /// out (they are being used up), and so are bags inside the grid.
    /// </summary>
    public static int Count(Machine m, string item)
    {
        int units = 0;
        if (m.Storage is { } grid)
        {
            foreach (var stack in grid.Items)
                if (stack.Record == item) units += stack.Quantity;
        }

        if (m.Output is { } output && output.Recipe.Item == item) units += output.Count;
        if (m.Craft is { } craft)
        {
            foreach (var done in craft.Done)
                if (done.Record == item) units += done.Quantity;
        }

        return units;
    }

    /// <summary>
    /// The player outpost <paramref name="site"/> stands in and its owner owns; null for a building outside every outpost.
    /// </summary>
    static int? OutpostOf(World world, BuildSite site) =>
        site.Town != 0 && world.Buildings.FindTown(site.Town) is { } town && town.Owner == site.Owner ? site.Town : null;

    /// <summary>
    /// Whether <paramref name="at"/> is a complete, standing building of <paramref name="owner"/>'s in outpost <paramref name="town"/>.
    /// </summary>
    static bool InOutpost(BuildSite at, int town, int owner) => at is { Complete: true, Destroyed: false } && at.Town == town && at.Owner == owner;

    /// <summary>
    /// The stock of <paramref name="item"/> in the complete storages of <paramref name="site"/>'s owner within the source range of
    /// <paramref name="m"/>, the machine itself left out.
    /// </summary>
    static int NearbyStock(World world, Machine m, BuildSite site, string item)
    {
        int stock = 0;
        foreach (var other in world.Machines.All)
        {
            if (other == m || other.Storage is null || !other.Data.IsStorage) continue;
            if (world.Buildings.Find(other.Site) is not { Complete: true, Destroyed: false } at || at.Owner != site.Owner) continue;
            if (Vector3.DistanceSquared(at.Position, site.Position) > ConstructionSystem.SourceRangeSquared) continue;

            stock += Count(other, item);
        }

        return stock;
    }
}
