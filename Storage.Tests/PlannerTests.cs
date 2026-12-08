using System.Numerics;
using Meitou.Data.Fcs;
using Meitou.Simulation.Items;
using Storage.Filters;
using Storage.Hauling;
using Storage.Network;
using static Storage.Tests.Fixtures;

namespace Storage.Tests;

/// <summary>
/// The haulers' plans (docs/storage.md "Haulers"): links first, card by card in the grid's reading order and round again, then gathering by tier
/// and distance.
/// </summary>
public sealed class PlannerTests
{
    [Fact]
    public void In_order_fills_the_first_target_before_the_next()
    {
        var network = new HaulingNetwork(House);
        Link(network, "crate", "a", "b");
        var crate = Node("crate", NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 0, ("plate", 10));
        var a = Node("a", NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 4);
        var b = Node("b", NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 20);

        var trip = HaulPlanner.Plan(Input(network, null, null, Storehouse(), crate, a, b), Vector3.Zero, 20)!;

        Assert.Equal(10, trip.Count);
        Assert.Equal([new Drop("a", 4), new Drop("b", 6)], trip.Drops);
        Assert.Equal(-1, network.Cursor);
    }

    [Fact]
    public void Top_left_first_starts_every_trip_at_the_top_left_card()
    {
        var network = new HaulingNetwork(House);
        network.SetActive("crate", true);
        network.SetActive("a", true);
        network.SetActive("b", true);
        network.Place("crate", 0, 1);
        network.AddCopy("crate", 0, 2);
        network.Link("crate", "a");
        network.Link("crate", "b", 1);
        var crate = Node("crate", NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 0, ("plate", 50));
        var a = Node("a", NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 50);
        var b = Node("b", NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 50);
        Trip Next() => HaulPlanner.Plan(Input(network, null, null, Storehouse(), crate, a, b), Vector3.Zero, 20)!;

        Assert.Equal(FlowOrder.WholeGrid, network.Order);
        network.Cursor = Next().Step;
        Assert.Equal([new Drop("b", 20)], Next().Drops);

        network.Order = FlowOrder.TopLeftFirst;
        Assert.Equal([new Drop("a", 20)], Next().Drops);
        network.Cursor = Next().Step;
        Assert.Equal([new Drop("a", 20)], Next().Drops);
    }

    [Fact]
    public void A_higher_filter_tier_never_jumps_the_grid_order()
    {
        var network = new HaulingNetwork(House);
        network.SetActive("wheat", true);
        network.SetActive("crate", true);
        network.SetActive("a", true);
        network.Place("wheat", 0, 0);
        network.Place("crate", 0, 1);
        network.Link("wheat", House);
        network.Link("crate", "a");
        var filter = new StorehouseFilter();
        filter.Put(FilterScope.Item, "wheat", StoragePriority.Critical, Catalog);
        var wheat = Node("wheat", NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 0, ("wheat", 50));
        var crate = Node("crate", NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 0, ("plate", 50));
        var a = Node("a", NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 50);
        Trip Next() => HaulPlanner.Plan(Input(network, filter, null, Storehouse(), wheat, crate, a), Vector3.Zero, 20)!;

        network.Cursor = Next().Step;
        Assert.Equal([new Drop("a", 20)], Next().Drops);
        network.Cursor = Next().Step;
        Assert.Equal("wheat", Next().Record);
    }

    [Fact]
    public void Copies_linked_to_different_targets_take_turns_round_the_grid()
    {
        var network = new HaulingNetwork(House);
        network.SetActive("crate", true);
        network.SetActive("a", true);
        network.SetActive("b", true);
        network.Place("crate", 0, 1);
        network.AddCopy("crate", 0, 2);
        network.Link("crate", "a");
        network.Link("crate", "b", 1);
        var crate = Node("crate", NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 0, ("plate", 50));
        var a = Node("a", NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 50);
        var b = Node("b", NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 50);
        Trip Next() => HaulPlanner.Plan(Input(network, null, null, Storehouse(), crate, a, b), Vector3.Zero, 20)!;

        // A, then B, then round to A: the cursor is the card last served, as a pick-up sets it.
        var first = Next();
        Assert.Equal([new Drop("a", 20)], first.Drops);
        network.Cursor = first.Step;
        var second = Next();
        Assert.Equal([new Drop("b", 20)], second.Drops);
        network.Cursor = second.Step;
        Assert.Equal([new Drop("a", 20)], Next().Drops);
    }

