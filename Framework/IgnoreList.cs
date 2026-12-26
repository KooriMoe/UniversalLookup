using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using StardewValley;
using StardewValley.Objects;
using StardewValley.TerrainFeatures;
using SObject = StardewValley.Object;

namespace UniversalLookup.Framework;

/// <summary>Remembers which crops and machines the player doesn't want reminders for.</summary>
/// <remarks>This is stored on the player, so it's kept in the save file and each multiplayer player has their own list.</remarks>
internal static class IgnoreList
{
    private const string DataKey = "koori.UniversalLookup/Ignored";
    private const char Separator = '|';

    /// <summary>Get the keys of everything that's ignored. Check it using <see cref="GetKey"/>.</summary>
    public static HashSet<string> Load()
    {
        return Game1.player.modData.TryGetValue(DataKey, out string? data)
            ? data.Split(Separator, StringSplitOptions.RemoveEmptyEntries).ToHashSet()
            : new HashSet<string>();
    }

    /// <summary>Get the key for one crop or machine. It includes the ID so that putting something else on the tile isn't ignored too.</summary>
    /// <param name="location">The location it's in.</param>
    /// <param name="tile">The tile it's on.</param>
    /// <param name="id">The crop's harvest ID or the machine's item ID.</param>
    public static string GetKey(GameLocation location, Vector2 tile, string id)
    {
        return $"{location.NameOrUniqueName},{(int)tile.X},{(int)tile.Y},{id}";
    }

    /// <summary>Ignore or stop ignoring a group of crops or machines.</summary>
    /// <param name="target">Where they are.</param>
    /// <param name="id">The crop's harvest ID or the machine's item ID.</param>
    /// <param name="ignored">Whether they should be ignored.</param>
    public static void Set(ViewTarget target, string id, bool ignored)
    {
        HashSet<string> keys = Load();
        IEnumerable<string> changed = target.Tiles.Select(tile => GetKey(target.Location, tile, id));

        if (ignored)
            keys.UnionWith(changed);
        else
            keys.ExceptWith(changed);

        Save(keys);
    }

    /// <summary>Forget ignored crops and machines which aren't on their tile anymore, so the list doesn't keep entries that can never be un-ignored.</summary>
    /// <param name="onlyLocations">The only locations to check, or null to check everywhere. A farmhand only has up-to-date contents for the locations near them, so everything else must be left alone.</param>
    public static void Prune(IEnumerable<GameLocation>? onlyLocations)
    {
        HashSet<string> keys = Load();
        if (keys.Count == 0)
            return;

        var locations = new Dictionary<string, GameLocation>();
        if (onlyLocations is not null)
        {
            foreach (GameLocation location in onlyLocations)
                locations[location.NameOrUniqueName] = location;
        }
        else
        {
            Utility.ForEachLocation(location =>
            {
                locations[location.NameOrUniqueName] = location;
                return true;
            });
        }

        int removed = keys.RemoveWhere(key =>
        {
            // the ID goes last because it's the only part that might contain a comma
            string[] parts = key.Split(',', 4);
            if (parts.Length != 4 || !int.TryParse(parts[1], out int x) || !int.TryParse(parts[2], out int y))
                return true;

            // a location that's missing from the full list is gone (like a demolished building)
            if (!locations.TryGetValue(parts[0], out GameLocation? location))
                return onlyLocations is null;

            return !Exists(location, new Vector2(x, y), parts[3]);
        });

        if (removed > 0)
            Save(keys);
    }

    /// <summary>Get whether a tile still has the crop or machine that was ignored there.</summary>
    /// <param name="location">The location to check.</param>
    /// <param name="tile">The tile to check.</param>
    /// <param name="id">The crop's harvest ID or the machine's item ID.</param>
    private static bool Exists(GameLocation location, Vector2 tile, string id)
    {
        if (location.objects.TryGetValue(tile, out SObject? obj))
        {
            if (obj.QualifiedItemId == id || (obj is IndoorPot pot && HasCrop(pot.hoeDirt.Value, id)))
                return true;
        }

        return location.terrainFeatures.TryGetValue(tile, out TerrainFeature? feature) && HasCrop(feature as HoeDirt, id);
    }

    /// <summary>Get whether a patch of dirt holds a living crop with the given harvest ID.</summary>
    private static bool HasCrop(HoeDirt? dirt, string harvestId)
    {
        return dirt?.crop is Crop crop && !crop.dead.Value && crop.indexOfHarvest.Value == harvestId;
    }

    private static void Save(HashSet<string> keys)
    {
        if (keys.Count > 0)
            Game1.player.modData[DataKey] = string.Join(Separator, keys);
        else
            Game1.player.modData.Remove(DataKey);
    }
}
