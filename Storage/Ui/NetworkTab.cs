using GutenStructure.Localisation;
using Meitou.Game.Ui;
using Storage.Hauling;
using Storage.Network;

namespace Storage.Ui;

/// <summary>
/// The Hauling network tab (docs/storage.md "Hauling network"): the storages and machines in the storehouse's range on the drag and drop
/// <see cref="FlowGrid"/>, with the Rescan button, the haulers' count and Assign selected.
/// </summary>
public sealed class NetworkTab : IWindowTab
{
    #region Grid and toolbar

    /// <summary>
    /// The toolbar's height, pixels.
    /// </summary>
    const float BarHeight = 34;

    /// <summary>
    /// The window.
    /// </summary>
    readonly ManageWindow _window;

    /// <summary>
    /// The flow grid.
    /// </summary>
    readonly FlowGrid _grid;

    /// <summary>
    /// The tab of <paramref name="window"/>.
    /// </summary>
    public NetworkTab(ManageWindow window)
    {
        _window = window;
        _grid = new FlowGrid(window);
    }

    /// <summary>
    /// Whether the help panel shows over the grid. Host thread.
    /// </summary>
    bool _help;

    public void Build(UiNode body, Kit kit, StorehouseView view, float width, float height)
    {
        Toolbar(body, kit, view, width);
        float top = BarHeight + 6;
        _grid.Build(body, kit, view, top, width, height - top);
        if (_help) HelpPanel(body, kit, top, width, height - top);
    }

    /// <summary>
    /// How the grid works (docs/storage.md "Flow grid"): its title, then a paragraph each, wrapped to the panel when shown.
    /// </summary>
    public static readonly string[] HelpLines =
    [
        ModText.Mark("How the hauling network works"),
        ModText.Mark("Drag storages and machines from the list onto the grid to add them. Drag a card's ▸ onto another card to link them:"
            + " haulers carry what the first holds to the second, if the second takes it."),
        ModText.Mark("Haulers work the grid like a page: top row first, left to right, then the next row down. After the last card that"
            + " sends something they start again at the top. Each card is one step, so every link gets its turn."),
        ModText.Mark("To share one storage's goods between several places, make copies of its card (Add a copy) and link each copy to a"
            + " different place. Each copy is its own step, so the haulers send to the first copy's target, then the next copy's, and"
            + " so on, round and round: A, B, C, as many as you have copies."),
        ModText.Mark("Order (in the toolbar): \"whole grid in turn\" has all the haulers go through every card before starting over;"
            + " \"top left first\" starts every trip at the top left again, so the first card with something to carry always goes first."),
        ModText.Mark("A card with several links fills them in its order (↑ in the details moves one earlier): the first with room first."),
        ModText.Mark("Links into this storehouse follow its Storage filters, and a higher filter tier goes first. With nothing to carry on"
            + " the grid, haulers bring finished goods here and loose items to the cards whose Pick up box is ticked."),
    ];

    /// <summary>
    /// The most lines a help paragraph wraps to.
    /// </summary>
    const int HelpParagraphLines = 6;

    /// <summary>
    /// The help panel over the grid, with its close button.
    /// </summary>
    void HelpPanel(UiNode body, Kit kit, float top, float width, float height)
    {
        var panel = kit.Box(0, top, width, height, kit.Keys.Popup);
        panel.Children.Add(kit.Button(ModText.Get("Close"), Kit.Args("n-help"), width - 96, 8, 88, 26));
        panel.Children.Add(kit.Label(ModText.Get(HelpLines[0]), 14, 10, width - 130, 22, kit.Keys.Title));
        float y = 44;
        foreach (string paragraph in HelpLines.Skip(1))
        {
            foreach (string line in Kit.Wrap(ModText.Get(paragraph), width - 130, HelpParagraphLines))
            {
                panel.Children.Add(kit.Label(line, 14, y, width - 130, 22, kit.Keys.Text));
                y += 24;
            }

            y += 10;
        }

        body.Children.Add(panel);
    }

    /// <summary>
    /// The haulers' order toggle: a press switches between working the whole grid in turn and starting at the top left every time.
    /// </summary>
    static UiNode OrderButton(Kit kit, FlowOrder order, float left, float top, float width, float height)
    {
        var next = order == FlowOrder.WholeGrid ? FlowOrder.TopLeftFirst : FlowOrder.WholeGrid;
        return kit.Button(OrderCaption(order), Kit.Args("n-order", next.ToString()), left, top, width, height);
    }

    /// <summary>
    /// The order toggle's caption for <paramref name="order"/>.
    /// </summary>
    public static string OrderCaption(FlowOrder order) =>
        order == FlowOrder.WholeGrid ? ModText.Get("Order: whole grid in turn") : ModText.Get("Order: top left first");

    /// <summary>
    /// Help, Rescan, the haulers' order, the network's summary, the haulers' count and Assign selected.
    /// </summary>
    void Toolbar(UiNode body, Kit kit, StorehouseView view, float width)
    {
        body.Children.Add(kit.Button(_help ? ModText.Get("Close help") : ModText.Get("Help"), Kit.Args("n-help"), 0, 2, 90, 28, style: _help ? kit.Keys.TabOn : null));
        body.Children.Add(kit.Button(ModText.Get("Rescan"), Kit.Args("n-rescan"), 96, 2, 90, 28));
        body.Children.Add(OrderButton(kit, view.Network.Order, 192, 2, 210, 28));
        int active = view.Nodes.Count(n => view.Network.IsActive(n.Site));
        string summary = ModText.Format("{1} in range, {2} in the network, {3} links.", view.Nodes.Count, active, view.Network.ActiveLinks.Count());
        body.Children.Add(kit.Label(summary, 410, 2, width - 410 - 330, 28, kit.Keys.Hint));
        body.Children.Add(kit.Label(ModText.Format("Haulers {1}/{2}", view.Haulers.Count, HaulerJobs.MaxHaulers), width - 320, 2, 110, 28, kit.Keys.Head));
        body.Children.Add(kit.Button(ModText.Get("Assign selected"), Kit.Args("n-assign"), width - 200, 2, 200, 28,
            view.Haulers.Count < HaulerJobs.MaxHaulers));
    }

