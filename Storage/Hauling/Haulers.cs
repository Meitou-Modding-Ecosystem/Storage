using System.Numerics;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Ai;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Production;
using Storage.Network;

namespace Storage.Hauling;

/// <summary>
/// One stop of a hauler's errand: where to go, what is done on arrival (false: the errand is called off), the site a drop-off stop puts
/// units into (null for the pick-up), and the building the stop is at ("" for a spot on the ground), whose edge the hauler's reach is measured to.
/// </summary>
public sealed record Stop(Vector3 Point, Func<World, int, bool> Done, string? Target = null, string Site = "");

/// <summary>
/// A hauler's errand: the job it serves (its index in the job list), its storehouse, its trip, its stops left, and when the work at the current stop
/// ends (NaN while walking). Not saved: tasks are not, so a loaded hauler plans again; what it carries stays in its inventory and its next errand
/// puts it away first.
/// </summary>
public sealed class Errand(int job, string storehouse, Trip trip)
{
    /// <summary>
    /// The job's index in the character's job list, kept in step with the list as the player reorders or shortens it (<see cref="Haulers"/>).
    /// </summary>
    public int Job { get; set; } = job;

    /// <summary>
    /// The storehouse the job is at.
    /// </summary>
    public string Storehouse { get; } = storehouse;

    /// <summary>
    /// The trip, cut to what was picked once picked. Setting it drops the drop-off stops of targets it no longer has, so a hauler who picked up
    /// fewer units than planned does not walk to a target with nothing for it.
    /// </summary>
    public Trip Trip
    {
        get => _trip;
        set
        {
            _trip = value;
            DropStopsOff(value);
        }
    }

    /// <summary>
    /// The trip.
    /// </summary>
    Trip _trip = trip;

    /// <summary>
    /// Keeps the pick-up stop and the drop-off stops of <paramref name="trip"/>'s targets, in order.
    /// </summary>
    void DropStopsOff(Trip trip)
    {
        var kept = Stops.Where(s => s.Target is null || trip.Drops.Any(d => d.Target == s.Target)).ToList();
        if (kept.Count == Stops.Count) return;

        Stops.Clear();
        foreach (var stop in kept) Stops.Enqueue(stop);
    }

    /// <summary>
    /// Whether the units are picked up (the claim on them ends).
    /// </summary>
    public bool Picked { get; set; }

    /// <summary>
    /// The stops left, the current one first.
    /// </summary>
    public Queue<Stop> Stops { get; } = [];

    /// <summary>
    /// The game hour the work at the current stop ends; NaN while walking.
    /// </summary>
    public double WorkUntil { get; set; } = double.NaN;

    /// <summary>
    /// How many walks to the current stop ended short of it.
    /// </summary>
    public int Misses { get; set; }
}

/// <summary>
/// The storehouse hauler job's contributor (docs/storage.md "Haulers"): for each listed hauler job the chooser asks whether there is a trip
/// (<see cref="HaulPlanner"/>), starts it on the job's row and the system's serial step walks it on: pick up, then each drop-off, then anything
/// left over back into the storehouse.
/// </summary>
public sealed class Haulers(Func<World, string, PlanInput?> plans, Action<string, Trip> served) : IJobSource
{
    #region Errands

    /// <summary>
    /// How near (ground plane) to a stop counts as there, in world units.
    /// </summary>
    public const float Reach = 30;

    /// <summary>
    /// How many times a walk that ended short of its stop is tried again before the errand is called off.
    /// </summary>
    public const int Retries = 2;

    /// <summary>
    /// Game hours the hauler works at each stop (picking up or putting down).
    /// </summary>
    public const double Handling = 0.03;

    /// <summary>
    /// Each hauler's errand.
    /// </summary>
    readonly SortedDictionary<CharacterId, Errand> _errands = new(Comparer<CharacterId>.Create(Compare));

    /// <summary>
    /// The records each hauler carries for its job (picked up and not yet all put down), with their record types: what a later errand puts away
    /// first, so its own things stay with it.
    /// </summary>
    readonly SortedDictionary<CharacterId, SortedDictionary<string, FcsRecordType>> _carried = new(Comparer<CharacterId>.Create(Compare));

