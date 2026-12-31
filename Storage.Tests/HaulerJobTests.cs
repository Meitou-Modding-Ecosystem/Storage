using System.Numerics;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Ai;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Items;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Production;
using Storage.Filters;
using Storage.Hauling;
using Storage.Network;
using static Storage.Tests.Fixtures;

namespace Storage.Tests;

/// <summary>
/// The storehouse hauler job (docs/storage.md "Haulers"): Shift and a right-click on the storehouse give it.
/// </summary>
public sealed class HaulerJobTests
{
    [Fact]
    public void Only_Hauling_to_jobs_on_a_storehouse_are_turned_into_the_hauler_job_last_first()
    {
        PermaJob[] jobs =
        [
            new(TaskType.OperateStorage, "house"),
            new(TaskType.OperateStorage, "crate"),
            new(TaskType.OperateMachinery, "house"),
            new(HaulerJobs.Type, "house"),
            new(TaskType.OperateStorage, "house2"),
        ];

        var found = HaulerJobs.HaulingToStorehouses(jobs, site => site.StartsWith("house", StringComparison.Ordinal)).ToList();

        Assert.Equal([(4, "house2"), (0, "house")], found);
    }
}

/// <summary>
/// Leftovers a hauler still carries for its job (docs/storage.md "Haulers"): the storehouse, then the nearest network node, then the ground.
/// </summary>
public sealed class LeftoverTests
{
    static readonly (string, FcsRecordType, int)[] Water = [("water", FcsRecordType.Item, 30)];

    [Fact]
    public void Leftovers_go_to_the_storehouse_while_it_has_room()
    {
        var network = new HaulingNetwork(House);
        var trip = Haulers.PutAway(Input(network, null, null, Storehouse(10)), Vector3.Zero, Water)!;

        Assert.Equal([new Drop(House, 10)], trip.Drops);
    }

    [Fact]
    public void Leftovers_the_storehouse_refuses_go_to_the_nearest_network_node_that_takes_them()
    {
        var network = new HaulingNetwork(House);
        network.SetActive("tank", true);
        network.SetActive("tower", true);
        var tank = Node("tank", NodeKind.Storage, ItemSet.Everything, ItemSet.Of(["water"]), 50);
        var tower = Node("tower", NodeKind.Storage, ItemSet.Everything, ItemSet.Of(["water"]), 50);
        var outside = Node("ot", NodeKind.Storage, ItemSet.Everything, ItemSet.Of(["water"]), 50);

        var trip = Haulers.PutAway(Input(network, null, null, Storehouse(0), tank, tower, outside), Vector3.Zero, Water)!;

        Assert.Equal([new Drop("tank", 30)], trip.Drops);
    }

    [Fact]
    public void Leftovers_no_network_node_takes_go_to_the_nearest_storage_in_range()
    {
        var network = new HaulingNetwork(House);
        var near = Node("ab", NodeKind.Storage, ItemSet.Everything, ItemSet.Of(["water"]), 50);
        var far = Node("abcdefgh", NodeKind.Storage, ItemSet.Everything, ItemSet.Of(["water"]), 50);

        var trip = Haulers.PutAway(Input(network, null, null, Storehouse(0), far, near), Vector3.Zero, Water)!;

        Assert.Equal([new Drop("ab", 30)], trip.Drops);
    }

    [Fact]
    public void A_flush_never_goes_to_a_storage_outside_the_network()
    {
        var network = new HaulingNetwork(House);
        var outside = Node("ab", NodeKind.Storage, ItemSet.Everything, ItemSet.Of(["water"]), 50);
        var input = Input(network, null, null, Storehouse(0), outside);

        Assert.Null(Haulers.PutAway(input, Vector3.Zero, Water, toGround: false));

        network.SetActive("ab", true);
        Assert.Equal([new Drop("ab", 30)], Haulers.PutAway(input, Vector3.Zero, Water, toGround: false)!.Drops);
    }

    [Fact]
    public void Leftovers_never_go_to_a_shop_counter_off_the_flow_grid()
    {
        var network = new HaulingNetwork(House);
        var counter = new NodeView
        {
            Site = "ab", Name = "Shop Counter", Record = "counter", Kind = NodeKind.Storage, Takes = ItemSet.Everything,
            Room = (_, _) => 50, WiredOnly = true,
        };
        var input = Input(network, null, null, Storehouse(0), counter);

        Assert.Equal([new Drop(Haulers.Ground, 30)], Haulers.PutAway(input, Vector3.Zero, Water)!.Drops);

        network.SetActive("ab", true);
        Assert.Equal([new Drop("ab", 30)], Haulers.PutAway(input, Vector3.Zero, Water)!.Drops);
    }

