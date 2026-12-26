using StardewModdingAPI;
using StardewValley;

namespace UniversalLookup.Framework;

/// <summary>Gets player-friendly location names, filling in the ones the game has no display name for.</summary>
internal static class LocationNames
{
    /// <summary>The mod translations. Set once when the mod starts.</summary>
    public static ITranslationHelper? I18n { get; set; }

    /// <summary>Get the name to show for a location.</summary>
    public static string Get(GameLocation location)
    {
        // when the game has no display name, DisplayName falls back to the internal name (like "IslandWest")
        string name = location.DisplayName ?? location.Name;
        if (name != location.Name || I18n is null)
            return name;

        return location.Name switch
        {
            "IslandWest" => I18n.Get("location.island-farm"),
            "IslandFarmHouse" => I18n.Get("location.island-farmhouse"),
            _ when name.StartsWith("Island") => I18n.Get("location.island"),
            _ => name
        };
    }
}
