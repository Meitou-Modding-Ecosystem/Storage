using Meitou.Game.Ui;
using Storage.Ui;

namespace Storage.Tests;

/// <summary>
/// <see cref="PanelOrder.At"/>: sets a button's priority where the engine has one, and leaves a button alone where it has none.
/// </summary>
public sealed class PanelOrderTests
{
    /// <summary>
    /// A button type with the engine's priority property, as a Meitou that orders the panel has it.
    /// </summary>
    sealed record WithPriority(string Caption)
    {
        public int Priority { get; init; }
    }

    [Fact]
    public void Sets_the_priority_where_the_type_has_one()
    {
        var button = new WithPriority("Manage storehouse").At(PanelOrder.Own);

        Assert.Equal(PanelOrder.Own, button.Priority);
    }

    [Fact]
    public void Returns_the_same_button_on_any_engine()
    {
        var button = new UiBuildingAction("Rename", null, () => { });

        Assert.Same(button, button.At(PanelOrder.Every));
    }

    [Fact]
    public void The_own_button_stands_above_the_every_building_one()
    {
        Assert.True(PanelOrder.Own > 0);
        Assert.True(PanelOrder.Every < 0);
    }
}
