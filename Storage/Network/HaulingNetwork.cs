using Meitou.Simulation;

namespace Storage.Network;

/// <summary>
/// How a storehouse's haulers go through the flow grid's cards (all of them share one order).
/// </summary>
public enum FlowOrder : byte
{
    /// <summary>
    /// Each trip starts looking at the card after the last one served, in reading order, round to the top again: the haulers work the whole grid
    /// before any card comes up again.
    /// </summary>
    WholeGrid,

    /// <summary>
    /// Each trip starts looking at the top left card again: the first card in reading order with work always goes first.
    /// </summary>
    TopLeftFirst,
}

/// <summary>
/// One link of a hauling network: units go from <see cref="From"/> to <see cref="To"/> (site ids), only units both ends can hold
/// (<see cref="ItemSet"/>). <see cref="Card"/> is the card of <see cref="From"/> on the grid the link leaves from (0 its own, 1 and up a copy): the
/// grid is worked card by card in reading order, so a node with links from several cards sends to each in turn.
/// </summary>
public sealed record NetworkLink(string From, string To, int Card = 0);

/// <summary>
/// A node's settings: whether it is in the network, whether haulers bring it loose items, and its cells on the network grid (the Hauling network tab's layout): its own card's and its copies' (more cards of the same node, so wires from far
/// apart can reach it nearby).
/// </summary>
public sealed class NodeSettings
{
    /// <summary>
    /// Whether the node is in the network: only active nodes' links are worked.
    /// </summary>
    public bool Active { get; set; }

    /// <summary>
    /// The node's column on the grid; -1 until placed (the tab places it).
    /// </summary>
    public int Column { get; set; } = -1;

    /// <summary>
    /// The node's row on the grid; -1 until placed.
    /// </summary>
    public int Row { get; set; } = -1;

    /// <summary>
    /// The cells of the node's copies on the grid, card 1 first (card 0 is the node's own, at <see cref="Column"/> and <see cref="Row"/>).
    /// </summary>
    public List<(int Column, int Row)> Copies { get; } = [];

    /// <summary>
    /// Whether the storehouse's haulers pick up loose items lying in range that the node takes and bring them to it (the storehouse's own is on at
    /// first, every other node's off).
    /// </summary>
    public bool PickUp { get; set; }

    /// <summary>
    /// A copy.
    /// </summary>
    public NodeSettings Copy()
    {
        var copy = new NodeSettings { Active = Active, Column = Column, Row = Row, PickUp = PickUp };
        copy.Copies.AddRange(Copies);
        return copy;
    }
}

/// <summary>
/// One storehouse's hauling network (docs/storage.md "Hauling network"): the storages and machines in its range the player activated, and the
/// links between them. The storehouse itself is always active. The grid is worked top to bottom, left to right, card by card, and round again
/// (<see cref="SendingOrder"/>, <see cref="Cursor"/>); a card's own links run in the player's order. A node may send from several cards (copies)
/// and receive from several. Changed only in the system's serial steps; the interface reads a copy.
/// </summary>
public sealed class HaulingNetwork(string storehouse)
{
    /// <summary>
    /// The grid's columns, and the rows it shows at least: it grows a row at a time as cards reach its bottom row (always one empty row under the
    /// lowest card, <see cref="Ui.GridLayout.Rows"/>), up to <see cref="MaxRows"/>.
    /// </summary>
    public const int GridColumns = 10, GridRows = 12;

    /// <summary>
    /// The most rows the grid grows to.
    /// </summary>
    public const int MaxRows = 100;

    /// <summary>
    /// The most links one network holds.
    /// </summary>
    public const int MaxLinks = 200;

    /// <summary>
    /// The most copies of one node on the grid.
    /// </summary>
    public const int MaxCopies = 8;

    /// <summary>
    /// The settings of each node the player touched, by site id.
    /// </summary>
    readonly SortedDictionary<string, NodeSettings> _nodes = new(StringComparer.Ordinal);

    /// <summary>
    /// The links, in the player's order.
    /// </summary>
    readonly List<NetworkLink> _links = [];

