using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using StardewValley;
using StardewValley.Objects;
using SObject = StardewValley.Object;

namespace UniversalLookup.Framework;

/// <summary>A set of machines in one location which hold the same product and finish on the same day.</summary>
internal sealed class MachineGroup
{
    /// <summary>The item being produced (or the machine itself, if it doesn't reveal its product until it's done).</summary>
    public Item Output { get; }

    /// <summary>The display name of the machine (like "Keg").</summary>
    public string MachineName { get; }

    /// <summary>The machine's item ID, used to ignore it.</summary>
    public string MachineId { get; }

    /// <summary>Where the machines are: their location and tiles.</summary>
    public ViewTarget Target { get; }

    /// <summary>Whether the product can be collected now.</summary>
    public bool IsReady { get; }

    /// <summary>The number of days until the product is ready (0 for today).</summary>
    public int DaysLeft { get; }

    /// <summary>Whether the player doesn't want reminders for these machines.</summary>
    public bool IsIgnored { get; }

    /// <summary>The total number of items being produced.</summary>
    public int Count { get; set; }

    /// <summary>The time of day the first machine finishes in 26-hour format, or null if they finish overnight.</summary>
    public int? EarliestTime { get; set; }

    /// <summary>The time of day the last machine finishes in 26-hour format, or null if they finish overnight.</summary>
    public int? LatestTime { get; set; }

    /// <summary>The display name of the location the machines are in.</summary>
    public string LocationName => LocationNames.Get(this.Target.Location);

    public MachineGroup(Item output, string machineName, string machineId, ViewTarget target, bool isReady, int daysLeft, bool isIgnored)
    {
        this.Output = output;
        this.MachineName = machineName;
        this.MachineId = machineId;
        this.Target = target;
        this.IsReady = isReady;
        this.DaysLeft = daysLeft;
        this.IsIgnored = isIgnored;
    }
}

/// <summary>Finds every machine that's working or waiting to be emptied, and works out when it finishes.</summary>
internal static class MachineScanner
{
    /// <summary>The length of a full day as machines count it: 6am to 2am is 1200 minutes, and the night counts as 400 more.</summary>
    private const int MinutesPerDay = 1600;

    /// <summary>The number of machine minutes from waking up (6am) to passing out (2am).</summary>
    private const int MinutesAwake = 1200;

    /// <summary>Get all busy machines, grouped and sorted by when they finish.</summary>
    public static List<MachineGroup> Scan()
    {
        var groups = new Dictionary<(bool IsReady, int DaysLeft, string OutputId, string OutputName, int Quality, string MachineId, string Location, bool IsIgnored), MachineGroup>();
        HashSet<string> ignored = IgnoreList.Load();

        Utility.ForEachLocation(location =>
        {
            foreach ((Vector2 tile, SObject machine) in location.objects.Pairs)
            {
                if (!TryGetFinishTime(machine, out bool isReady, out int daysLeft, out int? time))
                    continue;

                // most machines hold their product while working; a few only reveal it at the end
                Item output = machine.heldObject.Value ?? (Item)machine;

                bool isIgnored = ignored.Contains(IgnoreList.GetKey(location, tile, machine.QualifiedItemId));

                var key = (isReady, daysLeft, output.QualifiedItemId, output.DisplayName, output.Quality, machine.QualifiedItemId, location.NameOrUniqueName, isIgnored);
                if (!groups.TryGetValue(key, out MachineGroup? group))
                    groups[key] = group = new MachineGroup(output, machine.DisplayName, machine.QualifiedItemId, new ViewTarget(location, new List<Vector2>()), isReady, daysLeft, isIgnored);

                group.Target.Tiles.Add(tile);
                group.Count += machine.heldObject.Value?.Stack ?? 1;
                if (time is int finish)
                {
                    group.EarliestTime = Math.Min(group.EarliestTime ?? finish, finish);
                    group.LatestTime = Math.Max(group.LatestTime ?? finish, finish);
                }
            }

            return true;
        });

        return groups.Values
            .OrderByDescending(group => group.IsReady)
            .ThenBy(group => group.DaysLeft)
            .ThenBy(group => group.EarliestTime ?? int.MaxValue)
            .ThenBy(group => group.Output.DisplayName)
            .ThenBy(group => group.LocationName)
            .ToList();
    }

    /// <summary>Get when a machine finishes, if it's a machine that's working or waiting to be emptied.</summary>
    /// <param name="machine">The object to check.</param>
    /// <param name="isReady">Whether the product can be collected now.</param>
    /// <param name="daysLeft">The number of days until it's ready (0 for today).</param>
    /// <param name="time">The time of day it finishes in 26-hour format, or null if it's ready now or finishes overnight.</param>
    /// <returns>Returns whether the object is a busy machine.</returns>
    private static bool TryGetFinishTime(SObject machine, out bool isReady, out int daysLeft, out int? time)
    {
        isReady = false;
        daysLeft = 0;
        time = null;

        // chests inside objects (like auto-grabbers) are storage, not products
        if (machine is Chest || machine.heldObject.Value is Chest)
            return false;

        if (machine.readyForHarvest.Value)
        {
            isReady = true;
            return machine.heldObject.Value is not null;
        }

        // casks age a set amount each night instead of counting minutes
        if (machine is Cask cask)
        {
            if (cask.heldObject.Value is null || cask.agingRate.Value <= 0)
                return false;

            daysLeft = Math.Max(1, (int)Math.Ceiling(cask.daysToMature.Value / cask.agingRate.Value));
            return true;
        }

        if (machine.MinutesUntilReady <= 0 || (machine.heldObject.Value is null && machine.GetMachineData() is null))
            return false;

        int minutesSinceWaking = Utility.ConvertTimeToMinutes(Game1.timeOfDay) - Utility.ConvertTimeToMinutes(600);
        int finish = minutesSinceWaking + machine.MinutesUntilReady;
        daysLeft = finish / MinutesPerDay;
        int minutesIntoDay = finish % MinutesPerDay;

        // finishing after 2am means it's done when the player wakes up the next morning
        if (minutesIntoDay > MinutesAwake)
            daysLeft++;
        else
            time = Utility.ConvertMinutesToTime(Utility.ConvertTimeToMinutes(600) + minutesIntoDay);

        return true;
    }
}