    [Fact]
    public void One_card_linked_to_three_targets_feeds_each_in_turn_when_the_source_has_little()
    {
        var network = new HaulingNetwork(House);
        Link(network, "mine", "a");
        Link(network, "mine", "b");
        Link(network, "mine", "c");
        var a = Node("a", NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 50);
        var b = Node("b", NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 50);
        var c = Node("c", NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 50);
        Trip Next()
        {
            var mine = Node("mine", NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 0, ("iron", 1));
            var trip = HaulPlanner.Plan(Input(network, null, null, Storehouse(), mine, a, b, c), Vector3.Zero, 20)!;
            network.Delivered(trip.From.Site, trip.Card, trip.Drops[0].Target);
            return trip;
        }

        // one ore each time: A, then B, then C, then round to A
        Assert.Equal([new Drop("a", 1)], Next().Drops);
        Assert.Equal([new Drop("b", 1)], Next().Drops);
        Assert.Equal([new Drop("c", 1)], Next().Drops);
        Assert.Equal([new Drop("a", 1)], Next().Drops);
    }

    [Fact]
    public void A_full_target_is_passed_over_and_the_turn_starts_after_the_last_one_fed()
    {
        var network = new HaulingNetwork(House);
        Link(network, "mine", "a");
        Link(network, "mine", "b");
        Link(network, "mine", "c");
        network.Delivered("mine", 0, "a");
        var mine = Node("mine", NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 0, ("iron", 30));
        var a = Node("a", NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 50);
        var b = Node("b", NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 0);
        var c = Node("c", NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 5);

        var trip = HaulPlanner.Plan(Input(network, null, null, Storehouse(), mine, a, b, c), Vector3.Zero, 20)!;

        Assert.Equal([new Drop("c", 5), new Drop("a", 15)], trip.Drops);
    }

    [Fact]
    public void A_turn_to_a_target_no_longer_linked_starts_at_the_first()
    {
        var links = new List<NetworkLink> { new("mine", "a"), new("mine", "b") };

        Assert.Equal(["a", "b"], HaulPlanner.InTurn(links, "gone").Select(l => l.To));
        Assert.Equal(["b", "a"], HaulPlanner.InTurn(links, "a").Select(l => l.To));
        Assert.Equal(["a", "b"], HaulPlanner.InTurn(links, null).Select(l => l.To));
    }

    [Fact]
    public void A_card_higher_on_the_grid_goes_first()
    {
        var network = new HaulingNetwork(House);
        Link(network, "low", "a");
        Link(network, "high", "a");
        network.Place("low", 0, 6);
        network.Place("high", 8, 1);
        var low = Node("low", NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 0, ("plate", 5));
        var high = Node("high", NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 0, ("plate", 5));
        var a = Node("a", NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 50);

        var trip = HaulPlanner.Plan(Input(network, null, null, Storehouse(), low, high, a), Vector3.Zero, 20)!;

        Assert.Equal("high", trip.From.Site);
        Assert.Equal(18, trip.Step);
    }

    [Fact]
    public void A_link_moves_only_what_the_target_takes()
    {
        var network = new HaulingNetwork(House);
        Link(network, "crate", "plates");
        var crate = Node("crate", NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 0, ("wheat", 8), ("plate", 3));
        var plates = Node("plates", NodeKind.Storage, ItemSet.Of(["plate"]), ItemSet.Of(["plate"]), 20);

        var trip = HaulPlanner.Plan(Input(network, null, null, Storehouse(), crate, plates), Vector3.Zero, 20)!;

        Assert.Equal("plate", trip.Record);
        Assert.Equal(3, trip.Count);
    }

