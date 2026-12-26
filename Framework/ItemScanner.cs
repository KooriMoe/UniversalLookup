using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Buildings;
using StardewValley.Objects;
using StardewValley.TokenizableStrings;
using SObject = StardewValley.Object;

namespace UniversalLookup.Framework;

/// <summary>One item stack and the container it's stored in.</summary>
/// <param name="Item">The stored item stack.</param>
/// <param name="Name">The item's display name, read once because the game rebuilds it on every access.</param>
/// <param name="Container">The display name of the container (like "Chest" or "Keg").</param>
/// <param name="LocationName">The display name of the container's location, or empty if it has none (like the player inventory).</param>
/// <param name="Target">Where the container is in the world, if it has a position.</param>
internal sealed record StoredStack(Item Item, string Name, string Container, string LocationName, ViewTarget? Target);

/// <summary>A search result: how many of an item one container holds.</summary>
/// <param name="Item">A sample item, used for its icon.</param>
/// <param name="Name">The item's display name.</param>
/// <param name="Count">The total number of that item in the container.</param>
/// <param name="Container">The display name of the container.</param>
/// <param name="LocationName">The display name of the container's location, or empty if it has none.</param>
/// <param name="Target">Where the container is in the world, if it has a position.</param>
internal sealed record ItemHit(Item Item, string Name, int Count, string Container, string LocationName, ViewTarget? Target);

/// <summary>Finds every stored item in the world and searches them by name.</summary>
internal static class ItemScanner
{
    /// <summary>Get every item stack held in the player inventory, chests, fridges, machines, furniture, and buildings.</summary>
    /// <param name="i18n">The mod translations, for containers which have no in-game name.</param>
    public static List<StoredStack> Scan(ITranslationHelper i18n)
    {
        var stacks = new List<StoredStack>();

        // shared inventories (like Junimo chests) are reachable from several containers, so only list each once
        var seenInventories = new HashSet<object>(ReferenceEqualityComparer.Instance);

        void AddAll(IEnumerable<Item?> items, string container, string locationName, ViewTarget? target)
        {
            if (!seenInventories.Add(items))
                return;

            foreach (Item? item in items)
            {
                if (item is not null)
                    stacks.Add(new StoredStack(item, item.DisplayName, container, locationName, target));
            }
        }

        AddAll(Game1.player.Items, i18n.Get("container.inventory"), "", null);

        Utility.ForEachLocation(location =>
        {
            string locationName = LocationNames.Get(location);

            if (location.GetFridge(onlyUnlocked: false) is Chest fridge)
            {
                ViewTarget? fridgeTarget = location.GetFridgePosition() is Point position
                    ? At(location, position.ToVector2())
                    : null;
                AddAll(fridge.GetItemsForPlayer(), i18n.Get("container.fridge"), locationName, fridgeTarget);
            }

            foreach ((Vector2 tile, SObject obj) in location.objects.Pairs)
            {
                if (obj is Chest chest)
                    AddAll(chest.GetItemsForPlayer(), obj.DisplayName, locationName, At(location, tile));
                else
                    AddHeldObject(obj, tile);
            }

            foreach (Furniture furniture in location.furniture)
            {
                if (furniture is StorageFurniture storage)
                    AddAll(storage.heldItems, furniture.DisplayName, locationName, At(location, furniture.TileLocation));
                else
                    AddHeldObject(furniture, furniture.TileLocation);
            }

            foreach (Building building in location.buildings)
            {
                string buildingName = TokenParser.ParseText(building.GetData()?.Name) ?? building.buildingType.Value;
                ViewTarget target = Footprint(location, building);

                foreach (Chest buildingChest in building.buildingChests)
                    AddAll(buildingChest.GetItemsForPlayer(), buildingName, locationName, target);
            }

            return true;

            // auto-grabbers keep a whole chest inside; machines and tables hold a single item
            void AddHeldObject(SObject holder, Vector2 tile)
            {
                if (holder.heldObject.Value is Chest innerChest)
                    AddAll(innerChest.GetItemsForPlayer(), holder.DisplayName, locationName, At(location, tile));
                else if (holder.heldObject.Value is SObject held)
                    stacks.Add(new StoredStack(held, held.DisplayName, holder.DisplayName, locationName, At(location, tile)));
            }
        });

        Farm farm = Game1.getFarm();
        Building? shippingBin = farm.buildings.FirstOrDefault(building => building is ShippingBin);
        AddAll(
            farm.getShippingBin(Game1.player),
            i18n.Get("container.shipping-bin"),
            LocationNames.Get(farm),
            shippingBin is not null ? Footprint(farm, shippingBin) : null
        );

        return stacks;
    }

    /// <summary>Find the stored items whose name contains the search text, with one result per item per container.</summary>
    /// <param name="stacks">The stored item stacks to search.</param>
    /// <param name="query">The text to find in item names (case-insensitive).</param>
    public static List<ItemHit> Search(IEnumerable<StoredStack> stacks, string query)
    {
        query = query.Trim();
        if (query.Length == 0)
            return new List<ItemHit>();

        // every stack from one container shares the same Target instance, so grouping on it keeps containers apart
        return stacks
            .Where(stack => stack.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase))
            .GroupBy(stack => (stack.Item.QualifiedItemId, stack.Name, stack.Item.Quality, stack.Container, stack.LocationName, stack.Target))
            .Select(group =>
            {
                StoredStack first = group.First();
                return new ItemHit(first.Item, first.Name, group.Sum(stack => stack.Item.Stack), first.Container, first.LocationName, first.Target);
            })
            .OrderBy(hit => hit.Name)
            .ThenByDescending(hit => hit.Item.Quality)
            .ThenByDescending(hit => hit.Count)
            .ToList();
    }

    /// <summary>Get a view target for a single tile.</summary>
    private static ViewTarget At(GameLocation location, Vector2 tile)
    {
        return new ViewTarget(location, new List<Vector2> { tile });
    }

    /// <summary>Get a view target covering every tile a building stands on.</summary>
    private static ViewTarget Footprint(GameLocation location, Building building)
    {
        var tiles = new List<Vector2>();
        for (int y = 0; y < building.tilesHigh.Value; y++)
        {
            for (int x = 0; x < building.tilesWide.Value; x++)
                tiles.Add(new Vector2(building.tileX.Value + x, building.tileY.Value + y));
        }

        return tiles.Count > 0
            ? new ViewTarget(location, tiles)
            : At(location, new Vector2(building.tileX.Value, building.tileY.Value));
    }
}
