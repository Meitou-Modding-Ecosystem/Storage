using System.Numerics;
using Meitou.Data.Gameplay.Construction;
using Meitou.Game.Ui;
using Meitou.Modding;
using Storage.Filters;
using Storage.Network;
using Storage.Records;
using Storage.Ui;

namespace Storage.Tests;

/// <summary>
/// The pure parts of the interface: the network inventory's search, the flow grid's layout and wires, the list windowing, and the outdoor rule.
/// </summary>
public sealed class InterfaceTests
{
    static readonly InventoryLine[] Lines =
    [
        Line("plate", "Iron Plates", "Items", "Other", "Shelf of plates"),
        Line("wheat", "Wheatstraw", "Items", "Raw food", "Barn"),
        Line("katana", "Katana", "Weapons", "Katanas", "Armoury"),
    ];

    [Fact]
    public void Plain_search_finds_any_part_of_the_item_name()
    {
        var (lines, error) = InventorySearch.Match(Lines, "plat", regex: false, byContainer: false);

        Assert.Null(error);
        Assert.Equal(["plate"], lines.Select(l => l.Record));
    }

    [Fact]
    public void Container_search_looks_at_container_names()
    {
        var (lines, _) = InventorySearch.Match(Lines, "barn", regex: false, byContainer: true);

        Assert.Equal(["wheat"], lines.Select(l => l.Record));
    }

    [Fact]
    public void Regex_search_matches_patterns_ignoring_case()
    {
        var (lines, _) = InventorySearch.Match(Lines, "^(katana|wheat)", regex: true, byContainer: false);

        Assert.Equal(["wheat", "katana"], lines.Select(l => l.Record));
    }

    [Fact]
    public void A_broken_regex_says_so_and_matches_nothing()
    {
        var (lines, error) = InventorySearch.Match(Lines, "(", regex: true, byContainer: false);

        Assert.Empty(lines);
        Assert.NotNull(error);
    }

    [Fact]
    public void The_list_is_in_category_order()
    {
        var (lines, _) = InventorySearch.Match(Lines.Reverse(), "", regex: false, byContainer: false);

        Assert.Equal(["plate", "wheat", "katana"], lines.Select(l => l.Record));
    }

    [Fact]
    public void The_grid_keeps_placed_nodes_and_fills_free_cells_for_the_rest()
    {
        var network = new HaulingNetwork("house");
        network.Place("a", 0, 0);
        network.Place("b", 0, 0);

        var cells = GridLayout.Cells(network, ["house", "a", "b"]);

        Assert.Equal((0, 0), cells["a"]);
        Assert.Equal(3, cells.Values.Distinct().Count());
    }

    [Fact]
    public void A_node_s_copies_get_cards_of_their_own_but_never_on_a_taken_cell()
    {
        var network = new HaulingNetwork("house");
        network.Place("house", 0, 0);
        network.Place("wheat", 4, 0);
        network.AddCopy("wheat", 4, 6);
        network.AddCopy("wheat", 0, 0);

        var cards = GridLayout.Cards(network, ["house", "wheat"]);

        Assert.Equal(3, cards.Count);
        Assert.Contains(new GridCard("wheat", 1, 4, 6), cards);
        Assert.DoesNotContain(cards, c => c.Site == "wheat" && c.Card == 2);
    }

    [Fact]
    public void Several_farms_feeding_one_storage_each_wire_to_its_nearest_copy()
    {
        GridCard[] wheat = [new("wheat", 0, 5, 0), new("wheat", 1, 5, 6), new("wheat", 2, 5, 11)];

        Assert.Equal(1, GridLayout.Ends([new("farm1", 0, 4, 6)], wheat)!.Value.To.Card);
        Assert.Equal(2, GridLayout.Ends([new("farm2", 0, 4, 11)], wheat)!.Value.To.Card);
        Assert.Equal(0, GridLayout.Ends([new("farm3", 0, 4, 1)], wheat)!.Value.To.Card);
        Assert.Null(GridLayout.Ends([], wheat));
    }

