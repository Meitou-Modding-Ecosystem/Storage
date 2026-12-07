using Storage.Holds;

namespace Storage.Tests;

/// <summary>
/// The production hold's rule and save (docs/storage.md "Production holds").
/// </summary>
public sealed class HoldTests
{
    static HoldRule Rule(int? until, int? at)
    {
        var rule = new HoldRule();
        rule.Set(until, at);
        return rule;
    }

    [Fact]
    public void Production_pauses_at_make_until_and_resumes_below_it_without_resume_at()
    {
        var rule = Rule(50, null);

        Assert.False(rule.Update("wheat", 49));
        Assert.True(rule.Update("wheat", 50));
        Assert.True(rule.Holds("wheat"));
        Assert.False(rule.Update("wheat", 50));
        Assert.True(rule.Update("wheat", 49));
        Assert.False(rule.Holds("wheat"));
    }

    [Fact]
    public void A_paused_item_waits_for_resume_at()
    {
        var rule = Rule(50, 20);
        rule.Update("wheat", 60);

        Assert.False(rule.Update("wheat", 21));
        Assert.True(rule.Holds("wheat"));
        Assert.True(rule.Update("wheat", 20));
        Assert.False(rule.Holds("wheat"));
    }

    [Fact]
    public void Resume_at_must_be_below_make_until_and_off_releases_everything()
    {
        var rule = Rule(50, 50);
        Assert.Null(rule.ResumeAt);

        rule.Update("wheat", 60);
        rule.Set(null, 10);
        Assert.False(rule.On);
        Assert.Empty(rule.Held);

        Assert.Equal(HoldRule.MaxAmount, Rule(int.MaxValue, null).MakeUntil);
    }

    [Fact]
    public void The_save_keeps_settings_and_paused_items()
    {
        var holds = new HoldSystem();
        using (var seed = new MemoryStream())
        {
            // Settings come in through the save here: a world is needed for the command.
            using var w = new BinaryWriter(seed, System.Text.Encoding.UTF8, leaveOpen: true);
            w.Write(HoldSystem.Version);
            w.Write(1);
            w.Write("farm");
            w.Write(50);
            w.Write(20);
            w.Write(1);
            w.Write("wheat");
            w.Flush();
            seed.Position = 0;
            holds.Read(seed);
        }

        using var stream = new MemoryStream();
        holds.Write(stream);
        stream.Position = 0;
        var loaded = new HoldSystem();
        loaded.Read(stream);

        Assert.True(loaded.Holds("farm", "wheat"));
        Assert.False(loaded.Holds("farm", "hemp"));
        Assert.Equal((50, 20), (loaded.Rule("farm")!.MakeUntil, loaded.Rule("farm")!.ResumeAt));
    }
}

/// <summary>
/// The production hold's panel texts and the engine hook lookup.
/// </summary>
public sealed class HoldPanelTests
{
    /// <summary>
    /// A context type that has the hook, as a newer Meitou's would.
    /// </summary>
    sealed class Hooked
    {
        public Func<Meitou.Simulation.World, string, string, bool>? Holds;

        public void AddProductionHold(Func<Meitou.Simulation.World, string, string, bool> holds) => Holds = holds;
    }

    [Fact]
    public void A_box_sets_a_whole_amount_and_blank_turns_it_off()
    {
        Assert.Equal(40, Storage.Ui.HoldWindow.Amount(" 40 "));
        Assert.Null(Storage.Ui.HoldWindow.Amount(""));
        Assert.Null(Storage.Ui.HoldWindow.Amount("-3"));
        Assert.Null(Storage.Ui.HoldWindow.Amount("ten"));
        Assert.Equal(HoldRule.MaxAmount, Storage.Ui.HoldWindow.Amount("9999999"));
    }

    [Fact]
    public void The_bar_shows_stock_against_the_amount()
    {
        Assert.Equal("25/50", Storage.Ui.HoldWindow.Value(new HoldView(50, null, "wheat", 25, false)));
        Assert.Equal("60/50 (from 20)", Storage.Ui.HoldWindow.Value(new HoldView(50, 20, "wheat", 60, true)));
    }

    [Fact]
    public void The_hook_is_found_only_where_the_engine_has_it()
    {
        Assert.NotNull(ProductionHook.Find(typeof(Hooked)));
        Assert.Equal(ProductionHook.Find(typeof(Meitou.Modding.ModContext)) is not null,
            typeof(Meitou.Modding.ModContext).GetMethod(ProductionHook.Method) is not null);
    }
}