    /// <summary>
    /// The lasting id of each hauler that carries something for its job, given as it picks up, so the save can name it.
    /// </summary>
    readonly Dictionary<CharacterId, LastingId> _lasting = [];

    /// <summary>
    /// Carried records read from a save, by lasting id, waiting for their hauler to be found in the world.
    /// </summary>
    readonly List<CarriedRecord> _loaded = [];

    /// <summary>
    /// The errands under way, for the debug row and the window.
    /// </summary>
    public int Busy => _errands.Count;

    /// <summary>
    /// The units each errand not yet picked up holds claimed, by (place key, record), so two haulers do not go for the same units.
    /// </summary>
    public IReadOnlyDictionary<(string Place, string Record), int> Claimed()
    {
        var claimed = new Dictionary<(string, string), int>();
        foreach (var errand in _errands.Values.Where(e => !e.Picked))
        {
            var key = (errand.Trip.From.Key, errand.Trip.Record);
            claimed[key] = claimed.GetValueOrDefault(key) + errand.Trip.Count;
        }

        return claimed;
    }

    /// <summary>
    /// What each hauler of a storehouse is doing, for the window: (character, record, units, picked).
    /// </summary>
    public IEnumerable<(CharacterId Who, Trip Trip, bool Picked)> At(string storehouse) =>
        _errands.Where(e => e.Value.Storehouse == storehouse).Select(e => (e.Key, e.Value.Trip, e.Value.Picked));

    /// <summary>
    /// A stable order of character ids.
    /// </summary>
    static int Compare(CharacterId a, CharacterId b) => a.Slot != b.Slot ? a.Slot.CompareTo(b.Slot) : a.Generation.CompareTo(b.Generation);

    #endregion

    #region Chooser

    /// <summary>
    /// Runs while the character works this job's errand; else whether there is something to put away or a trip to make.
    /// </summary>
    public DecisionCheck CanRun(World world, int slot, int k)
    {
        if (JobAt(world, slot, k) is not { Site: { } storehouse } job || job.Type != HaulerJobs.Type) return DecisionCheck.No(null);
        if (_errands.TryGetValue(world.Characters.IdOf(slot), out var errand) && JobOf(world, slot, errand) == k) return DecisionCheck.Runs;

        return Next(world, slot, storehouse) is not null ? DecisionCheck.Run : DecisionCheck.No(null);
    }

    /// <summary>
    /// Plans the job's errand and walks to its first stop; an errand under way for it goes on.
    /// </summary>
    public void Start(World world, int slot, int k)
    {
        var who = world.Characters.IdOf(slot);
        if (_errands.TryGetValue(who, out var current) && JobOf(world, slot, current) == k)
        {
            current.Job = k;
            Resume(world, slot, current);
            return;
        }

        if (JobAt(world, slot, k) is not { Site: { } storehouse } || Next(world, slot, storehouse) is not { } trip) return;

        var errand = new Errand(k, storehouse, trip);
        Lay(world, errand);
        _errands[who] = errand;
        Walk(world, slot, errand);
    }

    /// <summary>
    /// The job can no longer run: its errand ends.
    /// </summary>
    public void Stop(World world, int slot, int k)
    {
        var who = world.Characters.IdOf(slot);
        if (!_errands.TryGetValue(who, out var errand) || JobOf(world, slot, errand) != k) return;

        _errands.Remove(who);
        TaskStart.Stand(world.Characters, slot);
    }

    /// <summary>
    /// The hauler's next trip: units it carries for the job put away first; then, at the end of a round of the grid (the planner's trip starts the
    /// grid over, or the grid has nothing to carry), its own inventory flushed as the game's Ditch resources would
    /// (<see cref="Ditchable"/>, <see cref="HaulPlanner.EndsRound"/>); else the planner's trip.
    /// </summary>
    Trip? Next(World world, int slot, string storehouse)
    {
        if (plans(world, storehouse) is not { } input || world.Characters.Cold(slot)?.Inventory is not { } carried) return null;

        var at = world.Characters.Next[slot].Position;
        var jobRecords = Carried(world.Characters.IdOf(slot)).ToList();
        var left = jobRecords.Select(r => (r.Key, r.Value, Carrying.Count(carried, r.Key)));
        if (PutAway(input, at, left) is { } putAway) return putAway;

        var trip = HaulPlanner.Plan(input, at, HaulPlanner.MaxUnits);
        if (!HaulPlanner.EndsRound(input, trip)) return trip;

        var job = jobRecords.Select(r => r.Key).ToHashSet(StringComparer.Ordinal);
        return PutAway(input, at, Ditchable(carried).Where(d => !job.Contains(d.Record)), toGround: false) ?? trip;
    }

