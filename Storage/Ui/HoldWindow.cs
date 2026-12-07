using System.Globalization;
using System.Numerics;
using Meitou.Game.Ui;
using Storage.Holds;

namespace Storage.Ui;

/// <summary>
/// A machine's production hold on its panel (docs/storage.md "Production holds"): a Make until bar under Condition (the outpost's stock of the item
/// against the amount), a Production hold button, and its window with Make until and Resume at boxes (blank: off). SET (or Enter) sends
/// <see cref="SetHoldCommand"/>; Cancel, Esc or a click outside changes nothing. Host thread.
/// </summary>
public sealed class HoldWindow(Func<HoldSystem?> holds, Func<bool> hooked)
{
    /// <summary>
    /// The window's size, pixels.
    /// </summary>
    const float Width = 440, Height = 214, Margin = 16;

    /// <summary>
    /// The button's tooltip.
    /// </summary>
    public const string Tooltip = "Stop making an item once the outpost holds enough of it, and start again when the stock runs low.";

    /// <summary>
    /// The button's tooltip on a Meitou without the engine's production hold hook.
    /// </summary>
    public const string NoHookTooltip = "Needs a newer Meitou: this version cannot pause a machine, so the hold is kept but nothing pauses.";

    /// <summary>
    /// The machine being set and the panel context it was opened from; null while closed.
    /// </summary>
    (string Site, UiBuildingContext Panel)? _open;

    /// <summary>
    /// The boxes' texts.
    /// </summary>
    string _until = "", _at = "";

    /// <summary>
    /// Whether the first box still has to take the keys (the first frame after opening).
    /// </summary>
    bool _focus;

    /// <summary>
    /// The registered styles and actions.
    /// </summary>
    string _dim = "", _panel = "", _title = "", _label = "", _field = "", _button = "", _typeUntil = "", _typeAt = "", _accept = "", _cancel = "";

    /// <summary>
    /// Whether the window is open.
    /// </summary>
    public bool IsOpen => _open is not null;

    /// <summary>
    /// Registers the panel bar and button, the window's styles, actions and control in the HUD's overlay.
    /// </summary>
    public void Register(UiRegistration registration)
    {
        registration.AddBuildingActions(Lines);
        registration.AddBuildingRows(Rows);
        _dim = registration.RegisterStyle("hold-dim", new UiStyle { Background = new Vector4(0, 0, 0, 0.35f) });
        _panel = registration.RegisterStyle("hold-panel", new UiStyle { Background = new Vector4(0.07f, 0.07f, 0.06f, 0.97f) });
        _title = registration.RegisterStyle("hold-title", new UiStyle
        {
            Text = new Vector4(0.95f, 0.85f, 0.55f, 1),
            TextScale = 1.1f,
            TextAlign = "Left VCenter",
        });
        _label = registration.RegisterStyle("hold-label", new UiStyle { Text = new Vector4(0.9f, 0.88f, 0.8f, 1), TextAlign = "Left VCenter" });
        _field = registration.RegisterStyle("hold-field", new UiStyle { Background = new Vector4(0.16f, 0.15f, 0.12f, 1) });
        _button = registration.RegisterStyle("hold-button", new UiStyle
        {
            Background = new Vector4(0.24f, 0.21f, 0.16f, 1),
            Hover = new Vector4(0.36f, 0.31f, 0.22f, 1),
            Text = new Vector4(0.95f, 0.92f, 0.85f, 1),
            TextAlign = "Center",
        });
        _typeUntil = registration.RegisterAction("hold-type-until", c => Typed(c, until: true));
        _typeAt = registration.RegisterAction("hold-type-at", c => Typed(c, until: false));
        _accept = registration.RegisterAction("hold-accept", _ => Accept());
        _cancel = registration.RegisterAction("hold-cancel", _ => Close());
        string control = registration.RegisterControl("hold", Window);
        registration.Contribute(UiSlots.Overlay, frame => frame.CreateControl(control), order: 31);
    }

    /// <summary>
    /// Closes the window without changing the hold.
    /// </summary>
    public void Close() => _open = null;