    [Fact]
    public void A_new_copy_goes_in_the_free_cell_nearest_its_node()
    {
        GridCard[] cards = [new("wheat", 0, 3, 3), new("farm", 0, 4, 3)];

        var cell = GridLayout.FreeNear(cards, (3, 3));

        Assert.NotNull(cell);
        Assert.Equal(1, Math.Abs(cell.Value.Column - 3) + Math.Abs(cell.Value.Row - 3));
        Assert.NotEqual((4, 3), cell.Value);
    }

    [Theory]
    [InlineData(0, 0, 3, 2)]
    [InlineData(4, 3, 1, 0)]
    [InlineData(2, 2, 2, 5)]
    [InlineData(2, 2, 1, 2)]
    public void A_wire_runs_from_the_source_card_to_the_target_card(int c1, int r1, int c2, int r2)
    {
        const float w = 84, h = 52, inset = 5, thick = 2;
        var segments = GridLayout.Route((c1, r1), (c2, r2), w, h, inset, thick);

        var start = new Vector2(c1 * w + w - inset, r1 * h + h / 2);
        var end = new Vector2(c2 * w + inset, r2 * h + h / 2);
        Assert.True(Covers(segments[0], start), "The wire starts at the source's right side.");
        Assert.True(Covers(segments[^1], end), "The wire ends at the target's left side.");
        for (int i = 1; i < segments.Count; i++) Assert.True(Touch(segments[i - 1], segments[i]), $"Segment {i} joins the one before.");
    }

    [Theory]
    [InlineData(0, 0, 3, 2)]
    [InlineData(4, 3, 1, 0)]
    [InlineData(2, 2, 1, 2)]
    public void A_wire_with_wide_side_gaps_keeps_off_the_cards(int c1, int r1, int c2, int r2)
    {
        const float w = 104, h = 52, insetX = 15, insetY = 5, thick = 2;
        var segments = GridLayout.Route((c1, r1), (c2, r2), w, h, insetX, insetY, thick);

        Assert.True(Covers(segments[0], new Vector2(c1 * w + w - insetX, r1 * h + h / 2)), "The wire starts at the source's right side.");
        Assert.True(Covers(segments[^1], new Vector2(c2 * w + insetX, r2 * h + h / 2)), "The wire ends at the target's left side.");
        if (c2 > c1 || r2 == r1) return;

        var along = segments[2];
        Assert.InRange(along.Top + thick / 2, r2 * h, r2 * h + insetY);
        Assert.InRange(along.Left, c2 * w, c2 * w + insetX);
    }

    [Theory]
    [InlineData(0, 17, 23, "Step 17 of 23")]
    [InlineData(2, 17, 23, "Copy 2 · step 17 of 23")]
    [InlineData(0, 0, 23, "Sends nothing yet")]
    [InlineData(1, 0, 23, "Copy 1 · sends nothing yet")]
    public void The_details_step_line_is_short(int card, int step, int steps, string line)
    {
        Assert.Equal(line, GridLayout.StepLine(card, step, steps));
        Assert.True(line.Length <= 26, "It fits the details box.");
    }

    [Fact]
    public void A_link_row_shows_its_wire_number()
    {
        Assert.Equal("17 → Soap Shelf", GridLayout.LinkRow(17, 1, 1, "Soap Shelf"));
        Assert.Equal("15.2 → Soap Shelf", GridLayout.LinkRow(15, 2, 2, "Soap Shelf"));
        Assert.Equal("→ Soap Shelf", GridLayout.LinkRow(0, 1, 1, "Soap Shelf"));
    }

    [Fact]
    public void Only_the_rows_in_view_are_made()
    {
        Assert.Equal((0, 13), Kit.Shown(0, 260, 26, 1000));
        Assert.Equal((99, 13), Kit.Shown(2600, 260, 26, 1000));
        Assert.Equal((0, 4), Kit.Shown(0, 260, 26, 4));
    }

