using System.Collections.Frozen;
using System.Numerics;
using System.Reflection;
using Meitou.Data.Fcs;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Network;
using Meitou.Simulation.Player;
using Storage.Filters;
using Storage.Holds;
using Storage.Multiplayer;
using Storage.Network;

namespace Storage.Tests;

/// <summary>
/// The mod in a shared game (docs/storage.md "Multiplayer"): every played faction counts, every command crosses machines with a check, and the
/// windows' view survives the trip to a joined player.
/// </summary>
public sealed class MultiplayerTests
{
    const int Host = 2, Clan = 5, Stranger = 0;

    #region Played factions

    [Fact]
    public void The_host_and_a_joined_players_faction_are_played_and_no_other()
    {
        using var world = World();

        Assert.True(Played.Faction(world, Host));
        Assert.True(Played.Faction(world, Clan));
        Assert.False(Played.Faction(world, Stranger));
        Assert.False(Played.Faction(world, -1));
    }

    /// <summary>
    /// A world the host plays at <see cref="Host"/> with a joined player's faction at <see cref="Clan"/> (the roster adds those on the server only,
    /// so the test reaches its internal member).
    /// </summary>
    static World World()
    {
        var world = new World(new WorldSettings { Seed = 3, PublishSnapshots = false }, new OpenGroundWalkability((_, _) => 0));
        world.Player.Faction = Host;
        var add = typeof(PlayerRoster).GetMethod("AddFaction", BindingFlags.Instance | BindingFlags.NonPublic, [typeof(int)])
            ?? throw new InvalidOperationException("PlayerRoster.AddFaction(int) is gone: update the test's faction setup.");
        add.Invoke(world.Players, [Clan]);
        return world;
    }

    #endregion

    #region Commands

    /// <summary>
    /// The command types registered, by name.
    /// </summary>
    sealed class Sink : ICommandSink
    {
        public readonly Dictionary<string, (Type Type, object Codec, Delegate Allow)> Types = [];

        public void Add<T>(string name, ICommandCodec<T> codec, Func<World, T, bool> allow) where T : SimCommand =>
            Types.Add(name, (typeof(T), codec, allow));

