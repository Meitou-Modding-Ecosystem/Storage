using GutenStructure.Localisation;
using Storage.Network;

namespace Storage.Ui;

/// <summary>
/// A straight piece of a wire on the flow grid, pixels from the grid's top left.
/// </summary>
public readonly record struct WireSegment(float Left, float Top, float Width, float Height);

/// <summary>
/// A card on the flow grid: node <see cref="Site"/>'s own (<see cref="Card"/> 0) or one of its copies (1 and up), in its cell.
/// </summary>
public readonly record struct GridCard(string Site, int Card, int Column, int Row)
{
    /// <summary>
    /// The card's cell.
    /// </summary>
    public (int Column, int Row) Cell => (Column, Row);
}

/// <summary>
/// The flow grid's layout (docs/storage.md "Flow grid"): where each node of the network stands and how a link's wire runs between two cards.
/// </summary>
public static class GridLayout
{
    /// <summary>
    /// The cells of <paramref name="sites"/> (the network's nodes in order): each placed node in its own cell (the first of two in one cell keeps
    /// it), then every other node in the free cells by rows.
    /// </summary>
    public static Dictionary<string, (int Column, int Row)> Cells(HaulingNetwork network, IReadOnlyList<string> sites)
    {
        var cells = new Dictionary<string, (int, int)>(StringComparer.Ordinal);
        var taken = new HashSet<(int, int)>();
        var unplaced = new List<string>();
        foreach (string site in sites)
        {
            var node = network.Nodes.GetValueOrDefault(site);
            if (node is { Column: >= 0, Row: >= 0 } && taken.Add((node.Column, node.Row))) cells[site] = (node.Column, node.Row);
            else unplaced.Add(site);
        }

        var free = FreeCells(taken).GetEnumerator();
        foreach (string site in unplaced)
            if (free.MoveNext()) cells[site] = free.Current;

        return cells;
    }

    /// <summary>
    /// The cards of <paramref name="sites"/>: each node's own card in its cell (<see cref="Cells"/>), then its copies in theirs, a copy on a cell
    /// another card holds left out.
    /// </summary>
    public static List<GridCard> Cards(HaulingNetwork network, IReadOnlyList<string> sites)
    {
        var own = Cells(network, sites);
        var cards = own.Select(c => new GridCard(c.Key, 0, c.Value.Column, c.Value.Row)).ToList();
        var taken = new HashSet<(int, int)>(own.Values);
        foreach (string site in sites)
        {
            var copies = network.Nodes.GetValueOrDefault(site)?.Copies ?? [];
            for (int k = 0; k < copies.Count; k++)
                if (taken.Add(copies[k])) cards.Add(new GridCard(site, k + 1, copies[k].Column, copies[k].Row));
        }

        return cards;
    }

    /// <summary>
    /// The two cards a link's wire joins: of the source's cards and the target's, the pair closest on the grid (steps along rows and columns),
    /// the earlier cards on a tie; null when either end has none.
    /// </summary>
    public static (GridCard From, GridCard To)? Ends(IReadOnlyList<GridCard> from, IReadOnlyList<GridCard> to)
    {
        (GridCard, GridCard)? best = null;
        int bestSteps = int.MaxValue;
        foreach (var a in from)
        {
            foreach (var b in to)
            {
                int steps = Math.Abs(a.Column - b.Column) + Math.Abs(a.Row - b.Row);
                if (steps >= bestSteps) continue;

                best = (a, b);
                bestSteps = steps;
            }
        }

        return best;
    }

    /// <summary>
    /// The free cell nearest <paramref name="near"/> (steps along rows and columns, then by rows); null on a full grid.
    /// </summary>
    public static (int Column, int Row)? FreeNear(IEnumerable<GridCard> cards, (int Column, int Row) near)
    {
        var taken = new HashSet<(int, int)>(cards.Select(c => c.Cell));
        return FreeCells(taken)
            .Select(c => ((int Column, int Row)?)c)
            .OrderBy(c => Math.Abs(c!.Value.Column - near.Column) + Math.Abs(c.Value.Row - near.Row))
            .FirstOrDefault();
    }

    /// <summary>
    /// The rows the grid shows for <paramref name="cards"/>: at least <see cref="HaulingNetwork.GridRows"/>, and always one empty row under the
    /// lowest card, so a card dropped on the bottom row grows the grid by a row; at most <see cref="HaulingNetwork.MaxRows"/>.
    /// </summary>
    public static int Rows(IEnumerable<GridCard> cards) =>
        Math.Clamp(cards.Select(c => c.Row + 2).DefaultIfEmpty(0).Max(), HaulingNetwork.GridRows, HaulingNetwork.MaxRows);

    /// <summary>
    /// The cells not taken, by rows, down to <see cref="HaulingNetwork.MaxRows"/>.
    /// </summary>
    static IEnumerable<(int, int)> FreeCells(HashSet<(int, int)> taken)
    {
        for (int row = 0; row < HaulingNetwork.MaxRows; row++)
            for (int column = 0; column < HaulingNetwork.GridColumns; column++)
                if (!taken.Contains((column, row))) yield return (column, row);
    }

