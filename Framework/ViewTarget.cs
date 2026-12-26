using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using StardewValley;

namespace UniversalLookup.Framework;

/// <summary>A spot in the world which the camera can be pointed at.</summary>
/// <param name="Location">The location to show.</param>
/// <param name="Tiles">The tiles to highlight.</param>
internal sealed record ViewTarget(GameLocation Location, List<Vector2> Tiles)
{
    /// <summary>Get the highlighted tile nearest the middle of the group, so the camera always centers on a real tile.</summary>
    public Vector2 GetCenterTile()
    {
        var middle = new Vector2(this.Tiles.Average(tile => tile.X), this.Tiles.Average(tile => tile.Y));
        return this.Tiles.MinBy(tile => Vector2.DistanceSquared(tile, middle));
    }
}
