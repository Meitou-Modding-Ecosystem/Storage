using GutenStructure.Localisation;
using Meitou.Data;
using Meitou.Data.Fcs;

namespace Storage.Records;

/// <summary>
/// The storehouse's BUILDING record (docs/storage.md "Storehouse"), made in the data phase: the imported granary model's look with the game's
/// General storage functionality, a large grid, and a place in the build menu from the start.
/// </summary>
public static class StorehouseRecords
{
    /// <summary>
    /// The game's General storage functionality: any item.
    /// </summary>
    public const string GeneralStorage = "2950-gamedata.base";

    /// <summary>
    /// The research every game starts with finished (<c>_Default Start</c>), whose <c>enable buildings</c> puts the storehouse in the build menu.
    /// </summary>
    public const string DefaultStart = "5359-gamedata.base";

    /// <summary>
    /// The storehouse's grid, in inventory cells: as wide and tall as a 1080-pixel screen shows beside a character's inventory.
    /// </summary>
    public const int GridWidth = 16, GridHeight = 12;

    /// <summary>
    /// How many times a stack in the storehouse is larger than in a character's inventory (<c>stackable bonus mult</c>): ten, so an item that does
    /// not stack elsewhere stacks to 10 and a stack of 20 holds 200.
    /// </summary>
    public const float StackMult = 10;

    /// <summary>
    /// The Building Materials the storehouse costs.
    /// </summary>
    public const int Materials = 40;

    /// <summary>
    /// The build menu category.
    /// </summary>
    public const string Category = "STORAGE";

    /// <summary>
    /// The build menu text.
    /// </summary>
    public static readonly string Description = ModText.Mark("An Edo-period granary roofed in salvaged metal: large general storage. Build it outdoors."
        + " Its haulers (up to three) gather the items its filters allow from around your outpost and run the hauling network you lay out in its Manage storehouse window (bottom-left panel button).");

    /// <summary>
    /// The storehouse record; null when the game has neither the imported look nor a General storage building to stand in for it.
    /// </summary>
    public static FcsRecord? Build(GameDatabase game) => Look(game) is { } look ? Storehouse(look) : null;

    /// <summary>
    /// Queues the storehouse and its unlocks: every start research gains it in <c>enable buildings</c> (a reference set adds that entry), and the
    /// Storehouse research unlocks it as a fallback.
    /// </summary>
    public static void Apply(Meitou.Modding.ModDataContext context)
    {
        if (Build(context.Data) is not { } storehouse) return;

        context.Apply(Functionality(context.Data));
        context.Apply(storehouse);
        context.Apply(Research(context.Data));
        foreach (string research in StartResearch(context.Data))
            context.Edit(research).References["enable buildings"] = [new FcsReference(Ids.Storehouse, 0, 0, 0)];
    }

    /// <summary>
    /// Every RESEARCH a new game can start with: <c>_Default Start</c> (a start that lists no research of its own gets it), and each research a
    /// start lists (a start that lists some, such as Freedom Seekers, gets only those), in string id order. The storehouse is unlocked by all of
    /// them, so it is in the build menu whatever start the player picked, in new games and in saves alike.
    /// </summary>
    public static List<string> StartResearch(GameDatabase game) =>
    [
        .. game.OfType(FcsRecordType.NewGameStartoff)
            .SelectMany(start => start.GetReferences("research"))
            .Select(link => link.TargetStringId)
            .Append(DefaultStart)
            .Distinct(StringComparer.Ordinal)
            .Where(id => game.Find(id) is { Type: FcsRecordType.Research })
            .Order(StringComparer.Ordinal),
    ];

    /// <summary>
    /// The Storehouse research's hours at the bench before the research rate: one, the least a research takes.
    /// </summary>
    public const int ResearchHours = 1;

    /// <summary>
    /// The research tree group the Storehouse research falls back to when no research unlocks a General storage building.
    /// </summary>
    public const string ResearchCategory = "Buildings";

    /// <summary>
    /// The Storehouse research: tech level 1, an hour, no cost and no requirements, so a game whose start finished no research that unlocks the
    /// storehouse (a mod that strips the start research) can still get it at any bench. Grouped with the research that unlocks a General storage.
    /// </summary>
    public static FcsRecord Research(GameDatabase game)
    {
        var record = RecordKit.New(Ids.StorehouseResearch, FcsRecordType.Research, ModText.Get("Storehouse"));
        record.Ints["level"] = 1;
        record.Ints["time"] = ResearchHours;
        record.Strings["category"] = StorageResearchCategory(game) ?? ResearchCategory;
        record.Strings["description"] = ModText.Get("Plans for a large general storage with haulers. Most starts already know them.");
        RecordKit.Links(record, "enable buildings", (Ids.Storehouse, 0, 0));
        return record;
    }

