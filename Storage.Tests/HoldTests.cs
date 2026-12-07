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
    /// What a hold is asked, shaped like the engine's.
    /// </summary>
    public readonly record struct Ask(long Tick, string Site, string Item);

    /// <summary>
    /// A hold interface shaped like the engine's IProductionHold.
    /// </summary>
    public interface IHold : Meitou.Simulation.ITickSystem
    {
        bool Holds(Meitou.Simulation.World world, in Ask ask);
    }

    /// <summary>
    /// An interface that is not a hold: Holds takes no ask.
    /// </summary>
    public interface INotHold : Meitou.Simulation.ITickSystem
    {
        bool Holds(Meitou.Simulation.World world);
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
        Assert.Equal(typeof(IHold), ProductionHook.Fits(typeof(IHold)));
        Assert.Null(ProductionHook.Fits(typeof(INotHold)));
        Assert.Null(ProductionHook.Fits(null));
        Assert.Equal(typeof(Meitou.Simulation.World).Assembly.GetType(ProductionHook.Interface) is not null, ProductionHook.Find() is not null);
    }

    [Fact]
    public void The_run_time_hold_answers_for_the_site_and_item_asked()
    {
        var hold = (IHold)ProductionHook.Create(typeof(IHold), (site, item) => site == "well" && item == "water");

        Assert.True(hold.Holds(null!, new Ask(1, "well", "water")));
        Assert.False(hold.Holds(null!, new Ask(1, "well", "wheat")));
        Assert.False(hold.Holds(null!, new Ask(1, "bench", "water")));
    }

    [Fact]
    public void The_run_time_hold_has_no_tick_step_of_its_own()
    {
        var hold = ProductionHook.Create(typeof(IHold), (_, _) => true);

        hold.Schedule(null!);
        hold.SlowWorld(null!);
        var map = hold.GetType().GetInterfaceMap(typeof(Meitou.Simulation.ITickSystem));
        Assert.All(map.TargetMethods, m => Assert.Equal(typeof(Meitou.Simulation.ITickSystem), m.DeclaringType));
    }

    [Fact]
    public void The_engine_hold_answers_through_its_own_interface_where_it_has_one()
    {
        var hold = ProductionHook.Find();
        Assert.SkipWhen(hold is null, "this engine has no production hold hook");

        var system = ProductionHook.Create(hold!, (site, item) => site == "well" && item == "water");
        var method = hold!.GetMethod("Holds")!;
        var ask = method.GetParameters()[1].ParameterType.GetElementType()!;

        Assert.True((bool)method.Invoke(system, [null, Activator.CreateInstance(ask, 1L, "well", "water")])!);
        Assert.False((bool)method.Invoke(system, [null, Activator.CreateInstance(ask, 1L, "well", "wheat")])!);
    }
}
