using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StardewModdingAPI;
using StardewModdingAPI.Utilities;
using StardewValley;
using StardewValley.Menus;
using UniversalLookup.Framework;

namespace UniversalLookup.Menus;

/// <summary>The tabs in the lookup menu, in display order.</summary>
internal enum LookupTab { Crops, Machines, Items }

/// <summary>The lookup menu, with tabs for the crop harvest schedule, machine progress, and item search. Any entry can pop up a small picture of where it is.</summary>
internal sealed class LookupMenu : IClickableMenu
{

    /// <summary>One line in the scrolling list: either a section header or an entry with an icon.</summary>
    /// <remarks>An entry can be ignored if it has an <c>IgnoreId</c>, which is the ID to pass to <see cref="IgnoreList"/>. An entry with a <c>Query</c> is a past search, which can be clicked to run it again.</remarks>
    private sealed record Row(string Text, string Detail = "", Item? Icon = null, ViewTarget? Target = null, bool IsHeader = false, bool IsWarning = false, string? IgnoreId = null, bool IsIgnored = false, string? Query = null);

    /// <summary>The buttons at the end of an entry.</summary>
    private enum RowButton { View, Ignore, Forget }

    private const int RowHeight = 64;
    private const int Padding = 32;
    private const int TabHeight = 64;
    private const int SearchBoxHeight = 48;
    private const int ArrowSize = 48;
    private const int RowButtonSize = 48;
    private const int FooterHeight = 48;
    private const int CheckboxSize = 36;
    private const int ClearButtonSize = 36;

    /// <summary>How long the search text must stay unchanged before it's added to the search history, so half-typed words aren't.</summary>
    private static readonly TimeSpan HistoryDelay = TimeSpan.FromSeconds(1);

    /// <summary>The size of the location picture in tiles.</summary>
    private const int PreviewTilesWide = 21, PreviewTilesHigh = 13;

    /// <summary>How much the location picture is shrunk on screen. Half size turns the game's 4x pixels into clean 2x ones.</summary>
    private const float PreviewScale = 0.5f;

    private static readonly Rectangle BoxSource = new(0, 256, 60, 60);
    private static readonly Rectangle UpArrowSource = new(421, 459, 11, 12);
    private static readonly Rectangle DownArrowSource = new(421, 472, 11, 12);
    /// <summary>The magnifier sprite, without the empty pixels on its right and bottom edges which would put it off-center.</summary>
    private static readonly Rectangle MagnifierSource = new(80, 0, 13, 13);
    private static readonly Rectangle ExclamationSource = new(403, 496, 5, 14);
    private static readonly Rectangle HighlightSource = new(194, 388, 16, 16);
    private static readonly Rectangle CrossSource = new(337, 494, 12, 12);

    private readonly ITranslationHelper I18n;
    private readonly IMonitor Monitor;
    /// <summary>Every stored item stack, scanned the first time the item tab is shown.</summary>
    private List<StoredStack>? StoredStacks;

    /// <summary>The crops and machines found by the last scan, including ignored ones.</summary>
    private List<CropGroup> CropGroups = new();
    private List<MachineGroup> MachineGroups = new();
    private readonly TextBox SearchBox;
    private readonly List<ClickableComponent> TabButtons = new();
    private ClickableTextureComponent UpArrow = null!;
    private ClickableTextureComponent DownArrow = null!;

    /// <summary>The button which empties the search box. It's only shown while there's text to clear.</summary>
    private ClickableTextureComponent ClearButton = null!;

    private List<Row> CropRows = new();
    private List<Row> MachineRows = new();

    /// <summary>The search results, or the search history while the search box is empty.</summary>
    private List<Row> ItemRows = new();

    /// <summary>The number of ignored entries in each list, whether or not they're shown.</summary>
    private int IgnoredCrops, IgnoredMachines;

    /// <summary>Whether ignored entries are listed too.</summary>
    private bool ShowIgnored;

    private LookupTab CurrentTab;
    private string LastQuery = "";

    /// <summary>The time left until the search text is added to the history, or zero if there's nothing to add.</summary>
    private TimeSpan HistoryCountdown;

    /// <summary>The history entry added for the text being typed, if any. It's replaced if the player goes on typing the same search.</summary>
    private string? HistoryDraft;

    private int ScrollOffset;
    private int HoveredRow = -1;
    private RowButton HoveredButton;

    /// <summary>The past search under the cursor, if any.</summary>
    private string? HoveredQuery;

    /// <summary>The entry whose location picture is open, if any.</summary>
    private Row? Previewing;

    /// <summary>The location picture for <see cref="Previewing"/>.</summary>
    private LocationSnapshot? Preview;

