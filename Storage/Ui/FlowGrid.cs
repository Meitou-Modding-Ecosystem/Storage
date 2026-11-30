using System.Globalization;
using Meitou.Game.Ui;
using Storage.Network;

namespace Storage.Ui;

/// <summary>
/// The hauling network's flow grid (docs/storage.md "Flow grid"): the network's nodes as cards on a grid with a wire for each link, in any
/// direction. Drag a card to move it, drag from a card's ▸ port onto another card to link them (an Split A / B card has a port per link, A, B...,
/// each setting its own destination), and drag a node from the tray onto the grid to put it in the network; a click on a card shows it under the tray, where Add a copy puts another card of the same node on the grid (a link's
/// wire joins the closest cards of its two nodes).
/// </summary>
public sealed class FlowGrid(ManageWindow window)
{
    #region Layout

    /// <summary>
    /// A cell's size, a card's inset in its cell, a wire's thickness, the port's width and the tray's width, pixels.
    /// </summary>
    const float CellWidth = 84, CellHeight = 52, Inset = 5, Thickness = 2, PortWidth = 14, TrayWidth = 210;

    /// <summary>
    /// An Split A / B card's port width, pixels: room for a copy's 1A.
    /// </summary>
    const float SplitPortWidth = 20;

    /// <summary>
    /// The height of a card's Pick up loose items box, under its port, pixels.
    /// </summary>
    const float BoxHeight = 16;

    /// <summary>
    /// The scroll views' ids.
    /// </summary>
    const string CanvasId = "storage-grid-canvas", TrayId = "storage-grid-tray";

    /// <summary>
    /// What is being dragged: a card to move, a port to link from, or a tray node to add. Host thread, as is everything below.
    /// </summary>
    enum DragKind
    {
        /// <summary>
        /// Nothing.
        /// </summary>
        None,

        /// <summary>
        /// A card, to move it.
        /// </summary>
        Move,

        /// <summary>
        /// A card's port, to link it to another.
        /// </summary>
        Link,

        /// <summary>
        /// A node of the tray, to put it in the network.
        /// </summary>
        Add,
    }

    /// <summary>
    /// The drag under way, its node, its card (0 the node's own, 1 and up a copy) and, for an Split A / B card's port, its link slot (0: A; -1 for
    /// any other drag).
    /// </summary>
    (DragKind Kind, string Site, int Card, int Slot) _drag;

    /// <summary>
    /// The node under the pointer during the drag (a card's or a cell's id); empty for none.
    /// </summary>
    string _over = "";

    /// <summary>
    /// The node shown under the tray (its site); null for none.
    /// </summary>
    string? _picked;

    /// <summary>
    /// The card of <see cref="_picked"/> clicked last (0 its own, 1 and up a copy).
    /// </summary>
    int _pickedCard;

    /// <summary>
    /// The last frame's drop targets: the cards' and ports' ids to their cards.
    /// </summary>
    readonly Dictionary<string, GridCard> _cardAt = new(StringComparer.Ordinal);

    /// <summary>
    /// The cells' ids to their cells.
    /// </summary>
    readonly Dictionary<string, (int Column, int Row)> _cellAt = new(StringComparer.Ordinal);

    /// <summary>
    /// The last frame's cards, each node's own first.
    /// </summary>
    List<GridCard> _cards = [];

    /// <summary>
    /// The grid, its tray and the picked node's details.
    /// </summary>
    public void Build(UiNode body, Kit kit, StorehouseView view, float top, float width, float height)
    {
        var sites = view.Nodes.Where(n => view.Network.IsActive(n.Site)).Select(n => n.Site).ToList();
        _cards = GridLayout.Cards(view.Network, sites);
        _cardAt.Clear();
        _cellAt.Clear();
        Tray(body, kit, view, top, height);
        Canvas(body, kit, view, TrayWidth + 10, top, width - TrayWidth - 10, height);
    }

    #endregion

    #region Tray and details

