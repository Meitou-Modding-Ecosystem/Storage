using System.Numerics;
using Meitou.Content;
using Meitou.Game.Ui;
using Meitou.Modding;

namespace Storage.Ui;

/// <summary>
/// The What's new window (docs/storage.md "What's new"): once a game is ready, when the mod is newer than the version the player last saw it
/// at, it lists the releases since (<see cref="Changes"/>). The X in its top right, a click outside it or Esc closes it, and the version is then
/// kept as seen (<see cref="StorageSettings.SeenVersion"/>). A player new to the mod gets no window; the version is kept at once. Host thread.
/// </summary>
public sealed class WhatsNewWindow(Func<StorageSystem?> system, CodeModVersion current, Action<string> keepSeen)
{
    /// <summary>
    /// The window's size, pixels.
    /// </summary>
    const float Width = 620, Height = 440, Margin = 18;

    /// <summary>
    /// The system the decision was made for: one decision per world.
    /// </summary>
    StorageSystem? _decidedFor;

    /// <summary>
    /// The releases shown; empty while closed.
    /// </summary>
    List<Change> _shown = [];

    /// <summary>
    /// The registered styles and action.
    /// </summary>
    string _dim = "", _panel = "", _title = "", _head = "", _text = "", _close = "", _action = "";

    /// <summary>
    /// Whether the window is open.
    /// </summary>
    public bool IsOpen => _shown.Count > 0;

    /// <summary>
    /// Registers the window's styles, action and control, above the Manage storehouse window in the HUD's overlay.
    /// </summary>
    public void Register(UiRegistration registration)
    {
        _dim = registration.RegisterStyle("whats-new-dim", new UiStyle { Background = new Vector4(0, 0, 0, 0.45f) });
        _panel = registration.RegisterStyle("whats-new-panel", new UiStyle { Background = new Vector4(0.07f, 0.07f, 0.06f, 0.97f) });
        _title = registration.RegisterStyle("whats-new-title", Label(new Vector4(0.95f, 0.85f, 0.55f, 1), 1.15f));
        _head = registration.RegisterStyle("whats-new-head", Label(new Vector4(0.85f, 0.75f, 0.5f, 1), 1));
        _text = registration.RegisterStyle("whats-new-text", Label(new Vector4(0.92f, 0.92f, 0.88f, 1), 0.95f) with { TextAlign = "Left Top" });
        _close = registration.RegisterStyle("whats-new-close", new UiStyle
        {
            Background = new Vector4(0.24f, 0.21f, 0.16f, 1),
            Hover = new Vector4(0.36f, 0.31f, 0.22f, 1),
            Text = new Vector4(0.95f, 0.92f, 0.85f, 1),
            TextAlign = "Center",
        });
        _action = registration.RegisterAction("whats-new-close", _ => Close());
        string control = registration.RegisterControl("whats-new", Window);
        registration.Contribute(UiSlots.Overlay, frame => frame.CreateControl(control), order: 20);
    }

    /// <summary>
    /// Closes the window and keeps the version as seen.
    /// </summary>
    public void Close()
    {
        if (!IsOpen) return;

        _shown = [];
        keepSeen(current.ToString());
    }

