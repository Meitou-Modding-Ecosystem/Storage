using Meitou.Content;
using Meitou.Data;
using Meitou.Data.Fcs;
using Storage.Records;
using Storage.Ui;

namespace Storage.Tests;

/// <summary>
/// The storehouse's BUILDING record as the data phase makes it (docs/storage.md "Storehouse"), and the What's new window's decision for a ready
/// world (docs/storage.md "What's new").
/// </summary>
public sealed class StorehouseRecordTests
{
    /// <summary>
    /// A database with General storage and one storage building using it, costing 5 of "plates", to stand in for the imported look.
    /// </summary>
    static GameDatabase Database()
    {
        var general = new FcsRecord { StringId = StorehouseRecords.GeneralStorage, Flags = 0x10, Name = "General storage", RecordType = FcsRecordType.Building };
        var crate = new FcsRecord { StringId = "10-test.mod", Flags = 0x10, Name = "Crate", RecordType = FcsRecordType.Building };
        crate.References["functionality"] = [new FcsReference(StorehouseRecords.GeneralStorage, 0, 0, 0)];
        crate.References["construction"] = [new FcsReference("plates", 5, 0, 0)];
        crate.Ints["max operators"] = 5;
        crate.Floats["stackable bonus mult"] = 1;
        var file = new FcsFile();
        file.Records.AddRange([general, crate]);
        var db = new GameDatabase();
        db.Apply(file, "test.mod");
        return db;
    }

    [Fact]
    public void The_storehouse_is_a_large_ten_times_stacking_general_storage_without_workers()
    {
        var record = StorehouseRecords.Build(Database())!;

        Assert.Equal(Ids.Storehouse, record.StringId);
        Assert.Equal(10f, record.Floats["stackable bonus mult"]);
        Assert.Equal(0, record.Ints["max operators"]);
        Assert.Equal((16, 12), (record.Ints["storage size width"], record.Ints["storage size height"]));
        Assert.Equal((int)FcsRecordType.Item, record.Ints["itemtype limit"]);
        Assert.True(record.Bools["has inventory"]);
        Assert.True(record.Bools["creates player town"]);
        Assert.Equal(StorehouseRecords.Category, record.Strings["building category"]);
        Assert.Equal(StorehouseRecords.GeneralStorage, Assert.Single(record.References["functionality"]).TargetStringId);
    }

    [Fact]
    public void The_storehouse_costs_forty_of_its_looks_building_material()
    {
        var cost = Assert.Single(StorehouseRecords.Build(Database())!.References["construction"]);

        Assert.Equal(("plates", StorehouseRecords.Materials), (cost.TargetStringId, cost.Value0));
    }

    [Fact]
    public void The_storehouse_never_joins_its_looks_build_menu_group()
    {
        // A stand-in look that another mod put in a group (Forgotten Buildings: the Storage Chest in "General Storage Chest").
        var db = Database();
        var change = new FcsRecord { StringId = "10-test.mod", Flags = 0x11, Name = "Crate", RecordType = FcsRecordType.Building };
        change.Strings["building group"] = "General Storage Chest";
        var file = new FcsFile();
        file.Records.Add(change);
        db.Apply(file, "grouping.mod");

        Assert.Equal("", StorehouseRecords.Build(db)!.Strings["building group"]);
    }

