using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Network;
using Storage.Filters;
using Storage.Holds;
using Storage.Network;

namespace Storage.Multiplayer;

/// <summary>
/// The mod's commands across machines (docs/storage.md "Multiplayer"): each command type's codec and the check a server runs on one a joined
/// player sends. A player may change only their own faction's storehouses and machines, and send or assign only their own faction's people.
/// </summary>
public static class CommandTypes
{
    /// <summary>
    /// The most characters one command may name: more than any squad.
    /// </summary>
    public const int MaxCharacters = 256;

    /// <summary>
    /// Registers every command type of the mod.
    /// </summary>
    public static void Register(ModContext context) => Register(new ContextSink(context));

    /// <summary>
    /// Hands every command type of the mod to <paramref name="sink"/>.
    /// </summary>
    public static void Register(ICommandSink sink)
    {
        Filters(sink);
        Grid(sink);
        People(sink);
        sink.Add("set-hold", Codec<SetHoldCommand>.Of(WriteHold, ReadHold), static (world, c) => OwnsSite(world, c, c.Site));
    }

    #region Storehouse settings

    /// <summary>
    /// The Storage filters tab's command and the Rescan button's.
    /// </summary>
    static void Filters(ICommandSink sink)
    {
        sink.Add("set-filter", Codec<SetFilterCommand>.Of(WriteFilter, ReadFilter), static (world, c) => OwnsSite(world, c, c.Storehouse));
        sink.Add("rescan", Codec<RescanCommand>.Of(static (w, c) => w.Write(c.Storehouse),
            static (r, t) => new RescanCommand(r.ReadString()) { Tick = t }), static (world, c) => OwnsSite(world, c, c.Storehouse));
    }

    static void WriteFilter(BinaryWriter w, SetFilterCommand c)
    {
        w.Write(c.Storehouse);
        w.Write((byte)c.Scope);
        w.Write(c.Key);
        w.Write(c.Level.HasValue);
        if (c.Level is { } level) w.Write((sbyte)level);
    }

    static SetFilterCommand ReadFilter(BinaryReader r, long tick)
    {
        string storehouse = r.ReadString();
        var scope = (FilterScope)r.ReadByte();
        string key = r.ReadString();
        StoragePriority? level = r.ReadBoolean() ? (StoragePriority)r.ReadSByte() : null;
        return new SetFilterCommand(storehouse, scope, key, level) { Tick = tick };
    }

    #endregion

    #region Flow grid

    /// <summary>
    /// The Hauling network tab's and the flow grid's commands: each names a storehouse the sender's faction owns.
    /// </summary>
    static void Grid(ICommandSink sink)
    {
        sink.Add("set-node-active", Codec<SetNodeActiveCommand>.Of(static (w, c) => Node(w, c.Storehouse, c.Node, c.Active),
            static (r, t) => new SetNodeActiveCommand(r.ReadString(), r.ReadString(), r.ReadBoolean()) { Tick = t }),
            static (world, c) => OwnsSite(world, c, c.Storehouse));
        sink.Add("set-pick-up", Codec<SetPickUpCommand>.Of(static (w, c) => Node(w, c.Storehouse, c.Node, c.PickUp),
            static (r, t) => new SetPickUpCommand(r.ReadString(), r.ReadString(), r.ReadBoolean()) { Tick = t }),
            static (world, c) => OwnsSite(world, c, c.Storehouse));
        sink.Add("set-flow-order", Codec<SetFlowOrderCommand>.Of(WriteOrder, ReadOrder), static (world, c) => OwnsSite(world, c, c.Storehouse));
        sink.Add("place-node", Codec<PlaceNodeCommand>.Of(WritePlace, ReadPlace), static (world, c) => OwnsSite(world, c, c.Storehouse));
        sink.Add("copy-node", Codec<CopyNodeCommand>.Of(WriteCopy, ReadCopy), static (world, c) => OwnsSite(world, c, c.Storehouse));
        sink.Add("link", Codec<LinkCommand>.Of(WriteLink, ReadLink), static (world, c) => OwnsSite(world, c, c.Storehouse));
    }

    static void Node(BinaryWriter w, string storehouse, string node, bool on)
    {
        w.Write(storehouse);
        w.Write(node);
        w.Write(on);
    }

    static void WriteOrder(BinaryWriter w, SetFlowOrderCommand c)
    {
        w.Write(c.Storehouse);
        w.Write((byte)c.Order);
    }

    static SetFlowOrderCommand ReadOrder(BinaryReader r, long tick) => new(r.ReadString(), (FlowOrder)r.ReadByte()) { Tick = tick };

    static void WritePlace(BinaryWriter w, PlaceNodeCommand c)
    {
        w.Write(c.Storehouse);
        w.Write(c.Node);
        w.Write(c.Column);
        w.Write(c.Row);
        w.Write(c.Card);
    }