    [Fact]
    public void Leftovers_the_storehouse_forbids_skip_it()
    {
        var network = new HaulingNetwork(House);
        network.SetActive("tank", true);
        var filter = new StorehouseFilter();
        filter.Put(FilterScope.Item, "water", StoragePriority.Forbidden, Catalog);
        var tank = Node("tank", NodeKind.Storage, ItemSet.Everything, ItemSet.Of(["water"]), 50);

        Assert.Equal([new Drop("tank", 30)], Haulers.PutAway(Input(network, filter, null, Storehouse(50), tank), Vector3.Zero, Water)!.Drops);
        Assert.Null(Haulers.PutAway(Input(network, filter, null, Storehouse(50)), Vector3.Zero, Water, toGround: false));
        Assert.Equal([new Drop(Haulers.Ground, 30)], Haulers.PutAway(Input(network, filter, null, Storehouse(50)), Vector3.Zero, Water)!.Drops);
    }

    [Fact]
    public void Leftovers_nothing_takes_are_ditched_at_the_storehouse()
    {
        var network = new HaulingNetwork(House);
        var trip = Haulers.PutAway(Input(network, null, null, Storehouse(0)), Vector3.Zero, Water)!;

        Assert.Equal([new Drop(Haulers.Ground, 30)], trip.Drops);
    }
}

/// <summary>
/// An errand's stops follow what its hauler picked up (docs/storage.md "Haulers").
/// </summary>
public sealed class ErrandTests
{
    [Fact]
    public void A_pick_up_short_of_the_plan_drops_the_stops_of_targets_left_with_nothing()
    {
        var place = new PickPlace(PickKind.Node, "tank", 0, Vector3.Zero);
        var trip = new Trip(place, "water", FcsRecordType.Item, 20, [new Drop("tower", 10), new Drop("well", 10)], 0);
        var errand = new Errand(0, House, trip);
        errand.Stops.Enqueue(new Stop(new Vector3(100, 0, 0), (_, _) => true, "tower"));
        errand.Stops.Enqueue(new Stop(new Vector3(200, 0, 0), (_, _) => true, "well"));

        errand.Trip = trip.Cut(6);

        Assert.Equal(["tower"], errand.Stops.Select(s => s.Target));
    }
}

/// <summary>
/// What the haulers carry for their job survives a save (docs/storage.md "Save").
/// </summary>
public sealed class CarriedSaveTests
{
    [Fact]
    public void The_save_round_trips_what_the_haulers_carry()
    {
        CarriedRecord[] carried = [new(0x1A5711D500000001UL, "water", FcsRecordType.Item), new(7UL, "plate", FcsRecordType.Item)];
        using var stream = new MemoryStream();
        StorageSave.Write(stream, [(House, new StorehouseState(House))], carried);
        stream.Position = 0;

        Assert.Single(StorageSave.Read(stream, out var read));

        Assert.Equal(carried, read);
    }
}

/// <summary>
/// A hauler's errand follows its job when the player reorders or removes jobs in the list (docs/storage.md "Haulers").
/// </summary>
public sealed class ErrandJobIndexTests
{
    [Fact]
    public void An_errand_follows_its_job_when_an_earlier_job_is_removed()
    {
        var (world, slot, haulers) = Hauler(new PermaJob(TaskType.OperateMachinery, "still"), new PermaJob(HaulerJobs.Type, House));
        var cold = Started(world, slot, haulers, 1);

        // as the game's Remove job does: the list shrinks and the running job's index follows
        cold.Jobs.RemoveAt(0);
        cold.Running = cold.Running! with { Job = 0 };

        Assert.True(haulers.CanRun(world, slot, 0).Running);
        haulers.Stop(world, slot, 1);
        Assert.Equal(1, haulers.Busy);
        haulers.Stop(world, slot, 0);
        Assert.Equal(0, haulers.Busy);
    }

    [Fact]
    public void A_moved_job_is_not_taken_for_the_errand_of_the_job_it_moved_past()
    {
        var (world, slot, haulers) = Hauler(new PermaJob(HaulerJobs.Type, House), new PermaJob(HaulerJobs.Type, "other"));
        var cold = Started(world, slot, haulers, 0);

        // as the game's Move job does: the second job goes first and the running job's index follows its job
        (cold.Jobs[0], cold.Jobs[1]) = (cold.Jobs[1], cold.Jobs[0]);
        cold.Running = cold.Running! with { Job = 1 };

        Assert.False(haulers.CanRun(world, slot, 0).Running);
        Assert.True(haulers.CanRun(world, slot, 1).Running);
    }

    /// <summary>
    /// Starts job <paramref name="k"/>'s errand, with the hauler on its row from that job as the game's start leaves it; its cold part.
    /// </summary>
    static CharacterCold Started(World world, int slot, Haulers haulers, int k)
    {
        haulers.Start(world, slot, k);
        Assert.Equal(1, haulers.Busy);
        var cold = world.Characters.Cold(slot)!;
        cold.Running = new RunningTask(CharacterTask.GoTo, HaulerJobs.Type, TaskSource.Job, k, CharacterId.None, null, 0);
        return cold;
    }