    /// <summary>
    /// What the game's Ditch resources (row 242) carries off a character's inventory, by record: ITEMs of item function 0 (goods, resources) or 15
    /// (raw food), and food (function 3) but the first, so the hauler keeps a meal; weapons, armour, kits and backpacks stay, and so does whatever
    /// it wears (<see cref="Carrying.InGrid"/>: a belt lantern is an ITEM of function 0).
    /// </summary>
    public static List<(string Record, FcsRecordType Type, int Count)> Ditchable(Meitou.Simulation.Items.Inventory inventory)
    {
        var counts = new List<(string Record, FcsRecordType Type, int Count)>();
        bool fed = false;
        foreach (var item in inventory.All())
        {
            if (item.Type != FcsRecordType.Item || item.Contents is not null || !Carrying.InGrid(item)) continue;

            int units = item.Quantity;
            if (item.ItemFunction == Meitou.Simulation.Items.FeedSystem.FoodFunction)
            {
                if (!fed)
                {
                    fed = true;
                    continue;
                }
            }
            else if (item.ItemFunction is not (0 or Meitou.Simulation.Items.FeedSystem.RawFoodFunction)) continue;

            int at = counts.FindIndex(c => c.Record == item.Record);
            if (at < 0) counts.Add((item.Record, item.Type, units));
            else counts[at] = counts[at] with { Count = counts[at].Count + units };
        }

        return counts;
    }

    /// <summary>
    /// The site of a ditch drop: no building, so the units go on the ground where the hauler stands at the storehouse.
    /// </summary>
    public const string Ground = "";

    /// <summary>
    /// A trip that takes the units the hauler still carries for its job (left over from an earlier trip, when a target took fewer than planned):
    /// into the storehouse while its filters allow them and it has room, else into the network's node nearest the hauler that takes them, else into the nearest storage or
    /// machine in range that does (as the game's Ditch resources looks for a storage), else onto the ground at the storehouse, so a hauler never
    /// stays loaded; null when it carries none. With <paramref name="toGround"/> false (a flush of the hauler's own things) only the network's
    /// nodes take them and nothing goes on the ground: a record none of them takes stays carried.
    /// </summary>
    public static Trip? PutAway(PlanInput input, Vector3 at, IEnumerable<(string Record, FcsRecordType Type, int Count)> carried,
        bool toGround = true)
    {
        if (!input.Nodes.TryGetValue(input.Network.Storehouse, out var storehouse)) return null;

        var here = new PickPlace(PickKind.Node, "", 0, storehouse.Position);
        foreach (var (record, type, count) in carried)
        {
            if (count <= 0) continue;

            var (target, room) = LeftoverTarget(input, storehouse, at, record, type, networkOnly: !toGround);
            if (target is null && !toGround) continue;

            int units = target is null ? count : Math.Min(count, room);
            return new Trip(here with { Position = target?.Position ?? storehouse.Position }, record, type, units,
                [new Drop(target?.Site ?? Ground, units)]);
        }

        return null;
    }

    /// <summary>
    /// Where leftover units of a record go: the storehouse while its filters allow the record and it has room, else the network's node with room nearest the hauler, else
    /// any in range but a <see cref="NodeView.WiredOnly"/> one (not with <paramref name="networkOnly"/>); null for none.
    /// </summary>
    static (NodeView? Target, int Room) LeftoverTarget(PlanInput input, NodeView storehouse, Vector3 at, string record, FcsRecordType type,
        bool networkOnly = false)
    {
        int room = input.Filter.Allows(record, input.Catalog) ? storehouse.RoomFor(record, type) : 0;
        if (room > 0) return (storehouse, room);

        var nearest = input.Nodes.Values
            .Where(n => n.Site != storehouse.Site && n.RoomFor(record, type) > 0)
            .Where(n => (!networkOnly && !n.WiredOnly) || input.Network.IsActive(n.Site))
            .OrderBy(n => input.Network.IsActive(n.Site) ? 0 : 1)
            .ThenBy(n => Vector3.DistanceSquared(n.Position, at))
            .ThenBy(n => n.Site, StringComparer.Ordinal)
            .FirstOrDefault();
        return nearest is null ? (null, 0) : (nearest, nearest.RoomFor(record, type));
    }