    /// <summary>
    /// The category of the first research (by string id) that unlocks a General storage building; null for none.
    /// </summary>
    static string? StorageResearchCategory(GameDatabase game) =>
        game.OfType(FcsRecordType.Research)
            .Where(r => r.GetReferences("enable buildings").Any(b => IsGeneralStorage(game, b.TargetStringId)))
            .OrderBy(r => r.StringId, StringComparer.Ordinal)
            .Select(r => r.GetString("category"))
            .FirstOrDefault(c => c.Length > 0);

    /// <summary>
    /// Whether <paramref name="id"/> is a BUILDING with General storage functionality.
    /// </summary>
    static bool IsGeneralStorage(GameDatabase game, string id) =>
        game.Find(id) is { Type: FcsRecordType.Building } building && building.GetReferences("functionality").Any(f => f.TargetStringId == GeneralStorage);

    /// <summary>
    /// The game's <c>function</c> number of a resource storage (BF_RESOURCE_STORAGE): the storages machine workers fetch their inputs from. General
    /// storage is 13 (BF_GENERAL_STORAGE), which the game fills but never fetches from.
    /// </summary>
    public const int ResourceStorageFunction = 2;

    /// <summary>
    /// The storehouse's FUNCTIONALITY record: General storage's (its name and fields, any item) as a resource storage, so a machine's workers fetch
    /// its inputs from the storehouse as from an ore or food storage, and the game's own haulers and workers put things in by its filters and Put
    /// priority (docs/storage.md "Storehouse"). Named General storage when the game has none to copy.
    /// </summary>
    public static FcsRecord Functionality(GameDatabase game)
    {
        var record = game.Find(GeneralStorage) is { } general
            ? RecordKit.Copy(general, Ids.StorehouseFunction, general.Name)
            : RecordKit.New(Ids.StorehouseFunction, FcsRecordType.BuildingFunctionality, "General storage");
        record.RecordType = FcsRecordType.BuildingFunctionality;
        record.Ints["function"] = ResourceStorageFunction;
        return record;
    }

    /// <summary>
    /// The storehouse record copied from <paramref name="look"/>.
    /// </summary>
    static FcsRecord Storehouse(GameRecord look)
    {
        var record = RecordKit.Copy(look, Ids.Storehouse, ModText.Get("Storehouse"), "functionality", "upgrades to", "produces", "limit inventory");
        RecordKit.Links(record, "functionality", (Ids.StorehouseFunction, 0, 0));
        record.Bools["has inventory"] = true;
        record.Bools["has lock"] = false;
        record.Bools["creates player town"] = true;

        // Nobody operates it: its haulers are a job of their own (the panel's Workers line reads "-", not General storage's 0/5).
        record.Ints["max operators"] = 0;
        record.Ints["storage size width"] = GridWidth;
        record.Ints["storage size height"] = GridHeight;
        record.Ints["itemtype limit"] = (int)FcsRecordType.Item;
        record.Floats["stackable bonus mult"] = StackMult;
        record.Strings["building category"] = Category;
        // Never the look's build menu group: copied from a stand-in look another mod put in a group (Forgotten Buildings groups the Storage Chest
        // as "General Storage Chest"), the storehouse would fold into that group behind its default member and seem missing from the menu.
        record.Strings["building group"] = "";
        record.Strings["Description"] = ModText.Get(Description);
        SetCost(record);
        return record;
    }

    /// <summary>
    /// Sets the build cost to <see cref="Materials"/> Building Materials, keeping the item the look's cost names.
    /// </summary>
    static void SetCost(FcsRecord record)
    {
        if (record.References.GetValueOrDefault("construction") is not { Count: > 0 } cost) return;

        record.References["construction"] = [.. cost.Take(1).Select(c => c with { Value0 = Materials })];
    }

    /// <summary>
    /// The imported look (docs/structures.md); else the first General storage BUILDING by string id, so tools and tests without the deployed model
    /// still get a storehouse; null for neither.
    /// </summary>
    internal static GameRecord? Look(GameDatabase game) =>
        game.Find(Ids.StorehouseLook) is { Type: FcsRecordType.Building } own
            ? own
            : game.OfType(FcsRecordType.Building)
                .Where(b => b.GetReferences("functionality").Any(f => f.TargetStringId == GeneralStorage))
                .OrderBy(b => b.StringId, StringComparer.Ordinal)
                .FirstOrDefault();
}
