using System.Collections.Frozen;
using System.Text;
using Meitou.Data.Fcs;
using Meitou.Simulation.Items;
using Meitou.Simulation.Network;
using Storage.Filters;
using Storage.Holds;
using Storage.Network;

namespace Storage.Multiplayer;

/// <summary>
/// Writes the windows' view for a joined player's machine and reads it back there (docs/storage.md "Multiplayer"). A node's room is written as
/// a table of the items its network's nodes hold, as the server counted it when it first wrote that view. The bytes of the last view are kept,
/// so a view the server publishes again unchanged costs nothing to write.
/// </summary>
public sealed class SnapshotCodec(ItemCatalog catalog) : ISnapshotExtraCodec<StorageSnapshot>
{
    /// <summary>
    /// The format version written; a reader refuses a newer one.
    /// </summary>
    public const int Version = 1;

    /// <summary>
    /// The view last written and its bytes.
    /// </summary>
    volatile Written? _last;

    /// <summary>
    /// A view and its bytes.
    /// </summary>
    sealed record Written(StorageSnapshot View, byte[] Bytes);

    public void Write(BinaryWriter writer, StorageSnapshot extra)
    {
        if (_last is not { } last || !ReferenceEquals(last.View, extra)) _last = last = new Written(extra, Bytes(extra));

        writer.Write(last.Bytes);
    }

    public StorageSnapshot Read(BinaryReader reader)
    {
        int version = reader.ReadInt32();
        if (version > Version) throw new InvalidDataException($"Storage view version {version} is newer than {Version}.");

        bool? ready = reader.ReadByte() switch { 0 => null, 1 => false, _ => true };
        bool played = reader.ReadBoolean();
        var views = reader.ReadList(ReadStorehouse).ToDictionary(v => v.Site, StringComparer.Ordinal);
        var holds = ReadHolds(reader);
        return new StorageSnapshot(views, holds, ready, played, catalog);
    }

    /// <summary>
    /// The bytes of a view.
    /// </summary>
    static byte[] Bytes(StorageSnapshot view)
    {
        using var stream = new MemoryStream();
        using (var w = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true))
        {
            w.Write(Version);
            w.Write((byte)(view.ReadyFrom is null ? 0 : view.ReadyFrom.Value ? 2 : 1));
            w.Write(view.PlayedBefore);
            w.WriteList(view.Views.Values.ToList(), WriteStorehouse);
            WriteHolds(w, view.Holds);
        }