    #endregion

    #region Stepping

    /// <summary>
    /// The serial step: each errand whose character left its row (an order, a fight) is dropped; an arrived one works; finished work moves on.
    /// </summary>
    public void Step(World world)
    {
        Restore(world);
        Tidy(world);
        foreach (var (who, errand) in _errands.ToList())
        {
            if (!world.Characters.TryResolveNext(who, out int slot) || !OnRow(world, slot) || JobOf(world, slot, errand) < 0)
            {
                _errands.Remove(who);
                continue;
            }

            errand.Job = JobOf(world, slot, errand);
            StepOne(world, slot, who, errand);
        }
    }

    /// <summary>
    /// One errand: work on arrival, move on when the work is done.
    /// </summary>
    void StepOne(World world, int slot, CharacterId who, Errand errand)
    {
        var stop = errand.Stops.Peek();
        if (double.IsNaN(errand.WorkUntil))
        {
            if (!Arrived(world, slot, stop))
            {
                Missed(world, slot, who, errand);
                return;
            }

            errand.Misses = 0;
            errand.WorkUntil = world.GameHours + Handling;
            Work(world, slot, errand);
        }

        if (world.GameHours < errand.WorkUntil) return;

        errand.Stops.Dequeue();
        errand.WorkUntil = double.NaN;
        if (!stop.Done(world, slot) || errand.Stops.Count == 0) Finish(world, slot, who);
        else Walk(world, slot, errand);
    }

    /// <summary>
    /// Lays out an errand's stops: the pick-up (none for units already carried), each drop-off in order, and the storehouse for what is left.
    /// </summary>
    void Lay(World world, Errand errand)
    {
        var trip = errand.Trip;
        if (trip.From.Site.Length == 0 && trip.From.Kind == PickKind.Node) errand.Picked = true;
        else errand.Stops.Enqueue(new Stop(trip.From.Position, (w, s) => PickUp(w, s, errand), Site: trip.From.Site));

        foreach (var drop in trip.Drops)
        {
            var point = world.Buildings.Find(drop.Target)?.Position ?? trip.From.Position;
            errand.Stops.Enqueue(new Stop(point, (w, s) => DropOff(w, s, errand, drop.Target), drop.Target, drop.Target));
        }
    }

    /// <summary>
    /// Picks the trip's units up and cuts the trip to what was picked; a link trip moves the network's cursor to its card and, when units were
    /// picked, the card's turn to its first target. False when nothing was picked.
    /// </summary>
    bool PickUp(World world, int slot, Errand errand)
    {
        if (world.Characters.Cold(slot)?.Inventory is not { } carried) return false;

        var trip = errand.Trip;
        int picked = Carrying.Pick(world, carried, trip.From, trip.Record, trip.Count);
        errand.Picked = true;

        // the card has had its turn even when its goods were gone, so the round goes on past it
        if (picked <= 0)
        {
            if (trip.Step >= 0) served(errand.Storehouse, trip);
            return false;
        }

        errand.Trip = trip.Cut(picked);
        if (trip.Step >= 0) served(errand.Storehouse, errand.Trip);
        var who = world.Characters.IdOf(slot);
        Note(who, trip.Record, trip.Type);
        _lasting[who] = world.LastingIds.GetOrGive(who);

        return true;
    }