    /// <summary>Whether the search box has keyboard focus, so key presses are text rather than commands.</summary>
    public bool IsTyping => this.Previewing is null && this.CurrentTab == LookupTab.Items && this.SearchBox.Selected;

    private bool CanClearSearch => this.CurrentTab == LookupTab.Items && this.SearchBox.Text.Length > 0;

    private List<Row> Rows => this.CurrentTab switch
    {
        LookupTab.Crops => this.CropRows,
        LookupTab.Machines => this.MachineRows,
        _ => this.ItemRows
    };
    private int ListLeft => this.xPositionOnScreen + Padding;
    private int ListWidth => this.width - Padding * 2 - ArrowSize;
    private int ListTop => this.yPositionOnScreen + Padding + (this.CurrentTab == LookupTab.Items ? SearchBoxHeight + 16 : 0);
    private int IgnoredCount => this.CurrentTab switch
    {
        LookupTab.Crops => this.IgnoredCrops,
        LookupTab.Machines => this.IgnoredMachines,
        _ => 0
    };

    /// <summary>The bottom of the list. The "show ignored" checkbox goes below it, if anything is ignored.</summary>
    private int ListBottom => this.yPositionOnScreen + this.height - Padding - (this.IgnoredCount > 0 ? FooterHeight : 0);
    private int VisibleRows => Math.Max(1, (this.ListBottom - this.ListTop) / RowHeight);
    private int MaxScroll => Math.Max(0, this.Rows.Count - this.VisibleRows);

    /// <param name="i18n">The mod translations.</param>
    /// <param name="monitor">Where to log errors.</param>
    /// <param name="tab">The tab to show first.</param>
    public LookupMenu(ITranslationHelper i18n, IMonitor monitor, LookupTab tab)
    {
        this.I18n = i18n;
        this.Monitor = monitor;
        this.CurrentTab = tab;
        this.RebuildSchedules();
        this.SearchBox = new TextBox(Game1.content.Load<Texture2D>("LooseSprites\\textBox"), null, Game1.smallFont, Game1.textColor);

        this.SearchBox.Selected = tab == LookupTab.Items;
        this.SearchBox.OnEnterPressed += _ => this.RecordSearch();
        this.ItemRows = this.BuildHistoryRows();

        this.UpdateLayout();
    }

    /*********
    ** Input
    *********/
    public override void receiveLeftClick(int x, int y, bool playSound = true)
    {
        // a click anywhere puts the picture away
        if (this.Previewing is not null)
        {
            this.ClosePreview();
            return;
        }

        base.receiveLeftClick(x, y, playSound);

        for (int i = 0; i < this.TabButtons.Count; i++)
        {
            if (this.TabButtons[i].containsPoint(x, y))
            {
                this.SetTab((LookupTab)i);
                return;
            }
        }

        if (this.UpArrow.containsPoint(x, y))
            this.Scroll(-1);
        else if (this.DownArrow.containsPoint(x, y))
            this.Scroll(1);
        else if (this.IgnoredCount > 0 && this.GetCheckboxBounds().Contains(x, y))
            this.ToggleShowIgnored();
        else if (this.CanClearSearch && this.ClearButton.containsPoint(x, y))
        {
            this.RecordSearch();
            this.SetSearch("");
            this.performHoverAction(x, y);
        }
        else if (this.GetRowAt(x, y, RowButton.View) is Row viewRow)
            this.OpenPreview(viewRow);
        else if (this.GetRowAt(x, y, RowButton.Ignore) is Row ignoreRow)
        {
            this.ToggleIgnored(ignoreRow);
            this.performHoverAction(x, y);
        }
        else if (this.GetRowAt(x, y, RowButton.Forget) is Row forgetRow)
        {
            this.ForgetSearch(forgetRow);
            this.performHoverAction(x, y);
        }
        else if (this.GetQueryAt(x, y) is string query)
        {
            this.SetSearch(query);
            this.RecordSearch();
            this.performHoverAction(x, y);
        }
    }

    public override void receiveScrollWheelAction(int direction)
    {
        if (this.Previewing is null)
            this.Scroll(direction > 0 ? -1 : 1);
    }

    public override void receiveKeyPress(Keys key)
    {
        if (this.Previewing is not null)
        {
            if (key == Keys.Escape || Game1.options.doesInputListContain(Game1.options.menuButton, key))
                this.ClosePreview();
            return;
        }

        switch (key)
        {
            case Keys.Escape:
                this.exitThisMenu();
                return;

            case Keys.Tab:
                this.SetTab((LookupTab)(((int)this.CurrentTab + 1) % this.TabButtons.Count));
                return;

            case Keys.Up:
                this.Scroll(-1);
                return;

            case Keys.Down:
                this.Scroll(1);
                return;

            case Keys.PageUp:
                this.Scroll(-this.VisibleRows);
                return;

            case Keys.PageDown:
                this.Scroll(this.VisibleRows);
                return;
        }

        // the default handler closes the menu on the menu key (E), which would make it impossible to type that letter
        if (!this.IsTyping)
            base.receiveKeyPress(key);
    }

