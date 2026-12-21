using UnityEngine;

public enum PlazaEntryDestination
{
    None = 0,
    CharacterSelect = 1,
    QuickMatch = 2,
    ComboGuide = 3
}

public static class PlazaEntryRequest
{
    public static PlazaEntryDestination PendingDestination { get; private set; } = PlazaEntryDestination.None;

    public static void Request(PlazaEntryDestination destination)
    {
        PendingDestination = destination;
    }

    public static PlazaEntryDestination Consume()
    {
        var dest = PendingDestination;
        PendingDestination = PlazaEntryDestination.None;
        return dest;
    }
}