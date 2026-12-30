namespace Storage.Ui;

/// <summary>
/// The Manage storehouse window's zoom for one frame (docs/storage.md "Manage storehouse"): screen pixels per design unit, the player's size it
/// shows at, and whether − and + can change it. The window grows with the player's text (the engine draws text at the screen's size, never under
/// its least size, while the window's places are pixels), times the player's own size, and never past the screen.
/// </summary>
/// <param name="Scale">Screen pixels per design unit.</param>
/// <param name="Size">The player's size the window shows at (1: 100%): their chosen one, or less where the screen holds no more.</param>
/// <param name="CanShrink">Whether − makes it smaller.</param>
/// <param name="CanGrow">Whether + makes it larger: below the largest size and not yet filling the screen.</param>
public readonly record struct WindowZoom(float Scale, float Size, bool CanShrink, bool CanGrow)
{
    /// <summary>
    /// The smallest, default and largest player's size, and the step of − and +, percent.
    /// </summary>
    public const int MinSize = 50, DefaultSize = 100, MaxSize = 300, Step = 10;

    /// <summary>
    /// The most the text can widen the window by itself.
    /// </summary>
    const float MaxTextFactor = 4;

    /// <summary>
    /// The share of the screen's width and height the window may fill.
    /// </summary>
    const float ScreenShare = 0.98f;

    /// <summary>
    /// The zoom on a <paramref name="screenWidth"/> by <paramref name="screenHeight"/> pixel screen, for text drawn <paramref name="textFactor"/>
    /// times as wide as the design reckons (0 or not finite: not measured, then the screen's height over 1080 stands in) and the player's size
    /// <paramref name="size"/> (1: 100%).
    /// </summary>
    public static WindowZoom Of(float screenWidth, float screenHeight, float textFactor, float size)
    {
        float auto = textFactor > 0 && float.IsFinite(textFactor) ? textFactor : screenHeight / 1080;
        auto = Math.Clamp(float.IsFinite(auto) ? auto : 1, 1, MaxTextFactor);
        size = Math.Clamp(float.IsFinite(size) ? size : 1, MinSize / 100f, MaxSize / 100f);
        float fit = screenWidth > 0 && screenHeight > 0
            ? Math.Min(screenWidth * ScreenShare / ManageWindow.Width, screenHeight * ScreenShare / ManageWindow.Height)
            : float.PositiveInfinity;
        float wanted = auto * size;
        float scale = Math.Min(wanted, fit);
        return new WindowZoom(scale, scale / auto, size * 100 > MinSize + 0.5f, wanted < fit * 0.999f && size * 100 < MaxSize - 0.5f);
    }

    /// <summary>
    /// The player's size, percent, as the window shows it: a whole step.
    /// </summary>
    public int Percent => Math.Clamp((int)MathF.Round(Size * 100 / Step) * Step, MinSize, MaxSize);

    /// <summary>
    /// The size one press of − (<paramref name="steps"/> -1) or + (1) gives from <paramref name="percent"/>, within <see cref="MinSize"/> and
    /// <see cref="MaxSize"/>.
    /// </summary>
    public static int Stepped(int percent, int steps) => Math.Clamp(percent + steps * Step, MinSize, MaxSize);
}