    public override void receiveGamePadButton(Buttons button)
    {
        // B also arrives as the menu key right after this, and that key press is what closes the location picture.
        // Closing it here too would let the key press go on to close the whole menu.
        // The menu itself is closed here while typing, because the key handler skips the menu key then.
        if (button == Buttons.B && this.IsTyping)
            this.exitThisMenu();
        else
            base.receiveGamePadButton(button);
    }

    public override void performHoverAction(int x, int y)
    {
        this.HoveredRow = -1;
        this.HoveredQuery = null;
        if (this.Previewing is not null)
            return;

        base.performHoverAction(x, y);
        this.UpArrow.tryHover(x, y);
        this.DownArrow.tryHover(x, y);
        this.ClearButton.tryHover(x, y);
        this.HoveredQuery = this.GetQueryAt(x, y);

        foreach (RowButton button in Enum.GetValues<RowButton>())
        {
            if (this.GetRowAt(x, y, button) is Row row)
            {
                this.HoveredRow = this.Rows.IndexOf(row);
                this.HoveredButton = button;
            }
        }
    }

    /*********
    ** Lifecycle
    *********/
    public override void update(GameTime time)
    {
        base.update(time);

        if (this.CurrentTab != LookupTab.Items)
            return;

        if (this.SearchBox.Text != this.LastQuery)
            this.RunSearch();
        else if (this.HistoryCountdown > TimeSpan.Zero)
        {
            if (this.HistoryCountdown <= time.ElapsedGameTime)
                this.RecordSearch();
            else
                this.HistoryCountdown -= time.ElapsedGameTime;
        }
    }

    public override void gameWindowSizeChanged(Rectangle oldBounds, Rectangle newBounds)
    {
        this.UpdateLayout();
    }

    protected override void cleanupBeforeExit()
    {
        this.RecordSearch();
        this.ReleaseResources();
        base.cleanupBeforeExit();
    }

    public override void emergencyShutDown()
    {
        this.ReleaseResources();
        base.emergencyShutDown();
    }

    private void ReleaseResources()
    {
        // release the keyboard, otherwise the game keeps sending typed text to the hidden search box
        this.SearchBox.Selected = false;

        this.Previewing = null;
        this.Preview?.Dispose();
        this.Preview = null;
    }

    /*********
    ** Searching
    *********/
    /// <summary>Replace the text in the search box and show what it finds.</summary>
    private void SetSearch(string query)
    {
        this.SearchBox.Text = query;
        this.RunSearch();
        Game1.playSound("smallSelect");
    }

    /// <summary>List what the search box's text finds, or the search history if it's empty.</summary>
    private void RunSearch()
    {
        this.LastQuery = this.SearchBox.Text;
        this.ScrollOffset = 0;

        if (string.IsNullOrWhiteSpace(this.LastQuery))
        {
            this.HistoryCountdown = TimeSpan.Zero;
            this.HistoryDraft = null;
            this.ItemRows = this.BuildHistoryRows();
            return;
        }

        this.HistoryCountdown = HistoryDelay;
        this.StoredStacks ??= ItemScanner.Scan(this.I18n);
        this.ItemRows = this.BuildItemRows(ItemScanner.Search(this.StoredStacks, this.LastQuery));
    }

    /// <summary>Add the current search to the history, unless that was already done since the text last changed.</summary>
    private void RecordSearch()
    {
        // the text may have changed since the last update
        if (this.SearchBox.Text != this.LastQuery)
            this.RunSearch();

        if (this.HistoryCountdown <= TimeSpan.Zero)
            return;
        this.HistoryCountdown = TimeSpan.Zero;

        // pausing in the middle of a word shouldn't leave the first half in the history,
        // but a search that was there before is kept (like "gold" when searching "gold bar")
        string query = this.LastQuery.Trim();
        string? unfinished = this.HistoryDraft is not null && query.StartsWith(this.HistoryDraft, StringComparison.CurrentCultureIgnoreCase)
            ? this.HistoryDraft
            : null;
        this.HistoryDraft = SearchHistory.Add(query, unfinished) ? query : null;
    }

