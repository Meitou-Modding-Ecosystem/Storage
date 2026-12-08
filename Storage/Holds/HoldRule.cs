namespace Storage.Holds;

/// <summary>
/// One machine's production hold, the player's Make until / Resume at (docs/storage.md "Production holds"): production of an item pauses once
/// the outpost holds <see cref="MakeUntil"/> of it and stays paused until the stock falls to <see cref="ResumeAt"/> (without one, below
/// <see cref="MakeUntil"/>).
/// </summary>
public sealed class HoldRule
{
    /// <summary>
    /// The largest amount either setting takes.
    /// </summary>
    public const int MaxAmount = 999_999;

    /// <summary>
    /// The stock that pauses production (null: off, the machine works as the game's).
    /// </summary>
    public int? MakeUntil { get; private set; }

    /// <summary>
    /// The stock a paused item waits for before production resumes (null: it resumes below <see cref="MakeUntil"/>); always below
    /// <see cref="MakeUntil"/>.
    /// </summary>
    public int? ResumeAt { get; private set; }

    /// <summary>
    /// The items whose production is paused now, in ordinal order.
    /// </summary>
    public SortedSet<string> Held { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Whether the hold is on (<see cref="MakeUntil"/> set).
    /// </summary>
    public bool On => MakeUntil is not null;

    /// <summary>
    /// Whether production of <paramref name="item"/> is paused.
    /// </summary>
    public bool Holds(string? item) => item is not null && Held.Contains(item);

    /// <summary>
    /// Sets both settings: amounts clamped to 0..<see cref="MaxAmount"/>, a resume amount at or above the make amount (or without one) turned off.
    /// Turning the hold off releases every held item.
    /// </summary>
    public void Set(int? makeUntil, int? resumeAt)
    {
        MakeUntil = makeUntil is { } until ? Math.Clamp(until, 0, MaxAmount) : null;
        ResumeAt = resumeAt is { } at && MakeUntil is { } top && at < top ? Math.Max(0, at) : null;
        if (MakeUntil is null) Held.Clear();
    }

    /// <summary>
    /// Whether an item is paused at <paramref name="stock"/>, given whether it was: a free item pauses at <see cref="MakeUntil"/> or more; a paused
    /// one resumes at <see cref="ResumeAt"/> or less, or without it below <see cref="MakeUntil"/>.
    /// </summary>
    public bool Next(bool held, int stock)
    {
        if (MakeUntil is not { } until) return false;
        if (!held) return stock >= until;

        return ResumeAt is { } at ? stock > at : stock >= until;
    }

    /// <summary>
    /// Updates <paramref name="item"/>'s pause for <paramref name="stock"/> (<see cref="Next"/>); true when it changed.
    /// </summary>
    public bool Update(string item, int stock)
    {
        bool was = Held.Contains(item);
        bool now = Next(was, stock);
        if (now == was) return false;

        if (now) Held.Add(item);
        else Held.Remove(item);
        return true;
    }
}