    [Fact]
    public void Every_start_research_unlocks_the_storehouse()
    {
        // A start with research of its own (as a mod's Freedom Seekers) never gets _Default Start, so its research must unlock the storehouse too.
        var db = Database();
        var defaultStart = new FcsRecord { StringId = StorehouseRecords.DefaultStart, Flags = 0x10, Name = "_Default Start", RecordType = FcsRecordType.Research };
        var seekers = new FcsRecord { StringId = "20-test.mod", Flags = 0x10, Name = "Seekers start", RecordType = FcsRecordType.Research };
        var start = new FcsRecord { StringId = "30-test.mod", Flags = 0x10, Name = "The Freedom Seekers", RecordType = FcsRecordType.NewGameStartoff };
        start.References["research"] = [new FcsReference("20-test.mod", 0, 0, 0), new FcsReference("missing-test.mod", 0, 0, 0)];
        var plain = new FcsRecord { StringId = "31-test.mod", Flags = 0x10, Name = "Wanderer", RecordType = FcsRecordType.NewGameStartoff };
        var file = new FcsFile();
        file.Records.AddRange([defaultStart, seekers, start, plain]);
        db.Apply(file, "starts.mod");

        Assert.Equal(["20-test.mod", StorehouseRecords.DefaultStart], StorehouseRecords.StartResearch(db));
    }

    [Fact]
    public void The_storehouse_research_is_a_free_level_one_unlock_beside_the_storage_research()
    {
        var research = StorehouseRecords.Research(Database());
        Assert.Equal(StorehouseRecords.ResearchCategory, research.Strings["category"]);

        // Grouped with the research that unlocks a General storage building.
        var db = Database();
        var crates = new FcsRecord { StringId = "40-test.mod", Flags = 0x10, Name = "Crates", RecordType = FcsRecordType.Research };
        crates.Strings["category"] = "Storage";
        crates.References["enable buildings"] = [new FcsReference("10-test.mod", 0, 0, 0)];
        var file = new FcsFile();
        file.Records.Add(crates);
        db.Apply(file, "research.mod");
        research = StorehouseRecords.Research(db);

        Assert.Equal((Ids.StorehouseResearch, FcsRecordType.Research), (research.StringId, research.RecordType));
        Assert.Equal("Storage", research.Strings["category"]);
        Assert.Equal((1, StorehouseRecords.ResearchHours), (research.Ints["level"], research.Ints["time"]));
        Assert.Equal(Ids.Storehouse, Assert.Single(research.References["enable buildings"]).TargetStringId);
        Assert.False(research.References.ContainsKey("cost"));
        Assert.False(research.References.ContainsKey("requirements"));
    }

    [Fact]
    public void No_storehouse_without_a_look_or_general_storage()
    {
        Assert.Null(StorehouseRecords.Build(new GameDatabase()));
    }

    static readonly CodeModVersion Current = CodeModVersion.TryParse("0.1.23", out var v) ? v : default;

    [Fact]
    public void A_player_updating_sees_the_window_and_it_keeps_the_version_when_closed()
    {
        var (shown, keep) = WhatsNewWindow.Plan("0.1.21", Current, fromSave: true, playedBefore: true);

        Assert.Equal(["0.1.23", "0.1.22"], shown.Select(c => c.Version));
        Assert.Null(keep);
    }

    [Fact]
    public void A_new_player_gets_no_window_and_starts_from_this_version()
    {
        var (fresh, keepFresh) = WhatsNewWindow.Plan("", Current, fromSave: false, playedBefore: false);
        Assert.Empty(fresh);
        Assert.Equal("0.1.23", keepFresh);

        // A save without the mod's data is a new player too.
        var (unplayed, keepUnplayed) = WhatsNewWindow.Plan("", Current, fromSave: true, playedBefore: false);
        Assert.Empty(unplayed);
        Assert.Equal("0.1.23", keepUnplayed);
    }

    [Fact]
    public void A_save_from_before_the_window_shows_the_newest_releases()
    {
        var (shown, keep) = WhatsNewWindow.Plan("", Current, fromSave: true, playedBefore: true);

        Assert.Equal(Changes.UnknownShows, shown.Count);
        Assert.Equal("0.1.23", shown[0].Version);
        Assert.Null(keep);
    }

    [Fact]
    public void Nothing_happens_once_this_version_was_seen()
    {
        var (shown, keep) = WhatsNewWindow.Plan("0.1.23", Current, fromSave: true, playedBefore: true);

        Assert.Empty(shown);
        Assert.Null(keep);
    }
}
