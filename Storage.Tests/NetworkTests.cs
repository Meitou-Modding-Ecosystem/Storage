using Meitou.Data.Fcs;
using Storage.Hauling;
using Storage.Network;
using static Storage.Tests.Fixtures;

namespace Storage.Tests;

/// <summary>
/// The hauling network's links and nodes (docs/storage.md "Hauling network"), compatibility, trips cut short, and the save.
/// </summary>
public sealed class NetworkTests
{
    [Fact]
    public void The_network_starts_with_only_the_storehouse()
    {
        var network = new HaulingNetwork(House);

        Assert.True(network.IsActive(House));
        Assert.False(network.IsActive("crate"));
        Assert.Empty(network.Links);
    }

    [Fact]
    public void The_storehouse_cannot_be_taken_out()
    {
        var network = new HaulingNetwork(House);
        network.SetActive(House, false);

        Assert.True(network.IsActive(House));
    }

    [Fact]
    public void A_link_is_added_once_and_never_to_itself()
    {
        var network = new HaulingNetwork(House);

        Assert.True(network.Link("a", "b"));
        Assert.False(network.Link("a", "b"));
        Assert.False(network.Link("a", "a"));
        Assert.Single(network.Links);
    }

    [Fact]
    public void Removing_a_copy_takes_its_links_and_moves_the_later_copies_links_down()
    {
        var network = new HaulingNetwork(House);
        network.AddCopy("a", 1, 1);
        network.AddCopy("a", 2, 2);
        network.Link("a", "x");
        network.Link("a", "y", 1);
        network.Link("a", "z", 2);

        network.RemoveCopy("a", 1);

        Assert.Equal([new NetworkLink("a", "x"), new NetworkLink("a", "z", 1)], network.Links);
    }

    [Fact]
    public void Removing_a_copy_drops_its_turn_and_moves_the_later_copies_turns_down()
    {
        var network = new HaulingNetwork(House);
        network.AddCopy("a", 1, 1);
        network.AddCopy("a", 2, 2);
        network.Link("a", "y", 1);
        network.Link("a", "z", 2);
        network.Link("a", "w", 2);
        network.Delivered("a", 1, "y");
        network.Delivered("a", 2, "z");

        network.RemoveCopy("a", 1);

        Assert.Equal("z", network.LastTarget("a", 1));
        Assert.Null(network.LastTarget("a", 2));
    }

    [Fact]
    public void Forget_drops_the_turns_of_cards_of_nodes_no_longer_in_range()
    {
        var network = new HaulingNetwork(House);
        network.Link("a", "b");
        network.Link("c", House);
        network.Delivered("a", 0, "b");
        network.Delivered("c", 0, House);

        network.Forget(new HashSet<string> { House, "c" });

        Assert.Equal([HaulingNetwork.TurnKey("c", 0)], network.Turns.Keys);
    }

    [Fact]
    public void The_grid_is_worked_by_rows_then_columns_card_by_card()
    {
        var network = new HaulingNetwork(House);
        network.SetActive("a", true);
        network.SetActive("b", true);
        network.Place("a", 5, 2);
        network.AddCopy("a", 0, 3);
        network.Place("b", 9, 0);
        network.Link("a", "b");
        network.Link("a", House, 1);
        network.Link("b", House);

        Assert.Equal([("b", 0, 9), ("a", 0, 25), ("a", 1, 30)], network.SendingOrder());
    }

    [Fact]
    public void A_placed_pick_up_card_is_a_step_even_with_no_links()
    {
        var network = new HaulingNetwork(House);
        network.SetActive("hemp", true);
        network.SetActive("loose", true);
        network.SetPickUp("hemp", true);
        network.SetPickUp("loose", true);
        network.SetActive("b", true);
        network.Place("hemp", 3, 1);
        network.Place("b", 9, 0);
        network.Link("b", House);

        Assert.Equal([("b", 0, 9), ("hemp", 0, 13)], network.SendingOrder());

        network.SetPickUp("hemp", false);
        Assert.Equal([("b", 0, 9)], network.SendingOrder());
    }

