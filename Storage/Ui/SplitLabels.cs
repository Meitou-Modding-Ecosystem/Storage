namespace Storage.Ui;

/// <summary>
/// The flow grid's words for split links and copies (docs/storage.md "Flow grid"): an odd / even node's links are A, B, C... in order, a copy is
/// Copy 1, Copy 2..., and a copy's ports carry its number (1A, 1B). Plain letters and digits only: the game's font has no ⧉ or ⇅.
/// </summary>
public static class SplitLabels
{
    /// <summary>
    /// The fewest and most ports an odd / even card shows: A and B at once, so the second destination has somewhere to come from, and one per
    /// link up to C.
    /// </summary>
    public const int MinPorts = 2, MaxPorts = 3;

    /// <summary>
    /// The letter of link <paramref name="slot"/> (0: A).
    /// </summary>
    public static string Letter(int slot) => ((char)('A' + Math.Clamp(slot, 0, 25))).ToString();

    /// <summary>
    /// A port's or wire's label: the link's letter, after the copy's number on a copy (card 1, slot 0: 1A).
    /// </summary>
    public static string Port(int card, int slot) => card > 0 ? $"{card}{Letter(slot)}" : Letter(slot);

    /// <summary>
    /// How many ports an odd / even card with <paramref name="links"/> links shows.
    /// </summary>
    public static int Ports(int links) => Math.Clamp(links, MinPorts, MaxPorts);

    /// <summary>
    /// A card's second line: Copy N on a copy, then the node's kind, and A/B on an odd / even node's own card.
    /// </summary>
    public static string CardLine(int card, string kind, bool alternate) =>
        card > 0 ? $"Copy {card} · {kind}" : alternate ? $"{kind} · A/B" : kind;

    /// <summary>
    /// A link's place in its source's list: A, B... for an odd / even source, else 1, 2... (<paramref name="index"/> 0 is the first).
    /// </summary>
    public static string Order(int index, bool alternate) =>
        alternate ? Letter(index) : (index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
}