    [Fact]
    public void A_chain_of_wells_passes_water_into_the_next_wells_output()
    {
        // A well takes its own product back (its output slot's room), so wells can relay water to a tower.
        var network = new HaulingNetwork(House);
        Link(network, "well1", "well2");
        var water = ItemSet.Of(["water"]);
        var well1 = Node("well1", NodeKind.Machine, water, water, 0, ("water", 7));
        var well2 = Node("well2", NodeKind.Machine, water, water, 5, ("water", 15));

        var trip = HaulPlanner.Plan(Input(network, null, null, Storehouse(), well1, well2), Vector3.Zero, 20)!;

        Assert.Equal(new PickPlace(PickKind.Node, "well1", 0, well1.Position), trip.From);
        Assert.Equal([new Drop("well2", 5)], trip.Drops);
    }

    [Fact]
    public void A_link_into_the_storehouse_respects_its_filters()
    {
        var network = new HaulingNetwork(House);
        Link(network, "crate", House);
        var filter = new StorehouseFilter();
        filter.Put(FilterScope.Item, "plate", StoragePriority.Forbidden, Catalog);
        var crate = Node("crate", NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 0, ("plate", 4));

        Assert.Null(HaulPlanner.Plan(Input(network, filter, null, Storehouse(), crate), Vector3.Zero, 20));
    }

    [Fact]
    public void Links_go_to_the_storehouse_in_tier_order()
    {
        var network = new HaulingNetwork(House);
        Link(network, "crate", House);
        var filter = new StorehouseFilter();
        filter.Put(FilterScope.Item, "katana", StoragePriority.Critical, Catalog);
        var crate = Node("crate", NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 0, ("plate", 4), ("katana", 1));

        var trip = HaulPlanner.Plan(Input(network, filter, null, Storehouse(), crate), Vector3.Zero, 20)!;

        Assert.Equal("katana", trip.Record);
    }

    [Fact]
    public void An_inactive_end_turns_the_link_off()
    {
        var network = new HaulingNetwork(House);
        Link(network, "crate", "a");
        network.SetActive("a", false);
        var crate = Node("crate", NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 0, ("plate", 4));
        var a = Node("a", NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 20);

        Assert.Null(HaulPlanner.Plan(Input(network, null, null, Storehouse(), crate, a), Vector3.Zero, 20));
    }

    [Fact]
    public void Gathering_takes_the_highest_tier_then_the_nearest()
    {
        var network = new HaulingNetwork(House);
        var filter = new StorehouseFilter();
        filter.Put(FilterScope.Item, "katana", StoragePriority.High, Catalog);
        var gather = new List<GatherSource>
        {
            Ground(1, "plate", new Vector3(10, 0, 0)),
            Ground(2, "plate", new Vector3(5, 0, 0)),
            Ground(3, "katana", new Vector3(500, 0, 0)),
        };

        var first = HaulPlanner.Plan(Input(network, filter, gather, Storehouse()), Vector3.Zero, 20)!;
        Assert.Equal(3, first.From.Ground);

        gather.RemoveAt(2);
        var second = HaulPlanner.Plan(Input(network, filter, gather, Storehouse()), Vector3.Zero, 20)!;
        Assert.Equal(2, second.From.Ground);
    }

    [Fact]
    public void A_round_ends_when_the_grid_starts_over_or_has_nothing_to_carry()
    {
        var network = new HaulingNetwork(House);
        var input = Input(network, null, null, Storehouse());
        var place = new PickPlace(PickKind.Node, "crate", 0, Vector3.Zero);
        Trip Link(int step) => new(place, "plate", FcsRecordType.Item, 1, [new Drop(House, 1)], step);

        Assert.True(HaulPlanner.EndsRound(input, null));
        Assert.True(HaulPlanner.EndsRound(input, Link(-1)));
        Assert.False(HaulPlanner.EndsRound(input, Link(10)));
        network.Cursor = 20;
        Assert.False(HaulPlanner.EndsRound(input, Link(30)));
        Assert.True(HaulPlanner.EndsRound(input, Link(20)));
        Assert.True(HaulPlanner.EndsRound(input, Link(10)));
        network.Order = FlowOrder.TopLeftFirst;
        Assert.False(HaulPlanner.EndsRound(input, Link(10)));
    }

