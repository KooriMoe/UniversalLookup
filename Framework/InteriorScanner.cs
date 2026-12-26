using System;
using System.Collections.Generic;
using System.Linq;
using StardewValley;
using StardewValley.Buildings;
using StardewValley.GameData.FarmAnimals;
using StardewValley.Objects;
using SObject = StardewValley.Object;

namespace UniversalLookup.Framework;

/// <summary>Finds what can be collected inside each building.</summary>
internal static class InteriorScanner
{
    private const string AutoGrabberId = "(BC)165";

    /// <summary>Get one item per kind of thing that can be collected in each building, leaving out buildings with nothing ready.</summary>
    /// <param name="readyCrops">The crops which can be harvested now.</param>
    /// <param name="readyMachines">The machines which can be emptied now.</param>
    /// <param name="includeKind">Get whether to include a kind of building.</param>
    public static Dictionary<Building, List<Item>> Scan(List<CropGroup> readyCrops, List<MachineGroup> readyMachines, Func<BuildingKind, bool> includeKind)
    {
        ILookup<string, Item> itemsByLocation = readyCrops.Select(group => (group.Target.Location, Item: group.Harvest))
            .Concat(readyMachines.Select(group => (group.Target.Location, Item: group.Output)))
            .ToLookup(pair => pair.Location.NameOrUniqueName, pair => pair.Item);

        var result = new Dictionary<Building, List<Item>>();

        Utility.ForEachLocation(location =>
        {
            foreach (Building building in location.buildings)
            {
                if (building.GetIndoors() is not GameLocation indoors)
                    continue;
                if (!includeKind(BuildingKinds.Get(building, indoors)))
                    continue;

                List<Item> items = itemsByLocation[indoors.NameOrUniqueName]
                    .Concat(GetAnimalProducts(indoors))
                    .DistinctBy(item => (item.QualifiedItemId, item.DisplayName))
                    .ToList();
                if (items.Count > 0)
                    result[building] = items;
            }

            return true;
        });

        return result;
    }

    /// <summary>Get the animal products waiting in a building: on the floor, in an auto-grabber, or still on the animal.</summary>
    private static IEnumerable<Item> GetAnimalProducts(GameLocation indoors)
    {
        foreach (SObject obj in indoors.objects.Values)
        {
            if (obj.QualifiedItemId == AutoGrabberId && obj.heldObject.Value is Chest chest)
            {
                foreach (Item? item in chest.Items)
                {
                    if (item is not null)
                        yield return item;
                }
            }
            else if (indoors is AnimalHouse && obj.IsSpawnedObject)
                yield return obj;
        }

        foreach (FarmAnimal animal in indoors.animals.Values)
        {
            // like cows and sheep, which need a milk pail or shears
            if (!string.IsNullOrEmpty(animal.currentProduce.Value) && animal.isAdult() && animal.GetHarvestType() == FarmAnimalHarvestType.HarvestWithTool)
                yield return ItemRegistry.Create(animal.currentProduce.Value);
        }
    }
}
