using System.Numerics;
using Meitou.Simulation;

namespace Storage.Multiplayer;

/// <summary>
/// The pieces the mod's commands and snapshot view are written with (docs/storage.md "Multiplayer"), each read back in the order it was written.
/// </summary>
public static class Wire
{
    /// <summary>
    /// The most entries one list on the wire may hold: a guard against a damaged or hostile payload.
    /// </summary>
    public const int MaxEntries = 1 << 20;

    /// <summary>
    /// Writes a character id.
    /// </summary>
    public static void Write(this BinaryWriter w, CharacterId id)
    {
        w.Write(id.Slot);
        w.Write(id.Generation);
    }

    /// <summary>
    /// Reads a character id.
    /// </summary>
    public static CharacterId ReadId(this BinaryReader r) => new(r.ReadInt32(), r.ReadInt32());

    /// <summary>
    /// Writes a point.
    /// </summary>
    public static void Write(this BinaryWriter w, Vector3 point)
    {
        w.Write(point.X);
        w.Write(point.Y);
        w.Write(point.Z);
    }

    /// <summary>
    /// Reads a point.
    /// </summary>
    public static Vector3 ReadPoint(this BinaryReader r) => new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());

    /// <summary>
    /// Writes a number that may be missing.
    /// </summary>
    public static void WriteMaybe(this BinaryWriter w, int? value)
    {
        w.Write(value.HasValue);
        if (value is { } v) w.Write(v);
    }

    /// <summary>
    /// Reads a number that may be missing.
    /// </summary>
    public static int? ReadMaybeInt(this BinaryReader r) => r.ReadBoolean() ? r.ReadInt32() : null;

    /// <summary>
    /// Writes a list, each item by <paramref name="item"/>.
    /// </summary>
    public static void WriteList<T>(this BinaryWriter w, IReadOnlyCollection<T> list, Action<BinaryWriter, T> item)
    {
        w.Write(list.Count);
        foreach (var entry in list) item(w, entry);
    }

    /// <summary>
    /// Reads a list <see cref="WriteList"/> wrote, each item by <paramref name="item"/>.
    /// </summary>
    public static List<T> ReadList<T>(this BinaryReader r, Func<BinaryReader, T> item)
    {
        int count = Count(r);
        var list = new List<T>(Math.Min(count, 1024));
        for (int k = 0; k < count; k++) list.Add(item(r));

        return list;
    }

    /// <summary>
    /// Reads a list's length; throws on one no writer makes.
    /// </summary>
    public static int Count(BinaryReader r)
    {
        int count = r.ReadInt32();
        if (count is < 0 or > MaxEntries) throw new InvalidDataException($"A list of {count} entries.");

        return count;
    }
}