    /// <summary>Remove a past search from the history.</summary>
    private void ForgetSearch(Row row)
    {
        if (row.Query is null)
            return;

        SearchHistory.Remove(row.Query);
        this.ItemRows = this.BuildHistoryRows();
        this.ScrollOffset = Math.Min(this.ScrollOffset, this.MaxScroll);
        Game1.playSound("drumkit6");
    }

    /*********
    ** Ignoring
    *********/
    /// <summary>Ignore an entry's crops or machines, or stop ignoring them.</summary>
    private void ToggleIgnored(Row row)
    {
        if (row.Target is null || row.IgnoreId is null)
            return;

        IgnoreList.Set(row.Target, row.IgnoreId, !row.IsIgnored);
        this.RebuildSchedules();
        Game1.playSound("drumkit6");
    }

    private void ToggleShowIgnored()
    {
        this.ShowIgnored = !this.ShowIgnored;
        this.BuildScheduleRows();
        Game1.playSound("drumkit6");
    }

    /// <summary>Scan the world again and update the crop and machine lists.</summary>
    private void RebuildSchedules()
    {
        this.CropGroups = CropScanner.Scan();
        this.MachineGroups = MachineScanner.Scan();
        this.BuildScheduleRows();
    }

    /// <summary>Update the crop and machine lists from the last scan, leaving out ignored entries unless they should be shown.</summary>
    private void BuildScheduleRows()
    {
        List<CropGroup> crops = this.CropGroups;
        List<MachineGroup> machines = this.MachineGroups;

        this.IgnoredCrops = crops.Count(group => group.IsIgnored);
        this.IgnoredMachines = machines.Count(group => group.IsIgnored);
        this.CropRows = this.BuildCropRows(crops.Where(group => this.ShowIgnored || !group.IsIgnored));
        this.MachineRows = this.BuildMachineRows(machines.Where(group => this.ShowIgnored || !group.IsIgnored));

        // the list may have gotten shorter
        this.ScrollOffset = Math.Min(this.ScrollOffset, this.MaxScroll);
    }

    /*********
    ** Location picture
    *********/
    /// <summary>Pop up a picture of where an entry is.</summary>
    private void OpenPreview(Row row)
    {
        if (row.Target is null)
            return;

        try
        {
            this.Preview?.Dispose();
            this.Preview = LocationSnapshot.Render(row.Target, PreviewTilesWide, PreviewTilesHigh);
        }
        catch (Exception ex)
        {
            this.Preview = null;
            this.Monitor.Log($"Couldn't draw a picture of {row.Target.Location.NameOrUniqueName}:\n{ex}", LogLevel.Error);
            Game1.playSound("cancel");
            return;
        }

        if (this.CurrentTab == LookupTab.Items)
            this.RecordSearch();

        this.Previewing = row;
        this.SearchBox.Selected = false;
        Game1.playSound("bigSelect");
    }

    private void ClosePreview()
    {
        this.Previewing = null;
        this.Preview?.Dispose();
        this.Preview = null;

        this.SearchBox.Selected = this.CurrentTab == LookupTab.Items;
        Game1.playSound("bigDeSelect");
    }

    /*********
    ** Drawing
    *********/
    public override void draw(SpriteBatch b)
    {
        b.Draw(Game1.fadeToBlackRect, Game1.graphics.GraphicsDevice.Viewport.Bounds, Color.Black * 0.5f);

        // tabs go first so the main box overlaps their bottom edge
        for (int i = 0; i < this.TabButtons.Count; i++)
        {
            ClickableComponent tab = this.TabButtons[i];
            bool isActive = (LookupTab)i == this.CurrentTab;
            Rectangle bounds = tab.bounds;

            drawTextureBox(b, Game1.menuTexture, BoxSource, bounds.X, bounds.Y + (isActive ? 0 : 8), bounds.Width, bounds.Height, isActive ? Color.White : Color.LightGray);

            Vector2 labelSize = Game1.smallFont.MeasureString(tab.label);
            Utility.drawTextWithShadow(b, tab.label, Game1.smallFont, new Vector2(bounds.X + (bounds.Width - labelSize.X) / 2, bounds.Y + (isActive ? 16 : 24)), Game1.textColor);
        }

        drawTextureBox(b, Game1.menuTexture, BoxSource, this.xPositionOnScreen, this.yPositionOnScreen, this.width, this.height, Color.White);

        if (this.CurrentTab == LookupTab.Items)
            this.SearchBox.Draw(b);
        if (this.CanClearSearch)
            this.ClearButton.draw(b);

        this.DrawRows(b);
        if (this.IgnoredCount > 0)
            this.DrawCheckbox(b);

        if (this.ScrollOffset > 0)
            this.UpArrow.draw(b);
        if (this.ScrollOffset < this.MaxScroll)
            this.DownArrow.draw(b);

        base.draw(b);

        if (this.Previewing is not null && this.Preview is not null)
            this.DrawPreview(b, this.Previewing, this.Preview);
        else if (this.HoveredRow >= 0 && this.HoveredRow < this.Rows.Count)
        {
            string hoverKey = this.HoveredButton switch
            {
                RowButton.View => "view",
                RowButton.Forget => "items.forget",
                _ => this.Rows[this.HoveredRow].IsIgnored ? "ignore.undo" : "ignore"
            };
            drawHoverText(b, this.I18n.Get(hoverKey), Game1.smallFont);
        }

        this.drawMouse(b);
    }

