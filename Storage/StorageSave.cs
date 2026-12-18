using System.Text;
using Meitou.Simulation.Items;
using Meitou.Data.Fcs;
using Storage.Filters;
using Storage.Hauling;
using Storage.Network;

namespace Storage;

/// <summary>
/// The mod's save (docs/storage.md "Save"): per storehouse, its filter levels, its network's node settings and links, in the mod's sidecar file.
/// Version 5: a count of storehouses, then each storehouse's site id, its filter entries (scope, key, level), its network's cursor and order (a
/// byte; version 4 has none: whole grid), its nodes
/// (site, active, column, row, a count of grid copies and each one's column and row, then pick up), its links (from, to, card) and, from version 7,
/// each card's turn (a count, then card key and the target it last delivered to). Versions 1 to
/// 3 have no cursor or link card (the own card's) and a split byte and a turn after active, both dropped; version 2 has no pick up (the
/// storehouse's on, the rest off), version 1 neither that nor copies. Version 6 ends with what the haulers carry for their job: a count, then
/// each one's lasting id, record and record type.
/// </summary>
public static class StorageSave
{
    /// <summary>
    /// The format version written.
    /// </summary>
    public const int Version = 7;

    /// <summary>
    /// Writes the storehouses' settings.
    /// </summary>
    public static void Write(Stream stream, IEnumerable<(string Site, StorehouseState State)> storehouses) => Write(stream, storehouses, []);

    /// <summary>
    /// Writes the storehouses' settings and what the haulers carry for their job.
    /// </summary>
    public static void Write(Stream stream, IEnumerable<(string Site, StorehouseState State)> storehouses, IReadOnlyList<CarriedRecord> carried)
    {
        using var w = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        var list = storehouses.ToList();
        w.Write(Version);
        w.Write(list.Count);
        foreach (var (site, state) in list)
        {
            w.Write(site);
            WriteFilter(w, state.Filter);
            WriteNetwork(w, state.Network);
        }

        w.Write(carried.Count);
        foreach (var entry in carried)
        {
            w.Write(entry.Lasting);
            w.Write(entry.Record);
            w.Write((int)entry.Type);
        }
    }

    /// <summary>
    /// Reads the storehouses' settings; none for a newer version than this one reads.
    /// </summary>
    public static List<StorehouseState> Read(Stream stream) => Read(stream, out _);

    /// <summary>
    /// Reads the storehouses' settings and what the haulers carry for their job (none before version 6); none for a newer version.
    /// </summary>
    public static List<StorehouseState> Read(Stream stream, out List<CarriedRecord> carried)
    {
        carried = [];
        using var r = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
        var states = new List<StorehouseState>();
        int version = r.ReadInt32();
        if (version > Version) return states;

        int count = r.ReadInt32();
        for (int k = 0; k < count; k++)
        {
            var state = new StorehouseState(r.ReadString());
            ReadFilter(r, state.Filter);
            ReadNetwork(r, state.Network, version);
            states.Add(state);
        }

        if (version >= 6) carried = ReadCarried(r);
        return states;
    }

    /// <summary>
    /// Reads what the haulers carry for their job.
    /// </summary>
    static List<CarriedRecord> ReadCarried(BinaryReader r)
    {
        var carried = new List<CarriedRecord>();
        int count = r.ReadInt32();
        for (int k = 0; k < count; k++) carried.Add(new CarriedRecord(r.ReadUInt64(), r.ReadString(), (FcsRecordType)r.ReadInt32()));

        return carried;
    }

    /// <summary>
    /// The filter's levels.
    /// </summary>
    internal static void WriteFilter(BinaryWriter w, StorehouseFilter filter)
    {
        var entries = filter.Entries().ToList();
        w.Write(entries.Count);
        foreach (var (scope, key, level) in entries)
        {
            w.Write((byte)scope);
            w.Write(key);
            w.Write((sbyte)level);
        }
    }

    /// <summary>
    /// Reads a filter's levels.
    /// </summary>
    internal static void ReadFilter(BinaryReader r, StorehouseFilter filter)
    {
        int count = r.ReadInt32();
        for (int k = 0; k < count; k++)
        {
            var scope = (FilterScope)r.ReadByte();
            string key = r.ReadString();
            filter.Load(scope, key, (StoragePriority)r.ReadSByte());
        }
    }

    /// <summary>
    /// The network's nodes and links.
    /// </summary>
    internal static void WriteNetwork(BinaryWriter w, HaulingNetwork network)
    {
        w.Write(network.Cursor);
        w.Write((byte)network.Order);
        w.Write(network.Nodes.Count);
        foreach (var (site, node) in network.Nodes)
        {
            w.Write(site);
            w.Write(node.Active);
            w.Write(node.Column);
            w.Write(node.Row);
            w.Write(node.Copies.Count);
            foreach (var (column, row) in node.Copies)
            {
                w.Write(column);
                w.Write(row);
            }

            w.Write(node.PickUp);
        }

        w.Write(network.Links.Count);
        foreach (var link in network.Links)
        {
            w.Write(link.From);
            w.Write(link.To);
            w.Write(link.Card);
        }

        w.Write(network.Turns.Count);
        foreach (var (key, target) in network.Turns)
        {
            w.Write(key);
            w.Write(target);
        }
    }

    /// <summary>
    /// Reads a network's nodes and links, as <paramref name="version"/> wrote them.
    /// </summary>
    internal static void ReadNetwork(BinaryReader r, HaulingNetwork network, int version)
    {
        if (version >= 4) network.Cursor = r.ReadInt32();
        if (version >= 5) network.Order = (FlowOrder)r.ReadByte();
        int nodes = r.ReadInt32();
        for (int k = 0; k < nodes; k++)
        {
            string site = r.ReadString();
            var node = new NodeSettings { Active = r.ReadBoolean() };
            if (version < 4)
            {
                r.ReadByte();   // the split of versions 1 to 3, gone: copies split a node's links now
                r.ReadInt64();  // its turn
            }

            node.Column = r.ReadInt32();
            node.Row = r.ReadInt32();
            if (version >= 2) ReadCopies(r, node);
            node.PickUp = version >= 3 ? r.ReadBoolean() : site == network.Storehouse;
            network.Load(site, node);
        }

        int links = r.ReadInt32();
        for (int k = 0; k < links; k++)
        {
            string from = r.ReadString(), to = r.ReadString();
            network.Load(new NetworkLink(from, to, version >= 4 ? r.ReadInt32() : 0));
        }

        if (version < 7) return;

        int turns = r.ReadInt32();
        for (int k = 0; k < turns; k++)
        {
            string key = r.ReadString();
            network.LoadTurn(key, r.ReadString());
        }
    }

    /// <summary>
    /// Reads a node's grid copies.
    /// </summary>
    static void ReadCopies(BinaryReader r, NodeSettings node)
    {
        int copies = r.ReadInt32();
        for (int k = 0; k < copies; k++)
        {
            var cell = (r.ReadInt32(), r.ReadInt32());
            if (node.Copies.Count < HaulingNetwork.MaxCopies) node.Copies.Add(cell);
        }
    }
}
