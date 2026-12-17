namespace Storage.Tests;

/// <summary>
/// The Steam Workshop description in <c>docs/workshop/description.txt</c>, which Workshop Watcher uploads with each release (docs/steam-workshop.md
/// "This mod's page"): steamcmd copies it into a VDF value as is and Steam keeps 8000 characters.
/// </summary>
public sealed class WorkshopPageTests
{
    #region Checks

    /// <summary>
    /// Longest description that still leaves room for the line Workshop Watcher adds.
    /// </summary>
    const int MaxDescriptionLength = 7900;

    [Fact]
    public void The_description_fits_in_a_VDF_value()
    {
        string text = Description();

        Assert.False(string.IsNullOrWhiteSpace(text), "The Workshop description is empty.");
        Assert.DoesNotContain('"', text);
        Assert.DoesNotContain('\\', text);
        Assert.True(text.Length <= MaxDescriptionLength, $"The Workshop description has {text.Length} characters.");
    }

    [Fact]
    public void The_description_leaves_the_MeitouClient_version_to_the_watcher()
    {
        // Workshop Watcher adds "Requires MeitouClient <floor> or newer." from meitou.json's gameVersion; a version written here goes stale.
        Assert.DoesNotMatch(@"Requires Meitou(Client)? \d", Description());
    }

    [Fact]
    public void Every_heading_in_the_description_is_closed()
    {
        string text = Description();

        Assert.Equal(CountOf(text, "[h1]"), CountOf(text, "[/h1]"));
        Assert.Equal(CountOf(text, "[h2]"), CountOf(text, "[/h2]"));
        Assert.Equal(CountOf(text, "[h3]"), CountOf(text, "[/h3]"));
    }

    /// <summary>
    /// How often a tag appears in a text.
    /// </summary>
    static int CountOf(string text, string tag) => text.Split(tag).Length - 1;

    #endregion

    #region Files

    /// <summary>
    /// The description's text, from the repo's <c>docs/workshop</c> folder: the first found walking up from the test's output folder.
    /// </summary>
    static string Description()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            string path = Path.Combine(dir.FullName, "docs", "workshop", "description.txt");
            if (File.Exists(path)) return File.ReadAllText(path);
        }

        throw new FileNotFoundException("No docs/workshop/description.txt above " + AppContext.BaseDirectory);
    }

    #endregion
}