    #endregion

    #region Shared parts

    /// <summary>
    /// A node's Pick up loose items box, captioned <paramref name="caption"/>: ticked, haulers bring it the loose items in range it takes. Off for a
    /// node that takes nothing.
    /// </summary>
    public static UiNode PickUpBox(Kit kit, StorehouseView view, NodeView node, float left, float top, float width, float height, string caption)
    {
        bool on = PickUpTicked(view.Network, node);
        string box = on ? "☑" : "☐";
        string label = caption.Length > 0 ? $"{box} {caption}" : box;
        return kit.Button(label, Kit.Args("n-pickup", node.Site, on ? "0" : "1"), left, top, width, height, !node.Takes.Equals(ItemSet.Nothing));
    }

    /// <summary>
    /// Whether a node's Pick up loose items box is ticked (the storehouse's is at first).
    /// </summary>
    public static bool PickUpTicked(HaulingNetwork network, NodeView node) =>
        network.Nodes.GetValueOrDefault(node.Site)?.PickUp ?? node.Kind == NodeKind.Storehouse;

    /// <summary>
    /// Whether a node's card gets the red Pick up underline: its box ticked and the node takes something.
    /// </summary>
    public static bool PickUpUnderline(HaulingNetwork network, NodeView node) => PickUpTicked(network, node) && !node.Takes.Equals(ItemSet.Nothing);

    /// <summary>
    /// The haulers and what each is doing, from <paramref name="top"/> in <paramref name="box"/>; the next free line's top.
    /// </summary>
    public static float Haulers(UiNode box, Kit kit, StorehouseView view, float top, float width)
    {
        box.Children.Add(kit.Label(ModText.Get("Haulers"), 6, top, width - 12, 22, kit.Keys.Head));
        float y = top + 24;
        if (view.Haulers.Count == 0)
        {
            box.Children.Add(kit.Label(ModText.Get("None yet: select people and press Assign selected."), 6, y, width - 12, 20, kit.Keys.Hint));
            return y + 22;
        }

        foreach (var hauler in view.Haulers)
        {
            box.Children.Add(kit.Label($"{hauler.Name}: {hauler.Doing}", 6, y, width - 12, 20, kit.Keys.Hint));
            y += 22;
        }

        return y;
    }

    #endregion

    #region Actions

    public bool Handle(string[] parts, UiActionContext action, StorehouseView view)
    {
        string house = view.Site;
        switch (parts[0])
        {
            case "n-order" when Enum.TryParse<FlowOrder>(parts[1], out var order):
                _window.Send(new SetFlowOrderCommand(house, order) { Tick = 0 });
                _window.Tell(order == FlowOrder.WholeGrid
                    ? ModText.Get("Haulers now work through the whole grid before any card comes up again.")
                    : ModText.Get("Haulers now start at the top left card every trip."));
                return true;
            case "n-rescan": _window.Send(new RescanCommand(house) { Tick = 0 }); _window.Tell(ModText.Get("Checking the network now.")); return true;
            case "n-assign": _window.Send(new AssignHaulersCommand(house, [.. _window.Selected()]) { Tick = 0 }); return true;
            case "n-active": _window.Send(new SetNodeActiveCommand(house, parts[1], parts[2] == "1") { Tick = 0 }); return true;
            case "n-pickup": SetPickUp(view, parts[1], parts[2] == "1"); return true;
            case "n-unlink": _window.Send(new LinkCommand(house, parts[1], parts[2], false, Card: CardArg(parts, 3)) { Tick = 0 }); return true;
            case "n-move" when int.TryParse(parts[3], out int step):
                _window.Send(new LinkCommand(house, parts[1], parts[2], true, step, CardArg(parts, 4)) { Tick = 0 });
                return true;
            case "n-help": _help = !_help; return true;
        }

        return _grid.Handle(parts, action, view);
    }

    /// <summary>
    /// The card number an argument carries at <paramref name="at"/>; 0 (the node's own) without one.
    /// </summary>
    static int CardArg(string[] parts, int at) => parts.Length > at && int.TryParse(parts[at], out int card) ? card : 0;

    /// <summary>
    /// Ticks or clears a node's Pick up loose items box; ticking one outside the network puts it in, since only the network's nodes are served.
    /// </summary>
    void SetPickUp(StorehouseView view, string site, bool pickUp)
    {
        string house = view.Site;
        if (pickUp && !view.Network.IsActive(site)) _window.Send(new SetNodeActiveCommand(house, site, true) { Tick = 0 });

        _window.Send(new SetPickUpCommand(house, site, pickUp) { Tick = 0 });
        if (!pickUp) return;

        string name = view.Node(site)?.Name ?? site;
        _window.Tell(StorageSettings.Current.GatherGround
            ? ModText.Format("Haulers will bring loose items in range that {1} takes.", name)
            : ModText.Format("Haulers will bring loose items in range that {1} takes (turn on Haulers gather loose items in the mod settings first).", name));
    }

    #endregion
}