    /// <summary>
    /// The storehouse's site id.
    /// </summary>
    public string Storehouse { get; } = storehouse;

    /// <summary>
    /// The grid position (<see cref="Position"/>) of the card the haulers last served; the next trip looks from the card after it, round to the
    /// top again. -1 before the first.
    /// </summary>
    public int Cursor { get; set; } = -1;

    /// <summary>
    /// The target each card last delivered to, by card key (<see cref="TurnKey"/>): a card's next trip starts at the target after it.
    /// </summary>
    readonly SortedDictionary<string, string> _turns = new(StringComparer.Ordinal);

    /// <summary>
    /// The target each card last delivered to, by card key.
    /// </summary>
    public IReadOnlyDictionary<string, string> Turns => _turns;

    /// <summary>
    /// The key of a node's card in <see cref="Turns"/>.
    /// </summary>
    public static string TurnKey(string from, int card) => from + "\n" + card;

    /// <summary>
    /// The target the card last delivered to; null before its first delivery.
    /// </summary>
    public string? LastTarget(string from, int card) => _turns.GetValueOrDefault(TurnKey(from, card));

    /// <summary>
    /// A hauler picked up units for <paramref name="target"/> down the card: its next trip starts at the target after it.
    /// </summary>
    public void Delivered(string from, int card, string target) => _turns[TurnKey(from, card)] = target;

    /// <summary>
    /// Sets a read turn as it is.
    /// </summary>
    internal void LoadTurn(string key, string target) => _turns[key] = target;

    /// <summary>
    /// Where each trip's search starts: after the last card served (the haulers go through the whole grid in turn) or at the top left every time.
    /// </summary>
    public FlowOrder Order { get; set; }

    /// <summary>
    /// The links, in order.
    /// </summary>
    public IReadOnlyList<NetworkLink> Links => _links;

    /// <summary>
    /// The settings of the nodes the player touched, by site id.
    /// </summary>
    public IReadOnlyDictionary<string, NodeSettings> Nodes => _nodes;

    /// <summary>
    /// A node's settings, made the first time.
    /// </summary>
    public NodeSettings Node(string site)
    {
        if (_nodes.TryGetValue(site, out var settings)) return settings;

        settings = new NodeSettings { Active = site == Storehouse, PickUp = site == Storehouse };
        _nodes[site] = settings;
        return settings;
    }

    /// <summary>
    /// Whether a node is in the network.
    /// </summary>
    public bool IsActive(string site) => site == Storehouse || _nodes.TryGetValue(site, out var n) && n.Active;

    /// <summary>
    /// Whether haulers pick up loose items for a node: its box ticked and the node in the network.
    /// </summary>
    public bool PicksUp(string site) => IsActive(site) && (_nodes.TryGetValue(site, out var n) ? n.PickUp : site == Storehouse);

    /// <summary>
    /// The nodes haulers pick up loose items for, in site order.
    /// </summary>
    public IEnumerable<string> PickUpNodes => _nodes.Keys.Append(Storehouse).Distinct().Where(PicksUp).Order(StringComparer.Ordinal);

    /// <summary>
    /// Ticks or clears a node's Pick up loose items box.
    /// </summary>
    public void SetPickUp(string site, bool pickUp) => Node(site).PickUp = pickUp;

    /// <summary>
    /// Puts a node in or out of the network; the storehouse stays in. Taking a node out keeps its links (they wait until it is back).
    /// </summary>
    public void SetActive(string site, bool active)
    {
        if (site == Storehouse) return;

        Node(site).Active = active;
    }

    /// <summary>
    /// Adds a link from card <paramref name="card"/> of <paramref name="from"/> at the end; false (nothing added) for a link to itself, one already
    /// there, or a full network.
    /// </summary>
    public bool Link(string from, string to, int card = 0)
    {
        var link = new NetworkLink(from, to, Math.Max(0, card));
        if (from == to || _links.Count >= MaxLinks || _links.Contains(link)) return false;

        _links.Add(link);
        return true;
    }

