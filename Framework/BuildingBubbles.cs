using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;
using StardewValley.Buildings;

namespace UniversalLookup.Framework;

/// <summary>Draws a floating bubble above buildings with something ready inside, like the game does for finished machines.</summary>
internal sealed class BuildingBubbles
{
    /// <summary>How long each item is shown before switching to the next one.</summary>
    private const double SecondsPerItem = 2;

    /// <summary>The bubble's opacity, matching the game's own.</summary>
    private const float Opacity = 0.75f;

    /// <summary>How far the bubble's tail reaches down from the top of the roof in pixels. This is more than the bubble's height, so it never covers the building behind.</summary>
    private const int RoofOverlap = 128;

    private static readonly Rectangle BubbleSource = new(141, 465, 20, 24);

    /// <summary>One item per kind of thing that's ready in each building.</summary>
    private Dictionary<Building, List<Item>> Ready = new();

    /// <summary>Set what's ready in each building. Buildings which aren't included have no bubble.</summary>
    public void Set(Dictionary<Building, List<Item>> ready)
    {
        this.Ready = ready;
    }

    /// <summary>Hide every bubble until something is set again.</summary>
    public void Clear()
    {
        this.Ready = new Dictionary<Building, List<Item>>();
    }

    /// <summary>Draw the bubbles in the current location. Call this after the world is drawn.</summary>
    public void Draw(SpriteBatch b)
    {
        if (this.Ready.Count == 0 || Game1.currentLocation is null)
            return;

        double seconds = Game1.currentGameTime.TotalGameTime.TotalSeconds;
        float bob = 4f * (float)Math.Round(Math.Sin(seconds * 4), 2);

        foreach (Building building in Game1.currentLocation.buildings)
        {
            if (building.isMoving || !this.Ready.TryGetValue(building, out List<Item>? items))
                continue;

            // building sprites stand on the bottom edge of their tile area
            Vector2 drawOffset = (building.GetData()?.DrawOffset ?? Vector2.Zero) * Game1.pixelZoom;
            float roofY = (building.tileY.Value + building.tilesHigh.Value) * Game1.tileSize + drawOffset.Y - building.getSourceRect().Height * Game1.pixelZoom;
            float centerX = (building.tileX.Value + building.tilesWide.Value / 2f) * Game1.tileSize;

            Vector2 position = Game1.GlobalToLocal(Game1.viewport, new Vector2(
                centerX - BubbleSource.Width * Game1.pixelZoom / 2f,
                roofY - BubbleSource.Height * Game1.pixelZoom + RoofOverlap + bob
            ));
            b.Draw(Game1.mouseCursors, position, BubbleSource, Color.White * Opacity, 0f, Vector2.Zero, Game1.pixelZoom, SpriteEffects.None, 0.9f);

            Item item = items[(int)(seconds / SecondsPerItem) % items.Count];
            item.drawInMenu(b, position + new Vector2(8, 8), 1f, Opacity, 0.91f, StackDrawType.Hide, Color.White, false);
        }
    }
}