    /// <summary>
    /// Puts the units planned for a target into it. Carries on to the next stop even when the target took fewer (the rest goes on to the
    /// storehouse at the end, <see cref="PutAway"/>).
    /// </summary>
    bool DropOff(World world, int slot, Errand errand, string target)
    {
        if (world.Characters.Cold(slot)?.Inventory is not { } carried) return false;

        int planned = errand.Trip.Drops.Where(d => d.Target == target).Sum(d => d.Count);
        if (target == Ground) Carrying.Ditch(world, carried, errand.Trip.Record, world.Characters.Next[slot].Position);
        else Carrying.Put(world, carried, target, errand.Trip.Record, planned);
        if (Carrying.Count(carried, errand.Trip.Record) == 0) Forget(world.Characters.IdOf(slot), errand.Trip.Record);

        return true;
    }

    /// <summary>
    /// Goes on with an errand: back to work at its stop, or on the walk there.
    /// </summary>
    static void Resume(World world, int slot, Errand errand)
    {
        if (double.IsNaN(errand.WorkUntil)) Walk(world, slot, errand);
        else Work(world, slot, errand);
    }

    /// <summary>
    /// Walks the hauler to its current stop on the job's row.
    /// </summary>
    static void Walk(World world, int slot, Errand errand)
    {
        var request = new TaskRequest(CharacterTask.GoTo, HaulerJobs.Type, TaskSource.Job) { Point = errand.Stops.Peek().Point, Job = errand.Job };
        TaskStart.Start(world, slot, request);
    }

    /// <summary>
    /// Stands the hauler working at its stop on the job's row.
    /// </summary>
    static void Work(World world, int slot, Errand errand) =>
        TaskStart.Start(world, slot, new TaskRequest(CharacterTask.Idle, HaulerJobs.Type, TaskSource.Job) { Job = errand.Job });

    /// <summary>
    /// Ends an errand: the hauler stands, and the chooser picks its next job (this one again when there is more work).
    /// </summary>
    void Finish(World world, int slot, CharacterId who)
    {
        _errands.Remove(who);
        TaskStart.Stand(world.Characters, slot);
        if (world.Characters.Cold(slot) is { } cold) DecisionSystem.Request(cold);
    }

    #endregion

    #region Carried

    /// <summary>
    /// The records a hauler carries for its job.
    /// </summary>
    IEnumerable<KeyValuePair<string, FcsRecordType>> Carried(CharacterId who) =>
        _carried.TryGetValue(who, out var records) ? records.ToList() : [];

    /// <summary>
    /// Notes that a hauler carries units of a record for its job.
    /// </summary>
    void Note(CharacterId who, string record, FcsRecordType type)
    {
        if (!_carried.TryGetValue(who, out var records)) _carried[who] = records = new(StringComparer.Ordinal);

        records[record] = type;
    }

    /// <summary>
    /// A record the hauler no longer carries for its job.
    /// </summary>
    void Forget(CharacterId who, string record)
    {
        if (!_carried.TryGetValue(who, out var records)) return;

        records.Remove(record);
        if (records.Count > 0) return;

        _carried.Remove(who);
        _lasting.Remove(who);
    }

    /// <summary>
    /// Forgets the carried records of characters gone from the world, and those they no longer carry.
    /// </summary>
    void Tidy(World world)
    {
        foreach (var (who, records) in _carried.ToList())
        {
            if (!world.Characters.TryResolveNext(who, out int slot) || world.Characters.Cold(slot)?.Inventory is not { } inventory)
            {
                _carried.Remove(who);
                _lasting.Remove(who);
                continue;
            }

            foreach (string record in records.Keys.Where(r => Carrying.Count(inventory, r) == 0).ToList()) Forget(who, record);
        }
    }

    /// <summary>
    /// Adds the errands and carried records to the state hash.
    /// </summary>
    public void Hash(ref StateHasher hasher)
    {
        foreach (var (who, errand) in _errands)
        {
            hasher.Add(who);
            hasher.Add(errand.Job);
            hasher.Add(Rng.StableHash(errand.Trip.Record));
            hasher.Add(errand.Trip.Count);
            hasher.Add(errand.Picked);
            hasher.Add(errand.Stops.Count);
            hasher.Add(errand.WorkUntil);
        }

        foreach (var (who, records) in _carried)
        {
            hasher.Add(who);
            foreach (string record in records.Keys) hasher.Add(Rng.StableHash(record));
        }
    }