        return stream.ToArray();
    }

    #region Storehouses

    /// <summary>
    /// Writes one storehouse's view.
    /// </summary>
    static void WriteStorehouse(BinaryWriter w, StorehouseView view)
    {
        w.Write(view.Site);
        w.Write(view.Name);
        StorageSave.WriteFilter(w, view.Filter);
        StorageSave.WriteNetwork(w, view.Network);
        var items = view.Nodes.SelectMany(n => n.Holds).Select(s => (s.Record, s.Type)).Distinct().ToList();
        w.WriteList(view.Nodes, (w, node) => WriteNode(w, node, items));
        w.WriteList(view.Inventory, WriteLine);
        w.WriteList(view.Haulers, static (w, h) =>
        {
            w.Write(h.Name);
            w.Write(h.Doing);
        });
        w.Write(view.ScannedTick);
        w.Write((sbyte)view.PutPriority);
        w.Write((sbyte)view.TakePriority);
    }

    /// <summary>
    /// Reads one storehouse's view.
    /// </summary>
    static StorehouseView ReadStorehouse(BinaryReader r)
    {
        string site = r.ReadString();
        string name = r.ReadString();
        var filter = new StorehouseFilter();
        StorageSave.ReadFilter(r, filter);
        var network = new HaulingNetwork(site);
        StorageSave.ReadNetwork(r, network, StorageSave.Version);
        var nodes = r.ReadList(ReadNode);
        var inventory = r.ReadList(ReadLine);
        var haulers = r.ReadList(static r => new HaulerLine(r.ReadString(), r.ReadString()));
        long tick = r.ReadInt64();
        return new StorehouseView(site, name, filter, network, nodes, inventory, haulers, tick)
        {
            PutPriority = (StoragePriority)r.ReadSByte(),
            TakePriority = (StoragePriority)r.ReadSByte(),
        };
    }

    #endregion

    #region Nodes

    /// <summary>
    /// Writes a node, its room counted for each of <paramref name="items"/> it takes (the rest: none).
    /// </summary>
    static void WriteNode(BinaryWriter w, NodeView node, IReadOnlyList<(string Record, FcsRecordType Type)> items)
    {
        w.Write(node.Site);
        w.Write(node.Name);
        w.Write(node.Record);
        w.Write(node.Position);
        w.Write((byte)node.Kind);
        WriteSet(w, node.Gives);
        WriteSet(w, node.Takes);
        w.Write(node.PutForbidden);
        w.Write(node.WiredOnly);
        w.WriteList(node.Holds, WriteStock);
        var room = items
            .Where(i => node.Takes.Contains(i.Record, i.Type))
            .Select(i => (i.Record, i.Type, Units: node.Room(i.Record, i.Type)))
            .Where(i => i.Units > 0)
            .ToList();
        w.WriteList(room, static (w, i) =>
        {
            w.Write(i.Record);
            w.Write((int)i.Type);
            w.Write(i.Units);
        });
    }

    /// <summary>
    /// Reads a node; its room is the table written, none for anything else.
    /// </summary>
    static NodeView ReadNode(BinaryReader r)
    {
        string site = r.ReadString(), name = r.ReadString(), record = r.ReadString();
        var position = r.ReadPoint();
        var kind = (NodeKind)r.ReadByte();
        var gives = ReadSet(r);
        var takes = ReadSet(r);
        bool forbidden = r.ReadBoolean(), wiredOnly = r.ReadBoolean();
        var holds = r.ReadList(ReadStock);
        var room = r.ReadList(static r => (Key: (r.ReadString(), (FcsRecordType)r.ReadInt32()), Units: r.ReadInt32()))
            .ToDictionary(e => e.Key, e => e.Units);
        return new NodeView
        {
            Site = site,
            Name = name,
            Record = record,
            Position = position,
            Kind = kind,
            Gives = gives,
            Takes = takes,
            PutForbidden = forbidden,
            WiredOnly = wiredOnly,
            Holds = holds,
            Room = (item, type) => room.GetValueOrDefault((item, type)),
        };
    }

    /// <summary>
    /// Writes an item set: its type (if one) and its records (if listed).
    /// </summary>
    static void WriteSet(BinaryWriter w, ItemSet set)
    {
        w.Write(set.Type.HasValue);
        if (set.Type is { } type) w.Write((int)type);
        w.Write(set.Records is not null);
        if (set.Records is { } records) w.WriteList(records.Order(StringComparer.Ordinal).ToList(), static (w, s) => w.Write(s));
    }

    /// <summary>
    /// Reads an item set.
    /// </summary>
    static ItemSet ReadSet(BinaryReader r)
    {
        FcsRecordType? type = r.ReadBoolean() ? (FcsRecordType)r.ReadInt32() : null;
        var records = r.ReadBoolean() ? r.ReadList(static r => r.ReadString()) : null;
        return ItemSet.Of(type, records);
    }

    static void WriteStock(BinaryWriter w, Stock stock)
    {
        w.Write(stock.Record);
        w.Write((int)stock.Type);
        w.Write(stock.Count);
    }

    static Stock ReadStock(BinaryReader r) => new(r.ReadString(), (FcsRecordType)r.ReadInt32(), r.ReadInt32());

    static void WriteLine(BinaryWriter w, InventoryLine line)
    {
        w.Write(line.Record);
        w.Write(line.Name);
        w.Write(line.Group);
        w.Write(line.Sub);
        w.Write(line.Count);
        w.Write(line.Site);
        w.Write(line.SiteName);
        w.Write(line.Position);
    }

    static InventoryLine ReadLine(BinaryReader r) =>
        new(r.ReadString(), r.ReadString(), r.ReadString(), r.ReadString(), r.ReadInt32(), r.ReadString(), r.ReadString(), r.ReadPoint());

    #endregion

    #region Holds

    /// <summary>
    /// Writes the production holds: each held machine's view, then the machines that take one.
    /// </summary>
    static void WriteHolds(BinaryWriter w, HoldsView holds)
    {
        w.WriteList(holds.Views.ToList(), static (w, e) =>
        {
            w.Write(e.Key);
            w.WriteMaybe(e.Value.MakeUntil);
            w.WriteMaybe(e.Value.ResumeAt);
            w.Write(e.Value.Item is not null);
            if (e.Value.Item is { } item) w.Write(item);
            w.Write(e.Value.Stock);
            w.Write(e.Value.Paused);
        });
        w.WriteList(holds.Machines.Order(StringComparer.Ordinal).ToList(), static (w, s) => w.Write(s));
    }

    /// <summary>
    /// Reads the production holds.
    /// </summary>
    static HoldsView ReadHolds(BinaryReader r)
    {
        var views = r.ReadList(static r =>
        {
            string site = r.ReadString();
            int? until = r.ReadMaybeInt(), at = r.ReadMaybeInt();
            string? item = r.ReadBoolean() ? r.ReadString() : null;
            return (Site: site, View: new HoldView(until, at, item, r.ReadInt32(), r.ReadBoolean()));
        }).ToDictionary(e => e.Site, e => e.View, StringComparer.Ordinal);
        var machines = r.ReadList(static r => r.ReadString()).ToFrozenSet(StringComparer.Ordinal);
        return new HoldsView(views, machines);
    }

    #endregion
}
