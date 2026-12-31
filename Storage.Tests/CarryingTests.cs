using Meitou.Simulation.Items;
using Storage.Hauling;

namespace Storage.Tests;

/// <summary>
/// Counting the units a pick-up puts into the hauler's inventory (docs/storage.md "Haulers").
/// </summary>
public sealed class CarryingTests
{
    [Fact]
    public void A_stack_placed_whole_in_a_free_cell_counts_every_unit()
    {
        var carrier = new Inventory();

        Assert.Equal(7, Carrying.Added(carrier, Wheat(7)));
        Assert.Equal(7, Carrying.Count(carrier, "wheat"));
    }

    [Fact]
    public void A_stack_topping_up_one_already_carried_counts_every_unit()
    {
        var carrier = new Inventory();
        Assert.True(carrier.Add(Wheat(3)));

        Assert.Equal(4, Carrying.Added(carrier, Wheat(4)));
        Assert.Equal(7, Carrying.Count(carrier, "wheat"));
    }

    [Fact]
    public void A_full_inventory_counts_none()
    {
        var carrier = new Inventory(1, 1);
        Assert.True(carrier.Add(new ItemInstance { Record = "plate", StackLimit = 1 }));

        Assert.Equal(0, Carrying.Added(carrier, Wheat(5)));
        Assert.Equal(0, Carrying.Count(carrier, "wheat"));
    }

    [Fact]
    public void A_worn_item_is_never_counted_as_carried()
    {
        var carrier = new Inventory();
        carrier.Items.Add(new ItemInstance { Record = "lantern", Quantity = 1, StackLimit = 1, Section = "belt" });
        Assert.Equal(0, Carrying.Count(carrier, "lantern"));

        Assert.True(carrier.Add(new ItemInstance { Record = "lantern", Quantity = 1, StackLimit = 1 }));
        Assert.Equal(1, Carrying.Count(carrier, "lantern"));
    }

    /// <summary>
    /// A stack of wheatstraw.
    /// </summary>
    static ItemInstance Wheat(int quantity) => new() { Record = "wheat", Quantity = quantity, StackLimit = 50 };
}