    /// <summary>
    /// The wire from the card in <paramref name="from"/> to the card in <paramref name="to"/>, on cells <paramref name="cellWidth"/> by
    /// <paramref name="cellHeight"/> whose cards sit <paramref name="inset"/> inside them: out of the source's right side and into the target's
    /// left side, along the gaps between the cards when the target is not further right; <paramref name="thickness"/> pixels wide.
    /// </summary>
    public static List<WireSegment> Route((int Column, int Row) from, (int Column, int Row) to, float cellWidth, float cellHeight, float inset,
        float thickness) => Route(from, to, cellWidth, cellHeight, inset, inset, thickness);

    /// <summary>
    /// A wire's segments with cards set in <paramref name="insetX"/> from their cell's sides and <paramref name="insetY"/> from its top and bottom.
    /// </summary>
    public static List<WireSegment> Route((int Column, int Row) from, (int Column, int Row) to, float cellWidth, float cellHeight, float insetX,
        float insetY, float thickness)
    {
        float x1 = from.Column * cellWidth + cellWidth - insetX, y1 = from.Row * cellHeight + cellHeight / 2;
        float x2 = to.Column * cellWidth + insetX, y2 = to.Row * cellHeight + cellHeight / 2;
        if (to.Column > from.Column)
        {
            float middle = (x2 + x1) / 2;
            return Path(thickness, (x1, y1), (middle, y1), (middle, y2), (x2, y2));
        }

        // Back or in the same column: out right into the gap, along the row gap above the target (below the source when it is in the same row),
        // then left of the target and in.
        float outX = x1 + insetX / 2, inX = x2 - insetX / 2;
        float gapY = to.Row != from.Row ? to.Row * cellHeight + insetY / 2 : from.Row * cellHeight + cellHeight - insetY / 2;
        return Path(thickness, (x1, y1), (outX, y1), (outX, gapY), (inX, gapY), (inX, y2), (x2, y2));
    }

    /// <summary>
    /// The segments joining <paramref name="points"/> in order, each axis-aligned.
    /// </summary>
    static List<WireSegment> Path(float thickness, params (float X, float Y)[] points)
    {
        var segments = new List<WireSegment>();
        for (int i = 1; i < points.Length; i++)
        {
            var (a, b) = (points[i - 1], points[i]);
            float left = Math.Min(a.X, b.X) - thickness / 2, top = Math.Min(a.Y, b.Y) - thickness / 2;
            segments.Add(new WireSegment(left, top, Math.Abs(a.X - b.X) + thickness, Math.Abs(a.Y - b.Y) + thickness));
        }

        return segments;
    }

    /// <summary>
    /// Each sending card's step in the grid's order (1 for the first card the haulers work, reading top to bottom, left to right), by node and card.
    /// </summary>
    public static Dictionary<(string Site, int Card), int> Steps(HaulingNetwork network)
    {
        var steps = new Dictionary<(string, int), int>();
        foreach (var (site, card, _) in network.SendingOrder()) steps[(site, card)] = steps.Count + 1;
        return steps;
    }

    /// <summary>
    /// One card's step in the grid's order; 0 when it sends nothing.
    /// </summary>
    public static int Step(HaulingNetwork network, string site, int card) => Steps(network).GetValueOrDefault((site, card));

    /// <summary>
    /// A wire's label at its start: its card's step, and its place among the card's links after a dot when the card sends down several (2.1, 2.2).
    /// </summary>
    public static string WireLabel(int step, int index, int links)
    {
        string own = step.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return links > 1 ? $"{own}.{index.ToString(System.Globalization.CultureInfo.InvariantCulture)}" : own;
    }

    /// <summary>
    /// The picked card's place in the grid's order, short enough for the details box: "Step 17 of 23", "Copy 2 · step 17 of 23", "Sends nothing yet".
    /// </summary>
    public static string StepLine(int card, int step, int steps)
    {
        if (step <= 0) return card > 0 ? ModText.Format("Copy {1} · sends nothing yet", card) : ModText.Get("Sends nothing yet");

        return card > 0 ? ModText.Format("Copy {1} · step {2} of {3}", card, step, steps) : ModText.Format("Step {1} of {2}", step, steps);
    }

    /// <summary>
    /// A link's row in the details box: its wire label (the number on the grid) and its target, "17.1 → Soap Shelf"; no number while the card has
    /// no step.
    /// </summary>
    public static string LinkRow(int step, int index, int links, string target) =>
        step > 0 ? $"{WireLabel(step, index, links)} → {target}" : $"→ {target}";

    /// <summary>
    /// A card's second line: Copy N on a copy, then the node's kind. Plain text only: the game's font has no ⧉.
    /// </summary>
    public static string CardLine(int card, string kind) => card > 0 ? ModText.Format("Copy {1} · {2}", card, kind) : kind;
}
