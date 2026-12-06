using System.Buffers.Binary;

namespace Storage.Tests;

/// <summary>
/// The Steam Workshop preview (docs/steam-workshop.md step 2): <c>Storage/preview.png</c>, square and under Steam's 1 MB limit.
/// </summary>
public sealed class PreviewTests
{
    [Fact]
    public void The_workshop_preview_is_a_square_png_under_one_megabyte()
    {
        byte[] bytes = File.ReadAllBytes(PreviewPath());

        Assert.True(bytes.Length < 1024 * 1024, $"{bytes.Length} bytes is over Steam's 1 MB preview limit.");
        Assert.Equal([0x89, (byte)'P', (byte)'N', (byte)'G'], bytes[..4]);
        int width = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16, 4));
        int height = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20, 4));
        Assert.Equal(width, height);
    }

    /// <summary>
    /// The preview: <c>Storage/preview.png</c> under the first folder above the test's output that has a README.md.
    /// </summary>
    static string PreviewPath()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "README.md"))) return Path.Combine(dir.FullName, "Storage", "preview.png");

        throw new FileNotFoundException("No README.md above " + AppContext.BaseDirectory);
    }
}