    [Fact]
    public void A_flush_takes_goods_and_all_but_the_first_food_and_leaves_gear()
    {
        var bag = new Inventory();
        foreach (var (record, function, quantity) in new[]
        {
            ("plate", 0, 3), ("meat", FeedSystem.FoodFunction, 1), ("wheat", FeedSystem.RawFoodFunction, 2), ("bread", FeedSystem.FoodFunction, 2),
            ("plate", 0, 1), ("kit", 9, 1),
        })
            Assert.True(bag.Add(new ItemInstance { Record = record, Type = FcsRecordType.Item, ItemFunction = function, Quantity = quantity, StackLimit = 1 }));
        Assert.True(bag.Add(new ItemInstance { Record = "katana", Type = FcsRecordType.Weapon, Quantity = 1 }));

        var flushed = Haulers.Ditchable(bag).ToDictionary(d => d.Record, d => d.Count);

        Assert.Equal(4, flushed["plate"]);
        Assert.Equal(2, flushed["wheat"]);
        Assert.Equal(2, flushed["bread"]);
        Assert.False(flushed.ContainsKey("meat"));
        Assert.False(flushed.ContainsKey("kit"));
        Assert.False(flushed.ContainsKey("katana"));
    }

    [Fact]
    public void A_source_whose_take_priority_is_forbidden_gives_nothing_down_its_links()
    {
        var network = new HaulingNetwork(House);
        Link(network, "crate", "shelf");
        var shelf = Node("shelf", NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 50);
        var open = Node("crate", NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 0, ("plate", 5));
        var closed = new NodeView
        {
            Site = "crate", Name = "crate", Record = "building", Kind = NodeKind.Storage, Gives = ItemSet.Everything, Takes = ItemSet.Everything,
            Holds = open.Holds, Room = (_, _) => 0, TakeForbidden = true,
        };

        Assert.Equal("crate", HaulPlanner.Plan(Input(network, null, null, Storehouse(), open, shelf), Vector3.Zero, 20)!.From.Site);
        Assert.Null(HaulPlanner.Plan(Input(network, null, null, Storehouse(), closed, shelf), Vector3.Zero, 20));

        var nodes = new[] { closed, shelf, Storehouse() }.ToDictionary(n => n.Site);
        Assert.Equal(GridProblem.TakeForbidden, GridProblems.Of(network, nodes, "crate"));
        Assert.Equal("Take priority Forbidden: haulers take nothing from here.", GridProblems.Describe(GridProblem.TakeForbidden));
    }

    [Fact]
    public void Gathering_leaves_forbidden_items()
    {
        var network = new HaulingNetwork(House);
        var filter = new StorehouseFilter();
        filter.Put(FilterScope.Group, "Items", StoragePriority.Forbidden, Catalog);

        Assert.Null(HaulPlanner.Plan(Input(network, filter, [Ground(1, "plate", Vector3.Zero)], Storehouse()), Vector3.Zero, 20));
    }

    [Fact]
    public void A_storehouse_whose_put_priority_is_forbidden_gets_nothing()
    {
        var network = new HaulingNetwork(House);
        Link(network, "crate", House);
        var crate = Node("crate", NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 0, ("plate", 5));
        var open = Storehouse();
        var closed = new NodeView
        {
            Site = House, Name = House, Record = "building", Kind = NodeKind.Storehouse, Gives = ItemSet.Everything, Takes = ItemSet.Everything,
            Room = (_, _) => 100, PutForbidden = true,
        };

        Assert.NotNull(HaulPlanner.Plan(Input(network, null, [Ground(1, "plate", Vector3.Zero)], open, crate), Vector3.Zero, 20));
        Assert.Null(HaulPlanner.Plan(Input(network, null, [Ground(1, "plate", Vector3.Zero)], closed, crate), Vector3.Zero, 20));
        Assert.Equal(GridProblem.None, GridProblems.Of(network, new[] { closed, crate }.ToDictionary(n => n.Site), House));
    }