    static PlaceNodeCommand ReadPlace(BinaryReader r, long tick) =>
        new(r.ReadString(), r.ReadString(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32()) { Tick = tick };

    static void WriteCopy(BinaryWriter w, CopyNodeCommand c)
    {
        w.Write(c.Storehouse);
        w.Write(c.Node);
        w.Write(c.Add);
        w.Write(c.Column);
        w.Write(c.Row);
        w.Write(c.Card);
    }

    static CopyNodeCommand ReadCopy(BinaryReader r, long tick) =>
        new(r.ReadString(), r.ReadString(), r.ReadBoolean(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32()) { Tick = tick };

    static void WriteLink(BinaryWriter w, LinkCommand c)
    {
        w.Write(c.Storehouse);
        w.Write(c.From);
        w.Write(c.To);
        w.Write(c.Add);
        w.Write(c.Step);
        w.Write(c.Card);
    }

    static LinkCommand ReadLink(BinaryReader r, long tick) =>
        new(r.ReadString(), r.ReadString(), r.ReadString(), r.ReadBoolean(), r.ReadInt32(), r.ReadInt32()) { Tick = tick };

    #endregion

    #region People

    /// <summary>
    /// The commands that name characters: Assign selected (the hauler job) and the network inventory's Go there.
    /// </summary>
    static void People(ICommandSink sink)
    {
        sink.Add("assign-haulers", Codec<AssignHaulersCommand>.Of(WriteAssign, ReadAssign),
            static (world, c) => OwnsSite(world, c, c.Storehouse) && OrdersAll(world, c, c.Who));
        sink.Add("go-to-storage", Codec<GoToStorageCommand>.Of(WriteGoTo, ReadGoTo),
            static (world, c) => OwnsSite(world, c, c.Site) && Orders(world, c, c.Who));
    }

    static void WriteAssign(BinaryWriter w, AssignHaulersCommand c)
    {
        w.Write(c.Storehouse);
        w.WriteList(c.Who, static (w, id) => w.Write(id));
    }

    static AssignHaulersCommand ReadAssign(BinaryReader r, long tick) => new(r.ReadString(), r.ReadList(static r => r.ReadId())) { Tick = tick };

    static void WriteGoTo(BinaryWriter w, GoToStorageCommand c)
    {
        w.Write(c.Who);
        w.Write(c.Site);
    }

    static GoToStorageCommand ReadGoTo(BinaryReader r, long tick) => new(r.ReadId(), r.ReadString()) { Tick = tick };

    #endregion

    #region Production holds

    static void WriteHold(BinaryWriter w, SetHoldCommand c)
    {
        w.Write(c.Site);
        w.WriteMaybe(c.MakeUntil);
        w.WriteMaybe(c.ResumeAt);
    }

    static SetHoldCommand ReadHold(BinaryReader r, long tick) => new(r.ReadString(), r.ReadMaybeInt(), r.ReadMaybeInt()) { Tick = tick };

    #endregion

    #region Checks

    /// <summary>
    /// The faction of the seat <paramref name="command"/> came from, or -1.
    /// </summary>
    public static int SeatFaction(World world, SimCommand command) =>
        world.Players.SeatOf(command) is { Faction.Index: >= 0 and var faction } ? faction : -1;

    /// <summary>
    /// Whether the building <paramref name="site"/> belongs to the sender's faction.
    /// </summary>
    public static bool OwnsSite(World world, SimCommand command, string site) =>
        SeatFaction(world, command) is >= 0 and var faction && world.Buildings.Find(site) is { } building && building.Owner == faction;

    /// <summary>
    /// Whether <paramref name="character"/> is of the sender's faction.
    /// </summary>
    public static bool Orders(World world, SimCommand command, CharacterId character) =>
        SeatFaction(world, command) is >= 0 and var faction && world.Characters.TryResolveNext(character, out int slot)
        && world.Characters.Cold(slot) is { } cold && cold.Faction == faction;

    /// <summary>
    /// Whether every one of <paramref name="characters"/> (at most <see cref="MaxCharacters"/>) is of the sender's faction.
    /// </summary>
    public static bool OrdersAll(World world, SimCommand command, IReadOnlyList<CharacterId> characters) =>
        characters.Count <= MaxCharacters && characters.All(c => Orders(world, command, c));

    #endregion
}

/// <summary>
/// Where the mod's command types go: the mod's context in the game, a list in the tests.
/// </summary>
public interface ICommandSink
{
    /// <summary>
    /// Takes the command type <typeparamref name="T"/> by <paramref name="name"/>, with its codec and its check.
    /// </summary>
    void Add<T>(string name, ICommandCodec<T> codec, Func<World, T, bool> allow) where T : SimCommand;
}

/// <summary>
/// Registers command types with the mod's context.
/// </summary>
sealed class ContextSink(ModContext context) : ICommandSink
{
    public void Add<T>(string name, ICommandCodec<T> codec, Func<World, T, bool> allow) where T : SimCommand =>
        context.RegisterCommand(name, codec, allow);
}

/// <summary>
/// A command codec from a writer and a reader.
/// </summary>
public sealed class Codec<T>(Action<BinaryWriter, T> write, Func<BinaryReader, long, T> read) : ICommandCodec<T> where T : SimCommand
{
    /// <summary>
    /// The codec of <paramref name="write"/> and <paramref name="read"/>.
    /// </summary>
    public static Codec<T> Of(Action<BinaryWriter, T> write, Func<BinaryReader, long, T> read) => new(write, read);

    public void Write(BinaryWriter writer, T command) => write(writer, command);

    public T Read(BinaryReader reader, long tick) => read(reader, tick);
}