    /// <summary>
    /// The amount a box's text sets: a whole number, else null (off).
    /// </summary>
    public static int? Amount(string text) =>
        int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) && value >= 0
            ? Math.Min(value, HoldRule.MaxAmount)
            : null;

    /// <summary>
    /// The Make until bar's number column: the stock against the amount, and the resume amount when there is one.
    /// </summary>
    public static string Value(HoldView view) =>
        view.ResumeAt is { } at ? $"{view.Stock}/{view.MakeUntil} (from {at})" : $"{view.Stock}/{view.MakeUntil}";

    /// <summary>
    /// The machine's site when the selected building is a machine of the player's that takes a hold; null otherwise.
    /// </summary>
    string? HoldableOf(UiBuildingContext context) =>
        context.Building is { Owned: true, SiteId: { } site } && holds() is { } system && system.Holdable(site) ? site : null;

    /// <summary>
    /// The Production hold button.
    /// </summary>
    IEnumerable<UiBuildingAction> Lines(UiBuildingContext context)
    {
        if (HoldableOf(context) is not { } site) return [];

        return [new UiBuildingAction("Production hold", hooked() ? Tooltip : NoHookTooltip, () => Open(site, context))];
    }

    /// <summary>
    /// The Make until bar of a held machine: the stock against the amount, "Paused" in its name while production waits.
    /// </summary>
    IEnumerable<UiBuildingRow> Rows(UiBuildingContext context)
    {
        if (HoldableOf(context) is not { } site || holds()?.Views.GetValueOrDefault(site) is not { MakeUntil: { } until } view) return [];

        string name = view.Paused ? "Make until (paused)" : "Make until";
        float fraction = until > 0 ? Math.Clamp(view.Stock / (float)until, 0, 1) : 1;
        return [new UiBuildingRow(name, fraction, Value(view), hooked() ? Tooltip : NoHookTooltip)];
    }

    /// <summary>
    /// Opens the window on <paramref name="site"/> with its current settings.
    /// </summary>
    void Open(string site, UiBuildingContext panel)
    {
        var rule = holds()?.Rule(site);
        _open = (site, panel);
        _until = rule?.MakeUntil?.ToString(CultureInfo.InvariantCulture) ?? "";
        _at = rule?.ResumeAt?.ToString(CultureInfo.InvariantCulture) ?? "";
        _focus = true;
    }

    /// <summary>
    /// A box's text changed, or Enter was pressed in it.
    /// </summary>
    void Typed(UiActionContext context, bool until)
    {
        if (context.Kind is not (UiEventKind.Text or UiEventKind.Submit)) return;

        if (until) _until = context.Text;
        else _at = context.Text;
        if (context.Kind == UiEventKind.Submit) Accept();
    }

    /// <summary>
    /// SET: sends the amounts and closes.
    /// </summary>
    void Accept()
    {
        if (_open is not { } open) return;

        open.Panel.Enqueue(new SetHoldCommand(open.Site, Amount(_until), Amount(_at)) { Tick = open.Panel.Tick });
        Close();
    }

    /// <summary>
    /// The window this frame.
    /// </summary>
    UiNode Window(UiFrameContext frame)
    {
        if (!IsOpen) return new UiNode("hold") { Visible = false };

        var root = new UiNode("hold") { Pickable = false };
        root.Children.Add(new UiNode("hold-backdrop", UiNodeKind.Button) { Style = _dim, Action = _cancel });
        var placement = new UiPlacement(Width, Height, Left: new UiLength(-Width / 2, 0.5f), Top: new UiLength(-Height / 2, 0.5f));
        var panel = new UiNode("hold-panel") { Placement = placement, Style = _panel };
        panel.Children.Add(Text("hold-title", "PRODUCTION HOLD", _title, 12));
        panel.Children.Add(Text("hold-hint", hooked() ? "Leave Resume at blank to start again just below Make until." : NoHookTooltip, _label, 40));
        panel.Children.Add(Field("hold-until", "Make until", _until, _typeUntil, 76, _focus));
        panel.Children.Add(Field("hold-at", "Resume at", _at, _typeAt, 116, focus: false));
        _focus = false;
        float buttonWidth = 120;
        float top = Height - Margin - 30;
        panel.Children.Add(Button("hold-ok", "SET", _accept, Width - Margin * 2 - buttonWidth * 2 - 10 + Margin, top, buttonWidth));
        panel.Children.Add(Button("hold-no", "CANCEL", _cancel, Width - Margin - buttonWidth, top, buttonWidth));
        root.Children.Add(panel);
        return root;
    }

    /// <summary>
    /// A line of text across the window.
    /// </summary>
    static UiNode Text(string id, string text, string style, float top) =>
        new(id, UiNodeKind.Label) { Placement = new UiPlacement(Width - Margin * 2, 26, Left: Margin, Top: top), Style = style, Text = text };

    /// <summary>
    /// A labelled number box.
    /// </summary>
    UiNode Field(string id, string label, string text, string action, float top, bool focus)
    {
        var row = new UiNode(id) { Placement = new UiPlacement(Width - Margin * 2, 30, Left: Margin, Top: top), Pickable = false };
        row.Children.Add(new UiNode(id + "-label", UiNodeKind.Label) { Placement = new UiPlacement(130, 30), Style = _label, Text = label });
        row.Children.Add(new UiNode(id + "-box", UiNodeKind.TextBox)
        {
            Placement = new UiPlacement(160, 30, Left: 140),
            Style = _field,
            Text = text,
            MaxLength = 6,
            Action = action,
            Focus = focus,
        });
        return row;
    }

    /// <summary>
    /// A button of the window.
    /// </summary>
    UiNode Button(string id, string caption, string action, float left, float top, float width) =>
        new(id, UiNodeKind.Button)
        {
            Placement = new UiPlacement(width, 30, Left: left, Top: top),
            Style = _button,
            Text = caption,
            Action = action,
        };
}