    [Fact]
    public void A_ticked_storage_gets_the_loose_items_it_takes()
    {
        var network = new HaulingNetwork(House);
        network.SetActive("barn", true);
        network.SetPickUp("barn", true);
        network.SetPickUp(House, false);
        var barn = Node("barn", NodeKind.Storage, ItemSet.Of(["wheat"]), ItemSet.Of(["wheat"]), 10);
        var gather = new List<GatherSource> { Ground(1, "plate", Vector3.Zero), Ground(2, "wheat", new Vector3(50, 0, 0)) };

        var trip = HaulPlanner.Plan(Input(network, null, gather, Storehouse(), barn), Vector3.Zero, 20)!;

        Assert.Equal(2, trip.From.Ground);
        Assert.Equal([new Drop("barn", 1)], trip.Drops);
    }

    [Fact]
    public void An_unlinked_pick_up_card_is_a_step_that_gathers_in_grid_order()
    {
        var network = new HaulingNetwork(House);
        network.SetPickUp(House, false);
        foreach (string site in new[] { "hemp", "farm", "barn" }) network.SetActive(site, true);
        network.SetPickUp("hemp", true);
        network.Place("hemp", 0, 0);
        network.Place("farm", 1, 0);
        network.Place("barn", 2, 0);
        network.Link("farm", "barn");
        var hemp = Node("hemp", NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 10);
        var farm = Node("farm", NodeKind.Machine, ItemSet.Of(["wheat"]), ItemSet.Nothing, 0, ("wheat", 5));
        var barn = Node("barn", NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 10);
        var gather = new List<GatherSource> { Ground(1, "plate", Vector3.Zero) };
        var input = Input(network, null, gather, Storehouse(), hemp, farm, barn);

        var first = HaulPlanner.Plan(input, Vector3.Zero, 20)!;
        Assert.Equal((1, 0), (first.From.Ground, first.Step));
        Assert.Equal([new Drop("hemp", 1)], first.Drops);

        network.Cursor = first.Step;
        var second = HaulPlanner.Plan(input, Vector3.Zero, 20)!;
        Assert.Equal(("farm", 1), (second.From.Site, second.Step));
    }

    [Fact]
    public void Loose_items_beyond_the_reach_of_the_pick_up_node_are_left()
    {
        var network = new HaulingNetwork(House);
        network.SetPickUp(House, false);
        network.SetActive("hemp", true);
        network.SetPickUp("hemp", true);
        network.Place("hemp", 0, 0);
        var hemp = Node("hemp", NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 10);
        var far = new List<GatherSource> { Ground(1, "plate", hemp.Position + new Vector3(1001, 0, 0)) };
        var near = new List<GatherSource> { Ground(2, "plate", hemp.Position + new Vector3(999, 0, 0)) };

        Assert.Null(HaulPlanner.Plan(Input(network, null, far, Storehouse(), hemp) with { LooseReach = 1000 }, Vector3.Zero, 20));
        var trip = HaulPlanner.Plan(Input(network, null, near, Storehouse(), hemp) with { LooseReach = 1000 }, Vector3.Zero, 20)!;
        Assert.Equal(2, trip.From.Ground);
    }

