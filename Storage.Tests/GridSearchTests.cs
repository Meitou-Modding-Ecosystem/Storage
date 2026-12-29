using Storage.Filters;
using Storage.Network;
using Storage.Ui;

namespace Storage.Tests;

/// <summary>
/// The flow grid's search: what a node matches by, and the tray listing only the matches.
/// </summary>
public sealed class GridSearchTests
{
    static string? Name(string record) => Fixtures.Catalog.Find(record)?.Name;

    [Fact]
    public void An_empty_search_matches_every_node()
    {
        var node = Fixtures.Node("Oven", NodeKind.Machine, ItemSet.Nothing, ItemSet.Nothing, 0);

        Assert.True(GridSearch.Matches(node, "", Name));
        Assert.True(GridSearch.Matches(node, "   ", Name));
    }

    [Fact]
    public void A_node_matches_by_any_part_of_its_name_ignoring_case()
    {
        var node = Fixtures.Node("Small Storage: Iron Ore", NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 10);

        Assert.True(GridSearch.Matches(node, "iron", Name));
        Assert.True(GridSearch.Matches(node, " STORAGE ", Name));
        Assert.False(GridSearch.Matches(node, "wheat", Name));
    }

    [Fact]
    public void A_node_matches_by_the_shown_name_of_what_it_holds()
    {
        var box = Fixtures.Node("Box", NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 10, ("katana", 1));

        Assert.True(GridSearch.Matches(box, "kata", Name));
        Assert.False(GridSearch.Matches(box, "plate", Name));
    }

    [Fact]
    public void A_node_matches_by_the_items_it_names_as_sending_or_taking()
    {
        var thresher = Fixtures.Node("Thresher", NodeKind.Machine, ItemSet.Of(["plate"]), ItemSet.Of(["wheat"]), 10);

        Assert.True(GridSearch.Matches(thresher, "wheatstraw", Name));
        Assert.True(GridSearch.Matches(thresher, "iron plates", Name));
        Assert.False(GridSearch.Matches(thresher, "water", Name));
    }

    [Fact]
    public void A_storage_open_to_any_item_matches_only_by_its_name_or_what_it_holds()
    {
        var general = Fixtures.Node("General", NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 10);
        var typed = Fixtures.Node("Racks", NodeKind.Storage, ItemSet.OfType(Meitou.Data.Fcs.FcsRecordType.Weapon),
            ItemSet.OfType(Meitou.Data.Fcs.FcsRecordType.Weapon), 10);

        Assert.False(GridSearch.Matches(general, "water", Name));
        Assert.False(GridSearch.Matches(typed, "katana", Name));
    }

    [Fact]
    public void An_unknown_record_is_searched_by_its_id()
    {
        var node = Fixtures.Node("Bin", NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 10, ("mystery_goo", 3));

        Assert.True(GridSearch.Matches(node, "goo", Name));
    }

    [Fact]
    public void The_tray_lists_only_the_nodes_outside_the_network_the_search_matches()
    {
        var network = new HaulingNetwork(Fixtures.House);
        network.SetActive("Wheat Farm", true);
        var nodes = new List<NodeView>
        {
            Fixtures.Storehouse(),
            Fixtures.Node("Wheat Farm", NodeKind.Machine, ItemSet.Of(["wheat"]), ItemSet.Nothing, 0),
            Fixtures.Node("Wheat Store", NodeKind.Storage, ItemSet.Of(["wheat"]), ItemSet.Of(["wheat"]), 10),
            Fixtures.Node("Thresher", NodeKind.Machine, ItemSet.Nothing, ItemSet.Of(["wheat"]), 10),
            Fixtures.Node("Well", NodeKind.Machine, ItemSet.Of(["water"]), ItemSet.Nothing, 0),
        };
        var view = new StorehouseView(Fixtures.House, "Barn", new StorehouseFilter(), network, nodes, [], [], 0);

        Assert.Equal(["Thresher", "Well", "Wheat Store"], FlowGrid.TrayNodes(view, "", Name).Select(n => n.Name));
        Assert.Equal(["Thresher", "Wheat Store"], FlowGrid.TrayNodes(view, "wheat", Name).Select(n => n.Name));
        Assert.Empty(FlowGrid.TrayNodes(view, "katana", Name));
    }
}