    [Fact]
    public void The_grid_finds_full_targets_idle_senders_and_unlinked_cards()
    {
        var network = new HaulingNetwork(House);
        foreach (string s in new[] { "crate", "full", "wrong", "plates", "mine", "lone", "picker" }) network.SetActive(s, true);
        network.Link("crate", "full");
        network.Link("wrong", "plates");
        network.Link("mine", "crate");
        network.SetPickUp("picker", true);
        var nodes = new[]
        {
            Node("crate", NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 10, ("plate", 5)),
            Node("full", NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 0),
            Node("wrong", NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 10, ("wheat", 3)),
            Node("plates", NodeKind.Storage, ItemSet.Of(["plate"]), ItemSet.Of(["plate"]), 10),
            Node("mine", NodeKind.Machine, ItemSet.Of(["plate"]), ItemSet.Nothing, 0),
            Node("lone", NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 10),
            Node("picker", NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 10),
            Storehouse(),
        }.ToDictionary(n => n.Site);

        Assert.Equal(GridProblem.Full, GridProblems.Of(network, nodes, "full"));
        // Holding wheat its target never takes is a problem; a mine whose output is empty right now is not.
        Assert.Equal(GridProblem.NothingToSend, GridProblems.Of(network, nodes, "wrong"));
        Assert.Equal(GridProblem.None, GridProblems.Of(network, nodes, "mine"));
        Assert.Equal(GridProblem.Unlinked, GridProblems.Of(network, nodes, "lone"));
        Assert.Equal(GridProblem.None, GridProblems.Of(network, nodes, "crate"));
        Assert.Equal(GridProblem.None, GridProblems.Of(network, nodes, "picker"));
        Assert.Equal(GridProblem.None, GridProblems.Of(network, nodes, House));
        Assert.True(GridProblems.IsUnlinked(network, "picker"));
        Assert.False(GridProblems.IsUnlinked(network, "crate"));
    }

    [Fact]
    public void A_storehouse_reaches_just_past_its_outpost()
    {
        // A new outpost (125 m) reaches 155 m from its centre; a storehouse with no outpost 150 m round itself.
        Assert.Equal(1550f, NetworkScan.Area(System.Numerics.Vector3.Zero, 1250).Radius);
        Assert.Equal((System.Numerics.Vector3.Zero, 1250 + NetworkScan.Margin), NetworkScan.Area(System.Numerics.Vector3.Zero, 1250));
    }

    [Fact]
    public void Move_swaps_a_link_with_its_sources_previous_or_next()
    {
        var network = new HaulingNetwork(House);
        network.Link("a", "x");
        network.Link("b", "y");
        network.Link("a", "z");

        network.Move("a", "z", -1);
        Assert.Equal([new NetworkLink("a", "z"), new NetworkLink("b", "y"), new NetworkLink("a", "x")], network.Links);

        network.Move("a", "z", -1);
        Assert.Equal(new NetworkLink("a", "z"), network.Links[0]);
    }

    [Fact]
    public void Forget_drops_nodes_and_links_no_longer_in_range()
    {
        var network = new HaulingNetwork(House);
        network.Link("a", "b");
        network.Link("a", House);
        network.SetActive("b", true);

        network.Forget(new HashSet<string> { House, "a" });

        Assert.Equal([new NetworkLink("a", House)], network.Links);
        Assert.False(network.Nodes.ContainsKey("b"));
    }

    [Fact]
    public void Place_keeps_a_node_on_the_grid()
    {
        var network = new HaulingNetwork(House);
        network.Place("a", 99, -4);

        Assert.Equal(HaulingNetwork.GridColumns - 1, network.Node("a").Column);
        Assert.Equal(0, network.Node("a").Row);
    }

    [Fact]
    public void Compatible_needs_something_the_source_sends_and_the_target_takes()
    {
        var general = Node("general", NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 0);
        var plates = Node("plates", NodeKind.Storage, ItemSet.Of(["plate"]), ItemSet.Of(["plate"]), 0);
        var fruit = Node("fruit", NodeKind.Storage, ItemSet.Of(["wheat"]), ItemSet.Of(["wheat"]), 0);
        var weapons = Node("weapons", NodeKind.Storage, ItemSet.Everything, ItemSet.OfType(FcsRecordType.Weapon), 0);

        Assert.True(StorehouseView.Compatible(general, plates, Catalog));
        Assert.False(StorehouseView.Compatible(plates, fruit, Catalog));
        Assert.False(StorehouseView.Compatible(plates, weapons, Catalog));
        Assert.True(StorehouseView.Compatible(general, weapons, Catalog));
        Assert.False(StorehouseView.Compatible(general, general, Catalog));
    }