    /// <summary>
    /// The nodes in range outside the network, to drag onto the grid, and the picked node's details under them.
    /// </summary>
    void Tray(UiNode body, Kit kit, StorehouseView view, float top, float height)
    {
        float trayHeight = height * 0.5f;
        body.Children.Add(kit.Label("Drag onto the grid to add:", 0, top, TrayWidth, 22, kit.Keys.Head));
        var tray = Kit.Scroll(TrayId, 0, top + 24, TrayWidth, trayHeight - 24);
        var outside = view.Nodes.Where(n => !view.Network.IsActive(n.Site)).OrderBy(n => n.Name, StringComparer.OrdinalIgnoreCase).ToList();
        for (int i = 0; i < outside.Count; i++)
            tray.Children.Add(Draggable(kit, $"storage-grid-tray-{i}", outside[i].Name, Kit.Args("g-add", outside[i].Site), 0, i * 28, TrayWidth - 18, 24,
                kit.Keys.Row));

        if (outside.Count == 0) tray.Children.Add(kit.Label("Everything in range is in.", 0, 0, TrayWidth - 18, 22, kit.Keys.Hint));
        body.Children.Add(tray);
        Details(body, kit, view, top + trayHeight + 6, height - trayHeight - 6);
    }

    /// <summary>
    /// The picked node: what it is and holds, its split, its links and the button that takes it out of the network.
    /// </summary>
    void Details(UiNode body, Kit kit, StorehouseView view, float top, float height)
    {
        var box = kit.Box(0, top, TrayWidth, height, kit.Keys.Popup);
        body.Children.Add(box);
        if (_picked is not { } site || view.Node(site) is not { } node)
        {
            box.Children.Add(kit.Label("Click a card to see it here.", 6, 4, TrayWidth - 12, 22, kit.Keys.Hint));
            NetworkTab.Haulers(box, kit, view, 32, TrayWidth);
            return;
        }

        box.Children.Add(kit.Label(node.Name, 6, 4, TrayWidth - 12, 22, kit.Keys.Head));
        float y = 28;
        foreach (var stock in node.Holds.OrderByDescending(s => s.Count).Take(2))
        {
            string name = window.Catalog?.Find(stock.Record)?.Name ?? stock.Record;
            box.Children.Add(kit.Label($"{name} × {stock.Count}", 6, y, TrayWidth - 12, 20, kit.Keys.Hint));
            y += 20;
        }

        var split = view.Network.Nodes.GetValueOrDefault(site)?.Split ?? SplitMode.InOrder;
        y = Links(box, kit, view, site, split == SplitMode.Alternate, y + 4);
        string next = split == SplitMode.Alternate ? nameof(SplitMode.InOrder) : nameof(SplitMode.Alternate);
        float half = (TrayWidth - 16) / 2;
        box.Children.Add(kit.Button(split == SplitMode.Alternate ? "Split A / B" : "In order", Kit.Args("n-split", site, next), 6, y, half, 24));
        box.Children.Add(NetworkTab.PickUpBox(kit, view, node, 10 + half, y, half, 24, "Pick up"));
        Copies(box, kit, view, site, y + 28);
        if (node.Kind != NodeKind.Storehouse)
            box.Children.Add(kit.Button("Take out of the network", Kit.Args("n-active", site, "0"), 6, y + 56, TrayWidth - 12, 24));
    }

    /// <summary>
    /// The picked node's copy buttons: Add a copy (another card of it on the grid, by its own), and Remove copy while a copy is picked.
    /// </summary>
    void Copies(UiNode box, Kit kit, StorehouseView view, string site, float y)
    {
        int copies = view.Network.Nodes.GetValueOrDefault(site)?.Copies.Count ?? 0;
        bool copyPicked = _pickedCard > 0 && _pickedCard <= copies;
        float half = (TrayWidth - 16) / 2;
        box.Children.Add(kit.Button("Add a copy", Kit.Args("g-copy", site), 6, y, copyPicked ? half : TrayWidth - 12, 24,
            copies < HaulingNetwork.MaxCopies));
        if (copyPicked)
            box.Children.Add(kit.Button("Remove copy", Kit.Args("g-uncopy", site, Card(_pickedCard)), 10 + half, y, half, 24));
    }

    /// <summary>
    /// A card number as an argument.
    /// </summary>
    static string Card(int card) => card.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// The picked node's links (A, B... on a Split A / B node), each with its move-earlier and remove buttons; the next free line's top.
    /// </summary>
    static float Links(UiNode box, Kit kit, StorehouseView view, string site, bool alternate, float y)
    {
        int index = 0;
        foreach (var link in view.Network.Links.Where(l => l.From == site).Take(4))
        {
            string order = SplitLabels.Order(index++, alternate);
            box.Children.Add(kit.Label($"{order}. → {view.Node(link.To)?.Name ?? "(gone)"}", 6, y, TrayWidth - 76, 22));
            box.Children.Add(kit.Button("↑", Kit.Args("n-move", link.From, link.To, "-1"), TrayWidth - 66, y + 1, 28, 20, index > 1));
            box.Children.Add(kit.Button("×", Kit.Args("n-unlink", link.From, link.To), TrayWidth - 34, y + 1, 28, 20));
            y += 24;
        }

        return y + 4;
    }

