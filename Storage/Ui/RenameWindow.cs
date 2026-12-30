using System.Numerics;
using GutenStructure.Localisation;
using Meitou.Game.Ui;
using Meitou.Simulation;
using Meitou.Simulation.Construction;

namespace Storage.Ui;

/// <summary>
/// The Rename button on the panel of every building the player built, and its name box (docs/storage.md "Building names"): RENAME (or Enter)
/// sends the engine's <see cref="RenameSite"/>, which the panel title, inventory titles and job list then show and the save keeps; Cancel, Esc or a
/// click outside changes nothing; an empty name gives back the building's own. The game keeps the command and the name but has no button for it.
/// Host thread.
/// </summary>
public sealed class RenameWindow
{
    /// <summary>
    /// The window's size in design units (<see cref="WindowZoom"/>: grown with the player's text).
    /// </summary>
    const float Width = 440, Height = 150, Margin = 16;

    /// <summary>
    /// This frame's zoom.
    /// </summary>
    WindowZoom _zoom = new(1, 1, false, false);

    /// <summary>
    /// The Rename button's tooltip.
    /// </summary>
    public static readonly string Tooltip = ModText.Mark("Give the building a name of your own, shown on its panel, its inventory and the jobs that use it.");

    /// <summary>
    /// The engine's own Rename dialog type (MeitouClientSandbox fork 39a1490b8, upstream next); a game that has it shows its own Rename button.
    /// </summary>
    public const string EngineDialog = "Meitou.Game.Building.RenameBuildingDialog";

    /// <summary>
    /// Whether the running game has its own Rename button, looked up once by name so the mod runs on a Meitou without it.
    /// </summary>
    public static readonly bool EngineHasButton = HasEngineButton(typeof(UiRegistration).Assembly);

    /// <summary>
    /// Whether <paramref name="game"/> (the Meitou.Game assembly) has the engine's Rename dialog.
    /// </summary>
    public static bool HasEngineButton(System.Reflection.Assembly game) => game.GetType(EngineDialog) is not null;

    /// <summary>
    /// The building being renamed and the panel context it was opened from (its command queue and tick); null while closed.
    /// </summary>
    (string Site, UiBuildingContext Panel)? _open;

    /// <summary>
    /// The text in the box.
    /// </summary>
    string _text = "";

    /// <summary>
    /// Whether the box still has to take the keys (the first frame after opening).
    /// </summary>
    bool _focus;

    /// <summary>
    /// The registered styles and actions.
    /// </summary>
    string _dim = "", _panel = "", _title = "", _field = "", _button = "", _type = "", _accept = "", _cancel = "";

    /// <summary>
    /// Whether the window is open.
    /// </summary>
    public bool IsOpen => _open is not null;

    /// <summary>
    /// Registers the panel button, the window's styles, actions and control, above the other windows in the HUD's overlay.
    /// </summary>
    public void Register(UiRegistration registration)
    {
        registration.AddBuildingActions(Lines);
        _dim = registration.RegisterStyle("rename-dim", new UiStyle { Background = new Vector4(0, 0, 0, 0.35f) });
        _panel = registration.RegisterStyle("rename-panel", new UiStyle { Background = new Vector4(0.07f, 0.07f, 0.06f, 0.97f) });
        _title = registration.RegisterStyle("rename-title", new UiStyle
        {
            Text = new Vector4(0.95f, 0.85f, 0.55f, 1),
            TextScale = 1.1f,
            TextAlign = "Left VCenter",
        });
        _field = registration.RegisterStyle("rename-field", new UiStyle { Background = new Vector4(0.16f, 0.15f, 0.12f, 1) });
        _button = registration.RegisterStyle("rename-button", new UiStyle
        {
            Background = new Vector4(0.24f, 0.21f, 0.16f, 1),
            Hover = new Vector4(0.36f, 0.31f, 0.22f, 1),
            Text = new Vector4(0.95f, 0.92f, 0.85f, 1),
            TextAlign = "Center",
        });
        _type = registration.RegisterAction("rename-type", Typed);
        _accept = registration.RegisterAction("rename-accept", _ => Accept());
        _cancel = registration.RegisterAction("rename-cancel", _ => Close());
        string control = registration.RegisterControl("rename", Window);
        registration.Contribute(UiSlots.Overlay, frame => frame.CreateControl(control), order: 30);
    }

    /// <summary>
    /// Closes the window without renaming.
    /// </summary>
    public void Close() => _open = null;

