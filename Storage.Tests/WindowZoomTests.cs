using Storage.Ui;

namespace Storage.Tests;

/// <summary>
/// The Manage storehouse window's zoom: it grows with the player's text and their own size, never past the screen, and its buttons stop there.
/// </summary>
public sealed class WindowZoomTests
{
    [Fact]
    public void Text_drawn_at_the_design_width_on_a_1080_screen_keeps_the_design_size()
    {
        var zoom = WindowZoom.Of(1920, 1080, 1, 1);

        Assert.Equal(1, zoom.Scale);
        Assert.Equal(100, zoom.Percent);
        Assert.True(zoom.CanShrink);
        Assert.True(zoom.CanGrow);
    }

    [Fact]
    public void Wider_text_widens_the_window_by_as_much()
    {
        var zoom = WindowZoom.Of(3840, 2160, 1.6f, 1);

        Assert.Equal(1.6f, zoom.Scale, 3);
        Assert.Equal(100, zoom.Percent);
    }

    [Fact]
    public void Narrower_text_never_shrinks_the_window_below_its_design()
    {
        Assert.Equal(1, WindowZoom.Of(1920, 1080, 0.8f, 1).Scale);
    }

    [Fact]
    public void Unmeasured_text_stands_in_with_the_screen_height()
    {
        Assert.Equal(1.5f, WindowZoom.Of(3000, 1620, 0, 1).Scale, 3);
        Assert.Equal(1, WindowZoom.Of(1920, 1080, float.NaN, 1).Scale);
    }

    [Fact]
    public void The_players_size_multiplies_the_text_fit()
    {
        var zoom = WindowZoom.Of(3840, 2160, 1.2f, 1.5f);

        Assert.Equal(1.8f, zoom.Scale, 3);
        Assert.Equal(150, zoom.Percent);
    }

    [Fact]
    public void The_window_never_grows_past_the_screen_and_plus_stops_there()
    {
        // The player's screenshot: 3322 by 1314 with text far wider than the design.
        var zoom = WindowZoom.Of(3322, 1314, 1.7f, 3);

        Assert.True(ManageWindow.Width * zoom.Scale <= 3322);
        Assert.True(ManageWindow.Height * zoom.Scale <= 1314);
        Assert.False(zoom.CanGrow);
        Assert.True(zoom.Percent < 300, "the size shown is what the screen holds, so − shrinks it at once");
    }

    [Fact]
    public void Minus_stops_at_the_smallest_size()
    {
        Assert.False(WindowZoom.Of(1920, 1080, 1, 0.5f).CanShrink);
        Assert.Equal(WindowZoom.MinSize, WindowZoom.Stepped(WindowZoom.MinSize, -1));
        Assert.Equal(WindowZoom.MaxSize, WindowZoom.Stepped(WindowZoom.MaxSize, 1));
        Assert.Equal(110, WindowZoom.Stepped(100, 1));
        Assert.Equal(90, WindowZoom.Stepped(100, -1));
    }

    [Fact]
    public void The_kit_draws_design_units_at_its_scale_and_text_at_its_zoom()
    {
        var keys = new WindowKeys("w", "t", "h", "x", "i", "b", "bt", "tb", "to", "r", "ro", "f", "c", "co", "ce", "cn", "wi", "p", "pl", "cb",
            "cw", "cl", "cd", "d", "a") { TextScales = new Dictionary<string, float> { ["x"] = 0.95f, ["bt"] = 0.9f } };
        var plain = new Kit(keys).Button("Go", "go", 10, 20, 100, 30);
        var kit = new Kit(keys, 2, 1.5f);
        var button = kit.Button("Go", "go", 10, 20, 100, 30);
        var label = kit.Label("Hello", 0, 0, 100, 20);
        var scroll = kit.Scroll("list", 5, 5, 200, 100);

        Assert.Null(plain.TextScale);
        Assert.Equal(new UiPlacementCheck(20, 40, 200, 60), UiPlacementCheck.Of(button));
        Assert.Equal(new UiPlacementCheck(10, 10, 400, 200), UiPlacementCheck.Of(scroll));
        Assert.Equal(0.9f * 1.5f, button.TextScale!.Value, 3);
        Assert.Equal(0.95f * 1.5f, label.TextScale!.Value, 3);
        Assert.Equal(96, scroll.ScrollStep);
    }

    [Fact]
    public void A_small_window_grows_with_the_text_and_stays_in_the_middle_of_the_screen()
    {
        // The Rename window (440 by 150) on the player's 3322 by 1314 screen with text 1.7 times as wide.
        var zoom = WindowZoom.Of(3322, 1314, 1.7f, 1, 440, 150);
        var window = zoom.Centred(440, 150);
        var box = zoom.At(16, 50, 408, 30);

        Assert.Equal(1.7f, zoom.Scale, 3);
        Assert.Equal(440 * 1.7f, window.Width.Pixels, 2);
        Assert.Equal(0.5f, window.Left.Fraction);
        Assert.Equal(-440 * 1.7f / 2, window.Left.Pixels, 2);
        Assert.Equal(16 * 1.7f, box.Left.Pixels, 2);
        Assert.Equal(408 * 1.7f, box.Width.Pixels, 2);
    }

    /// <summary>
    /// A node's placement in pixels.
    /// </summary>
    readonly record struct UiPlacementCheck(float Left, float Top, float Width, float Height)
    {
        public static UiPlacementCheck Of(Meitou.Game.Ui.UiNode node) =>
            new(node.Placement.Left.Pixels, node.Placement.Top.Pixels, node.Placement.Width.Pixels, node.Placement.Height.Pixels);
    }
}