    private void DrawRows(SpriteBatch b)
    {
        int left = this.ListLeft;
        int top = this.ListTop;

        List<Row> rows = this.Rows;
        if (rows.Count == 0)
        {
            Utility.drawTextWithShadow(b, this.GetEmptyText(), Game1.smallFont, new Vector2(left + 8, top + 16), Game1.textColor);
            return;
        }

        int last = Math.Min(rows.Count, this.ScrollOffset + this.VisibleRows);

        for (int i = this.ScrollOffset; i < last; i++)
        {
            Row row = rows[i];
            int y = top + (i - this.ScrollOffset) * RowHeight;

            if (row.IsHeader)
            {
                Utility.drawTextWithShadow(b, row.Text, Game1.dialogueFont, new Vector2(left + 8, y + 12), Game1.textColor);
                continue;
            }

            if (row.Query is not null)
            {
                if (row.Query == this.HoveredQuery)
                    b.Draw(Game1.staminaRect, new Rectangle(left, y, this.ListWidth, RowHeight), Color.White * 0.25f);

                float queryX = left + 24;
                DrawFittedText(b, row.Text, queryX, y, this.GetButtonBounds(i - this.ScrollOffset, RowButton.Forget).X - 8 - queryX, Game1.textColor, 1f);
                this.DrawRowButton(b, i, RowButton.Forget, CrossSource, 1f);
                continue;
            }

            float opacity = row.IsIgnored ? 0.5f : 1f;
            row.Icon?.drawInMenu(b, new Vector2(left + 16, y), 0.75f, opacity, 0.9f, StackDrawType.HideButShowQuality, Color.White, false);

            Color color = (row.IsWarning ? Color.Firebrick : Game1.textColor) * opacity;

            // shrink long names so they don't run into the details, and long details so they don't run under the buttons
            float textX = left + 88;
            float detailX = left + this.ListWidth * 0.42f;
            RowButton lastButton = row.IgnoreId is not null ? RowButton.Ignore : RowButton.View;
            float buttonsX = this.GetButtonBounds(i - this.ScrollOffset, lastButton).X;
            DrawFittedText(b, row.Text, textX, y, detailX - 8 - textX, color, opacity);
            DrawFittedText(b, row.Detail, detailX, y, buttonsX - 8 - detailX, color, opacity);

            if (row.Target is not null)
            {
                this.DrawRowButton(b, i, RowButton.View, MagnifierSource, 1f);

                // the "!" is bright while reminders are on, and faded while they're ignored
                if (row.IgnoreId is not null)
                    this.DrawRowButton(b, i, RowButton.Ignore, ExclamationSource, row.IsIgnored ? 0.35f : 1f);
            }
        }
    }

    /// <summary>Draw text centered vertically in a row, shrunk if needed to fit the space it has.</summary>
    /// <param name="b">The sprite batch being drawn.</param>
    /// <param name="text">The text to draw.</param>
    /// <param name="x">The left edge of the text.</param>
    /// <param name="rowY">The top edge of the row.</param>
    /// <param name="space">The width the text must fit in.</param>
    /// <param name="color">The text color.</param>
    /// <param name="opacity">The shadow opacity.</param>
    private static void DrawFittedText(SpriteBatch b, string text, float x, int rowY, float space, Color color, float opacity)
    {
        Vector2 size = Game1.smallFont.MeasureString(text);
        float scale = Math.Min(1f, space / Math.Max(1f, size.X));
        Utility.drawTextWithShadow(b, text, Game1.smallFont, new Vector2(x, rowY + (RowHeight - size.Y * scale) / 2), color, scale, shadowIntensity: opacity);
    }

