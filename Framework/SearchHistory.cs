using System;
using System.Collections.Generic;
using System.Linq;
using StardewValley;

namespace UniversalLookup.Framework;

/// <summary>Remembers what the player searched for, newest first.</summary>
/// <remarks>This is stored on the player, so it's kept in the save file and each multiplayer player has their own list.</remarks>
internal static class SearchHistory
{
    private const string DataKey = "koori.UniversalLookup/SearchHistory";
    private const char Separator = '\n';
    private const int MaxEntries = 20;

    /// <summary>Get the remembered searches, newest first.</summary>
    public static List<string> Load()
    {
        return Game1.player.modData.TryGetValue(DataKey, out string? data)
            ? data.Split(Separator, StringSplitOptions.RemoveEmptyEntries).ToList()
            : new List<string>();
    }

    /// <summary>Put a search at the top of the list, dropping the oldest one if the list is full.</summary>
    /// <param name="query">The search text.</param>
    /// <param name="replaces">An unfinished version of the same search to remove, if any.</param>
    /// <returns>Returns whether the search wasn't in the list before.</returns>
    public static bool Add(string query, string? replaces = null)
    {
        List<string> entries = Load();
        if (replaces is not null)
            entries.RemoveAll(entry => IsSame(entry, replaces));
        bool isNew = entries.RemoveAll(entry => IsSame(entry, query)) == 0;

        entries.Insert(0, query);
        Save(entries.Take(MaxEntries));
        return isNew;
    }

    /// <summary>Forget a search.</summary>
    public static void Remove(string query)
    {
        Save(Load().Where(entry => !IsSame(entry, query)));
    }

    /// <summary>Get whether two searches find the same things, since searching ignores case.</summary>
    private static bool IsSame(string a, string b)
    {
        return a.Equals(b, StringComparison.CurrentCultureIgnoreCase);
    }

    private static void Save(IEnumerable<string> entries)
    {
        string data = string.Join(Separator, entries);

        if (data.Length > 0)
            Game1.player.modData[DataKey] = data;
        else
            Game1.player.modData.Remove(DataKey);
    }
}
