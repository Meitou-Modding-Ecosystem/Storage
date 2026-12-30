using System.Globalization;
using GutenStructure.Localisation;
using Meitou.Game.Ui;
using Storage.Network;

namespace Storage.Ui;

/// <summary>
/// The hauling network's flow grid (docs/storage.md "Flow grid"): the network's nodes as cards on a grid with a wire for each link, in any
/// direction. Drag a card to move it, drag from a card's ▸ port onto another card to link them from that card, and drag a node from the tray
/// onto the grid to put it in the network (the search over the tray lists only the nodes it matches and greys out the cards it does not); a click
/// on a card shows it under the tray, where Add a copy puts another card of the same node on the grid (a link's
/// wire joins the closest cards of its two nodes).
/// </summary>
public sealed class FlowGrid(ManageWindow window)
{
    #region Layout

    /// <summary>
    /// The most lines the details box gives the picked node's name.
    /// </summary>
    const int NameLines = 2;

    /// <summary>
    /// A cell's size, a card's inset in its cell, a wire's thickness, the port's width and the tray's width, pixels.
    /// </summary>
    const float CellWidth = 104, CellHeight = 52, Inset = 5, InsetX = 15, Thickness = 2, PortWidth = 14, TrayWidth = 240;


    /// <summary>
    /// The height of a card's Pick up loose items box, under its port, pixels.
    /// </summary>
    const float BoxHeight = 16;

    /// <summary>
    /// The height of the red Pick up underline along a card's bottom, pixels.
    /// </summary>
    const float UnderlineHeight = 3;

    /// <summary>
    /// The scroll views' ids, and the search box's.
    /// </summary>
    const string CanvasId = "storage-grid-canvas", TrayId = "storage-grid-tray", SearchId = "storage-grid-search";

    /// <summary>
    /// The search box's height, pixels.
    /// </summary>
    const float SearchHeight = 26;

    /// <summary>
    /// The search text (<see cref="GridSearch"/>): the tray lists only the nodes it matches and the grid greys out the cards it does not. Host
    /// thread, as is everything below.
    /// </summary>
    string _search = "";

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
    /// The drag under way, its node and its card (0 the node's own, 1 and up a copy).
    /// </summary>
    (DragKind Kind, string Site, int Card) _drag;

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
    /// Whether the grid highlights unlinked cards, and whether it highlights problems (full, nothing to send). Host thread.
    /// </summary>
    bool _showUnlinked, _showProblems;

