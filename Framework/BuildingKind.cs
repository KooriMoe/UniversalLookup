using System.Collections.Generic;
using StardewValley;
using StardewValley.Buildings;
using StardewValley.Locations;

namespace UniversalLookup.Framework;

/// <summary>The kinds of building whose bubbles can be turned on or off separately.</summary>
internal enum BuildingKind { Home, Barn, Coop, Shed, Greenhouse, Other }

/// <summary>Works out what kind a building is.</summary>
internal static class BuildingKinds
{
    /// <summary>Get a building's kind. Upgrades (like Deluxe Barn) count as the same kind as the original.</summary>
    /// <param name="building">The building to check.</param>
    /// <param name="indoors">The building's interior.</param>
    public static BuildingKind Get(Building building, GameLocation indoors)
    {
        switch (indoors)
        {
            // this includes multiplayer cabins, which are a type of farmhouse
            case FarmHouse:
                return BuildingKind.Home;

            case Shed:
                return BuildingKind.Shed;

            case AnimalHouse:
                // animals are assigned to "Barn" or "Coop", and each upgrade lists which of those it accepts
                List<string>? occupants = building.GetData()?.ValidOccupantTypes;
                if (occupants?.Contains("Barn") == true)
                    return BuildingKind.Barn;
                if (occupants?.Contains("Coop") == true)
                    return BuildingKind.Coop;
                return BuildingKind.Other;

            default:
                return indoors.IsGreenhouse ? BuildingKind.Greenhouse : BuildingKind.Other;
        }
    }
}