    [Fact]
    public void A_trip_cut_short_keeps_its_first_drops()
    {
        var place = new PickPlace(PickKind.Node, "crate", 0, default);
        var trip = new Trip(place, "plate", FcsRecordType.Item, 10, [new Drop("a", 4), new Drop("b", 6)], 12);
        var cut = trip.Cut(6);
        Assert.Equal([new Drop("a", 4), new Drop("b", 2)], cut.Drops);
        Assert.Equal(12, cut.Step);
    }

    [Fact]
    public void The_save_round_trips_filters_nodes_and_links()
    {
        var state = new StorehouseState(House);
        state.Filter.Put(Filters.FilterScope.Item, "plate", Meitou.Simulation.Items.StoragePriority.High, Catalog);
        state.Network.Link("a", "b");
        state.Network.SetActive("a", true);
        state.Network.Cursor = 23;
        state.Network.Order = FlowOrder.TopLeftFirst;
        state.Network.Place("b", 3, 4);
        state.Network.AddCopy("b", 6, 1);
        state.Network.AddCopy("b", 7, 2);
        state.Network.Link("b", "a", 2);
        state.Network.SetPickUp("b", true);
        state.Network.SetPickUp(House, false);
        state.Network.Delivered("b", 2, "a");

        using var stream = new MemoryStream();
        StorageSave.Write(stream, [(House, state)]);
        stream.Position = 0;
        var read = Assert.Single(StorageSave.Read(stream));

        Assert.Equal(state.Filter.Entries(), read.Filter.Entries());
        Assert.Equal(state.Network.Links, read.Network.Links);
        var a = read.Network.Node("a");
        Assert.True(a.Active);
        Assert.Equal(23, read.Network.Cursor);
        Assert.Equal(FlowOrder.TopLeftFirst, read.Network.Order);
        Assert.Equal((3, 4), (read.Network.Node("b").Column, read.Network.Node("b").Row));
        Assert.Equal([(6, 1), (7, 2)], read.Network.Node("b").Copies);
        Assert.True(read.Network.Node("b").PickUp);
        Assert.False(read.Network.Node(House).PickUp);
        Assert.False(read.Network.Node("a").PickUp);
        Assert.Equal("a", read.Network.LastTarget("b", 2));
        Assert.Null(read.Network.LastTarget("b", 0));
    }

    [Fact]
    public void A_version_1_save_reads_with_no_copies()
    {
        using var stream = new MemoryStream();
        using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            w.Write(1);
            w.Write(1);
            w.Write(House);
            w.Write(0);
            w.Write(1);
            w.Write("b");
            w.Write(true);
            w.Write((byte)0);
            w.Write(0L);
            w.Write(3);
            w.Write(4);
            w.Write(1);
            w.Write("a");
            w.Write("b");
        }

        stream.Position = 0;
        var read = Assert.Single(StorageSave.Read(stream));

        var b = read.Network.Node("b");
        Assert.Equal((3, 4), (b.Column, b.Row));
        Assert.Empty(b.Copies);
        Assert.False(b.PickUp);
        Assert.True(read.Network.PicksUp(House));
        Assert.Equal([new NetworkLink("a", "b")], read.Network.Links);
    }

    [Fact]
    public void A_node_takes_copies_up_to_the_cap_and_each_moves_and_goes_on_its_own()
    {
        var network = new HaulingNetwork(House);
        for (int k = 0; k < HaulingNetwork.MaxCopies; k++) Assert.True(network.AddCopy("wheat", k, 5));
        Assert.False(network.AddCopy("wheat", 9, 9));

        network.Place("wheat", 99, 99, card: 2);
        Assert.Equal((HaulingNetwork.GridColumns - 1, 99), network.Node("wheat").Copies[1]);

        network.RemoveCopy("wheat", 1);
        Assert.Equal(HaulingNetwork.MaxCopies - 1, network.Node("wheat").Copies.Count);
        Assert.Equal((HaulingNetwork.GridColumns - 1, 99), network.Node("wheat").Copies[0]);

        network.Place("wheat", 0, 0, card: 50);
        network.RemoveCopy("wheat", 0);
        Assert.Equal(HaulingNetwork.MaxCopies - 1, network.Node("wheat").Copies.Count);
    }

    [Fact]
    public void Copies_change_the_grid_only_never_the_links()
    {
        var network = new HaulingNetwork(House);
        network.Link("farm1", "wheat");
        network.Link("farm2", "wheat");
        var links = network.Links.ToList();

        network.AddCopy("wheat", 5, 5);

        Assert.Equal(links, network.Links);
        Assert.Equal(network.Copy().Node("wheat").Copies, network.Node("wheat").Copies);
    }
}
