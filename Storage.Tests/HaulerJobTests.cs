using System.Numerics;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Ai;
using Meitou.Simulation.Production;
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
