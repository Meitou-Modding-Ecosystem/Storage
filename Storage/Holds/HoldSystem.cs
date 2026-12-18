using System.Collections.Frozen;
using System.Text;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Production;

namespace Storage.Holds;

/// <summary>
/// Sets (null turns one off) a machine's Make until / Resume at (docs/storage.md "Production holds").
/// </summary>
public sealed record SetHoldCommand(string Site, int? MakeUntil, int? ResumeAt) : SimCommand;

/// <summary>
/// What a machine's panel shows of its hold: the settings, the item it counts (the output or a bench's first queued craft's), its stock in the
/// outpost and whether it is paused.
/// </summary>
public sealed record HoldView(int? MakeUntil, int? ResumeAt, string? Item, int Stock, bool Paused);

/// <summary>
/// What the panels show of the production holds: each held machine's <see cref="HoldView"/>, and the played factions' machines that take a hold.
/// Never changes once published.
/// </summary>
public sealed record HoldsView(IReadOnlyDictionary<string, HoldView> Views, IReadOnlySet<string> Machines)
{
    /// <summary>
    /// No hold and no machine.
    /// </summary>
    public static readonly HoldsView Empty = new(new Dictionary<string, HoldView>(), FrozenSet<string>.Empty);

    /// <summary>
    /// Whether the machine at <paramref name="site"/> takes a hold.
    /// </summary>
    public bool Holdable(string site) => Machines.Contains(site);

    /// <summary>
    /// The hold of the machine at <paramref name="site"/>; null when it has none.
    /// </summary>
    public HoldView? Of(string site) => Views.GetValueOrDefault(site);
}

/// <summary>
/// The production holds (docs/storage.md "Production holds"): each machine's Make until / Resume at, updated from the outpost's stock every
/// <see cref="UpdateEveryTicks"/>; the engine asks <see cref="Holds"/> whether a machine may make an item. Saved in the mod's sidecar.
/// </summary>
public sealed class HoldSystem : ITickSystem, IStateHashed, IModSaveData
{
    /// <summary>
    /// The save format version written: a count of holds, then each one's site, make until, resume at (-1: none), a count of held items and each.
    /// </summary>
    public const int Version = 1;

    /// <summary>
    /// Ticks between stock counts (one game second at 30 ticks a second).
    /// </summary>
    public const int UpdateEveryTicks = 30;

    /// <summary>
    /// Each machine's hold, by site id; only holds that are on.
    /// </summary>
    readonly SortedDictionary<string, HoldRule> _rules = new(StringComparer.Ordinal);

    /// <summary>
    /// The paused (site, item) pairs, replaced whole after each change, so any thread may ask <see cref="Holds"/>.
    /// </summary>
    volatile FrozenSet<(string Site, string Item)> _paused = FrozenSet<(string, string)>.Empty;

    /// <summary>
    /// What the panels show (each held machine's hold, the machines that take one), replaced whole by each update.
    /// </summary>
    volatile HoldsView _published = HoldsView.Empty;

    /// <summary>
    /// What the panels show, as of the last update; any thread. The snapshot carries it to every machine (docs/storage.md "Multiplayer").
    /// </summary>
    public HoldsView Published => _published;

    /// <summary>
    /// The panel views by site id; any thread.
    /// </summary>
    public IReadOnlyDictionary<string, HoldView> Views => _published.Views;

    /// <summary>
    /// Whether the played faction's machine at <paramref name="site"/> takes a hold (it makes an item); any thread, as of the last update.
    /// </summary>
    public bool Holdable(string site) => _published.Holdable(site);

    /// <summary>
    /// Whether production of <paramref name="item"/> at <paramref name="site"/> is paused; any thread.
    /// </summary>
    public bool Holds(string site, string? item) => item is not null && _paused.Contains((site, item));

    /// <summary>
    /// A machine's hold settings (none: off).
    /// </summary>
    public HoldRule? Rule(string site) => _rules.GetValueOrDefault(site);

    public void Inputs(World world, IReadOnlyList<SimCommand> commands)
    {
        foreach (var command in commands)
            if (command is SetHoldCommand set) Set(world, set);
    }

    public void SlowWorld(World world)
    {
        if (world.Tick % UpdateEveryTicks == 0) Update(world);
    }