    #endregion

    #region Canvas

    /// <summary>
    /// The grid: its cells (the drop targets), the wires under the cards, then the cards.
    /// </summary>
    void Canvas(UiNode body, Kit kit, StorehouseView view, float left, float top, float width, float height)
    {
        var canvas = Kit.Scroll(CanvasId, left, top, width, height);
        Cells(canvas, kit);
        Wires(canvas, kit, view);
        foreach (var card in _cards.OrderBy(c => c.Site, StringComparer.Ordinal).ThenBy(c => c.Card))
            if (view.Node(card.Site) is { } node) canvas.Children.Add(Card(kit, view, node, card));

        body.Children.Add(canvas);
    }

    /// <summary>
    /// The cells, each a drop target lit while a drag is over it.
    /// </summary>
    void Cells(UiNode canvas, Kit kit)
    {
        for (int row = 0; row < HaulingNetwork.GridRows; row++)
        {
            for (int column = 0; column < HaulingNetwork.GridColumns; column++)
            {
                string id = $"storage-grid-cell-{column}-{row}";
                _cellAt[id] = (column, row);
                bool lit = _drag.Kind is DragKind.Move or DragKind.Add && _over == id;
                canvas.Children.Add(new UiNode(id)
                {
                    Placement = new UiPlacement(CellWidth - 2, CellHeight - 2, Left: column * CellWidth + 1, Top: row * CellHeight + 1),
                    Style = lit ? kit.Keys.CellOn : kit.Keys.Cell,
                });
            }
        }
    }

    /// <summary>
    /// A wire for each link between the closest cards of its two nodes, the picked node's lit, with its order at its start and an arrow at its
    /// end.
    /// </summary>
    void Wires(UiNode canvas, Kit kit, StorehouseView view)
    {
        var bySite = _cards.GroupBy(c => c.Site, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
        var order = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var link in view.Network.ActiveLinks)
        {
            if (!bySite.TryGetValue(link.From, out var fromCards) || !bySite.TryGetValue(link.To, out var toCards)) continue;
            if (GridLayout.Ends(fromCards, toCards) is not var (fromCard, toCard)) continue;

            var (from, to) = (fromCard.Cell, toCard.Cell);
            int index = order[link.From] = order.GetValueOrDefault(link.From) + 1;
            bool alternate = view.Network.Nodes.GetValueOrDefault(link.From)?.Split == SplitMode.Alternate;
            string style = link.From == _picked || link.To == _picked ? kit.Keys.CardOn : kit.Keys.Wire;
            foreach (var s in GridLayout.Route(from, to, CellWidth, CellHeight, Inset, Thickness))
                canvas.Children.Add(kit.Box(s.Left, s.Top, s.Width, s.Height, style));

            float endX = to.Column * CellWidth + Inset - 9, endY = to.Row * CellHeight + CellHeight / 2 - 9;
            canvas.Children.Add(kit.Label("▸", endX, endY, 10, 18, kit.Keys.Head));
            // The wire's number at its start (A, B... from an Split A / B card, with the copy's number from a copy: 1A), a row each so the labels of
            // the wires leaving one card do not overlap.
            string label = alternate ? SplitLabels.Port(fromCard.Card, index - 1) : index.ToString(CultureInfo.InvariantCulture);
            float startX = from.Column * CellWidth + CellWidth - Inset + 1;
            float startY = from.Row * CellHeight + Inset + (index - 1) % SplitLabels.MaxPorts * 13;
            canvas.Children.Add(kit.Label(label, startX, startY, 18, 14, kit.Keys.Hint));
        }
    }

