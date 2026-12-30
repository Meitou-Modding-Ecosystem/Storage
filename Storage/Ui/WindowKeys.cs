using System.Numerics;
using Meitou.Game.Ui;

namespace Storage.Ui;

/// <summary>
/// The Manage storehouse window's registered styles and its one action, whose argument names what to do (<see cref="Kit.Args"/>).
/// </summary>
public sealed record WindowKeys(string Window, string Title, string Head, string Text, string Hint, string Bad, string Button, string Tab,
    string TabOn, string Row, string RowOn, string Field, string Card, string CardOn, string Cell, string CellOn, string Wire, string Popup,
    string PickUpLine, string CardBad, string CardWarn, string CardLoose, string CardDim, string Dim, string Action)
{
    /// <summary>
    /// Each registered style's text scale, by its key (a style not listed: 1).
    /// </summary>
    public IReadOnlyDictionary<string, float> TextScales { get; init; } = new Dictionary<string, float>(StringComparer.Ordinal);

    /// <summary>
    /// The text scale of style <paramref name="style"/> (null: the plain text's).
    /// </summary>
    public float TextScaleOf(string? style) => TextScales.GetValueOrDefault(style ?? Text, 1);

    /// <summary>
    /// Registers the styles and the action <paramref name="dispatch"/>.
    /// </summary>
    public static WindowKeys Register(UiRegistration registration, Action<UiActionContext> dispatch)
    {
        var scales = new Dictionary<string, float>(StringComparer.Ordinal);
        var recording = new StyleRecorder(registration, scales);
        return Registered(recording, dispatch) with { TextScales = scales };
    }

    /// <summary>
    /// Registers styles on <see cref="UiRegistration"/>, noting each one's text scale.
    /// </summary>
    sealed class StyleRecorder(UiRegistration registration, Dictionary<string, float> scales)
    {
        /// <summary>
        /// Registers <paramref name="style"/> as <paramref name="name"/>; its key.
        /// </summary>
        public string RegisterStyle(string name, UiStyle style)
        {
            string key = registration.RegisterStyle(name, style);
            scales[key] = style.TextScale;
            return key;
        }

        /// <summary>
        /// Registers the action; its key.
        /// </summary>
        public string RegisterAction(string name, Action<UiActionContext> dispatch) => registration.RegisterAction(name, dispatch);
    }

    /// <summary>
    /// The keys of the styles and the action, registered through <paramref name="r"/>.
    /// </summary>
    static WindowKeys Registered(StyleRecorder r, Action<UiActionContext> dispatch) => new(
        r.RegisterStyle("window", new UiStyle { Background = new Vector4(0.07f, 0.07f, 0.06f, 0.95f) }),
        r.RegisterStyle("title", LabelStyle(new Vector4(0.95f, 0.85f, 0.55f, 1), 1.15f)),
        r.RegisterStyle("head", LabelStyle(new Vector4(0.85f, 0.75f, 0.5f, 1), 1)),
        r.RegisterStyle("text", LabelStyle(new Vector4(0.92f, 0.92f, 0.88f, 1), 0.95f)),
        r.RegisterStyle("hint", LabelStyle(new Vector4(0.68f, 0.68f, 0.64f, 1), 0.85f)),
        r.RegisterStyle("bad", LabelStyle(new Vector4(0.95f, 0.45f, 0.4f, 1), 0.9f)),
        r.RegisterStyle("button", ButtonStyle(new Vector4(0.24f, 0.21f, 0.16f, 1))),
        r.RegisterStyle("tab", ButtonStyle(new Vector4(0.18f, 0.16f, 0.12f, 1))),
        r.RegisterStyle("tab-on", ButtonStyle(new Vector4(0.45f, 0.36f, 0.2f, 1))),
        r.RegisterStyle("row", Fill(new Vector4(0.11f, 0.105f, 0.09f, 1), new Vector4(0.17f, 0.15f, 0.12f, 1))),
        r.RegisterStyle("row-on", Fill(new Vector4(0.26f, 0.22f, 0.14f, 1), new Vector4(0.3f, 0.26f, 0.17f, 1))),
        // A text box's fill: the tab buttons' (Storage filters) brown hue, a step brighter so the box reads as a place to type.
        r.RegisterStyle("field", new UiStyle { Background = new Vector4(0.3f, 0.27f, 0.2f, 1), Text = new Vector4(0.95f, 0.95f, 0.9f, 1) }),
        r.RegisterStyle("card", Fill(new Vector4(0.2f, 0.25f, 0.3f, 1), new Vector4(0.26f, 0.32f, 0.38f, 1)) with { TextAlign = "Center" }),
        r.RegisterStyle("card-on", Fill(new Vector4(0.45f, 0.36f, 0.2f, 1), new Vector4(0.5f, 0.4f, 0.24f, 1)) with { TextAlign = "Center" }),
        r.RegisterStyle("cell", Fill(new Vector4(0.1f, 0.1f, 0.09f, 1), new Vector4(0.14f, 0.14f, 0.12f, 1))),
        r.RegisterStyle("cell-on", Fill(new Vector4(0.2f, 0.3f, 0.2f, 1), new Vector4(0.24f, 0.36f, 0.24f, 1))),
        r.RegisterStyle("wire", new UiStyle { Background = new Vector4(0.9f, 0.75f, 0.35f, 0.9f) }),
        r.RegisterStyle("popup", new UiStyle { Background = new Vector4(0.13f, 0.12f, 0.1f, 0.99f) }),
        r.RegisterStyle("pickup-line", new UiStyle { Background = new Vector4(0.85f, 0.18f, 0.15f, 1) }),
        // The flow grid's highlights: full (red), nothing to send (amber), unlinked (grey-violet, apart from the plain cards' blue).
        r.RegisterStyle("card-bad", Fill(new Vector4(0.55f, 0.14f, 0.12f, 1), new Vector4(0.62f, 0.18f, 0.15f, 1)) with { TextAlign = "Center" }),
        r.RegisterStyle("card-warn", Fill(new Vector4(0.55f, 0.4f, 0.1f, 1), new Vector4(0.62f, 0.46f, 0.13f, 1)) with { TextAlign = "Center" }),
        r.RegisterStyle("card-loose", Fill(new Vector4(0.33f, 0.26f, 0.4f, 1), new Vector4(0.4f, 0.32f, 0.47f, 1)) with { TextAlign = "Center" }),
        // A card the grid's search does not match: greyed out, a little lighter than the empty cells, with its text dimmed to match.
        r.RegisterStyle("card-dim", Fill(new Vector4(0.15f, 0.15f, 0.14f, 1), new Vector4(0.19f, 0.19f, 0.18f, 1)) with { TextAlign = "Center" }),
        r.RegisterStyle("dim", LabelStyle(new Vector4(0.42f, 0.42f, 0.4f, 1), 0.9f)),
        r.RegisterAction("act", dispatch));

    /// <summary>
    /// A label style in <paramref name="colour"/> at <paramref name="scale"/>.
    /// </summary>
    static UiStyle LabelStyle(Vector4 colour, float scale) => new() { Text = colour, TextScale = scale, TextAlign = "Left VCenter" };

    /// <summary>
    /// A button style on <paramref name="background"/>.
    /// </summary>
    static UiStyle ButtonStyle(Vector4 background) => new()
    {
        Background = background,
        Hover = new Vector4(0.36f, 0.31f, 0.22f, 1),
        Disabled = new Vector4(0.14f, 0.13f, 0.12f, 1),
        Text = new Vector4(0.95f, 0.92f, 0.85f, 1),
        TextAlign = "Center",
        TextScale = 0.9f,
    };

    /// <summary>
    /// A filled panel style with a hover colour.
    /// </summary>
    static UiStyle Fill(Vector4 background, Vector4 hover) => new()
    {
        Background = background,
        Hover = hover,
        Text = new Vector4(0.92f, 0.92f, 0.88f, 1),
        TextScale = 0.9f,
    };
}
