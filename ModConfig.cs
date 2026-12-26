using StardewModdingAPI.Utilities;
using UniversalLookup.Framework;

namespace UniversalLookup;

/// <summary>The mod settings, saved to config.json.</summary>
internal sealed class ModConfig
{
    /// <summary>The key which opens or closes the lookup menu.</summary>
    public KeybindList ToggleKey { get; set; } = KeybindList.Parse("L");

    /// <summary>Whether to show an icon under the clock while any crop is ready to harvest.</summary>
    public bool ShowHarvestIcon { get; set; } = true;

    /// <summary>Whether to show an icon under the clock while any machine has a finished product.</summary>
    public bool ShowMachineIcon { get; set; } = true;

    /// <summary>Whether to show a bubble above buildings with something to collect inside. If this is off, the options for each kind of building have no effect.</summary>
    public bool ShowBuildingBubbles { get; set; } = true;

    /// <summary>Whether homes get a bubble: the farmhouse and every player's cabin.</summary>
    public bool ShowHomeBubble { get; set; } = true;

    /// <summary>Whether barns get a bubble.</summary>
    public bool ShowBarnBubble { get; set; } = true;

    /// <summary>Whether coops get a bubble.</summary>
    public bool ShowCoopBubble { get; set; } = true;

    /// <summary>Whether sheds get a bubble.</summary>
    public bool ShowShedBubble { get; set; } = true;

    /// <summary>Whether greenhouses get a bubble.</summary>
    public bool ShowGreenhouseBubble { get; set; } = true;

    /// <summary>Whether any other building gets a bubble, like slime hutches and most buildings added by mods.</summary>
    public bool ShowOtherBubble { get; set; } = true;

    /// <summary>Get whether a kind of building should have a bubble when something inside is ready.</summary>
    public bool HasBubble(BuildingKind kind)
    {
        return this.ShowBuildingBubbles && kind switch
        {
            BuildingKind.Home => this.ShowHomeBubble,
            BuildingKind.Barn => this.ShowBarnBubble,
            BuildingKind.Coop => this.ShowCoopBubble,
            BuildingKind.Shed => this.ShowShedBubble,
            BuildingKind.Greenhouse => this.ShowGreenhouseBubble,
            _ => this.ShowOtherBubble
        };
    }
}