        public T Trip<T>(T command) where T : SimCommand
        {
            var codec = (ICommandCodec<T>)Types.Values.Single(t => t.Type == typeof(T)).Codec;
            using var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true)) codec.Write(w, command);
            stream.Position = 0;
            using var r = new BinaryReader(stream);
            var read = codec.Read(r, command.Tick);
            Assert.Equal(stream.Length, stream.Position);
            return read;
        }
    }

    static Sink Registered()
    {
        var sink = new Sink();
        CommandTypes.Register(sink);
        return sink;
    }

    [Fact]
    public void Every_command_of_the_mod_is_registered_once()
    {
        var sink = Registered();
        var commands = typeof(StorageMod).Assembly.GetTypes().Where(t => t.IsSubclassOf(typeof(SimCommand)) && !t.IsAbstract).ToHashSet();

        Assert.Equal(commands, sink.Types.Values.Select(t => t.Type).ToHashSet());
        Assert.Equal(11, sink.Types.Count);
    }

    [Fact]
    public void Each_command_reads_back_as_written()
    {
        var sink = Registered();

        Assert.Equal(new SetFilterCommand("h", FilterScope.Item, "wheat", StoragePriority.High) { Tick = 7 },
            sink.Trip(new SetFilterCommand("h", FilterScope.Item, "wheat", StoragePriority.High) { Tick = 7 }));
        Assert.Equal(new SetFilterCommand("h", FilterScope.Item, "wheat", null) { Tick = 0 }, sink.Trip(new SetFilterCommand("h", FilterScope.Item, "wheat", null) { Tick = 0 }));
        Assert.Equal(new SetNodeActiveCommand("h", "n", true) { Tick = 0 }, sink.Trip(new SetNodeActiveCommand("h", "n", true) { Tick = 0 }));
        Assert.Equal(new SetFlowOrderCommand("h", (FlowOrder)1) { Tick = 0 }, sink.Trip(new SetFlowOrderCommand("h", (FlowOrder)1) { Tick = 0 }));
        Assert.Equal(new SetPickUpCommand("h", "n", false) { Tick = 0 }, sink.Trip(new SetPickUpCommand("h", "n", false) { Tick = 0 }));
        Assert.Equal(new PlaceNodeCommand("h", "n", 3, 4, 2) { Tick = 0 }, sink.Trip(new PlaceNodeCommand("h", "n", 3, 4, 2) { Tick = 0 }));
        Assert.Equal(new CopyNodeCommand("h", "n", true, 1, 2, 3) { Tick = 0 }, sink.Trip(new CopyNodeCommand("h", "n", true, 1, 2, 3) { Tick = 0 }));
        Assert.Equal(new LinkCommand("h", "a", "b", true, -1, 2) { Tick = 0 }, sink.Trip(new LinkCommand("h", "a", "b", true, -1, 2) { Tick = 0 }));
        Assert.Equal(new RescanCommand("h") { Tick = 0 }, sink.Trip(new RescanCommand("h") { Tick = 0 }));
        Assert.Equal(new GoToStorageCommand(new CharacterId(4, 9), "box") { Tick = 0 }, sink.Trip(new GoToStorageCommand(new CharacterId(4, 9), "box") { Tick = 0 }));
        Assert.Equal(new SetHoldCommand("farm", 50, null) { Tick = 0 }, sink.Trip(new SetHoldCommand("farm", 50, null) { Tick = 0 }));

        var assign = sink.Trip(new AssignHaulersCommand("h", [new CharacterId(1, 2), new CharacterId(3, 4)]) { Tick = 9 });
        Assert.Equal(("h", 9L), (assign.Storehouse, assign.Tick));
        Assert.Equal([new CharacterId(1, 2), new CharacterId(3, 4)], assign.Who);
    }

    [Fact]
    public void A_command_for_a_building_that_is_not_there_is_refused()
    {
        using var world = World();
        var allow = (Func<World, RescanCommand, bool>)Registered().Types["rescan"].Allow;

        Assert.False(allow(world, new RescanCommand("nowhere") { Tick = 0 }));
    }

    [Fact]
    public void Assigning_more_people_than_any_squad_is_refused()
    {
        using var world = World();
        var many = Enumerable.Range(0, CommandTypes.MaxCharacters + 1).Select(k => new CharacterId(k, 0)).ToList();

        Assert.False(CommandTypes.OrdersAll(world, new AssignHaulersCommand("h", many) { Tick = 0 }, many));
    }

    #endregion

    #region Snapshot view

    [Fact]
    public void The_windows_view_reads_back_as_the_server_wrote_it()
    {
        var codec = new SnapshotCodec(Fixtures.Catalog);
        var sent = View();

        var read = Trip(codec, sent);

        Assert.Same(Fixtures.Catalog, read.Catalog);
        Assert.Equal((true, true), (read.ReadyFrom, read.PlayedBefore));
        var house = read.Views[Fixtures.House];
        var was = sent.Views[Fixtures.House];
        Assert.Equal(("Big barn", 120L, StoragePriority.High, StoragePriority.Low), (house.Name, house.ScannedTick, house.PutPriority, house.TakePriority));
        Assert.Equal(was.Filter.Entries(), house.Filter.Entries());
        Assert.Equal(was.Network.Links, house.Network.Links);
        Assert.Equal(was.Network.Nodes.Keys, house.Network.Nodes.Keys);
        Assert.Equal(was.Inventory, house.Inventory);
        Assert.Equal(was.Haulers, house.Haulers);
    }

    [Fact]
    public void Nodes_keep_what_they_give_take_hold_and_have_room_for()
    {
        var read = Trip(new SnapshotCodec(Fixtures.Catalog), View()).Views[Fixtures.House];

        var store = read.Node(Fixtures.House)!;
        Assert.Same(ItemSet.Everything, store.Takes);
        Assert.Equal(100, store.RoomFor("wheat", FcsRecordType.Item));
        Assert.Equal(0, store.RoomFor("water", FcsRecordType.Item));

        var farm = read.Node("farm")!;
        Assert.Equal(NodeKind.Machine, farm.Kind);
        Assert.Same(ItemSet.Nothing, farm.Takes);
        Assert.True(farm.Gives.Contains("wheat", FcsRecordType.Item));
        Assert.False(farm.Gives.Contains("water", FcsRecordType.Item));
        Assert.Equal(30, farm.Count("wheat"));
        Assert.Equal(new Vector3(400, 0, 0), farm.Position);

        var rack = read.Node("rack")!;
        Assert.Equal(FcsRecordType.Weapon, rack.Takes.Type);
        Assert.Null(rack.Takes.Records);
        Assert.True(rack.PutForbidden);
    }

    [Fact]
    public void Production_holds_reach_a_joined_player()
    {
        var holds = Trip(new SnapshotCodec(Fixtures.Catalog), View()).Holds;

        Assert.True(holds.Holdable("farm"));
        Assert.False(holds.Holdable("rack"));
        Assert.Equal(new HoldView(50, 20, "wheat", 30, true), holds.Of("farm"));
        Assert.Null(holds.Of("well"));
    }

    [Fact]
    public void A_view_published_again_is_written_once()
    {
        var codec = new SnapshotCodec(Fixtures.Catalog);
        var view = View();

        byte[] first = Bytes(codec, view), again = Bytes(codec, view);

        Assert.Equal(first, again);
        Assert.Equal(SnapshotCodec.Version, BitConverter.ToInt32(first, 0));
    }

    [Fact]
    public void A_source_publishes_the_same_view_while_nothing_changed()
    {
        var source = new SnapshotSource(() => null, () => null, Fixtures.Catalog);

        var first = (StorageSnapshot)source.Publish(null!)!;

        Assert.Same(first, source.Publish(null!));
        Assert.Empty(first.Views);
        Assert.Same(HoldsView.Empty, first.Holds);
        Assert.Null(first.ReadyFrom);
    }

    [Fact]
    public void Whats_new_counts_a_player_who_played_before_from_the_view()
    {
        var holds = HoldsView.Empty;
        var views = new Dictionary<string, StorehouseView>();

        Assert.True(StorageMod.PlayedBefore(new StorageSnapshot(views, holds, true, true, Fixtures.Catalog)));
        Assert.False(StorageMod.PlayedBefore(new StorageSnapshot(views, holds, false, true, Fixtures.Catalog)));
        Assert.False(StorageMod.PlayedBefore(null));
    }

    [Fact]
    public void Item_sets_come_back_as_the_shared_sets()
    {
        Assert.Same(ItemSet.Everything, ItemSet.Of(null, null));
        Assert.Same(ItemSet.Nothing, ItemSet.Of(null, []));
        Assert.Equal(FcsRecordType.Weapon, ItemSet.Of(FcsRecordType.Weapon, null).Type);
        Assert.True(ItemSet.Of(null, ["wheat"]).Contains("wheat", FcsRecordType.Item));
    }

    /// <summary>
    /// A storehouse with a farm and a weapon rack in its network, and a held farm.
    /// </summary>
    static StorageSnapshot View()
    {
        var filter = new StorehouseFilter();
        filter.Put(FilterScope.Item, "wheat", StoragePriority.High, Fixtures.Catalog);
        var network = new HaulingNetwork(Fixtures.House);
        network.Link("farm", Fixtures.House, 0);
        var nodes = new List<NodeView>
        {
            Fixtures.Node(Fixtures.House, NodeKind.Storehouse, ItemSet.Everything, ItemSet.Everything, 100),
            Fixtures.Node("farm", NodeKind.Machine, ItemSet.Of(["wheat"]), ItemSet.Nothing, 0, ("wheat", 30)),
            new NodeView
            {
                Site = "rack", Name = "Rack", Record = "rack", Kind = NodeKind.Storage, Gives = ItemSet.OfType(FcsRecordType.Weapon),
                Takes = ItemSet.OfType(FcsRecordType.Weapon), PutForbidden = true, Holds = [new Stock("katana", FcsRecordType.Weapon, 1)],
                Room = (_, _) => 5,
            },
        };
        var inventory = new List<InventoryLine> { new("wheat", "Wheatstraw", "Items", "Raw food", 30, "farm", "Farm", new Vector3(1, 2, 3)) };
        var house = new StorehouseView(Fixtures.House, "Big barn", filter, network, nodes, inventory, [new HaulerLine("Ruka", "Waiting")], 120)
        {
            PutPriority = StoragePriority.High,
            TakePriority = StoragePriority.Low,
        };
        var holds = new HoldsView(new Dictionary<string, HoldView> { ["farm"] = new(50, 20, "wheat", 30, true) },
            new[] { "farm" }.ToFrozenSet(StringComparer.Ordinal));
        return new StorageSnapshot(new Dictionary<string, StorehouseView> { [house.Site] = house }, holds, true, true, Fixtures.Catalog);
    }

    static byte[] Bytes(SnapshotCodec codec, StorageSnapshot view)
    {
        using var stream = new MemoryStream();
        using (var w = new BinaryWriter(stream)) codec.Write(w, view);
        return stream.ToArray();
    }

    static StorageSnapshot Trip(SnapshotCodec codec, StorageSnapshot view)
    {
        using var stream = new MemoryStream(Bytes(codec, view));
        using var r = new BinaryReader(stream);
        var read = codec.Read(r);
        Assert.Equal(stream.Length, stream.Position);
        return read;
    }

    #endregion
}
