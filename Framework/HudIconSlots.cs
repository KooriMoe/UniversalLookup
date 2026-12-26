using System;
using System.Linq;
using System.Reflection;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;

namespace UniversalLookup.Framework;

/// <summary>Picks where a HUD icon goes in the row under the clock, sharing the row with UI Info Suite 2 when it's installed.</summary>
internal sealed class HudIconSlots
{
    private const string UiInfoSuiteId = "Annosz.UiInfoSuite2";

    /// <summary>The distance between the left edges of neighboring icons, matching UI Info Suite 2's row.</summary>
    private const int SlotWidth = 48;

    /// <summary>How many positions this mod has handed out this frame, when UI Info Suite 2 isn't doing the counting.</summary>
    private int SlotsUsed;

    /// <summary>UI Info Suite 2's own "give me the next free icon position" method, if that mod is installed.</summary>
    private readonly Func<Point>? GetUiInfoSuiteSlot;

    /// <param name="modRegistry">The mod registry, to check whether UI Info Suite 2 is installed.</param>
    /// <param name="monitor">Where to log a warning if UI Info Suite 2 is installed but can't be hooked.</param>
    /// <remarks>This must be created after all mods are loaded (e.g. in GameLaunched).</remarks>
    public HudIconSlots(IModRegistry modRegistry, IMonitor monitor)
    {
        if (!modRegistry.IsLoaded(UiInfoSuiteId))
            return;

        // UI Info Suite 2 has no public API, so reach its icon counter by reflection.
        // Taking slots from the same counter is what keeps the icons from overlapping, whichever mod draws first.
        try
        {
            Type type = AppDomain.CurrentDomain.GetAssemblies()
                .Select(assembly => assembly.GetType("UIInfoSuite2.Infrastructure.IconHandler"))
                .First(found => found is not null)!;
            object handler = type.GetProperty("Handler", BindingFlags.Public | BindingFlags.Static)!.GetValue(null)!;
            MethodInfo method = type.GetMethod("GetNewIconPosition", BindingFlags.Public | BindingFlags.Instance)!;

            this.GetUiInfoSuiteSlot = method.CreateDelegate<Func<Point>>(handler);
        }
        catch (Exception ex)
        {
            monitor.Log($"Couldn't share the icon row with UI Info Suite 2, so the harvest icon may overlap its icons.\n{ex}", LogLevel.Warn);
        }
    }

    /// <summary>Start a new frame, so the first icon drawn goes back in the first slot.</summary>
    public void BeginFrame()
    {
        this.SlotsUsed = 0;
    }

    /// <summary>Get the top-left position for an icon drawn this frame. Each call returns the next slot to the left.</summary>
    public Point GetNextPosition()
    {
        if (this.GetUiInfoSuiteSlot is not null)
            return this.GetUiInfoSuiteSlot();

        // same row UI Info Suite 2 uses: under the clock, starting left of the journal button
        int x = GetPlayAreaRight() - 70 - SlotWidth * this.SlotsUsed++;
        if (Game1.player.questLog.Any() || Game1.player.team.specialOrders.Any())
            x -= 65;

        return new Point(x, Game1.options.zoomButtons ? 290 : 260);
    }

    /// <summary>Get the right edge of the HUD, which moves inward when a small outdoor map is centered on screen.</summary>
    private static int GetPlayAreaRight()
    {
        int right = Game1.graphics.GraphicsDevice.Viewport.TitleSafeArea.Right;
        if (!Game1.isOutdoorMapSmallerThanViewport())
            return right;

        int mapWidth = Game1.currentLocation.map.Layers[0].LayerWidth * Game1.tileSize;
        return right - (right - mapWidth) / 2;
    }
}
