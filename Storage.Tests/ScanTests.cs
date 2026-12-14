using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Construction;
using Meitou.Data.World;
using Meitou.Simulation.Items;
using Meitou.Simulation.Production;
using Storage.Network;

namespace Storage.Tests;

/// <summary>
/// Which buildings the network scan makes a storage node of, and what they take (docs/storage.md "Hauling network").
/// </summary>
public sealed class ScanTests
{
    static MachineData Data(int function, FcsRecordType type = FcsRecordType.Item) =>
        new() { Id = "b", Name = "b", Function = function, HasInventory = true, ItemTypeLimit = type };

    static Machine With(MachineData data, Inventory? storage) => new() { Site = "s", Data = data, Storage = storage };

    [Fact]
    public void A_shop_counter_holds_items_like_a_storage()
    {
        Assert.True(NetworkScan.HoldsItems(With(Data(TownBuildings.ShopFunction), new Inventory())));
        Assert.True(NetworkScan.HoldsItems(With(Data(TownBuildings.GeneralStorageFunction), new Inventory())));
        Assert.False(NetworkScan.HoldsItems(With(Data(TownBuildings.ShopFunction), null)));
    }

    [Fact]
    public void A_shop_counter_takes_whatever_a_hand_could_put_in()
    {
        var counter = NetworkScan.TakenByStorage(Data(TownBuildings.ShopFunction), NodeKind.Storage);
        Assert.True(counter.Contains("cloth", FcsRecordType.Item));
        Assert.True(counter.Contains("katana", FcsRecordType.Weapon));

        var rack = NetworkScan.TakenByStorage(Data(TownBuildings.ShopFunction, FcsRecordType.Weapon), NodeKind.Storage);
        Assert.False(rack.Contains("cloth", FcsRecordType.Item));
        Assert.True(rack.Contains("katana", FcsRecordType.Weapon));
    }

    [Fact]
    public void A_storage_building_keeps_its_type_limit()
    {
        var store = NetworkScan.TakenByStorage(Data(TownBuildings.GeneralStorageFunction), NodeKind.Storage);

        Assert.True(store.Contains("cloth", FcsRecordType.Item));
        Assert.False(store.Contains("katana", FcsRecordType.Weapon));
    }

    /// <summary>
    /// A bench (an arrow station, say) whose front craft draws wood and wheat; a third section the craft does not use.
    /// </summary>
    static Machine Bench(out CraftState craft)
    {
        craft = new CraftState();
        var wood = new InputSlot(new RecipeInput("wood", 10, 1)) { Count = 4 };
        var wheat = new InputSlot(new RecipeInput("wheat", 10, 1));
        wheat.Strays.Add(new StrayStack("cloth") { Count = 3 });
        var unused = new InputSlot(new RecipeInput("iron", 10, 0)) { Idle = true };
        return new Machine { Site = "s", Data = Data(0), Craft = craft, Inputs = [wood, wheat, unused] };
    }

    [Fact]
    public void A_crafting_bench_gives_its_finished_items_and_takes_what_its_front_craft_draws()
    {
        var bench = Bench(out var craft);
        craft.Done.Add(new ItemInstance { Record = "arrow", Quantity = 30, StackLimit = 50 });
        craft.Done.Add(new ItemInstance { Record = "arrow", Quantity = 5, StackLimit = 50 });

        Assert.Equal([("arrow", 35)], NetworkScan.BenchHolds(craft, Fixtures.Catalog).Select(s => (s.Record, s.Count)));
        Assert.Equal(["wood", "wheat"], NetworkScan.BenchTakes(bench));
        Assert.Equal(6, NetworkScan.InputRoom(bench, "wood"));
        Assert.Equal(7, NetworkScan.InputRoom(bench, "wheat"));   // leftover cloth takes 3 of the 10
        Assert.Equal(0, NetworkScan.InputRoom(bench, "iron"));
    }

    [Fact]
    public void A_hauler_takes_finished_items_off_a_bench_as_they_are()
    {
        Bench(out var craft);
        craft.Done.Add(new ItemInstance { Record = "arrow", Quantity = 30, StackLimit = 50, Quality = 80 });
        var carrier = new Inventory();

        Assert.Equal(10, Storage.Hauling.Carrying.FromBench(craft, carrier, "arrow", 10));
        Assert.Equal(20, Assert.Single(craft.Done).Quantity);
        Assert.Equal(20, Storage.Hauling.Carrying.FromBench(craft, carrier, "arrow", 40));
        Assert.Empty(craft.Done);
        Assert.Equal(30, Storage.Hauling.Carrying.Count(carrier, "arrow"));
        Assert.All(carrier.Items, i => Assert.Equal(80, i.Quality));
    }

    [Fact]
    public void An_empty_bench_offers_everything_it_can_craft()
    {
        // An arrow bench that has made nothing yet can still be wired to an ammo locker.
        var craft = new CraftBench { Options = [new CraftOption(CraftKind.Item, "bolts", null, 0, 10)] };
        var bench = new Machine { Site = "s", Data = Data(0) with { Craft = craft }, Craft = new CraftState() };

        Assert.Equal(["bolts"], NetworkScan.BenchGives(bench, []));
        Assert.Equal(["bolts", "arrow"], NetworkScan.BenchGives(bench, [new Stock("arrow", FcsRecordType.Item, 3)]));
    }
}