    /// <summary>
    /// A node's card (its own, or a copy: Copy 1, Copy 2...): its name and kind, lit while its node is picked or while a link drag is over it, with
    /// its port on its right (an Split A / B node: a port per link, A, B..., 1A, 1B... on copy 1).
    /// </summary>
    UiNode Card(Kit kit, StorehouseView view, NodeView node, GridCard at)
    {
        string id = $"storage-grid-card-{_cardAt.Count}";
        _cardAt[id] = at;
        bool lit = node.Site == _picked || _drag.Kind == DragKind.Link && _over == id;
        float width = CellWidth - Inset * 2, height = CellHeight - Inset * 2;
        string argument = Kit.Args("g-card", node.Site, Card(at.Card));
        var card = Draggable(kit, id, "", argument, at.Column * CellWidth + Inset, at.Row * CellHeight + Inset, width, height,
            lit ? kit.Keys.CardOn : kit.Keys.Card);
        bool alternate = view.Network.Nodes.GetValueOrDefault(node.Site)?.Split == SplitMode.Alternate;
        float portWidth = alternate ? SplitPortWidth : PortWidth;
        card.Children.Add(kit.Label(node.Name, 3, 1, width - portWidth - 4, 20));
        card.Children.Add(kit.Label(SplitLabels.CardLine(at.Card, Kind(node), alternate), 3, 20, width - portWidth - 4, 18, kit.Keys.Hint));
        if (!node.Gives.Equals(ItemSet.Nothing)) Ports(card, kit, view, node.Site, at, alternate, width, height);

        if (!node.Takes.Equals(ItemSet.Nothing))
            card.Children.Add(NetworkTab.PickUpBox(kit, view, node, width - PortWidth, height - BoxHeight, PortWidth, BoxHeight, ""));

        return card;
    }

    /// <summary>
    /// A card's ports: one ▸ that adds a link, or on an Split A / B node one per link slot, A, B... (1A, 1B... on copy 1), stacked, each setting its
    /// own link's destination.
    /// </summary>
    void Ports(UiNode card, Kit kit, StorehouseView view, string site, GridCard at, bool alternate, float width, float height)
    {
        float area = height - BoxHeight - 1;
        if (!alternate)
        {
            AddPort(card, kit, "▸", Kit.Args("g-port", site, Card(at.Card)), at, width - PortWidth, 0, PortWidth, area);
            return;
        }

        int ports = SplitLabels.Ports(view.Network.Links.Count(l => l.From == site));
        float each = area / ports;
        for (int slot = 0; slot < ports; slot++)
        {
            string argument = Kit.Args("g-port", site, Card(at.Card), slot.ToString(CultureInfo.InvariantCulture));
            AddPort(card, kit, SplitLabels.Port(at.Card, slot), argument, at, width - SplitPortWidth, slot * each, SplitPortWidth, each - 1);
        }
    }

    /// <summary>
    /// One port: a link drag's start, and a drop target for its card.
    /// </summary>
    void AddPort(UiNode card, Kit kit, string text, string argument, GridCard at, float left, float top, float width, float height)
    {
        string port = $"storage-grid-port-{_cardAt.Count}";
        _cardAt[port] = at;
        card.Children.Add(Draggable(kit, port, text, argument, left, top, width, height, kit.Keys.Button));
    }

    /// <summary>
    /// A node's kind, short.
    /// </summary>
    static string Kind(NodeView node) => node.Kind switch { NodeKind.Storehouse => "storehouse", NodeKind.Machine => "machine", _ => "storage" };

    /// <summary>
    /// A node that takes presses, drags and the release.
    /// </summary>
    static UiNode Draggable(Kit kit, string id, string text, string argument, float left, float top, float width, float height, string style) =>
        new(id, UiNodeKind.Button)
        {
            Placement = new UiPlacement(width, height, Left: left, Top: top),
            Style = style,
            Text = text.Length > 0 ? Kit.Fit(text, width - 6, 0.9f) : "",
            Action = kit.Keys.Action,
            Argument = argument,
            Pointer = UiPointerEvents.Drag | UiPointerEvents.Release,
        };

    #endregion

    #region Actions

    /// <summary>
    /// The grid's verbs: Add a copy and Remove copy; for the rest a press starts a drag (and picks a card), a drag follows the pointer, a release
    /// drops.
    /// </summary>
    public bool Handle(string[] parts, UiActionContext action, StorehouseView view)
    {
        if (parts[0] == "g-copy") return AddCopy(view, parts[1]);
        if (parts[0] == "g-uncopy") return RemoveCopy(view, parts[1], CardOf(parts));

        var kind = parts[0] switch { "g-card" => DragKind.Move, "g-port" => DragKind.Link, "g-add" => DragKind.Add, _ => DragKind.None };
        if (kind == DragKind.None) return false;

        switch (action.Kind)
        {
            case UiEventKind.Press:
                _drag = (kind, parts[1], CardOf(parts), SlotOf(parts));
                if (kind != DragKind.Add) (_picked, _pickedCard) = (parts[1], _drag.Card);
                break;
            case UiEventKind.Drag:
                _over = action.Over;
                break;
            case UiEventKind.Release:
                Drop(view, action.Over);
                _drag = default;
                _over = "";
                break;
        }

        return true;
    }