    /// <summary>
    /// A world with one character holding <paramref name="jobs"/>, and the haulers with a crate of plates linked to a storage for any storehouse.
    /// </summary>
    internal static (World World, int Slot, Haulers Haulers) Hauler(params PermaJob[] jobs)
    {
        var world = new World(new WorldSettings { Seed = 3, PublishSnapshots = false }, new OpenGroundWalkability((_, _) => 0));
        var who = world.Characters.Spawn(new CharacterHot { Position = Vector3.Zero, Health = 100 }, new CharacterCold { Name = "H", Inventory = new Meitou.Simulation.Items.Inventory() }, 0);
        world.Characters.Cold(who.Slot)!.Jobs.AddRange(jobs);
        var haulers = new Haulers((_, house) => Input(house), (_, _) => { });
        return (world, who.Slot, haulers);
    }

    /// <summary>
    /// A plan's input for a storehouse: a crate of plates linked to a storage with room.
    /// </summary>
    static PlanInput Input(string house)
    {
        var network = new HaulingNetwork(house);
        network.SetActive("crate", true);
        network.SetActive("a", true);
        network.Place("crate", 0, 0);
        network.Link("crate", "a");
        var crate = Node("crate", NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 0, ("plate", 50));
        var a = Node("a", NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 50);
        var storehouse = Node(house, NodeKind.Storehouse, ItemSet.Everything, ItemSet.Everything, 100);
        return new PlanInput(network, new[] { storehouse, crate, a }.ToDictionary(n => n.Site), new(), Catalog,
            new Dictionary<(string, string), int>(), []);
    }
}

/// <summary>
/// A hauler is at a building by its footprint's edge, as the game's own workers are, and a walk that ends short of a stop never holds it for good
/// (docs/storage.md "Haulers", #177).
/// </summary>
public sealed class HaulerReachTests
{
    /// <summary>
    /// A big machine at the origin.
    /// </summary>
    static readonly BuildSite Refinery = new() { Id = "refinery", Record = "steel refinery", Position = Vector3.Zero, Materials = [] };

    [Fact]
    public void A_hauler_stopped_at_a_big_machine_s_edge_is_there()
    {
        var hot = new CharacterHot { Position = new Vector3(105, 0, 0) };

        Assert.True(Haulers.Reaches(hot, Refinery.Position, Refinery, Square));
    }

    [Fact]
    public void A_hauler_stopped_just_past_the_old_reach_of_a_building_s_centre_is_there()
    {
        var hot = new CharacterHot { Position = new Vector3(31.2f, 0, 0) };

        Assert.True(Haulers.Reaches(hot, Refinery.Position, Refinery, null));
    }

    [Fact]
    public void A_hauler_far_off_a_building_s_edge_is_not_there()
    {
        var hot = new CharacterHot { Position = new Vector3(190, 0, 0) };

        Assert.False(Haulers.Reaches(hot, Refinery.Position, Refinery, Square));
    }

    [Fact]
    public void A_spot_on_the_ground_keeps_its_reach()
    {
        Assert.True(Haulers.Reaches(new CharacterHot { Position = new Vector3(29, 0, 0) }, Vector3.Zero, null, null));
        Assert.False(Haulers.Reaches(new CharacterHot { Position = new Vector3(31, 0, 0) }, Vector3.Zero, null, null));
    }

    [Fact]
    public void A_walk_that_ends_short_of_its_stop_is_tried_again_then_the_errand_is_called_off()
    {
        var (world, slot, haulers) = ErrandJobIndexTests.Hauler(new PermaJob(HaulerJobs.Type, House));
        haulers.Start(world, slot, 0);

        for (int miss = 0; miss <= Haulers.Retries; miss++)
        {
            Assert.Equal(1, haulers.Busy);
            EndWalkShort(world, slot);
            haulers.Step(world);
        }

        Assert.Equal(0, haulers.Busy);
    }

    /// <summary>
    /// A square footprint 200 across round a site's position: the gap to its edge, 0 inside.
    /// </summary>
    static float? Square(BuildSite site, Vector2 point) =>
        MathF.Max(0, MathF.Max(MathF.Abs(point.X - site.Position.X), MathF.Abs(point.Y - site.Position.Z)) - 100);

    /// <summary>
    /// Ends the hauler's walk far from every stop, on its job's row, as a walk the navmesh cut short leaves it.
    /// </summary>
    static void EndWalkShort(World world, int slot)
    {
        world.Characters.Next[slot].Position = new Vector3(5000, 0, 5000);
        world.Characters.Next[slot].Task = (byte)CharacterTask.Idle;
        world.Characters.Cold(slot)!.Running = new RunningTask(CharacterTask.Idle, HaulerJobs.Type, TaskSource.Job, 0, CharacterId.None, null, 0);
    }

}
