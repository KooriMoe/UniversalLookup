using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewModdingAPI.Utilities;
using StardewValley;
using UniversalLookup.Framework;
using UniversalLookup.Menus;

namespace UniversalLookup;

/// <summary>The mod entry point.</summary>
internal sealed class ModEntry : Mod
{
    private const string GenericModConfigMenuId = "spacechase0.GenericModConfigMenu";
    private const int MaxTooltipLines = 8;

    private ModConfig Config = null!;

    /// <summary>Hands out HUD icon positions. This and both icons are created once all mods are loaded.</summary>
    private HudIconSlots? IconSlots;

    /// <summary>The "crops are ready" HUD icon, one for each split-screen player.</summary>
    private PerScreen<HudReminder>? CropReminders;

    /// <summary>The "machines are done" HUD icon, one for each split-screen player.</summary>
    private PerScreen<HudReminder>? MachineReminders;

    /// <summary>The bubbles above buildings with something ready inside, one set for each split-screen player.</summary>
    private readonly PerScreen<BuildingBubbles> AllBuildingBubbles = new(() => new BuildingBubbles());

    private HudReminder? CropReminder => this.CropReminders?.Value;
    private HudReminder? MachineReminder => this.MachineReminders?.Value;
    private BuildingBubbles BuildingBubbles => this.AllBuildingBubbles.Value;

    public override void Entry(IModHelper helper)
    {
        this.Config = helper.ReadConfig<ModConfig>();
        LocationNames.I18n = helper.Translation;

        helper.Events.GameLoop.GameLaunched += this.OnGameLaunched;
        helper.Events.GameLoop.DayStarted += this.OnDayStarted;
        helper.Events.GameLoop.TimeChanged += (_, _) => this.RefreshReminders();
        helper.Events.GameLoop.ReturnedToTitle += (_, _) => this.RefreshReminders();
        helper.Events.Player.Warped += this.OnWarped;
        helper.Events.Display.MenuChanged += this.OnMenuChanged;
        helper.Events.Display.RenderedWorld += (_, e) => this.BuildingBubbles.Draw(e.SpriteBatch);
        helper.Events.Display.RenderingHud += this.OnRenderingHud;
        helper.Events.Display.RenderedHud += this.OnRenderedHud;
        helper.Events.Input.ButtonsChanged += this.OnButtonsChanged;
        helper.Events.Input.ButtonPressed += this.OnButtonPressed;
    }

    /*********
    ** Setup
    *********/
    private void OnGameLaunched(object? sender, GameLaunchedEventArgs e)
    {
        // both of these look for other mods, which are only all loaded by now
        HudIconSlots slots = this.IconSlots = new HudIconSlots(this.Helper.ModRegistry, this.Monitor);
        this.CropReminders = new PerScreen<HudReminder>(() => new HudReminder(slots));
        this.MachineReminders = new PerScreen<HudReminder>(() => new HudReminder(slots));

        this.RegisterConfigMenu();
    }

    /// <summary>Add this mod's settings to Generic Mod Config Menu, if it's installed.</summary>
    private void RegisterConfigMenu()
    {
        var configMenu = this.Helper.ModRegistry.GetApi<IGenericModConfigMenuApi>(GenericModConfigMenuId);
        if (configMenu is null)
            return;

        ITranslationHelper i18n = this.Helper.Translation;

        configMenu.Register(
            mod: this.ModManifest,
            reset: () => this.Config = new ModConfig(),
            save: () =>
            {
                this.Helper.WriteConfig(this.Config);
                this.RefreshReminders();
            }
        );

        configMenu.AddKeybindList(
            mod: this.ModManifest,
            getValue: () => this.Config.ToggleKey,
            setValue: value => this.Config.ToggleKey = value,
            name: () => i18n.Get("config.toggle-key")
        );

        configMenu.AddBoolOption(
            mod: this.ModManifest,
            getValue: () => this.Config.ShowHarvestIcon,
            setValue: value => this.Config.ShowHarvestIcon = value,
            name: () => i18n.Get("config.show-harvest-icon")
        );

        configMenu.AddBoolOption(
            mod: this.ModManifest,
            getValue: () => this.Config.ShowMachineIcon,
            setValue: value => this.Config.ShowMachineIcon = value,
            name: () => i18n.Get("config.show-machine-icon")
        );

        configMenu.AddSectionTitle(
            mod: this.ModManifest,
            text: () => i18n.Get("config.bubbles")
        );

        configMenu.AddBoolOption(
            mod: this.ModManifest,
            getValue: () => this.Config.ShowBuildingBubbles,
            setValue: value => this.Config.ShowBuildingBubbles = value,
            name: () => i18n.Get("config.show-building-bubbles")
        );

        void AddBubbleOption(string key, Func<bool> getValue, Action<bool> setValue)
        {
            configMenu.AddBoolOption(this.ModManifest, getValue, setValue, name: () => i18n.Get($"config.bubbles.{key}"));
        }

        AddBubbleOption("barns", () => this.Config.ShowBarnBubble, value => this.Config.ShowBarnBubble = value);
        AddBubbleOption("coops", () => this.Config.ShowCoopBubble, value => this.Config.ShowCoopBubble = value);
        AddBubbleOption("sheds", () => this.Config.ShowShedBubble, value => this.Config.ShowShedBubble = value);
        AddBubbleOption("greenhouses", () => this.Config.ShowGreenhouseBubble, value => this.Config.ShowGreenhouseBubble = value);
        AddBubbleOption("homes", () => this.Config.ShowHomeBubble, value => this.Config.ShowHomeBubble = value);
        AddBubbleOption("other", () => this.Config.ShowOtherBubble, value => this.Config.ShowOtherBubble = value);
    }

