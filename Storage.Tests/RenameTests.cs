using Meitou.Game.Ui;
using Meitou.Simulation;
using Meitou.Simulation.Construction;
using Storage.Ui;

namespace Storage.Tests;

/// <summary>
/// The Rename button's rules: which buildings get it, the name the box starts with, and the command it sends.
/// </summary>
public sealed class RenameTests
{
    const string Built = "12-zone3.4-INGAME", Repaired = "house-zone5.5";

    static readonly WorldSnapshot Snapshot = WorldSnapshot.Empty with
    {
        Buildings =
        [
            Site(Built) with { Name = "Storage Chest" },
            Site(Repaired) with { LevelPlacement = new Meitou.Data.World.BuildingPlacement(new(5, 5), "house", "house", default, default, null, null) },
            Site("13-zone3.4-INGAME") with { Destroyed = true },
        ],
    };

    [Fact]
    public void A_building_the_player_built_and_owns_gets_the_button()
    {
        var site = RenameWindow.Renamable(Selected(Built), Snapshot);

        Assert.Equal(Built, site?.Id);
    }

    [Fact]
    public void Someone_else_s_building_gets_none()
    {
        Assert.Null(RenameWindow.Renamable(Selected(Built, owned: false), Snapshot));
    }

    [Fact]
    public void A_town_building_the_player_repairs_gets_none()
    {
        Assert.Null(RenameWindow.Renamable(Selected(Repaired), Snapshot));
    }

    [Fact]
    public void A_destroyed_or_unknown_building_gets_none()
    {
        Assert.Null(RenameWindow.Renamable(Selected("13-zone3.4-INGAME"), Snapshot));
        Assert.Null(RenameWindow.Renamable(Selected("99-zone3.4-INGAME"), Snapshot));
        Assert.Null(RenameWindow.Renamable(new UiSelectedBuilding("x", null, null, "Rock", true), Snapshot));
    }

    [Fact]
    public void The_box_starts_with_the_player_s_name_else_the_building_s_own()
    {
        var site = Site(Built) with { Name = "Storage Chest" };

        Assert.Equal("Storage Chest", RenameWindow.Current(site));
        Assert.Equal("Bandages", RenameWindow.Current(site with { CustomName = "Bandages" }));
    }

    [Fact]
    public void The_command_names_the_site_at_the_tick_for_the_engine_to_clean()
    {
        var command = RenameWindow.Command(Built, "  Bandages ", 42);

        Assert.Equal(Built, command.Site);
        Assert.Equal("  Bandages ", command.Name);
        Assert.Equal(42, command.Tick);
        Assert.Equal("Bandages", RenameSite.Clean(command.Name));
        Assert.Null(RenameSite.Clean(RenameWindow.Command(Built, "   ", 0).Name));
    }

    static UiSelectedBuilding Selected(string site, bool owned = true) => new(site, "storage chest", site, "Storage Chest", owned);

    static BuildingSnapshot Site(string id) => new(id, "storage chest", default, default, 0, null, 0, 1, 1, [], true, false);

    [Fact]
    public void The_button_steps_aside_only_for_a_game_with_its_own_rename_dialog()
    {
        // The test assembly has no such type; the pinned engine lacks it until an upstream release brings it.
        Assert.False(RenameWindow.HasEngineButton(typeof(RenameTests).Assembly));
        Assert.Equal(typeof(Meitou.Game.Ui.UiRegistration).Assembly.GetType(RenameWindow.EngineDialog) is not null, RenameWindow.EngineHasButton);
    }
}