    /// <summary>Draw one of the buttons at the end of an entry, slightly bigger while the cursor is on it.</summary>
    private void DrawRowButton(SpriteBatch b, int rowIndex, RowButton button, Rectangle source, float opacity)
    {
        Rectangle bounds = this.GetButtonBounds(rowIndex - this.ScrollOffset, button);
        float scale = rowIndex == this.HoveredRow && button == this.HoveredButton ? 3.3f : 3f;
        var middle = new Vector2(bounds.Center.X, bounds.Center.Y);
        b.Draw(Game1.mouseCursors, middle, source, Color.White * opacity, 0f, new Vector2(source.Width / 2f, source.Height / 2f), scale, SpriteEffects.None, 0.9f);
    }

    /// <summary>Draw the "show ignored" checkbox below the list.</summary>
    private void DrawCheckbox(SpriteBatch b)
    {
        string label = this.GetCheckboxLabel();
        Rectangle bounds = this.GetCheckboxBounds();
        Rectangle source = this.ShowIgnored ? OptionsCheckbox.sourceRectChecked : OptionsCheckbox.sourceRectUnchecked;

        b.Draw(Game1.mouseCursors, new Rectangle(bounds.X, bounds.Y, CheckboxSize, CheckboxSize), source, Color.White);
        float labelY = bounds.Y + (CheckboxSize - Game1.smallFont.MeasureString(label).Y) / 2;
        Utility.drawTextWithShadow(b, label, Game1.smallFont, new Vector2(bounds.X + CheckboxSize + 12, labelY), Game1.textColor);
    }

    /// <summary>Draw the framed location picture over the list, with the entry's tiles highlighted.</summary>
    private void DrawPreview(SpriteBatch b, Row row, LocationSnapshot snapshot)
    {
        const int border = 24;
        const int titleGap = 12;

        string title = $"{row.Text} - {row.Detail}";
        Vector2 titleSize = Game1.smallFont.MeasureString(title);

        int pictureWidth = (int)(snapshot.Texture.Width * PreviewScale);
        int pictureHeight = (int)(snapshot.Texture.Height * PreviewScale);
        int boxWidth = Math.Max(pictureWidth, (int)titleSize.X) + border * 2;
        int boxHeight = pictureHeight + (int)titleSize.Y + titleGap + border * 2;
        int boxX = (Game1.uiViewport.Width - boxWidth) / 2;
        int boxY = (Game1.uiViewport.Height - boxHeight) / 2;
        int pictureX = boxX + (boxWidth - pictureWidth) / 2;
        int pictureY = boxY + border + (int)titleSize.Y + titleGap;

        b.Draw(Game1.fadeToBlackRect, Game1.graphics.GraphicsDevice.Viewport.Bounds, Color.Black * 0.4f);
        drawTextureBox(b, Game1.menuTexture, BoxSource, boxX, boxY, boxWidth, boxHeight, Color.White);
        Utility.drawTextWithShadow(b, title, Game1.smallFont, new Vector2(boxX + (boxWidth - titleSize.X) / 2, boxY + border), Game1.textColor);
        b.Draw(snapshot.Texture, new Rectangle(pictureX, pictureY, pictureWidth, pictureHeight), Color.White);

        // pulse the highlight so it stands out from the scenery
        float pulse = 0.6f + 0.3f * (float)Math.Sin(Game1.currentGameTime.TotalGameTime.TotalMilliseconds / 250.0);
        int tileSize = (int)(Game1.tileSize * PreviewScale);
        var picture = new Rectangle(pictureX, pictureY, pictureWidth, pictureHeight);

        foreach (Vector2 tile in row.Target!.Tiles)
        {
            Vector2 offset = (tile * Game1.tileSize - snapshot.Origin) * PreviewScale;
            var area = new Rectangle(pictureX + (int)offset.X, pictureY + (int)offset.Y, tileSize, tileSize);

            if (picture.Contains(area))
                b.Draw(Game1.mouseCursors, area, HighlightSource, Color.White * pulse);
        }
    }

    private string GetEmptyText()
    {
        if (this.IgnoredCount > 0)
            return this.I18n.Get("ignore.all");
        if (this.CurrentTab == LookupTab.Crops)
            return this.I18n.Get("crops.empty");
        if (this.CurrentTab == LookupTab.Machines)
            return this.I18n.Get("machines.empty");

        string query = this.SearchBox.Text.Trim();
        return query.Length == 0
            ? this.I18n.Get("items.empty-query")
            : this.I18n.Get("items.no-results", new { query });
    }

