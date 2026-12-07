using System.Text.Json;
using Meitou.Content;

namespace Storage;

/// <summary>
/// One release's changes as players see them in the What's new window (docs/storage.md "What's new").
/// </summary>
public sealed record Change(string Version, IReadOnlyList<string> Lines);

/// <summary>
/// The mod's changes by version, newest first: add an entry to <c>changes.json</c> with each version bump that changes what players get.
/// </summary>
public static class Changes
{
    /// <summary>
    /// The most releases the window lists for a player whose last version is not known (a save that had the mod before the window existed).
    /// </summary>
    public const int UnknownShows = 5;

    /// <summary>
    /// Field names in <c>changes.json</c> are lower case.
    /// </summary>
    static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    /// <summary>
    /// Every release, newest first, read from the embedded <c>changes.json</c> (engine-update adds an entry when it bumps the version).
    /// </summary>
    public static readonly IReadOnlyList<Change> All = Load();

    /// <summary>
    /// Reads the embedded <c>changes.json</c>: an array of <c>{"version", "lines"}</c>, newest first.
    /// </summary>
    static List<Change> Load()
    {
        using var stream = typeof(Changes).Assembly.GetManifestResourceStream("Storage.changes.json")
            ?? throw new InvalidOperationException("changes.json is not embedded");
        var entries = JsonSerializer.Deserialize<List<Entry>>(stream, Json) ?? [];

        return [.. entries.Select(e => new Change(e.Version, e.Lines))];
    }

    /// <summary>
    /// One entry as stored in <c>changes.json</c>.
    /// </summary>
    sealed record Entry(string Version, List<string> Lines);

    /// <summary>
    /// The releases after <paramref name="seen"/> up to <paramref name="current"/>, newest first; with no <paramref name="seen"/>, the newest
    /// <see cref="UnknownShows"/>.
    /// </summary>
    public static List<Change> Since(CodeModVersion? seen, CodeModVersion current)
    {
        var shown = All.Where(c => CodeModVersion.TryParse(c.Version, out var v) && v.CompareTo(current) <= 0
            && (seen is not { } s || v.CompareTo(s) > 0));
        return seen is null ? [.. shown.Take(UnknownShows)] : [.. shown];
    }

    /// <summary>
    /// Whether the window shows: <paramref name="current"/> is newer than <paramref name="seen"/> (the version last shown, empty for none), or,
    /// with none, the player has the mod's data in the save they loaded (they played an older version before the window existed).
    /// </summary>
    public static bool Shows(string seen, CodeModVersion current, bool playedBefore)
    {
        if (CodeModVersion.TryParse(seen, out var last)) return current.CompareTo(last) > 0;

        return playedBefore;
    }
}
