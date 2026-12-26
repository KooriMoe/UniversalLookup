using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;
using StardewValley.Menus;

namespace UniversalLookup.Framework;

/// <summary>A HUD icon under the clock which appears while something is ready to collect.</summary>
internal sealed class HudReminder
{
    /// <summary>The icon size in pixels. This matches UI Info Suite 2's icons so they line up in its row.</summary>
    private const int IconSize = 40;

    /// <summary>How long each item's icon is shown before switching to the next one.</summary>
    private const double SecondsPerIcon = 2;

    private readonly HudIconSlots Slots;

    /// <summary>One item per kind of thing that's ready.</summary>
    private List<Item> Icons = new();

    /// <summary>The hover text listing what's ready and where.</summary>
    private string Tooltip = "";

    /// <summary>How many game ticks the icon stays clickable after it was last drawn. More than one, because the game can update a few times between two draws.</summary>
    private const int ClickableTicks = 5;

    /// <summary>Where the icon was last drawn, or empty if it was hidden.</summary>
    private Rectangle Bounds;

    /// <summary>The game tick when the icon was last drawn. The HUD isn't always drawn, and then <see cref="Bounds"/> is out of date.</summary>
    private int DrawnTick;

    public HudReminder(HudIconSlots slots)
    {
        this.Slots = slots;
    }

    /// <summary>Set what's ready. The icon is hidden while the list is empty.</summary>
    /// <param name="icons">One item per kind of thing that's ready.</param>
    /// <param name="tooltip">The hover text.</param>
    public void Set(List<Item> icons, string tooltip)
    {
        this.Icons = icons;
        this.Tooltip = tooltip;
    }

    /// <summary>Hide the icon until something is set again.</summary>
    public void Clear()
    {
        this.Icons = new List<Item>();
        this.Bounds = Rectangle.Empty;
    }

    /// <summary>Get whether a UI pixel position is on the visible icon.</summary>
    public bool Contains(int x, int y)
    {
        return Game1.ticks - this.DrawnTick <= ClickableTicks && this.Bounds.Contains(x, y);
    }

    /// <summary>Draw the icon, cycling through the ready items. Call this before the HUD is drawn.</summary>
    public void Draw(SpriteBatch b)
    {
        this.Bounds = Rectangle.Empty;
        if (this.Icons.Count == 0 || !IsHudVisible())
            return;

        Point position = this.Slots.GetNextPosition();
        this.Bounds = new Rectangle(position.X, position.Y, IconSize, IconSize);
        this.DrawnTick = Game1.ticks;

        int index = (int)(Game1.currentGameTime.TotalGameTime.TotalSeconds / SecondsPerIcon) % this.Icons.Count;

        // drawInMenu centers the sprite in a 64px box, so shift the box to center it on the smaller icon area instead
        float offset = (IconSize - Game1.tileSize) / 2f;
        this.Icons[index].drawInMenu(b, new Vector2(position.X + offset, position.Y + offset), (float)IconSize / Game1.tileSize, 1f, 1f, StackDrawType.Hide, Color.White, false);
    }

    /// <summary>Draw the hover text if the cursor is on the icon. Call this after the HUD is drawn.</summary>
    public void DrawTooltip(SpriteBatch b)
    {
        if (Game1.activeClickableMenu is null && this.Contains(Game1.getMouseX(), Game1.getMouseY()))
            IClickableMenu.drawHoverText(b, this.Tooltip, Game1.smallFont);
    }

    /// <summary>Get whether the HUD is being shown normally (not hidden for a cutscene, screenshot, or camera pan).</summary>
    private static bool IsHudVisible()
    {
        return
            Game1.displayHUD
            && !Game1.eventUp
            && !Game1.viewportFreeze
            && !Game1.freezeControls
            && Game1.viewportHold <= 0
            && !Game1.game1.takingMapScreenshot;
    }
}