    /*********
    ** Layout and state
    *********/
    /// <summary>Position everything for the current window size.</summary>
    private void UpdateLayout()
    {
        this.width = Math.Min(1000, Game1.uiViewport.Width - 64);
        this.height = Math.Min(720, Game1.uiViewport.Height - 64 - TabHeight);

        Vector2 topLeft = Utility.getTopLeftPositionForCenteringOnScreen(this.width, this.height);
        this.xPositionOnScreen = (int)topLeft.X;
        this.yPositionOnScreen = (int)topLeft.Y + TabHeight / 2;
        this.initializeUpperRightCloseButton();

        this.TabButtons.Clear();
        int tabX = this.xPositionOnScreen + Padding;
        foreach (LookupTab tab in Enum.GetValues<LookupTab>())
        {
            string label = this.I18n.Get(tab switch
            {
                LookupTab.Crops => "tab.crops",
                LookupTab.Machines => "tab.machines",
                _ => "tab.items"
            });
            int tabWidth = (int)Game1.smallFont.MeasureString(label).X + 64;

            // tabs stick out above the main box and tuck 16px behind its top edge
            this.TabButtons.Add(new ClickableComponent(new Rectangle(tabX, this.yPositionOnScreen - TabHeight + 16, tabWidth, TabHeight), tab.ToString(), label));
            tabX += tabWidth + 8;
        }

        this.SearchBox.X = this.xPositionOnScreen + Padding;
        this.SearchBox.Y = this.yPositionOnScreen + Padding;
        this.SearchBox.Width = this.width - Padding * 2 - ClearButtonSize - 24;
        this.ClearButton = new ClickableTextureComponent(
            new Rectangle(this.SearchBox.X + this.SearchBox.Width + 12, this.SearchBox.Y + (SearchBoxHeight - ClearButtonSize) / 2, ClearButtonSize, ClearButtonSize),
            Game1.mouseCursors, CrossSource, 3f
        );

        int arrowX = this.xPositionOnScreen + this.width - Padding - ArrowSize + 4;
        this.UpArrow = new ClickableTextureComponent(new Rectangle(arrowX, this.ListTop, 44, ArrowSize), Game1.mouseCursors, UpArrowSource, 4f);
        this.DownArrow = new ClickableTextureComponent(new Rectangle(arrowX, this.yPositionOnScreen + this.height - Padding - ArrowSize, 44, ArrowSize), Game1.mouseCursors, DownArrowSource, 4f);

        this.Scroll(0);
    }

    private void SetTab(LookupTab tab)
    {
        if (tab == this.CurrentTab)
            return;

        if (this.CurrentTab == LookupTab.Items)
            this.RecordSearch();

        this.CurrentTab = tab;
        this.ScrollOffset = 0;
        this.SearchBox.Selected = tab == LookupTab.Items;
        this.UpArrow.bounds.Y = this.ListTop;
        Game1.playSound("smallSelect");
    }

    private void Scroll(int rows)
    {
        int previous = this.ScrollOffset;
        this.ScrollOffset = Math.Clamp(this.ScrollOffset + rows, 0, this.MaxScroll);

        if (this.ScrollOffset != previous)
            Game1.playSound("shiny4");
    }

    private string GetCheckboxLabel()
    {
        return this.I18n.Get("ignore.show", new { count = this.IgnoredCount });
    }

    /// <summary>Get the clickable area of the "show ignored" checkbox, including its label.</summary>
    private Rectangle GetCheckboxBounds()
    {
        int labelWidth = (int)Game1.smallFont.MeasureString(this.GetCheckboxLabel()).X;
        return new Rectangle(this.ListLeft + 8, this.ListBottom + FooterHeight - CheckboxSize, CheckboxSize + 12 + labelWidth, CheckboxSize);
    }

    /// <summary>Get the area of a button for a visible row.</summary>
    /// <param name="visibleIndex">The row's position on screen, where 0 is the top visible row.</param>
    /// <param name="button">The button to get.</param>
    private Rectangle GetButtonBounds(int visibleIndex, RowButton button)
    {
        // the ignore button goes left of the view button; any other button is at the end of the row
        int slot = button == RowButton.Ignore ? 2 : 1;

        return new Rectangle(
            this.ListLeft + this.ListWidth - RowButtonSize * slot - 8,
            this.ListTop + visibleIndex * RowHeight + (RowHeight - RowButtonSize) / 2,
            RowButtonSize,
            RowButtonSize
        );
    }

    /// <summary>Get the row whose button of the given kind is under the cursor, if any.</summary>
    private Row? GetRowAt(int x, int y, RowButton button)
    {
        List<Row> rows = this.Rows;
        int last = Math.Min(rows.Count, this.ScrollOffset + this.VisibleRows);

        for (int i = this.ScrollOffset; i < last; i++)
        {
            bool hasButton = button switch
            {
                RowButton.View => rows[i].Target is not null,
                RowButton.Ignore => rows[i].IgnoreId is not null,
                _ => rows[i].Query is not null
            };
            if (hasButton && this.GetButtonBounds(i - this.ScrollOffset, button).Contains(x, y))
                return rows[i];
        }

        return null;
    }

