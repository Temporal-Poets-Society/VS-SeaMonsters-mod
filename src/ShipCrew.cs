using System;
using Hansa;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;

namespace SeaMonsters;

public static class ShipCrew
{
    public static bool WithinDeck(ShipDefinition def, Vec3d local) => def != null
        && local.X >= (def.Grid?.OX ?? -def.Length / 2) - 2
        && local.X <= (def.Grid?.MaxX ?? def.Length / 2) + 2 && Math.Abs(local.Z) <= def.Beam / 2 + 2
        && local.Y >= def.KeelY - 1 && local.Y <= def.DeckY + 6;

    public static bool IsAboard(EntityShip ship, Entity passenger) => ship?.Def != null && passenger != null
        && passenger.Alive && passenger.Pos.Dimension == ship.Pos.Dimension
        && (passenger is EntityAgent agent && agent.MountedOn?.Entity?.EntityId == ship.EntityId
            || WithinDeck(ship.Def, ship.WorldToLocal(passenger.Pos.X, passenger.Pos.Y, passenger.Pos.Z)));

    public static bool HasCrew(EntityShip ship)
    {
        if (ship.Manned()) return true;
        foreach (var player in ship.World.AllOnlinePlayers)
            if (IsAboard(ship, player.Entity)) return true;
        return false;
    }
}
