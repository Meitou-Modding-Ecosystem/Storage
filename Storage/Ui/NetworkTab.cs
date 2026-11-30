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

    public void Build(UiNode body, Kit kit, StorehouseView view, float width, float height)
    {
        Toolbar(body, kit, view, width);
        float top = BarHeight + 6;
        _grid.Build(body, kit, view, top, width, height - top);
    }

    /// <summary>
    /// Rescan, the network's summary, the haulers' count and Assign selected.
    /// </summary>
    void Toolbar(UiNode body, Kit kit, StorehouseView view, float width)
    {
        body.Children.Add(kit.Button("Rescan", Kit.Args("n-rescan"), 0, 2, 90, 28));
        int active = view.Nodes.Count(n => view.Network.IsActive(n.Site));
        string summary = $"{view.Nodes.Count} storages and machines in range, {active} in the network, {view.Network.ActiveLinks.Count()} links.";
        body.Children.Add(kit.Label(summary, 100, 2, width - 100 - 330, 28, kit.Keys.Hint));
        body.Children.Add(kit.Label($"Haulers {view.Haulers.Count}/{HaulerJobs.MaxHaulers}", width - 320, 2, 110, 28, kit.Keys.Head));
        body.Children.Add(kit.Button("Assign selected", Kit.Args("n-assign"), width - 200, 2, 200, 28,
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
        bool on = view.Network.Nodes.GetValueOrDefault(node.Site)?.PickUp ?? node.Kind == NodeKind.Storehouse;
        string box = on ? "☑" : "☐";
        string label = caption.Length > 0 ? $"{box} {caption}" : box;
        return kit.Button(label, Kit.Args("n-pickup", node.Site, on ? "0" : "1"), left, top, width, height, !node.Takes.Equals(ItemSet.Nothing));
    }

    /// <summary>
    /// The haulers and what each is doing, from <paramref name="top"/> in <paramref name="box"/>; the next free line's top.
    /// </summary>
    public static float Haulers(UiNode box, Kit kit, StorehouseView view, float top, float width)
    {
        box.Children.Add(kit.Label("Haulers", 6, top, width - 12, 22, kit.Keys.Head));
        float y = top + 24;
        if (view.Haulers.Count == 0)
        {
            box.Children.Add(kit.Label("None yet: select people and press Assign selected.", 6, y, width - 12, 20, kit.Keys.Hint));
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
            case "n-rescan": _window.Send(new RescanCommand(house) { Tick = 0 }); _window.Tell("Checking the network now."); return true;
            case "n-assign": _window.Send(new AssignHaulersCommand(house) { Tick = 0 }); return true;
            case "n-active": _window.Send(new SetNodeActiveCommand(house, parts[1], parts[2] == "1") { Tick = 0 }); return true;
            case "n-pickup": SetPickUp(view, parts[1], parts[2] == "1"); return true;
            case "n-unlink": _window.Send(new LinkCommand(house, parts[1], parts[2], false) { Tick = 0 }); return true;
            case "n-move" when int.TryParse(parts[3], out int step):
                _window.Send(new LinkCommand(house, parts[1], parts[2], true, step) { Tick = 0 });
                return true;
            case "n-split" when Enum.TryParse<SplitMode>(parts[2], out var split):
                _window.Send(new SetSplitCommand(house, parts[1], split) { Tick = 0 });
                return true;
        }

        return _grid.Handle(parts, action, view);
    }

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
        string note = StorageSettings.Current.GatherGround ? "" : " (turn on Haulers gather loose items in the mod settings first)";
        _window.Tell($"Haulers will bring loose items in range that {name} takes{note}.");
    }

    #endregion
}