    [Fact]
    public void A_pick_up_step_with_nothing_lying_around_passes_its_turn()
    {
        var network = new HaulingNetwork(House);
        network.SetPickUp(House, false);
        foreach (string site in new[] { "hemp", "farm", "barn" }) network.SetActive(site, true);
        network.SetPickUp("hemp", true);
        network.Place("hemp", 0, 0);
        network.Place("farm", 1, 0);
        network.Link("farm", "barn");
        var hemp = Node("hemp", NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 10);
        var farm = Node("farm", NodeKind.Machine, ItemSet.Of(["wheat"]), ItemSet.Nothing, 0, ("wheat", 5));
        var barn = Node("barn", NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 10);

        var trip = HaulPlanner.Plan(Input(network, null, null, Storehouse(), hemp, farm, barn), Vector3.Zero, 20)!;

        Assert.Equal(("farm", 1), (trip.From.Site, trip.Step));
    }

    [Fact]
    public void An_unticked_storage_or_one_out_of_the_network_gets_no_loose_items()
    {
        var network = new HaulingNetwork(House);
        network.SetPickUp(House, false);
        network.SetPickUp("barn", true);
        var barn = Node("barn", NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 10);
        var gather = new List<GatherSource> { Ground(1, "wheat", Vector3.Zero) };

        Assert.Null(HaulPlanner.Plan(Input(network, null, gather, Storehouse(), barn), Vector3.Zero, 20));

        network.SetActive("barn", true);
        network.SetPickUp("barn", false);
        Assert.Null(HaulPlanner.Plan(Input(network, null, gather, Storehouse(), barn), Vector3.Zero, 20));
    }

    [Fact]
    public void A_loose_item_goes_to_the_higher_tier_then_the_nearer_ticked_storage()
    {
        var network = new HaulingNetwork(House);
        foreach (string site in new[] { "a", "bbbbbbbb" })
        {
            network.SetActive(site, true);
            network.SetPickUp(site, true);
        }

        var a = Node("a", NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 10);
        var far = Node("bbbbbbbb", NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 10);
        var gather = new List<GatherSource> { Ground(1, "plate", new Vector3(100, 0, 0)) };

        var filter = new StorehouseFilter();
        filter.Put(FilterScope.Item, "plate", StoragePriority.Low, Catalog);
        var toA = HaulPlanner.Plan(Input(network, filter, gather, Storehouse(), a, far), Vector3.Zero, 20)!;
        Assert.Equal("a", Assert.Single(toA.Drops).Target);

        filter.Put(FilterScope.Item, "plate", StoragePriority.High, Catalog);
        var toHouse = HaulPlanner.Plan(Input(network, filter, gather, Storehouse(), a, far), Vector3.Zero, 20)!;
        Assert.Equal(House, Assert.Single(toHouse.Drops).Target);
    }

    [Fact]
    public void Only_the_storehouse_picks_up_loose_items_at_first()
    {
        var network = new HaulingNetwork(House);
        network.SetActive("barn", true);

        Assert.Equal([House], network.PickUpNodes);
        Assert.False(network.Node("barn").PickUp);
    }

    [Fact]
    public void A_trip_carries_at_most_what_the_hauler_can()
    {
        var network = new HaulingNetwork(House);
        Link(network, "crate", "a");
        var crate = Node("crate", NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 0, ("plate", 50));
        var a = Node("a", NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 100);

        Assert.Equal(7, HaulPlanner.Plan(Input(network, null, null, Storehouse(), crate, a), Vector3.Zero, 7)!.Count);
        Assert.Equal(HaulPlanner.MaxUnits, HaulPlanner.Plan(Input(network, null, null, Storehouse(), crate, a), Vector3.Zero, 99)!.Count);
    }

    /// <summary>
    /// Links <paramref name="from"/> to each target, all in the network.
    /// </summary>
    static void Link(HaulingNetwork network, string from, params string[] targets)
    {
        network.SetActive(from, true);
        foreach (string to in targets)
        {
            network.Link(from, to);
            network.SetActive(to, true);
        }
    }

    /// <summary>
    /// A loose item to gather.
    /// </summary>
    static GatherSource Ground(int id, string record, Vector3 at) =>
        new(new PickPlace(PickKind.Ground, "", id, at), record, Catalog.Find(record)!.Type, 1);
}