    /// <summary>
    /// What the haulers carry for their job, by lasting id, for the save.
    /// </summary>
    public List<CarriedRecord> CarriedForSave() =>
        _carried
            .Where(c => _lasting.TryGetValue(c.Key, out var id) && !id.IsNone)
            .SelectMany(c => c.Value.Select(r => new CarriedRecord(_lasting[c.Key].Value, r.Key, r.Value)))
            .Concat(_loaded)
            .ToList();

    /// <summary>
    /// Takes the carried records a save read, put back on their haulers as each is found in the world.
    /// </summary>
    public void Load(IEnumerable<CarriedRecord> carried)
    {
        _loaded.Clear();
        _loaded.AddRange(carried);
    }

    /// <summary>
    /// Puts the loaded carried records back on the haulers the world has now.
    /// </summary>
    void Restore(World world)
    {
        if (_loaded.Count == 0) return;

        foreach (var entry in _loaded.ToList())
        {
            var who = world.LastingIds.Find(new LastingId(entry.Lasting));
            if (who.IsNone) continue;

            Note(who, entry.Record, entry.Type);
            _lasting[who] = new LastingId(entry.Lasting);
            _loaded.Remove(entry);
        }
    }

    #endregion

    #region Reading

    /// <summary>
    /// The character's job <paramref name="k"/>; null past the list.
    /// </summary>
    static PermaJob? JobAt(World world, int slot, int k) =>
        world.Characters.Cold(slot)?.Jobs is { } jobs && (uint)k < (uint)jobs.Count ? jobs[k] : null;

    /// <summary>
    /// The index of the job an errand serves now: the running job's while the hauler is on its row, which the game keeps pointing at its job when
    /// the player moves or removes jobs in the list (-1 once its job left the list); else the index it was started with.
    /// </summary>
    static int JobOf(World world, int slot, Errand errand) =>
        world.Characters.Cold(slot)?.Running is { Source: TaskSource.Job, Implicit: false } run && run.Row == HaulerJobs.Type ? run.Job : errand.Job;

    /// <summary>
    /// Whether the character's last start was the hauler row's, from a job.
    /// </summary>
    static bool OnRow(World world, int slot) =>
        world.Characters.Cold(slot)?.Running is { Source: TaskSource.Job } run && run.Row == HaulerJobs.Type;

    /// <summary>
    /// A hauler not at its stop: still walking, it goes on; a walk that ended short is tried again, and after <see cref="Retries"/> the errand is
    /// called off, so a stop it can't reach never leaves it standing on the job.
    /// </summary>
    void Missed(World world, int slot, CharacterId who, Errand errand)
    {
        if (world.Characters.Next[slot].Task == (byte)CharacterTask.GoTo) return;

        if (++errand.Misses > Retries) Finish(world, slot, who);
        else Walk(world, slot, errand);
    }

    /// <summary>
    /// Whether the character has stopped walking at the stop (<see cref="Reaches"/>).
    /// </summary>
    static bool Arrived(World world, int slot, Stop stop)
    {
        ref readonly var hot = ref world.Characters.Next[slot];
        if (hot.Task == (byte)CharacterTask.GoTo) return false;

        var site = stop.Site.Length == 0 ? null : world.Buildings.Find(stop.Site);
        var edge = world.Systems.OfType<ProductionSystem>().FirstOrDefault()?.Settings.EdgeGap;
        return Reaches(hot, stop.Point, site, edge);
    }

    /// <summary>
    /// Whether a hauler standing as <paramref name="hot"/> reaches its stop: a building as the game's own workers reach one, within
    /// <see cref="SiteReach.Building"/> of its position or its footprint's edge by <paramref name="edge"/> (twice that once stopped); a spot on the
    /// ground (no <paramref name="site"/>) within <see cref="Reach"/> of the point. Measured to the position alone, a big machine's centre lay
    /// inside it and the walk ended just past the reach, so the hauler stood there for good (#177).
    /// </summary>
    internal static bool Reaches(in CharacterHot hot, Vector3 point, BuildSite? site, Func<BuildSite, Vector2, float?>? edge) =>
        site is null
            ? NetworkScan.Flat(hot.Position, point) <= Reach
            : SiteReach.Within(hot, SiteReach.Gap(edge, site, hot.Position), SiteReach.Building);

    #endregion
}
