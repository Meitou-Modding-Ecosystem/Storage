using System.Globalization;
using System.Numerics;
using System.Reflection;
using GutenStructure.Localisation;
using Meitou.Game.Ui;
using Storage.Holds;

namespace Storage.Ui;

/// <summary>
/// A machine's production hold on its panel (docs/storage.md "Production holds"): Pause at and Resume at bars under Condition (the outpost's stock
/// of the item against the pause amount, the resume amount against it). Where the engine's bars take a click and - / + buttons
/// (<see cref="BarControls"/>) a click opens the window and the buttons step the amount; on an older Meitou a Production hold button opens it. The
/// window has Pause at and Resume at boxes (blank: off); SET (or Enter) sends <see cref="SetHoldCommand"/>; Cancel, Esc or a click outside changes
/// nothing. Host thread.
/// </summary>
public sealed class HoldWindow(Func<HoldsView?> holds, Func<bool> hooked)
{
    /// <summary>
    /// The window's size in design units (<see cref="WindowZoom"/>: grown with the player's text).
    /// </summary>
    const float Width = 440, Height = 214, Margin = 16;

    /// <summary>
    /// This frame's zoom.
    /// </summary>
    WindowZoom _zoom = new(1, 1, false, false);

    /// <summary>
    /// The button's tooltip.
    /// </summary>
    public static readonly string Tooltip = ModText.Mark("Stop making an item once the outpost holds enough of it, and start again when the stock runs low.");

    /// <summary>
    /// The button's tooltip on a Meitou without the engine's production hold hook.
    /// </summary>
    public static readonly string NoHookTooltip = ModText.Mark("Needs a newer Meitou: this version cannot pause a machine, so the hold is kept but nothing pauses.");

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
    /// The machine's site when the selected building is a machine of the player's that takes a hold; null otherwise.
    /// </summary>
    string? HoldableOf(UiBuildingContext context) =>
        context.Building is { Owned: true, SiteId: { } site } && holds() is { } system && system.Holdable(site) ? site : null;

    /// <summary>
    /// The Production hold button, only where the bars cannot be clicked.
    /// </summary>
    IEnumerable<UiBuildingAction> Lines(UiBuildingContext context)
    {
        if (BarControls.Clickable || HoldableOf(context) is not { } site) return [];

        return [new UiBuildingAction(ModText.Get("Production hold"), ModText.Get(hooked() ? Tooltip : NoHookTooltip), () => Open(site, context))];
    }

    /// <summary>
    /// The Pause at and Resume at bars of a machine that takes a hold: Pause at fills with the stock toward the amount ("(paused)" in its name
    /// while production waits), Resume at with its amount against Pause at; Off without one.
    /// </summary>
    IEnumerable<UiBuildingRow> Rows(UiBuildingContext context)
    {
        if (HoldableOf(context) is not { } site) return [];

        var view = holds()?.Of(site);
        int? until = view?.MakeUntil, at = view?.ResumeAt;
        string tip = !hooked() ? ModText.Get(NoHookTooltip)
            : BarControls.Clickable ? ModText.Get(Tooltip) + " " + ModText.Get(BarControls.Hint)
            : ModText.Get(Tooltip);
        var pause = new UiBuildingRow(view is { Paused: true } ? ModText.Get("Pause at (paused)") : ModText.Get("Pause at"), Fill(view?.Stock ?? 0, until),
            until is null ? ModText.Get("Off") : $"{view?.Stock ?? 0}/{until}", tip);
        var resume = new UiBuildingRow(ModText.Get("Resume at"), Fill(at ?? 0, until), at?.ToString(CultureInfo.InvariantCulture) ?? ModText.Get("Off"), tip);

        return
        [
            BarControls.With(pause, () => Open(site, context), d => Step(context, site, until, at, resume: false, d)),
            BarControls.With(resume, () => Open(site, context), d => Step(context, site, until, at, resume: true, d)),
        ];
    }

    /// <summary>
    /// A bar's fill: <paramref name="amount"/> over the pause amount, empty while it is off.
    /// </summary>
    public static float Fill(int amount, int? until) => until is > 0 ? Math.Clamp(amount / (float)until, 0, 1) : until == 0 ? 1 : 0;

    /// <summary>
    /// A - or + press on a bar: sends the stepped amounts.
    /// </summary>
    static void Step(UiBuildingContext context, string site, int? until, int? at, bool resume, int delta)
    {
        var (u, a) = Stepped(until, at, resume, delta);
        if (u == until && a == at) return;

        context.Enqueue(new SetHoldCommand(site, u, a) { Tick = context.Tick });
    }

    /// <summary>
    /// The amounts after a step of <paramref name="delta"/> on the Pause at bar or (<paramref name="resume"/>) the Resume at bar: below 0 turns it
    /// off, a + on Off starts at the step, Resume at needs Pause at and stays below it.
    /// </summary>
    public static (int? Until, int? At) Stepped(int? until, int? at, bool resume, int delta)
    {
        if (!resume) until = StepAmount(until, delta);
        else if (until is not null) at = StepAmount(at, delta);

        if (until is null) return (null, null);
        if (at >= until) at = until > 0 ? until - 1 : null;
        return (until, at);
    }