    /// <summary>Get the past search whose row is under the cursor, if any.</summary>
    private string? GetQueryAt(int x, int y)
    {
        if (x < this.ListLeft || x >= this.ListLeft + this.ListWidth || y < this.ListTop)
            return null;

        int visibleIndex = (y - this.ListTop) / RowHeight;
        int index = this.ScrollOffset + visibleIndex;
        return visibleIndex < this.VisibleRows && index < this.Rows.Count
            ? this.Rows[index].Query
            : null;
    }

    /*********
    ** Row building
    *********/
    /// <summary>Turn the crop groups into list rows, with a dated header before each harvest day.</summary>
    private List<Row> BuildCropRows(IEnumerable<CropGroup> groups)
    {
        var rows = new List<Row>();
        SDate today = SDate.Now();

        foreach (IGrouping<int, CropGroup> day in groups.GroupBy(group => group.DaysLeft))
        {
            rows.Add(new Row(this.GetDayHeader(today, day.Key, isReady: day.Key == 0), IsHeader: true));

            foreach (CropGroup group in day)
            {
                var notes = new List<string>();
                if (group.NeedsWater)
                    notes.Add(this.I18n.Get("crops.needs-water"));
                if (group.DiesFirst)
                    notes.Add(this.I18n.Get("crops.dies-first"));

                string detail = notes.Count > 0
                    ? $"{group.LocationName} ({string.Join(", ", notes)})"
                    : group.LocationName;

                rows.Add(new Row($"{group.Harvest.DisplayName} x{group.Count}", detail, group.Harvest, group.Target, IsWarning: group.DiesFirst, IgnoreId: group.HarvestId, IsIgnored: group.IsIgnored));
            }
        }

        return rows;
    }

    /// <summary>Turn the machine groups into list rows, with a header before each finish day.</summary>
    private List<Row> BuildMachineRows(IEnumerable<MachineGroup> groups)
    {
        var rows = new List<Row>();
        SDate today = SDate.Now();

        foreach (var day in groups.GroupBy(group => (group.IsReady, group.DaysLeft)))
        {
            rows.Add(new Row(this.GetDayHeader(today, day.Key.DaysLeft, day.Key.IsReady), IsHeader: true));

            foreach (MachineGroup group in day)
            {
                string detail = $"{group.MachineName} - {group.LocationName}";

                // machines finishing today show the time, or the time range if they don't all finish together
                if (group.EarliestTime is int earliest && group.LatestTime is int latest)
                {
                    detail += earliest == latest
                        ? $" ({Game1.getTimeOfDayString(earliest)})"
                        : $" ({Game1.getTimeOfDayString(earliest)} - {Game1.getTimeOfDayString(latest)})";
                }

                rows.Add(new Row($"{group.Output.DisplayName} x{group.Count}", detail, group.Output, group.Target, IgnoreId: group.MachineId, IsIgnored: group.IsIgnored));
            }
        }

        return rows;
    }

    /// <summary>Get the header text for a group of things which are ready on the same day.</summary>
    /// <param name="today">The current date.</param>
    /// <param name="days">The number of days from today.</param>
    /// <param name="isReady">Whether the things can be collected right now.</param>
    private string GetDayHeader(SDate today, int days, bool isReady)
    {
        if (isReady)
            return this.I18n.Get("date.ready");

        string date = today.AddDays(days).ToLocaleString(withYear: false);
        return days switch
        {
            0 => this.I18n.Get("date.today"),
            1 => this.I18n.Get("date.tomorrow", new { date }),
            _ => this.I18n.Get("date.in-days", new { days, date })
        };
    }

    /// <summary>Turn the search history into list rows under a header, or an empty list if there's no history.</summary>
    private List<Row> BuildHistoryRows()
    {
        var rows = new List<Row>();

        foreach (string query in SearchHistory.Load())
        {
            if (rows.Count == 0)
                rows.Add(new Row(this.I18n.Get("items.history"), IsHeader: true));
            rows.Add(new Row(query, Query: query));
        }

        return rows;
    }

    /// <summary>Turn the search results into list rows.</summary>
    private List<Row> BuildItemRows(List<ItemHit> hits)
    {
        var rows = new List<Row>();

        foreach (ItemHit hit in hits)
        {
            string where = hit.LocationName.Length > 0
                ? $"{hit.Container} - {hit.LocationName}"
                : hit.Container;

            rows.Add(new Row($"{hit.Name} x{hit.Count}", where, hit.Item, hit.Target));
        }

        return rows;
    }
}