    /*********
    ** Reminders
    *********/
    /// <summary>Update what the HUD icons and building bubbles show, hiding each one that's turned off or has nothing ready (besides ignored things).</summary>
    private void RefreshReminders()
    {
        if (!Context.IsWorldReady)
        {
            this.CropReminder?.Clear();
            this.MachineReminder?.Clear();
            this.BuildingBubbles.Clear();
            return;
        }

        List<CropGroup> crops = CropScanner.Scan().Where(group => group.DaysLeft == 0 && !group.IsIgnored).ToList();
        List<MachineGroup> machines = MachineScanner.Scan().Where(group => group.IsReady && !group.IsIgnored).ToList();

        if (this.Config.ShowHarvestIcon)
        {
            this.CropReminder?.Set(
                icons: crops.Select(group => group.Harvest).Distinct().ToList(),
                tooltip: this.BuildTooltip("tab.crops", crops.Select(group => $"{group.Harvest.DisplayName} x{group.Count} - {group.LocationName}"))
            );
        }
        else
            this.CropReminder?.Clear();

        if (this.Config.ShowMachineIcon)
        {
            this.MachineReminder?.Set(
                icons: machines.Select(group => group.Output).DistinctBy(item => (item.QualifiedItemId, item.DisplayName)).ToList(),
                tooltip: this.BuildTooltip("tab.machines", machines.Select(group => $"{group.Output.DisplayName} x{group.Count} - {group.MachineName}, {group.LocationName}"))
            );
        }
        else
            this.MachineReminder?.Clear();

        if (this.Config.ShowBuildingBubbles)
            this.BuildingBubbles.Set(InteriorScanner.Scan(crops, machines, this.Config.HasBubble));
        else
            this.BuildingBubbles.Clear();
    }

    /// <summary>Build an icon's hover text: a title, then one line per ready thing.</summary>
    /// <param name="titleKey">The translation key for what kind of thing is ready.</param>
    /// <param name="lines">The lines describing each ready thing.</param>
    private string BuildTooltip(string titleKey, IEnumerable<string> lines)
    {
        List<string> all = lines.ToList();

        var text = new List<string> { $"{this.Helper.Translation.Get(titleKey)} - {this.Helper.Translation.Get("date.ready")}" };
        text.AddRange(all.Take(MaxTooltipLines));
        if (all.Count > MaxTooltipLines)
            text.Add("...");

        return string.Join(Environment.NewLine, text);
    }

    private void OnDayStarted(object? sender, DayStartedEventArgs e)
    {
        // a farmhand only has up-to-date contents for the locations near them
        IgnoreList.Prune(Context.IsMainPlayer ? null : this.Helper.Multiplayer.GetActiveLocations());
        this.RefreshReminders();
    }

    private void OnWarped(object? sender, WarpedEventArgs e)
    {
        if (e.IsLocalPlayer)
            this.RefreshReminders();
    }

    private void OnMenuChanged(object? sender, MenuChangedEventArgs e)
    {
        // time is paused in menus, so catch anything that changed while one was open
        if (e.NewMenu is null)
            this.RefreshReminders();
    }

    private void OnRenderingHud(object? sender, RenderingHudEventArgs e)
    {
        SpriteBatch b = e.SpriteBatch;
        this.IconSlots?.BeginFrame();
        this.CropReminder?.Draw(b);
        this.MachineReminder?.Draw(b);
    }

    private void OnRenderedHud(object? sender, RenderedHudEventArgs e)
    {
        SpriteBatch b = e.SpriteBatch;
        this.CropReminder?.DrawTooltip(b);
        this.MachineReminder?.DrawTooltip(b);
    }

    /*********
    ** Lookup menu
    *********/
    private void OnButtonsChanged(object? sender, ButtonsChangedEventArgs e)
    {
        if (!Context.IsWorldReady || !this.Config.ToggleKey.JustPressed())
            return;

        if (Game1.activeClickableMenu is LookupMenu menu)
        {
            // while the search box has focus, the key is just a letter being typed
            if (!menu.IsTyping)
                menu.exitThisMenu();
        }
        else if (Context.IsPlayerFree)
            this.OpenMenu(LookupTab.Crops);
    }

    private void OnButtonPressed(object? sender, ButtonPressedEventArgs e)
    {
        if (e.Button != SButton.MouseLeft || !Context.IsPlayerFree)
            return;

        // clicking a HUD icon opens the matching list
        int x = Game1.getMouseX(), y = Game1.getMouseY();
        LookupTab? tab =
            this.CropReminder?.Contains(x, y) == true ? LookupTab.Crops
            : this.MachineReminder?.Contains(x, y) == true ? LookupTab.Machines
            : null;

        if (tab is not null)
        {
            this.Helper.Input.Suppress(e.Button);
            this.OpenMenu(tab.Value);
        }
    }

    private void OpenMenu(LookupTab tab)
    {
        Game1.activeClickableMenu = new LookupMenu(this.Helper.Translation, this.Monitor, tab);
    }
}
