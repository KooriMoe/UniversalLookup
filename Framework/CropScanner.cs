using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using StardewModdingAPI.Utilities;
using StardewValley;
using StardewValley.Objects;
using StardewValley.TerrainFeatures;
using SObject = StardewValley.Object;

namespace UniversalLookup.Framework;

/// <summary>A set of identical crops in one location which mature on the same day.</summary>
/// <param name="Harvest">The item the crop produces.</param>
/// <param name="Target">Where the crops are: their location and tiles.</param>
/// <param name="DaysLeft">The number of days until harvest (0 if ready now), assuming they're watered every day.</param>
/// <param name="NeedsWater">Whether the crops still need to be watered today to stay on schedule.</param>
/// <param name="DiesFirst">Whether the season will change and kill the crops before they mature.</param>
/// <param name="HarvestId">The crop's harvest ID, used to ignore it.</param>
/// <param name="IsIgnored">Whether the player doesn't want reminders for these crops.</param>
internal sealed record CropGroup(Item Harvest, ViewTarget Target, int DaysLeft, bool NeedsWater, bool DiesFirst, string HarvestId, bool IsIgnored)
{
    /// <summary>The number of crops in the group.</summary>
    public int Count => this.Target.Tiles.Count;

    /// <summary>The display name of the location the crops are in.</summary>
    public string LocationName => LocationNames.Get(this.Target.Location);
}

/// <summary>Finds every planted crop in the world and works out when it matures.</summary>
internal static class CropScanner
{
    /// <summary>Get all planted crops, grouped and sorted by harvest day.</summary>
    public static List<CropGroup> Scan()
    {
        var groups = new Dictionary<(string HarvestId, string Location, int DaysLeft, bool NeedsWater, bool DiesFirst, bool IsIgnored), CropGroup>();
        var harvestItems = new Dictionary<string, Item>();
        HashSet<string> ignored = IgnoreList.Load();

        void Add(HoeDirt? dirt, GameLocation location, Vector2 tile)
        {
            Crop? crop = dirt?.crop;
            if (dirt is null || crop is null || crop.dead.Value || crop.forageCrop.Value || string.IsNullOrEmpty(crop.indexOfHarvest.Value))
                return;

            string harvestId = crop.indexOfHarvest.Value;
            int daysLeft = GetDaysLeft(crop);
            bool needsWater =
                daysLeft > 0
                && dirt.state.Value != HoeDirt.watered
                && (crop.GetData()?.NeedsWatering ?? true);
            bool diesFirst = DiesBeforeHarvest(crop, location, daysLeft);

            bool isIgnored = ignored.Contains(IgnoreList.GetKey(location, tile, harvestId));

            var key = (harvestId, location.NameOrUniqueName, daysLeft, needsWater, diesFirst, isIgnored);
            if (!groups.TryGetValue(key, out CropGroup? group))
            {
                if (!harvestItems.TryGetValue(harvestId, out Item? harvest))
                    harvestItems[harvestId] = harvest = ItemRegistry.Create(harvestId);

                groups[key] = group = new CropGroup(harvest, new ViewTarget(location, new List<Vector2>()), daysLeft, needsWater, diesFirst, harvestId, isIgnored);
            }
            group.Target.Tiles.Add(tile);
        }

        Utility.ForEachLocation(location =>
        {
            foreach ((Vector2 tile, TerrainFeature feature) in location.terrainFeatures.Pairs)
                Add(feature as HoeDirt, location, tile);

            foreach ((Vector2 tile, SObject obj) in location.objects.Pairs)
            {
                if (obj is IndoorPot pot)
                    Add(pot.hoeDirt.Value, location, tile);
            }

            return true;
        });

        return groups.Values
            .OrderBy(group => group.DaysLeft)
            .ThenBy(group => group.Harvest.DisplayName)
            .ThenBy(group => group.LocationName)
            .ToList();
    }

    /// <summary>Get the number of days until a crop can be harvested, assuming it's watered every day.</summary>
    private static int GetDaysLeft(Crop crop)
    {
        // a regrowing crop counts dayOfCurrentPhase down to zero
        if (crop.fullyGrown.Value)
            return Math.Max(0, crop.dayOfCurrentPhase.Value);

        // the last phase is the harvestable one
        int lastPhase = crop.phaseDays.Count - 1;
        if (crop.currentPhase.Value >= lastPhase)
            return 0;

        // otherwise: what's left of this phase, plus every full phase after it
        int days = -crop.dayOfCurrentPhase.Value;
        for (int phase = crop.currentPhase.Value; phase < lastPhase; phase++)
            days += crop.phaseDays[phase];
        return Math.Max(1, days);
    }

    /// <summary>Get whether the season will change and kill the crop before it's ready.</summary>
    private static bool DiesBeforeHarvest(Crop crop, GameLocation location, int daysLeft)
    {
        if (daysLeft == 0 || !location.IsOutdoors || location.SeedsIgnoreSeasonsHere())
            return false;

        // locations with their own fixed season never change, so a crop that's alive there stays alive
        if (HasFixedSeason(location))
            return false;

        Season harvestSeason = SDate.Now().AddDays(daysLeft).Season;
        return crop.GetData()?.Seasons?.Contains(harvestSeason) == false;
    }

    /// <summary>Get whether a location always has the same season, set by its map or its location context.</summary>
    private static bool HasFixedSeason(GameLocation location)
    {
        return
            (location.TryGetMapProperty("SeasonOverride", out string? season) && !string.IsNullOrWhiteSpace(season))
            || location.GetLocationContext()?.SeasonOverride is not null;
    }
}
