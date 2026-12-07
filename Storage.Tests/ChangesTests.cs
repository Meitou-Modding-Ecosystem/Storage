using System.Text.Json;
using Meitou.Content;
using Storage.Ui;

namespace Storage.Tests;

/// <summary>
/// The What's new window's rules (docs/storage.md "What's new"): when it shows, what it lists, and how it wraps a line.
/// </summary>
public sealed class ChangesTests
{
    static readonly CodeModVersion Current = V("0.1.23");

    static CodeModVersion V(string text) => CodeModVersion.TryParse(text, out var v) ? v : throw new ArgumentException(text);

    [Fact]
    public void The_newest_change_is_the_manifests_version()
    {
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "meitou.json")));
        Assert.Equal(manifest.RootElement.GetProperty("version").GetString(), Changes.All[0].Version);
    }

    [Fact]
    public void Every_change_has_a_version_and_lines_newest_first()
    {
        var versions = Changes.All.Select(c => V(c.Version)).ToList();

        Assert.All(Changes.All, c => Assert.NotEmpty(c.Lines));
        Assert.Equal(versions.OrderDescending(), versions);
        Assert.Equal(versions.Count, versions.Distinct().Count());
    }

    [Fact]
    public void It_shows_only_when_the_mod_is_newer_than_the_version_last_seen()
    {
        Assert.True(Changes.Shows("0.1.22", Current, playedBefore: false));
        Assert.False(Changes.Shows("0.1.23", Current, playedBefore: true));
        Assert.False(Changes.Shows("0.1.24", Current, playedBefore: true));

        // Nothing kept: a save with the mod's data means an older version was played; a new player gets no window.
        Assert.True(Changes.Shows("", Current, playedBefore: true));
        Assert.False(Changes.Shows("", Current, playedBefore: false));
    }

    [Fact]
    public void It_lists_the_releases_since_the_one_seen_newest_first()
    {
        Assert.Equal(["0.1.23", "0.1.22", "0.1.21", "0.1.20", "0.1.19", "0.1.18"], Changes.Since(V("0.1.17"), Current).Select(c => c.Version));
        Assert.Empty(Changes.Since(Current, Current));
        Assert.Equal(Changes.UnknownShows, Changes.Since(null, Current).Count);
    }

    [Fact]
    public void A_long_line_wraps_between_words()
    {
        var rows = WhatsNewWindow.Wrap("one two three four five", 9).ToList();

        Assert.Equal(["one two", "three", "four five"], rows);
        Assert.All(Changes.All.SelectMany(c => c.Lines).SelectMany(l => WhatsNewWindow.Wrap(l, WhatsNewWindow.WrapAt)),
            row => Assert.True(row.Length <= WhatsNewWindow.WrapAt || !row.Contains(' ')));
    }
}