    /// <summary>
    /// The Rename button: on a building the player built and owns, none otherwise, and none in a game with its own Rename button.
    /// </summary>
    IEnumerable<UiBuildingAction> Lines(UiBuildingContext context)
    {
        if (EngineHasButton || Renamable(context.Building, context.Snapshot) is not { } site) return [];

        return [new UiBuildingAction(ModText.Get("Rename"), ModText.Get(Tooltip), () => Open(site, context)).At(PanelOrder.Every)];
    }

    /// <summary>
    /// The selected building as the engine renames it: the player's own building, built by the player (not a town building it bought or repairs)
    /// and standing; null otherwise.
    /// </summary>
    public static BuildingSnapshot? Renamable(UiSelectedBuilding building, WorldSnapshot snapshot)
    {
        if (!building.Owned || building.SiteId is not { } id) return null;

        foreach (var site in snapshot.Buildings)
        {
            if (site.Id == id) return site is { LevelPlacement: null, Destroyed: false } ? site : null;
        }

        return null;
    }

    /// <summary>
    /// The name the box starts with: the player's name for the building, else its own.
    /// </summary>
    public static string Current(BuildingSnapshot site) => site.CustomName ?? site.Name;

    /// <summary>
    /// The command that names <paramref name="site"/> <paramref name="text"/> (the engine trims it, drops control characters, cuts it to
    /// <see cref="RenameSite.MaxLength"/> and clears the name when it is blank).
    /// </summary>
    public static RenameSite Command(string site, string text, long tick) => new(site, text) { Tick = tick };

    /// <summary>
    /// Opens the window on <paramref name="site"/>.
    /// </summary>
    internal void Open(BuildingSnapshot site, UiBuildingContext panel)
    {
        _open = (site.Id, panel);
        _text = Current(site);
        _focus = true;
    }

    /// <summary>
    /// The box's text changed, or Enter was pressed in it.
    /// </summary>
    void Typed(UiActionContext context)
    {
        if (context.Kind == UiEventKind.Submit)
        {
            _text = context.Text;
            Accept();
            return;
        }

        if (context.Kind == UiEventKind.Text) _text = context.Text;
    }

    /// <summary>
    /// RENAME: sends the name and closes.
    /// </summary>
    void Accept()
    {
        if (_open is not { } open) return;

        open.Panel.Enqueue(Command(open.Site, _text, open.Panel.Tick));
        Close();
    }

    /// <summary>
    /// The window this frame.
    /// </summary>
    UiNode Window(UiFrameContext frame)
    {
        if (!IsOpen) return new UiNode("rename") { Visible = false };

        var root = new UiNode("rename") { Pickable = false, Layer = UiOverlayLayer.Popup };
        root.Children.Add(new UiNode("rename-backdrop", UiNodeKind.Button) { Style = _dim, Action = _cancel });
        _zoom = WindowZoom.Of(frame, Width, Height);
        var panel = new UiNode("rename-panel") { Placement = _zoom.Centred(Width, Height), Style = _panel };
        panel.Children.Add(new UiNode("rename-title", UiNodeKind.Label)
        {
            Placement = _zoom.At(Margin, 12, Width - Margin * 2, 26),
            Style = _title,
            Text = ModText.Get("RENAME"),
        });
        panel.Children.Add(new UiNode("rename-box", UiNodeKind.TextBox)
        {
            Placement = _zoom.At(Margin, 50, Width - Margin * 2, 30),
            Style = _field,
            Text = _text,
            MaxLength = RenameSite.MaxLength,
            Action = _type,
            Focus = _focus,
        });
        _focus = false;
        float buttonWidth = 120, top = Height - Margin - 30;
        panel.Children.Add(Button("rename-ok", ModText.Get("RENAME"), _accept, Width - Margin * 2 - buttonWidth * 2 - 10 + Margin, top, buttonWidth));
        panel.Children.Add(Button("rename-no", ModText.Get("CANCEL"), _cancel, Width - Margin - buttonWidth, top, buttonWidth));
        root.Children.Add(panel);
        return root;
    }

    /// <summary>
    /// A button of the window.
    /// </summary>
    UiNode Button(string id, string caption, string action, float left, float top, float width) =>
        new(id, UiNodeKind.Button)
        {
            Placement = _zoom.At(left, top, width, 30),
            Style = _button,
            Text = caption,
            Action = action,
        };
}