    [Fact]
    public void Cards_and_wires_read_copy_numbers_and_grid_steps()
    {
        Assert.Equal("Copy 1 · storage", GridLayout.CardLine(1, "storage"));
        Assert.Equal("storage", GridLayout.CardLine(0, "storage"));
        Assert.Equal("3", GridLayout.WireLabel(3, 1, 1));
        Assert.Equal("3.2", GridLayout.WireLabel(3, 2, 2));
        Assert.DoesNotContain(NetworkTab.HelpLines, l => l.Contains("A / B", StringComparison.Ordinal) || l.Contains('?'));
    }

    [Fact]
    public void The_grid_grows_a_row_whenever_a_card_reaches_its_bottom()
    {
        Assert.Equal(HaulingNetwork.GridRows, GridLayout.Rows([]));
        Assert.Equal(HaulingNetwork.GridRows, GridLayout.Rows([new GridCard("a", 0, 0, 3)]));
        Assert.Equal(13, GridLayout.Rows([new GridCard("a", 0, 0, 11)]));
        Assert.Equal(21, GridLayout.Rows([new GridCard("a", 0, 0, 2), new GridCard("b", 1, 4, 19)]));
        Assert.Equal(HaulingNetwork.MaxRows, GridLayout.Rows([new GridCard("a", 0, 0, HaulingNetwork.MaxRows - 1)]));
    }

    [Fact]
    public void A_storehouse_must_stand_outside()
    {
        var storehouse = new BuildingBuildData { Id = Ids.Storehouse, Name = "Storehouse" };
        var other = new BuildingBuildData { Id = "other", Name = "Other" };

        Assert.Equal(Placement.OutsideOnly, Placement.Refuse(new PlacementAsk(storehouse, default, 0, "house-1", 0, false)));
        Assert.Null(Placement.Refuse(new PlacementAsk(storehouse, default, 0, null, 0, false)));
        Assert.Null(Placement.Refuse(new PlacementAsk(other, default, 0, "house-1", 0, false)));
    }

    /// <summary>
    /// An inventory line.
    /// </summary>
    static InventoryLine Line(string record, string name, string group, string sub, string site) =>
        new(record, name, group, sub, 1, site, site, default);

    /// <summary>
    /// Whether a segment covers a point.
    /// </summary>
    static bool Covers(WireSegment s, Vector2 p) =>
        p.X >= s.Left - 0.01f && p.X <= s.Left + s.Width + 0.01f && p.Y >= s.Top - 0.01f && p.Y <= s.Top + s.Height + 0.01f;

    /// <summary>
    /// Whether two segments overlap or touch.
    /// </summary>
    static bool Touch(WireSegment a, WireSegment b) =>
        a.Left <= b.Left + b.Width + 0.01f && b.Left <= a.Left + a.Width + 0.01f && a.Top <= b.Top + b.Height + 0.01f && b.Top <= a.Top + a.Height + 0.01f;

    [Fact]
    public void A_card_is_underlined_while_its_Pick_up_box_is_ticked()
    {
        var network = new HaulingNetwork(Fixtures.House);
        var barn = Fixtures.Node("barn", NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 10);
        var well = Fixtures.Node("well", NodeKind.Machine, ItemSet.Everything, ItemSet.Nothing, 0);

        Assert.True(NetworkTab.PickUpUnderline(network, Fixtures.Storehouse()));
        Assert.False(NetworkTab.PickUpUnderline(network, barn));

        network.SetPickUp("barn", true);
        network.SetPickUp("well", true);
        network.SetPickUp(Fixtures.House, false);
        Assert.True(NetworkTab.PickUpUnderline(network, barn));
        Assert.False(NetworkTab.PickUpUnderline(network, well));
        Assert.False(NetworkTab.PickUpUnderline(network, Fixtures.Storehouse()));
    }