    /// <summary>
    /// Applies a panel's settings to a complete machine of the player's that makes an item, and counts at once so the panel shows it.
    /// </summary>
    public void Set(World world, SetHoldCommand set)
    {
        if (world.Machines.Find(set.Site) is not { } m || !HoldStock.CanHold(m)) return;
        if (world.Buildings.Find(set.Site) is not { Complete: true } site || !Played.Faction(world, site.Owner)) return;

        if (!_rules.TryGetValue(set.Site, out var rule)) rule = new HoldRule();
        rule.Set(set.MakeUntil, set.ResumeAt);
        if (rule.On) _rules[set.Site] = rule;
        else _rules.Remove(set.Site);
        Update(world);
    }

    /// <summary>
    /// Counts the stock of each held machine's items, pauses or releases them, forgets holds of machines gone, and publishes the pauses and views.
    /// A machine whose building is not complete keeps its pauses as they are.
    /// </summary>
    public void Update(World world)
    {
        var counted = new Dictionary<(int Town, string Item), int>();
        var views = new Dictionary<string, HoldView>(StringComparer.Ordinal);
        foreach (var (id, rule) in _rules.ToList())
        {
            if (world.Machines.Find(id) is not { } m || !HoldStock.CanHold(m) || world.Buildings.Find(id) is not { Destroyed: false } site)
            {
                _rules.Remove(id);
                continue;
            }

            views[id] = site.Complete ? UpdateOne(world, m, site, rule, counted) : View(rule, null, 0);
        }

        var holdable = world.Machines.All
            .Where(m => HoldStock.CanHold(m) && world.Buildings.Find(m.Site) is { Complete: true, Destroyed: false } at && Played.Faction(world, at.Owner))
            .Select(m => m.Site)
            .ToFrozenSet(StringComparer.Ordinal);
        _published = new HoldsView(views, holdable);
        _paused = _rules.SelectMany(r => r.Value.Held.Select(item => (r.Key, item))).ToFrozenSet();
    }

    /// <summary>
    /// Pauses or releases each item one machine makes by its stock, forgets paused items it no longer makes, and returns its panel view.
    /// </summary>
    static HoldView UpdateOne(World world, Machine m, Meitou.Simulation.Construction.BuildSite site, HoldRule rule,
        Dictionary<(int Town, string Item), int> counted)
    {
        var items = HoldStock.ItemsOf(m);
        rule.Held.RemoveWhere(item => !items.Contains(item));
        string? shown = items.Count > 0 ? items[0] : null;
        int shownStock = 0;

        foreach (var item in items)
        {
            int stock = HoldStock.Stock(world, m, site, item, counted);
            rule.Update(item, stock);
            if (item == shown) shownStock = stock;
        }

        return View(rule, shown, shownStock);
    }

    /// <summary>
    /// A panel view of a hold.
    /// </summary>
    static HoldView View(HoldRule rule, string? item, int stock) => new(rule.MakeUntil, rule.ResumeAt, item, stock, rule.Holds(item));

    public void Hash(ref StateHasher hasher)
    {
        foreach (var (site, rule) in _rules)
        {
            hasher.Add(Rng.StableHash(site));
            hasher.Add(rule.MakeUntil ?? -1);
            hasher.Add(rule.ResumeAt ?? -1);
            hasher.Add(rule.Held.Count);
            foreach (var item in rule.Held) hasher.Add(Rng.StableHash(item));
        }
    }

    public void Write(Stream stream)
    {
        using var w = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        w.Write(Version);
        w.Write(_rules.Count);
        foreach (var (site, rule) in _rules)
        {
            w.Write(site);
            w.Write(rule.MakeUntil ?? -1);
            w.Write(rule.ResumeAt ?? -1);
            w.Write(rule.Held.Count);
            foreach (var item in rule.Held) w.Write(item);
        }
    }

    public void Read(Stream stream)
    {
        _rules.Clear();
        using var r = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
        if (r.ReadInt32() > Version) return;

        int count = r.ReadInt32();
        for (int k = 0; k < count; k++)
        {
            string site = r.ReadString();
            var rule = new HoldRule();
            int until = r.ReadInt32();
            int at = r.ReadInt32();
            rule.Set(until < 0 ? null : until, at < 0 ? null : at);
            int held = r.ReadInt32();
            for (int h = 0; h < held; h++) rule.Held.Add(r.ReadString());
            if (rule.On) _rules[site] = rule;
        }

        _paused = _rules.SelectMany(p => p.Value.Held.Select(item => (p.Key, item))).ToFrozenSet();
    }
}
