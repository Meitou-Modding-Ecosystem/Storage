using Meitou.Data.Ui;
using Meitou.Game.Ui;
using Meitou.Simulation;
using Meitou.Simulation.Construction;
using Storage.Ui;

namespace Storage.Tests;

/// <summary>
/// The mod's windows sit on the overlay's Popup layer, so they are drawn over the HUD and take the clicks before the HUD's buttons under them.
/// </summary>
public sealed class WindowLayerTests
{
    const int ScreenWidth = 1280, ScreenHeight = 720;

    const string Site = "12-zone3.4-INGAME";

    [Fact]
    public void The_rename_window_takes_clicks_over_the_hud()
    {
        var rename = new RenameWindow();
        var host = Host(rename.Register);
        rename.Open(new BuildingSnapshot(Site, "storage chest", default, default, 0, null, 0, 1, 1, [], true, false), Panel());

        AssertOnPopup(Arrange(host));
    }

    [Fact]
    public void The_hold_window_takes_clicks_over_the_hud()
    {
        var hold = new HoldWindow(() => null, () => true);
        var host = Host(hold.Register);
        hold.Open(Site, Panel());

        AssertOnPopup(Arrange(host));
    }

    static void AssertOnPopup(IReadOnlyList<UiControl> controls)
    {
        Assert.NotEmpty(controls);
        Assert.All(controls, c => Assert.Equal(UiOverlayLayer.Popup, UiHost.LayerOf(c)));
    }

    static UiHost Host(Action<UiRegistration> register)
    {
        var host = new UiHost();
        host.Register(new Extension(register));
        return host;
    }

    static UiBuildingContext Panel() =>
        new(new UiSelectedBuilding(Site, "storage chest", Site, "Storage Chest", true), WorldSnapshot.Empty, () => 0, _ => { });

    static IReadOnlyList<UiControl> Arrange(UiHost host) =>
        host.Arrange(UiMode.Meitou, ScreenWidth, ScreenHeight, new UiBindings(),
            new Dictionary<string, UiRect> { [UiSlots.Overlay] = new(0, 0, ScreenWidth, ScreenHeight) });

    /// <summary>
    /// An extension that registers one window, as the mod's interface does.
    /// </summary>
    sealed class Extension(Action<UiRegistration> register) : IUiExtension
    {
        public string Id => "storage.tests";

        public void Register(UiRegistration registration) => register(registration);
    }
}