    /// <summary>
    /// The last scan's nodes by site, for the problem checks.
    /// </summary>
    Dictionary<string, NodeView> _nodes = new(StringComparer.Ordinal);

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
        _nodes = view.Nodes.ToDictionary(n => n.Site, StringComparer.Ordinal);
        KeepPlaces(view);
        _cardAt.Clear();
        _cellAt.Clear();
        Tray(body, kit, view, top, height);
        Canvas(body, kit, view, TrayWidth + 10, top, width - TrayWidth - 10, height);
    }

    /// <summary>
    /// The nodes asked to keep the cell the grid shows them in, so each is asked once.
    /// </summary>
    readonly HashSet<string> _kept = new(StringComparer.Ordinal);

    /// <summary>
    /// Saves the cell of each card the grid placed by itself (a node added by a link or its Pick up box, never dropped on a cell): the haulers'
    /// order reads the saved cells, so it must match what the grid shows.
    /// </summary>
    void KeepPlaces(StorehouseView view)
    {
        foreach (var card in _cards.Where(c => c.Card == 0))
        {
            if (view.Network.Nodes.GetValueOrDefault(card.Site) is { Column: >= 0, Row: >= 0 } || !_kept.Add($"{view.Site}|{card.Site}")) continue;

            window.Send(new PlaceNodeCommand(view.Site, card.Site, card.Column, card.Row) { Tick = 0 });
        }
    }

    #endregion

    #region Tray and details

    /// <summary>
    /// The search box, the nodes in range outside the network that it matches, to drag onto the grid, and the picked node's details under them.
    /// </summary>
    void Tray(UiNode body, Kit kit, StorehouseView view, float top, float height)
    {
        float trayHeight = height * 0.5f;
        body.Children.Add(kit.Label(ModText.Get("Drag onto the grid to add:"), 0, top, TrayWidth, 22, kit.Keys.Head));
        body.Children.Add(kit.Label(ModText.Get("Search"), 0, top + 24, 56, SearchHeight, kit.Keys.Head));
        body.Children.Add(kit.TextBox(SearchId, _search, Kit.Args("g-search"), 60, top + 24, TrayWidth - 60, SearchHeight, field: true));
        float listTop = top + 24 + SearchHeight + 4;
        var tray = kit.Scroll(TrayId, 0, listTop, TrayWidth, top + trayHeight - listTop);
        bool anyOutside = view.Nodes.Any(n => !view.Network.IsActive(n.Site));
        var outside = TrayNodes(view, _search, ItemName);
        for (int i = 0; i < outside.Count; i++)
            tray.Children.Add(Draggable(kit, $"storage-grid-tray-{i}", outside[i].Name, Kit.Args("g-add", outside[i].Site), 0, i * 28, TrayWidth - 18, 24,
                kit.Keys.Row));

        if (outside.Count == 0)
        {
            string empty = anyOutside ? ModText.Get("Nothing in range matches.") : ModText.Get("Everything in range is in.");
            tray.Children.Add(kit.Label(empty, 0, 0, TrayWidth - 18, 22, kit.Keys.Hint));
        }

        body.Children.Add(tray);
        Details(body, kit, view, top + trayHeight + 6, height - trayHeight - 6);
    }

    /// <summary>
    /// The tray's nodes: those in range outside the network that <paramref name="search"/> matches, by name.
    /// </summary>
    internal static List<NodeView> TrayNodes(StorehouseView view, string search, Func<string, string?> itemName) =>
    [
        .. view.Nodes
            .Where(n => !view.Network.IsActive(n.Site) && GridSearch.Matches(n, search, itemName))
            .OrderBy(n => n.Name, StringComparer.OrdinalIgnoreCase),
    ];

    /// <summary>
    /// A record's shown name from the item catalogue; null while it is unknown.
    /// </summary>
    string? ItemName(string record) => window.Catalog?.Find(record)?.Name;

    /// <summary>
    /// The details panel's id: a scroll view, so a card with many links shows them all.
    /// </summary>
    public const string DetailsId = "storage-grid-details";

    /// <summary>
    /// The width of the details panel's lines, left of its scroll bar.
    /// </summary>
    const float DetailWidth = TrayWidth - 16;

    /// <summary>
    /// The picked card: what its node is and holds, its place in the grid's order, every link it sends, and the node's buttons, in a scroll view
    /// that scrolls when they do not fit.
    /// </summary>
    void Details(UiNode body, Kit kit, StorehouseView view, float top, float height)
    {
        body.Children.Add(kit.Box(0, top, TrayWidth, height, kit.Keys.Popup));
        var box = kit.Scroll(DetailsId, 0, top, TrayWidth, height);
        body.Children.Add(box);
        if (_picked is not { } site || view.Node(site) is not { } node)
        {
            box.Children.Add(kit.Label(ModText.Get("Click a card to see it here."), 6, 4, DetailWidth - 12, 22, kit.Keys.Hint));
            float under = NetworkTab.Haulers(box, kit, view, 32, DetailWidth);
            float at = Math.Max(height - 30, under + 4);
            Highlights(box, kit, at);
            box.Children.Add(kit.Extent(at + 30));
            return;
        }

        float y = 4;
        foreach (string line in Kit.Wrap(node.Name, DetailWidth - 12, NameLines))
        {
            box.Children.Add(kit.Label(line, node.Name, 6, y, DetailWidth - 12, 22, kit.Keys.Head));
            y += 20;
        }

        y += 4;
        foreach (var stock in node.Holds.OrderByDescending(s => s.Count).Take(2))
        {
            string name = window.Catalog?.Find(stock.Record)?.Name ?? stock.Record;
            box.Children.Add(kit.Label($"{name} × {stock.Count}", 6, y, DetailWidth - 12, 20, kit.Keys.Hint));
            y += 20;
        }

        int card = view.Network.CardOf(new NetworkLink(site, "", _pickedCard));
        y = Links(box, kit, view, site, card, y + 4);
        box.Children.Add(NetworkTab.PickUpBox(kit, view, node, 6, y, DetailWidth - 12, 24, ModText.Get("Pick up loose items")));
        Copies(box, kit, view, site, y + 28);
        if (node.Kind != NodeKind.Storehouse)
            box.Children.Add(kit.Button(ModText.Get("Take out of the network"), Kit.Args("n-active", site, "0"), 6, y + 56, DetailWidth - 12, 24));
        Highlights(box, kit, y + 84);
        float end = y + 112;
        if (GridProblems.Of(view.Network, _nodes, site) is var problem and not GridProblem.None)
        {
            box.Children.Add(kit.Label(GridProblems.Describe(problem), 6, end, DetailWidth - 12, 20, kit.Keys.Bad));
            end += 22;
        }

        box.Children.Add(kit.Extent(end + 4));
    }

    /// <summary>
    /// The highlight toggles: Unlinked (cards with no wire in or out) and Problems (full in red, nothing to send in amber), lit while on.
    /// </summary>
    void Highlights(UiNode box, Kit kit, float y)
    {
        float half = (DetailWidth - 16) / 2;
        box.Children.Add(kit.Button((_showUnlinked ? "☑ " : "☐ ") + ModText.Get("Unlinked"), Kit.Args("g-show", "unlinked"), 6, y, half, 24,
            style: _showUnlinked ? kit.Keys.TabOn : null));
        box.Children.Add(kit.Button((_showProblems ? "☑ " : "☐ ") + ModText.Get("Problems"), Kit.Args("g-show", "problems"), 10 + half, y, half, 24,
            style: _showProblems ? kit.Keys.TabOn : null));
    }

    /// <summary>
    /// The picked node's copy buttons: Add a copy (another card of it on the grid, by its own), and Remove copy while a copy is picked.
    /// </summary>
    void Copies(UiNode box, Kit kit, StorehouseView view, string site, float y)
    {
        int copies = view.Network.Nodes.GetValueOrDefault(site)?.Copies.Count ?? 0;
        bool copyPicked = _pickedCard > 0 && _pickedCard <= copies;
        float half = (DetailWidth - 16) / 2;
        box.Children.Add(kit.Button(ModText.Get("Add a copy"), Kit.Args("g-copy", site), 6, y, copyPicked ? half : DetailWidth - 12, 24,
            copies < HaulingNetwork.MaxCopies));
        if (copyPicked)
            box.Children.Add(kit.Button(ModText.Get("Remove copy"), Kit.Args("g-uncopy", site, Card(_pickedCard)), 10 + half, y, half, 24));
    }

    /// <summary>
    /// A card number as an argument.
    /// </summary>
    static string Card(int card) => card.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// The links the picked card sends, in its order (its step in the grid's order first), each with its move-earlier and remove buttons; the next
    /// free line's top.
    /// </summary>
    internal static float Links(UiNode box, Kit kit, StorehouseView view, string site, int card, float y)
    {
        var steps = GridLayout.Steps(view.Network);
        int step = steps.GetValueOrDefault((site, card));
        box.Children.Add(kit.Label(GridLayout.StepLine(card, step, steps.Count), 6, y, DetailWidth - 12, 20, kit.Keys.Hint));
        y += 22;
        var links = view.Network.Links.Where(l => l.From == site && view.Network.CardOf(l) == card).ToList();
        int index = 0;
        foreach (var link in links)
        {
            index++;
            string label = GridLayout.LinkRow(step, index, links.Count, view.Node(link.To)?.Name ?? ModText.Get("(gone)"));
            y = LinkRow(box, kit, link, label, index, y);
        }

        return y + 4;
    }

    /// <summary>
    /// One link of the picked card: its text over up to <see cref="LinkLines"/> lines (the whole on hover), its move-earlier and remove buttons;
    /// the next row's top.
    /// </summary>
    static float LinkRow(UiNode box, Kit kit, NetworkLink link, string label, int index, float y)
    {
        float width = DetailWidth - 76;
        var lines = Kit.Wrap(label, width, LinkLines);
        for (int k = 0; k < lines.Count; k++)
            box.Children.Add(kit.Label(lines[k], label, 6, y + k * 18, width, 20));

        box.Children.Add(kit.Button("↑", Kit.Args("n-move", link.From, link.To, "-1", Card(link.Card)), DetailWidth - 66, y + 1, 28, 20, index > 1));
        box.Children.Add(kit.Button("×", Kit.Args("n-unlink", link.From, link.To, Card(link.Card)), DetailWidth - 34, y + 1, 28, 20));
        return y + Math.Max(24, lines.Count * 18 + 6);
    }

    /// <summary>
    /// The most lines a link's text takes in the details panel: two, so long storage names ("Small Storage: Iron Ore") can be told apart.
    /// </summary>
    const int LinkLines = 2;

    #endregion

    #region Canvas

    /// <summary>
    /// The grid: its cells (the drop targets), the wires under the cards, then the cards.
    /// </summary>
    void Canvas(UiNode body, Kit kit, StorehouseView view, float left, float top, float width, float height)
    {
        var canvas = kit.Scroll(CanvasId, left, top, width, height);
        Cells(canvas, kit);
        Wires(canvas, kit, view);
        foreach (var card in _cards.OrderBy(c => c.Site, StringComparer.Ordinal).ThenBy(c => c.Card))
            if (view.Node(card.Site) is { } node) canvas.Children.Add(Card(kit, view, node, card));

        body.Children.Add(canvas);
    }

    /// <summary>
    /// The cells, each a drop target lit while a drag is over it: as many rows as the cards need plus an empty one (<see cref="GridLayout.Rows"/>),
    /// so the grid grows as cards reach its bottom; the canvas scrolls.
    /// </summary>
    void Cells(UiNode canvas, Kit kit)
    {
        int rows = GridLayout.Rows(_cards);
        for (int row = 0; row < rows; row++)
        {
            for (int column = 0; column < HaulingNetwork.GridColumns; column++)
            {
                string id = $"storage-grid-cell-{column}-{row}";
                _cellAt[id] = (column, row);
                bool lit = _drag.Kind is DragKind.Move or DragKind.Add && _over == id;
                canvas.Children.Add(new UiNode(id)
                {
                    Placement = kit.At(column * CellWidth + 1, row * CellHeight + 1, CellWidth - 2, CellHeight - 2),
                    Style = lit ? kit.Keys.CellOn : kit.Keys.Cell,
                });
            }
        }
    }

    /// <summary>
    /// A wire for each link from the card it leaves (its step in the grid's order at its start, with the link's place after a dot when the card
    /// sends down several) to the closest card of its target, the picked node's lit, with an arrow at its end.
    /// </summary>
    void Wires(UiNode canvas, Kit kit, StorehouseView view)
    {
        var bySite = _cards.GroupBy(c => c.Site, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
        var steps = GridLayout.Steps(view.Network);
        var counts = view.Network.ActiveLinks.GroupBy(l => (l.From, view.Network.CardOf(l))).ToDictionary(g => g.Key, g => g.Count());
        var order = new Dictionary<(string, int), int>();
        foreach (var link in view.Network.ActiveLinks)
        {
            int card = view.Network.CardOf(link);
            if (!bySite.TryGetValue(link.From, out var fromCards) || !bySite.TryGetValue(link.To, out var toCards)) continue;
            if (fromCards.FirstOrDefault(c => c.Card == card) is not { Site: not null } fromCard) continue;
            if (GridLayout.Ends([fromCard], toCards) is not var (_, toCard)) continue;

            var (from, to) = (fromCard.Cell, toCard.Cell);
            int index = order[(link.From, card)] = order.GetValueOrDefault((link.From, card)) + 1;
            string style = link.From == _picked || link.To == _picked ? kit.Keys.CardOn : kit.Keys.Wire;
            foreach (var s in GridLayout.Route(from, to, CellWidth, CellHeight, InsetX, Inset, Thickness))
                canvas.Children.Add(kit.Box(s.Left, s.Top, s.Width, s.Height, style));

            float endX = to.Column * CellWidth + InsetX - 9, endY = to.Row * CellHeight + CellHeight / 2 - 9;
            canvas.Children.Add(kit.Label("▸", endX, endY, 10, 18, kit.Keys.Head));
            string label = GridLayout.WireLabel(steps.GetValueOrDefault((link.From, card)), index, counts[(link.From, card)]);
            float startX = from.Column * CellWidth + CellWidth - InsetX + 1;
            float startY = from.Row * CellHeight + Inset + (index - 1) % 3 * 13;
            canvas.Children.Add(kit.Label(label, startX, startY, InsetX * 2 - 2, 14, kit.Keys.Hint));
        }
    }

    /// <summary>
    /// A node's card (its own, or a copy: Copy 1, Copy 2...): its name and kind, lit while its node is picked or while a link drag is over it, greyed
    /// out while the search does not match it, with its ▸ port on its right.
    /// </summary>
    UiNode Card(Kit kit, StorehouseView view, NodeView node, GridCard at)
    {
        string id = $"storage-grid-card-{_cardAt.Count}";
        _cardAt[id] = at;
        bool lit = node.Site == _picked || _drag.Kind == DragKind.Link && _over == id;
        bool dim = !lit && !GridSearch.Matches(node, _search, ItemName);
        float width = CellWidth - InsetX * 2, height = CellHeight - Inset * 2;
        string argument = Kit.Args("g-card", node.Site, Card(at.Card));
        string style = lit ? kit.Keys.CardOn : dim ? kit.Keys.CardDim : Highlight(kit, view, node.Site);
        var card = Draggable(kit, id, "", argument, at.Column * CellWidth + InsetX, at.Row * CellHeight + Inset, width, height, style);
        card.Children.Add(kit.Label(node.Name, 3, 1, width - PortWidth - 4, 20, dim ? kit.Keys.Dim : null));
        card.Children.Add(kit.Label(GridLayout.CardLine(at.Card, Kind(node)), 3, 20, width - PortWidth - 4, 18, dim ? kit.Keys.Dim : kit.Keys.Hint));
        if (!node.Gives.Equals(ItemSet.Nothing))
        {
            string port = $"storage-grid-port-{_cardAt.Count}";
            _cardAt[port] = at;
            string portArgument = Kit.Args("g-port", node.Site, Card(at.Card));
            card.Children.Add(Draggable(kit, port, "▸", portArgument, width - PortWidth, 0, PortWidth, height - BoxHeight - 1, kit.Keys.Button));
        }

        if (!node.Takes.Equals(ItemSet.Nothing))
            card.Children.Add(NetworkTab.PickUpBox(kit, view, node, width - PortWidth, height - BoxHeight, PortWidth, BoxHeight, ""));

        // A red line along the bottom while haulers pick up loose items for it, so the grid shows which cards gather at a glance.
        if (NetworkTab.PickUpUnderline(view.Network, node))
            card.Children.Add(kit.Box(0, height - UnderlineHeight, width, UnderlineHeight, kit.Keys.PickUpLine));

        return card;
    }

    /// <summary>
    /// A card's style while the highlights are on: red for full, amber for nothing to send (Problems), grey-violet for unlinked (Unlinked, or
    /// Problems), else the plain card.
    /// </summary>
    string Highlight(Kit kit, StorehouseView view, string site)
    {
        if (_showProblems)
        {
            switch (GridProblems.Of(view.Network, _nodes, site))
            {
                case GridProblem.Full or GridProblem.PutForbidden: return kit.Keys.CardBad;
                case GridProblem.NothingToSend: return kit.Keys.CardWarn;
                case GridProblem.Unlinked: return kit.Keys.CardLoose;
            }
        }

        return _showUnlinked && GridProblems.IsUnlinked(view.Network, site) ? kit.Keys.CardLoose : kit.Keys.Card;
    }

    /// <summary>
    /// A node's kind, short.
    /// </summary>
    static string Kind(NodeView node) => node.Kind switch
    {
        NodeKind.Storehouse => ModText.Get("storehouse"),
        NodeKind.Machine => ModText.Get("machine"),
        _ => ModText.Get("storage"),
    };

    /// <summary>
    /// A node that takes presses, drags and the release.
    /// </summary>
    static UiNode Draggable(Kit kit, string id, string text, string argument, float left, float top, float width, float height, string style) =>
        new(id, UiNodeKind.Button)
        {
            Placement = kit.At(left, top, width, height),
            Style = style,
            TextScale = kit.TextScale(style),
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
        if (parts[0] == "g-search")
        {
            _search = action.Text;
            window.ScrollTop(TrayId);
            return true;
        }

        if (parts[0] == "g-show")
        {
            if (parts[1] == "unlinked") _showUnlinked = !_showUnlinked;
            else _showProblems = !_showProblems;
            return true;
        }
        if (parts[0] == "g-uncopy") return RemoveCopy(view, parts[1], CardOf(parts));

        var kind = parts[0] switch { "g-card" => DragKind.Move, "g-port" => DragKind.Link, "g-add" => DragKind.Add, _ => DragKind.None };
        if (kind == DragKind.None) return false;

        switch (action.Kind)
        {
            case UiEventKind.Press:
                _drag = (kind, parts[1], CardOf(parts));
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
    /// Adds a copy of a node's card in the free cell nearest its own card, and picks the copy.
    /// </summary>
    bool AddCopy(StorehouseView view, string site)
    {
        var own = _cards.FirstOrDefault(c => c.Site == site && c.Card == 0);
        if (own.Site is null || GridLayout.FreeNear(_cards, own.Cell) is not { } cell)
        {
            window.Tell(ModText.Get("No free cell on the grid for a copy."));
            return true;
        }

        window.Send(new CopyNodeCommand(view.Site, site, true, cell.Column, cell.Row) { Tick = 0 });
        _pickedCard = (view.Network.Nodes.GetValueOrDefault(site)?.Copies.Count ?? 0) + 1;
        window.Tell(ModText.Format("Added a copy of {1}: drag it where its wires should meet it.", view.Node(site)?.Name ?? site));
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
        var (kind, site, card) = _drag;
        string house = view.Site;
        if (kind == DragKind.Link)
        {
            if (_cardAt.TryGetValue(over, out var target) && target.Site != site) Link(view, site, target.Site, card);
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
    /// Links card <paramref name="card"/> of a node to another node when the target takes something the source sends; else says why not.
    /// </summary>
    void Link(StorehouseView view, string from, string to, int card)
    {
        if (view.Node(from) is not { } source || view.Node(to) is not { } target || window.Catalog is not { } catalog) return;

        if (!StorehouseView.Compatible(source, target, catalog))
        {
            window.Tell(ModText.Format("{1} takes nothing {2} sends.", target.Name, source.Name));
            return;
        }

        window.Send(new LinkCommand(view.Site, from, to, true, Card: card) { Tick = 0 });
        window.Tell(card > 0
            ? ModText.Format("Linked {1} (copy {2}) → {3}.", source.Name, card, target.Name)
            : ModText.Format("Linked {1} → {2}.", source.Name, target.Name));
    }

    #endregion
}
