using Meitou.Modding;

namespace Storage;

/// <summary>
/// The player's settings (docs/storage.md "Settings"), shown under the mod's row on the Settings screen. Systems and the interface read
/// <see cref="Current"/>.
/// </summary>
public sealed class StorageSettings
{
    /// <summary>
    /// The settings in force: the registered object once the mod has loaded, defaults before (and in tests).
    /// </summary>
    public static StorageSettings Current { get; internal set; } = new();

    /// <summary>
    /// The default of <see cref="AccessMetres"/>.
    /// </summary>
    public const int DefaultAccessMetres = 100;

    /// <summary>
    /// The longest <see cref="AccessMetres"/>.
    /// </summary>
    public const int MaxAccessMetres = 500;

    /// <summary>
    /// How far from a storehouse a selected character may be and still open its inventory with a click, in metres.
    /// </summary>
    [Setting("Inventory reach (m)", Hint = "How far from a storehouse one of your selected people may stand and still open its inventory with a click.",
        Min = DefaultAccessMetres, Max = MaxAccessMetres, Step = 10)]
    public int AccessMetres { get; set; } = DefaultAccessMetres;

    /// <summary>
    /// Whether a storehouse's haulers pick up loose items lying within its range, for the network's nodes whose Pick up box is ticked (the
    /// storehouse's at first, only what its filters allow).
    /// </summary>
    [Setting("Haulers gather loose items", Hint = "Storehouse haulers pick up items lying on the ground within range for the storages whose Pick up box is ticked.")]
    public bool GatherGround { get; set; } = true;

    /// <summary>
    /// The default of <see cref="LooseReachMetres"/>.
    /// </summary>
    public const int DefaultLooseReachMetres = 100;

    /// <summary>
    /// How far from a storage whose Pick up box is ticked a loose item may lie and still be gathered into it, in metres.
    /// </summary>
    [Setting("Loose item reach (m)", Hint = "How far from a storage with Pick up ticked haulers go to gather loose items for it.", Min = 10,
        Max = 1500, Step = 10)]
    public int LooseReachMetres { get; set; } = DefaultLooseReachMetres;

    /// <summary>
    /// How large the Manage storehouse window is drawn, percent, on top of the size that fits the player's text (its − and + buttons set it,
    /// up to what fills the screen).
    /// </summary>
    [Setting("Storehouse window size (%)", Hint = "How large the Manage storehouse window is, on top of the size that fits your text. Its − and + buttons change it too.",
        Min = Ui.WindowZoom.MinSize, Max = Ui.WindowZoom.MaxSize, Step = Ui.WindowZoom.Step)]
    public int WindowSize { get; set; } = Ui.WindowZoom.DefaultSize;

    /// <summary>
    /// The mod version the player last saw the What's new window at (or started with), kept in <c>meitou.user.json</c>; empty before. Never
    /// shown on the settings page (<see cref="Hidden"/>).
    /// </summary>
    [Setting("What's new seen at", VisibleWhen = nameof(Hidden))]
    public string SeenVersion { get; set; } = "";

    /// <summary>
    /// Always false: hides <see cref="SeenVersion"/> from the settings page.
    /// </summary>
    public bool Hidden => false;
}
