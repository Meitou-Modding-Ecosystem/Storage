using Meitou.Simulation;

namespace Storage;

/// <summary>
/// The factions people play (docs/storage.md "Multiplayer"): the host's, and in multiplayer every joined player's. The mod's storehouses, networks
/// and production holds work for any of them; <c>world.Player.Faction</c> alone is the host's only.
/// </summary>
public static class Played
{
    /// <summary>
    /// Whether <paramref name="faction"/> is a played faction.
    /// </summary>
    public static bool Faction(World world, int faction) =>
        faction >= 0 && (faction == world.Player.Faction || world.Players.Of(faction) is not null);
}