    /// <summary>
    /// Removes a link; false when it was not there.
    /// </summary>
    public bool Unlink(string from, string to, int card = 0) => _links.Remove(new NetworkLink(from, to, card));

    /// <summary>
    /// Moves a link one place earlier (<paramref name="step"/> -1) or later (+1) among its card's links.
    /// </summary>
    public void Move(string from, string to, int step, int card = 0)
    {
        int at = _links.IndexOf(new NetworkLink(from, to, card));
        if (at < 0) return;

        int other = step < 0
            ? (at == 0 ? -1 : _links.FindLastIndex(at - 1, l => l.From == from && l.Card == card))
            : _links.FindIndex(at + 1, l => l.From == from && l.Card == card);
        if (other < 0 || other == at) return;

        (_links[at], _links[other]) = (_links[other], _links[at]);
    }

    /// <summary>
    /// The card a link leaves from: its own card, or the node's own when that copy is gone.
    /// </summary>
    public int CardOf(NetworkLink link) =>
        link.Card > 0 && _nodes.TryGetValue(link.From, out var node) && link.Card <= node.Copies.Count ? link.Card : 0;

    /// <summary>
    /// A card's place in reading order (top to bottom, left to right): row × columns + column; a card not placed yet comes after every placed one.
    /// </summary>
    public int Position(string site, int card)
    {
        if (!_nodes.TryGetValue(site, out var node)) return GridColumns * MaxRows;

        var (column, row) = card > 0 && card <= node.Copies.Count ? node.Copies[card - 1] : (node.Column, node.Row);
        return column < 0 || row < 0 ? GridColumns * MaxRows : row * GridColumns + column;
    }

    /// <summary>
    /// The haulers' steps in reading order (ties: by site, then card): each card active links leave from, and the own card of each node on the grid
    /// that picks up loose items, linked or not (gathering is a step of its own).
    /// </summary>
    public List<(string Site, int Card, int Position)> SendingOrder() =>
    [
        .. ActiveLinks.Select(l => (l.From, Card: CardOf(l)))
            .Concat(PickUpCards())
            .Distinct()
            .Select(c => (c.From, c.Card, Position(c.From, c.Card)))
            .OrderBy(c => c.Item3).ThenBy(c => c.From, StringComparer.Ordinal).ThenBy(c => c.Card),
    ];

    /// <summary>
    /// The own card of each node placed on the grid that picks up loose items.
    /// </summary>
    IEnumerable<(string From, int Card)> PickUpCards() => PickUpNodes.Where(s => Position(s, 0) < GridColumns * MaxRows).Select(s => (s, 0));

    /// <summary>
    /// The active links one card sends down, in the player's order.
    /// </summary>
    public IEnumerable<NetworkLink> OutOf(string from, int card) => Out(from).Where(l => CardOf(l) == card);

    /// <summary>
    /// The active links a node sends down, in order: both ends active.
    /// </summary>
    public IEnumerable<NetworkLink> Out(string from) => _links.Where(l => l.From == from && IsActive(l.From) && IsActive(l.To));

    /// <summary>
    /// Every active link, in order.
    /// </summary>
    public IEnumerable<NetworkLink> ActiveLinks => _links.Where(l => IsActive(l.From) && IsActive(l.To));

    /// <summary>
    /// Places a node's card on the grid (clamped to it): <paramref name="card"/> 0 is the node's own, 1 and up its copies (a copy it does not have:
    /// no change).
    /// </summary>
    public void Place(string site, int column, int row, int card = 0)
    {
        var node = Node(site);
        var cell = Clamp(column, row);
        if (card == 0)
        {
            (node.Column, node.Row) = cell;
            return;
        }

        if (card > 0 && card <= node.Copies.Count) node.Copies[card - 1] = cell;
    }

    /// <summary>
    /// Adds a copy of a node's card on the grid (clamped to it); false (nothing added) when it has <see cref="MaxCopies"/>.
    /// </summary>
    public bool AddCopy(string site, int column, int row)
    {
        var node = Node(site);
        if (node.Copies.Count >= MaxCopies) return false;

        node.Copies.Add(Clamp(column, row));
        return true;
    }