    /// <summary>
    /// One amount stepped: Off and + starts at the step, below 0 is Off, at most <see cref="HoldRule.MaxAmount"/>.
    /// </summary>
    static int? StepAmount(int? amount, int delta)
    {
        int next = (amount ?? (delta > 0 ? 0 : -1)) + delta;
        return next < 0 ? null : Math.Min(next, HoldRule.MaxAmount);
    }

    /// <summary>
    /// Opens the window on <paramref name="site"/> with its current settings.
    /// </summary>
    internal void Open(string site, UiBuildingContext panel)
    {
        var rule = holds()?.Of(site);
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

        var root = new UiNode("hold") { Pickable = false, Layer = UiOverlayLayer.Popup };
        root.Children.Add(new UiNode("hold-backdrop", UiNodeKind.Button) { Style = _dim, Action = _cancel });
        _zoom = WindowZoom.Of(frame, Width, Height);
        var panel = new UiNode("hold-panel") { Placement = _zoom.Centred(Width, Height), Style = _panel };
        panel.Children.Add(Text("hold-title", ModText.Get("PRODUCTION HOLD"), _title, 12));
        string hint = hooked() ? ModText.Get("Leave Resume at blank to start again just below Pause at.") : ModText.Get(NoHookTooltip);
        panel.Children.Add(Text("hold-hint", hint, _label, 40));
        panel.Children.Add(Field("hold-until", ModText.Get("Pause at"), _until, _typeUntil, 76, _focus));
        panel.Children.Add(Field("hold-at", ModText.Get("Resume at"), _at, _typeAt, 116, focus: false));
        _focus = false;
        float buttonWidth = 120;
        float top = Height - Margin - 30;
        panel.Children.Add(Button("hold-ok", ModText.Get("SET"), _accept, Width - Margin * 2 - buttonWidth * 2 - 10 + Margin, top, buttonWidth));
        panel.Children.Add(Button("hold-no", ModText.Get("CANCEL"), _cancel, Width - Margin - buttonWidth, top, buttonWidth));
        root.Children.Add(panel);
        return root;
    }

    /// <summary>
    /// A line of text across the window.
    /// </summary>
    UiNode Text(string id, string text, string style, float top) =>
        new(id, UiNodeKind.Label) { Placement = _zoom.At(Margin, top, Width - Margin * 2, 26), Style = style, Text = text };

    /// <summary>
    /// A labelled number box.
    /// </summary>
    UiNode Field(string id, string label, string text, string action, float top, bool focus)
    {
        var row = new UiNode(id) { Placement = _zoom.At(Margin, top, Width - Margin * 2, 30), Pickable = false };
        row.Children.Add(new UiNode(id + "-label", UiNodeKind.Label) { Placement = _zoom.At(0, 0, 130, 30), Style = _label, Text = label });
        row.Children.Add(new UiNode(id + "-box", UiNodeKind.TextBox)
        {
            Placement = _zoom.At(140, 0, 160, 30),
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
            Placement = _zoom.At(left, top, width, 30),
            Style = _button,
            Text = caption,
            Action = action,
        };
}

/// <summary>
/// The engine's clickable building panel bars (<c>UiBuildingRow.Press</c> and <c>Step</c>), found by reflection: on a Meitou without them the bars
/// only show state.
/// </summary>
public static class BarControls
{
    /// <summary>
    /// The bar's click.
    /// </summary>
    static readonly PropertyInfo? PressProperty = Find("Press", typeof(Action));

    /// <summary>
    /// The bar's - and + buttons.
    /// </summary>
    static readonly PropertyInfo? StepProperty = Find("Step", typeof(Action<int>));

    /// <summary>
    /// The bars' tooltip addition where they take clicks.
    /// </summary>
    public static readonly string Hint = ModText.Mark("Click the bar to type an amount; - and + change it by 1, Shift by 10.");

    /// <summary>
    /// Whether the running Meitou's bars take a click and - / + buttons.
    /// </summary>
    public static bool Clickable => PressProperty is not null && StepProperty is not null;

    /// <summary>
    /// <paramref name="row"/> with its click and steps where the bars take them; as it is otherwise.
    /// </summary>
    public static UiBuildingRow With(UiBuildingRow row, Action press, Action<int> step)
    {
        if (!Clickable) return row;

        PressProperty!.SetValue(row, press);
        StepProperty!.SetValue(row, step);
        return row;
    }

    /// <summary>
    /// A settable property of the bar type; null when it has none of that type.
    /// </summary>
    static PropertyInfo? Find(string name, Type type) =>
        typeof(UiBuildingRow).GetProperty(name) is { CanWrite: true } p && p.PropertyType == type ? p : null;
}