    /// <summary>
    /// The card number an argument carries after its site; 0 (the node's own) without one.
    /// </summary>
    static int CardOf(string[] parts) =>
        parts.Length > 2 && int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int card) ? card : 0;

    /// <summary>
    /// The link slot a port's argument carries after its card (0: A); -1 for a plain port or any other argument.
    /// </summary>
    static int SlotOf(string[] parts) =>
        parts.Length > 3 && int.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int slot) ? slot : -1;

    /// <summary>
    /// Adds a copy of a node's card in the free cell nearest its own card, and picks the copy.
    /// </summary>
    bool AddCopy(StorehouseView view, string site)
    {
        var own = _cards.FirstOrDefault(c => c.Site == site && c.Card == 0);
        if (own.Site is null || GridLayout.FreeNear(_cards, own.Cell) is not { } cell)
        {
            window.Tell("No free cell on the grid for a copy.");
            return true;
        }

        window.Send(new CopyNodeCommand(view.Site, site, true, cell.Column, cell.Row) { Tick = 0 });
        _pickedCard = (view.Network.Nodes.GetValueOrDefault(site)?.Copies.Count ?? 0) + 1;
        window.Tell($"Added a copy of {view.Node(site)?.Name ?? site}: drag it where its wires should meet it.");
        return true;
    }

    /// <summary>
    /// Removes copy <paramref name="card"/> of a node's card and picks the node's own.
    /// </summary>
    bool RemoveCopy(StorehouseView view, string site, int card)
    {
        if (card <= 0) return true;

        window.Send(new CopyNodeCommand(view.Site, site, false, Card: card) { Tick = 0 });
        _pickedCard = 0;
        return true;
    }

    /// <summary>
    /// Drops the drag on <paramref name="over"/>: a card or tray node onto a free cell moves or adds it (onto another card, the two swap); a port
    /// onto another card links them when the card takes something the port's node sends.
    /// </summary>
    void Drop(StorehouseView view, string over)
    {
        var (kind, site, card, slot) = _drag;
        string house = view.Site;
        if (kind == DragKind.Link)
        {
            if (_cardAt.TryGetValue(over, out var target) && target.Site != site) Link(view, site, target.Site, card, slot);
            return;
        }

        if (_cellAt.TryGetValue(over, out var cell)) Place(house, kind, site, card, cell);
        else if (kind == DragKind.Move && _cardAt.TryGetValue(over, out var other) && (other.Site, other.Card) != (site, card))
            Swap(house, site, card, other);
    }

    /// <summary>
    /// Moves a card or adds a node to a free cell (an occupied one: no change).
    /// </summary>
    void Place(string house, DragKind kind, string site, int card, (int Column, int Row) cell)
    {
        if (_cards.Any(c => c.Cell == cell && (c.Site, c.Card) != (site, card))) return;
        if (kind == DragKind.Add) window.Send(new SetNodeActiveCommand(house, site, true) { Tick = 0 });

        window.Send(new PlaceNodeCommand(house, site, cell.Column, cell.Row, card) { Tick = 0 });
    }

    /// <summary>
    /// Swaps two cards' cells.
    /// </summary>
    void Swap(string house, string site, int card, GridCard other)
    {
        if (_cards.FirstOrDefault(c => c.Site == site && c.Card == card) is not { Site: not null } moved) return;

        window.Send(new PlaceNodeCommand(house, site, other.Column, other.Row, card) { Tick = 0 });
        window.Send(new PlaceNodeCommand(house, other.Site, moved.Column, moved.Row, other.Card) { Tick = 0 });
    }

    /// <summary>
    /// Links two nodes when the target takes something the source sends; else says why not. From an Split A / B port (<paramref name="slot"/> 0
    /// and up) the link of that letter is pointed at the target, keeping its place.
    /// </summary>
    void Link(StorehouseView view, string from, string to, int card, int slot)
    {
        if (view.Node(from) is not { } source || view.Node(to) is not { } target || window.Catalog is not { } catalog) return;

        if (!StorehouseView.Compatible(source, target, catalog))
        {
            window.Tell($"{target.Name} takes nothing {source.Name} sends.");
            return;
        }

        window.Send(new LinkCommand(view.Site, from, to, true, Slot: slot) { Tick = 0 });
        string port = slot >= 0 ? " " + SplitLabels.Port(card, slot) : "";
        window.Tell($"Linked {source.Name}{port} → {target.Name}.");
    }

    #endregion
}