    /// <summary>
    /// Removes copy <paramref name="card"/> (1 and up) of a node's card; the later copies move down one.
    /// </summary>
    public void RemoveCopy(string site, int card)
    {
        if (!_nodes.TryGetValue(site, out var node) || card <= 0 || card > node.Copies.Count) return;

        // The copy's links and turn go with it; the later copies' links and turns follow their cards down one.
        node.Copies.RemoveAt(card - 1);
        _links.RemoveAll(l => l.From == site && l.Card == card);
        for (int i = 0; i < _links.Count; i++)
            if (_links[i].From == site && _links[i].Card > card) _links[i] = _links[i] with { Card = _links[i].Card - 1 };

        _turns.Remove(TurnKey(site, card));
        for (int later = card + 1; later <= node.Copies.Count + 1; later++)
        {
            if (!_turns.Remove(TurnKey(site, later), out var target)) continue;

            _turns[TurnKey(site, later - 1)] = target;
        }
    }

    /// <summary>
    /// A cell kept on the grid.
    /// </summary>
    static (int Column, int Row) Clamp(int column, int row) => (Math.Clamp(column, 0, GridColumns - 1), Math.Clamp(row, 0, MaxRows - 1));

    /// <summary>
    /// Forgets nodes gone from the world (dismantled, destroyed): their settings, their links and the turns of their cards or to them.
    /// </summary>
    public void Forget(IReadOnlySet<string> present)
    {
        foreach (string site in _nodes.Keys.Where(s => s != Storehouse && !present.Contains(s)).ToList()) _nodes.Remove(site);
        _links.RemoveAll(l => !present.Contains(l.From) || !present.Contains(l.To));
        foreach (var (key, target) in _turns.ToList())
            if (!present.Contains(TurnSource(key)) || !present.Contains(target)) _turns.Remove(key);
    }

    /// <summary>
    /// The node of a card key (<see cref="TurnKey"/>).
    /// </summary>
    static string TurnSource(string key) => key[..Math.Max(0, key.LastIndexOf('\n'))];

    /// <summary>
    /// Adds a read link as it is (a loaded save's).
    /// </summary>
    internal void Load(NetworkLink link) => _links.Add(link);

    /// <summary>
    /// Sets a read node as it is.
    /// </summary>
    internal void Load(string site, NodeSettings settings) => _nodes[site] = settings;

    /// <summary>
    /// A copy, for the interface.
    /// </summary>
    public HaulingNetwork Copy()
    {
        var copy = new HaulingNetwork(Storehouse) { Cursor = Cursor, Order = Order };
        foreach (var (site, node) in _nodes) copy.Load(site, node.Copy());
        foreach (var link in _links) copy.Load(link);
        foreach (var (key, target) in _turns) copy.LoadTurn(key, target);
        return copy;
    }

    /// <summary>
    /// Adds the network to the state hash.
    /// </summary>
    public void Hash(ref StateHasher hasher)
    {
        hasher.Add(Rng.StableHash(Storehouse));
        hasher.Add(Cursor);
        hasher.Add((int)Order);
        foreach (var (key, target) in _turns)
        {
            hasher.Add(Rng.StableHash(key));
            hasher.Add(Rng.StableHash(target));
        }

        foreach (var (site, node) in _nodes)
        {
            hasher.Add(Rng.StableHash(site));
            hasher.Add(node.Active);
            hasher.Add(node.Column);
            hasher.Add(node.Row);
            hasher.Add(node.PickUp);
            hasher.Add(node.Copies.Count);
            foreach (var (column, row) in node.Copies)
            {
                hasher.Add(column);
                hasher.Add(row);
            }
        }

        foreach (var link in _links)
        {
            hasher.Add(Rng.StableHash(link.From));
            hasher.Add(Rng.StableHash(link.To));
            hasher.Add(link.Card);
        }
    }
}