    [Fact]
    public void A_long_name_wraps_at_a_space_onto_a_second_line()
    {
        Assert.Equal(["Medium Storage: Building", "Material"], Storage.Ui.Kit.Wrap("Medium Storage: Building Material", 228, 2));
        Assert.Equal(["Bread"], Storage.Ui.Kit.Wrap("Bread", 228, 2));
        var cut = Storage.Ui.Kit.Wrap(new string('x', 40) + " " + new string('y', 40), 100, 2);
        Assert.Equal(2, cut.Count);
        Assert.EndsWith("…", cut[1]);
    }

    [Fact]
    public void A_cut_label_shows_the_whole_text_as_its_tooltip()
    {
        var keys = new Storage.Ui.WindowKeys("w", "t", "h", "x", "i", "b", "bt", "tb", "to", "r", "ro", "f", "c", "co", "ce", "cn", "wi", "p", "pl",
            "cb", "cw", "cl", "cd", "d", "a");
        var kit = new Storage.Ui.Kit(keys);

        var cut = kit.Label("Medium Storage: Building Material", 0, 0, 100, 20);
        var whole = kit.Label("Bread", 0, 0, 100, 20);

        Assert.Equal("Medium Storage: Building Material", cut.Tooltip);
        // The game shows a label's tooltip under the pointer without it being a mouse target; a pickable label would take a card's clicks.
        Assert.False(cut.Pickable);
        Assert.Equal("", whole.Tooltip);
        Assert.False(whole.Pickable);
    }
    [Fact]
    public void The_details_panel_lists_every_link_of_a_card_and_tells_long_names_apart()
    {
        var network = new HaulingNetwork(Fixtures.House);
        string[] shops = ["Shop Armor Storage", "Shop Weapon Storage", "Shop Food Storage", "Shop Medical Storage", "Shop Clothing Storage"];
        network.Place("plates", 1, 0);
        network.SetActive("plates", true);
        network.Link(Fixtures.House, "plates");
        var nodes = new List<NodeView> { Fixtures.Node("plates", NodeKind.Machine, ItemSet.Everything, ItemSet.Nothing, 0) };
        foreach (string shop in shops)
        {
            network.Place(shop, nodes.Count + 1, 2);
            network.SetActive(shop, true);
            network.Link("plates", shop);
            nodes.Add(Fixtures.Node(shop, NodeKind.Storage, ItemSet.Everything, ItemSet.Everything, 10));
        }

        var view = new StorehouseView(Fixtures.House, "Barn", new StorehouseFilter(), network, nodes, [], [], 0);
        var box = Storage.Ui.Kit.Scroll(FlowGrid.DetailsId, 0, 0, 240, 200);
        float end = FlowGrid.Links(box, TestKit(), view, "plates", 0, 0);

        var labels = box.Children.Where(c => c.Kind == UiNodeKind.Label).ToList();
        foreach (string shop in shops)
            Assert.Contains(labels, l => l.Tooltip.EndsWith(shop, StringComparison.Ordinal) || l.Text.EndsWith(shop, StringComparison.Ordinal));
        Assert.Contains(labels, l => l.Text.StartsWith("Step ", StringComparison.Ordinal));
        Assert.Contains(labels, l => System.Text.RegularExpressions.Regex.IsMatch(l.Text, @"^\d+\.5 → "));
        Assert.Equal(shops.Length, box.Children.Count(c => c.Text == "×"));
        Assert.True(end > 200, "five long rows overflow a 200-high panel, so it must scroll");
        Assert.Contains(labels, l => l.Text.Contains("Weapon", StringComparison.Ordinal));
    }

    static Storage.Ui.Kit TestKit() => new(new Storage.Ui.WindowKeys("w", "t", "h", "x", "i", "b", "bt", "tb", "to", "r", "ro", "f", "c", "co", "ce",
        "cn", "wi", "p", "pl", "cb", "cw", "cl", "cd", "d", "a"));
}
