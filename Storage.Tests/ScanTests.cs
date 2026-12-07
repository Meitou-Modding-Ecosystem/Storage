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
}
