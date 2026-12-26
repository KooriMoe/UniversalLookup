using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;
using xTile;
using xTile.Layers;

namespace UniversalLookup.Framework;

/// <summary>A picture of part of a location, drawn the same way the game draws the world.</summary>
internal sealed class LocationSnapshot : IDisposable
{
    /// <summary>The picture, at the game's native 64 pixels per tile.</summary>
    public RenderTarget2D Texture { get; }

    /// <summary>The world pixel position at the picture's top-left corner.</summary>
    public Vector2 Origin { get; }

    private LocationSnapshot(RenderTarget2D texture, Vector2 origin)
    {
        this.Texture = texture;
        this.Origin = origin;
    }

    /// <summary>Draw the area around a target into a new picture.</summary>
    /// <param name="target">The location and tiles to center on.</param>
    /// <param name="tilesWide">The picture width in tiles.</param>
    /// <param name="tilesHigh">The picture height in tiles.</param>
    public static LocationSnapshot Render(ViewTarget target, int tilesWide, int tilesHigh)
    {
        GameLocation location = target.Location;
        int width = tilesWide * Game1.tileSize;
        int height = tilesHigh * Game1.tileSize;

        // center on the target, but don't show the void past the map edges
        Vector2 center = target.GetCenterTile();
        Map map = location.Map;
        int x = FitToMap((int)(center.X * Game1.tileSize + Game1.tileSize / 2f - width / 2f), width, map.DisplayWidth);
        int y = FitToMap((int)(center.Y * Game1.tileSize + Game1.tileSize / 2f - height / 2f), height, map.DisplayHeight);

        GraphicsDevice device = Game1.graphics.GraphicsDevice;
        SpriteBatch b = Game1.spriteBatch;
        var texture = new RenderTarget2D(device, width, height, false, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.PreserveContents);

        // The game's draw code reads these globals, so point them at the target while drawing and put them back after.
        // The location field is set directly because the property would announce a real location change.
        RenderTargetBinding[] oldTargets = device.GetRenderTargets();
        GameLocation oldLocation = Game1.game1.instanceGameLocation;
        xTile.Dimensions.Rectangle oldViewport = Game1.viewport;
        int oldUiModeCount = Game1.uiModeCount;
        bool batchOpen = false;

        void Begin(SpriteSortMode sortMode)
        {
            b.Begin(sortMode, BlendState.AlphaBlend, SamplerState.PointClamp);
            batchOpen = true;
        }
        void End()
        {
            b.End();
            batchOpen = false;
        }
        void DrawLayers(List<KeyValuePair<Layer, int>> layers, float baseSort)
        {
            for (int i = 0; i < layers.Count; i++)
            {
                float order = layers.Count > 1 ? (float)i / (layers.Count - 1) : 0f;
                layers[i].Key.Draw(Game1.mapDisplayDevice, Game1.viewport, xTile.Dimensions.Location.Origin, false, Game1.pixelZoom, baseSort + 0.1f * order);
            }
        }
        void DrawLayersUnsorted(List<KeyValuePair<Layer, int>> layers)
        {
            foreach (KeyValuePair<Layer, int> layer in layers)
            {
                Begin(SpriteSortMode.Texture);
                layer.Key.Draw(Game1.mapDisplayDevice, Game1.viewport, xTile.Dimensions.Location.Origin, false, Game1.pixelZoom, -1f);
                End();
            }
        }

        try
        {
            while (Game1.uiModeCount > 0)
                Game1.PopUIMode();

            Game1.game1.instanceGameLocation = location;
            Game1.viewport = new xTile.Dimensions.Rectangle(x, y, width, height);
            device.SetRenderTarget(texture);
            device.Clear(Color.Black);

            // same order as Game1.DrawWorld, minus lighting, weather, and the HUD
            Game1.mapDisplayDevice.BeginScene(b);

            Begin(SpriteSortMode.Deferred);
            location.drawBackground(b);
            End();

            DrawLayersUnsorted(location.backgroundLayers);

            Begin(SpriteSortMode.Deferred);
            location.drawWater(b);
            End();

            Begin(SpriteSortMode.FrontToBack);
            location.drawFloorDecorations(b);
            End();

            Begin(SpriteSortMode.Deferred);
            DrawLayers(location.buildingLayers, 0f);
            End();

            Begin(SpriteSortMode.FrontToBack);
            location.draw(b);
            DrawLayers(location.frontLayers, 64f);
            location.drawAboveFrontLayer(b);
            End();

            DrawLayersUnsorted(location.alwaysFrontLayers);

            Game1.mapDisplayDevice.EndScene();
        }
        catch
        {
            texture.Dispose();
            throw;
        }
        finally
        {
            if (batchOpen)
                b.End();

            Game1.game1.instanceGameLocation = oldLocation;
            Game1.viewport = oldViewport;
            device.SetRenderTargets(oldTargets);

            while (Game1.uiModeCount < oldUiModeCount)
                Game1.PushUIMode();
        }

        return new LocationSnapshot(texture, new Vector2(x, y));
    }

    public void Dispose()
    {
        this.Texture.Dispose();
    }

    /// <summary>Keep a view inside the map along one axis, or center the map if it's smaller than the view.</summary>
    private static int FitToMap(int position, int viewSize, int mapSize)
    {
        return mapSize <= viewSize
            ? (mapSize - viewSize) / 2
            : Math.Clamp(position, 0, mapSize - viewSize);
    }
}