    /// <summary>
    /// The window this frame; first, once a new world is ready, whether to open it.
    /// </summary>
    UiNode Window(UiFrameContext frame)
    {
        Decide();
        if (!IsOpen) return new UiNode("whats-new") { Visible = false };

        // The dim backdrop over the whole screen closes the window on a click; the panel on top of it takes its own clicks.
        var root = new UiNode("whats-new") { Pickable = false };
        root.Children.Add(new UiNode("whats-new-backdrop", UiNodeKind.Button) { Style = _dim, Action = _action });
        var placement = new UiPlacement(Width, Height, Left: new UiLength(-Width / 2, 0.5f), Top: new UiLength(-Height / 2, 0.5f));
        var panel = new UiNode("whats-new-panel") { Placement = placement, Style = _panel };
        panel.Children.Add(Text("whats-new-title", $"Storage {current}: what's new", Margin, 12, Width - Margin * 2 - 40, 28, _title));
        panel.Children.Add(new UiNode("whats-new-x", UiNodeKind.Button)
        {
            Placement = new UiPlacement(30, 28, Left: Width - Margin - 30, Top: 12),
            Style = _close,
            Text = "×",
            Action = _action,
        });

        var list = new UiNode("whats-new-list", UiNodeKind.ScrollView)
        {
            Placement = new UiPlacement(Width - Margin * 2, Height - 60 - Margin, Left: Margin, Top: 52),
            ScrollStep = 48,
        };
        float y = 0;
        int n = 0;
        foreach (var change in _shown)
        {
            list.Children.Add(Text($"whats-new-v{n}", change.Version, 0, y, Width - Margin * 2 - 20, 24, _head));
            y += 26;
            foreach (string line in change.Lines)
            {
                bool first = true;
                foreach (string row in Wrap(line, WrapAt))
                {
                    list.Children.Add(Text($"whats-new-l{n++}", (first ? "• " : "   ") + row, 8, y, Width - Margin * 2 - 30, 20, _text));
                    first = false;
                    y += 20;
                }

                y += 2;
            }

            y += 10;
            n++;
        }

        panel.Children.Add(list);
        root.Children.Add(panel);
        return root;
    }

    /// <summary>
    /// Once per world, when it is ready: opens the window if the mod is newer than the version last seen (or, none kept, if the save had the
    /// mod's data); otherwise keeps this version as seen, so a player new to the mod starts from it.
    /// </summary>
    void Decide()
    {
        if (system() is not { ReadyFrom: { } fromSave } sys || ReferenceEquals(sys, _decidedFor)) return;

        _decidedFor = sys;
        var (shown, keep) = Plan(StorageSettings.Current.SeenVersion, current, fromSave, sys.PlayedBefore);
        _shown = shown;
        if (keep is not null) keepSeen(keep);
    }

    /// <summary>
    /// What a ready world does with the window: the releases to show (empty: no window), and the version to keep as seen at once (null: none
    /// now; the window keeps it when it closes). <paramref name="seen"/> is the version kept (empty for none), <paramref name="fromSave"/> whether
    /// the world came from a save, <paramref name="playedBefore"/> whether that save had the mod's data.
    /// </summary>
    public static (List<Change> Shown, string? Keep) Plan(string seen, CodeModVersion current, bool fromSave, bool playedBefore)
    {
        if (Changes.Shows(seen, current, fromSave && playedBefore))
        {
            var shown = Changes.Since(CodeModVersion.TryParse(seen, out var last) ? last : null, current);
            if (shown.Count > 0) return (shown, null);
        }

        return ([], seen == current.ToString() ? null : current.ToString());
    }

    /// <summary>
    /// The most characters a row of a change holds (labels do not wrap by themselves).
    /// </summary>
    public const int WrapAt = 70;

    /// <summary>
    /// <paramref name="text"/> in rows of at most <paramref name="width"/> characters, broken between words (a longer word gets a row of its own).
    /// </summary>
    public static IEnumerable<string> Wrap(string text, int width)
    {
        var row = new System.Text.StringBuilder();
        foreach (string word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (row.Length > 0 && row.Length + 1 + word.Length > width)
            {
                yield return row.ToString();
                row.Clear();
            }

            if (row.Length > 0) row.Append(' ');
            row.Append(word);
        }

        if (row.Length > 0) yield return row.ToString();
    }

    /// <summary>
    /// A text node.
    /// </summary>
    static UiNode Text(string id, string text, float left, float top, float width, float height, string style) =>
        new(id, UiNodeKind.Label) { Placement = new UiPlacement(width, height, Left: left, Top: top), Style = style, Text = text };

    /// <summary>
    /// A label style.
    /// </summary>
    static UiStyle Label(Vector4 colour, float scale) => new() { Text = colour, TextScale = scale, TextAlign = "Left VCenter" };
}
