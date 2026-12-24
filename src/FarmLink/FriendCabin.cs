using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using StardewValley;
using StardewValley.Buildings;
using StardewValley.TerrainFeatures;

namespace FarmLink;

/// <summary>Nobody can join a farm without a cabin. An old farm often has none, so FarmLink offers to put one up.</summary>
internal static class FriendCabin
{
    private const string Type = "Cabin";
    private const int Doorway = 3; // tiles that stay free around the house's own door

    public static bool IsMissing => !Game1.getAllFarmhands().Any();

    /// <summary>Ask the host, who has to stand on the farm. Only a "yes" changes anything.</summary>
    public static void Offer(Farm farm) => farm.createQuestionDialogue("Your friend needs a cabin to live in. Put one near your house now? It's free.",
        new Response[] { new("Yes", "Yes, please"), new("No", "Not now") }, (_, answer) =>
        {
            if (answer == "Yes")
                Game1.addHUDMessage(Build(farm) ? new HUDMessage("The cabin is ready. Your friend can come in!", HUDMessage.newQuest_type)
                    : new HUDMessage("There's no room near your house. Clear some space and come back out.", HUDMessage.error_type));
        });

    /// <summary>Put it on the nearest free spot that one can walk to from the house. Crops, paths, trees and everything else on the farm stay.</summary>
    private static bool Build(Farm farm)
    {
        if (!Building.TryGetData(Type, out var data))
            return false;
        Point house = farm.GetMainFarmHouseEntry(), door = new(data.HumanDoor.X, data.HumanDoor.Y + 1);
        foreach (Point inFront in Reachable(farm, house))
        {
            Rectangle place = new(inFront.X - door.X, inFront.Y - door.Y, data.Size.X, data.Size.Y), doorway = new(house.X - Doorway, house.Y - Doorway, 2 * Doorway + 1, 2 * Doorway + 1);
            if (!place.Intersects(doorway) && Tiles(place).All(tile => farm.isBuildable(tile) && (!farm.terrainFeatures.TryGetValue(tile, out TerrainFeature? thing) || thing is Grass))
                && farm.buildStructure(Type, new Vector2(place.X, place.Y), Game1.player, out _, magicalConstruction: true))
                return true;
        }
        return false;
    }

    /// <summary>All places that one can walk to, the nearest first.</summary>
    private static IEnumerable<Point> Reachable(Farm farm, Point start)
    {
        HashSet<Point> seen = new() { start };
        Queue<Point> next = new(seen);
        while (next.TryDequeue(out Point here))
        {
            yield return here;
            foreach (Point step in new Point[] { new(0, 1), new(1, 0), new(-1, 0), new(0, -1) })
            {
                Point there = here + step;
                if (farm.isTileOnMap(there.X, there.Y) && farm.isBuildable(there.ToVector2(), onlyNeedsToBePassable: true) && seen.Add(there))
                    next.Enqueue(there);
            }
        }
    }

    private static IEnumerable<Vector2> Tiles(Rectangle place) =>
        Enumerable.Range(place.X, place.Width).SelectMany(x => Enumerable.Range(place.Y, place.Height).Select(y => new Vector2(x, y)));
}
