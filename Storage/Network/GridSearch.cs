namespace Storage.Network;

/// <summary>
/// The flow grid's search (docs/storage.md "Flow grid"): plain text, any part, ignoring case, over a node's name, the items it holds and the items
/// it names as sending or taking (a machine's inputs and output, a storage's listed items). A node that sends or takes any item (a general storage)
/// matches only by its name or what it holds, else every search would match it.
/// </summary>
public static class GridSearch
{
    /// <summary>
    /// Whether <paramref name="node"/> matches <paramref name="text"/>; every node matches an empty search. <paramref name="itemName"/> gives a
    /// record's shown name (null: unknown, then its id is searched).
    /// </summary>
    public static bool Matches(NodeView node, string text, Func<string, string?> itemName)
    {
        string wanted = text.Trim();
        if (wanted.Length == 0) return true;
        if (Has(node.Name, wanted)) return true;

        return Records(node).Any(record => Has(itemName(record) ?? record, wanted));
    }

    /// <summary>
    /// The records a node holds now and names in what it sends or takes.
    /// </summary>
    static IEnumerable<string> Records(NodeView node) =>
        node.Holds.Select(s => s.Record)
            .Concat(node.Gives.Records ?? Enumerable.Empty<string>())
            .Concat(node.Takes.Records ?? Enumerable.Empty<string>());

    /// <summary>
    /// Whether <paramref name="name"/> holds <paramref name="wanted"/>, ignoring case.
    /// </summary>
    static bool Has(string name, string wanted) => name.Contains(wanted, StringComparison.OrdinalIgnoreCase);
}
