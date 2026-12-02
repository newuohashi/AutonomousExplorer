using System;
using System.Linq;
using AutonomousExplorer.Domain.Actors;
using AutonomousExplorer.Domain.Common;
using AutonomousExplorer.Domain.Definitions;
using AutonomousExplorer.Domain.Enemies;
using AutonomousExplorer.Domain.Navigation;
using AutonomousExplorer.Domain.Perception;
using AutonomousExplorer.Domain.World;
using UnityEngine;
using Terrain = AutonomousExplorer.Domain.World.Terrain;

public static class VerifyT008
{
    public static void Run()
    {
        if (!Application.isPlaying) throw new InvalidOperationException("Play Mode is required.");
        var cells = new MapCell[8, 3];
        for (int x = 0; x < 8; x++) for (int z = 0; z < 3; z++) cells[x, z] = new MapCell(Terrain.Floor);
        var map = new GridMap(cells);
        var target = new ActorState(EntityRef.Character("10000000000000000000000000000001"), "Job", "Job", "Profile",
            new CombatStats(100, 12, 3, 10, 2, 6), 100, new WorldPosition(3.5, 1.5), new WorldPosition(1, 0));
        var enemy = new ActorState(EntityRef.Enemy(1), "Enemy", null, null,
            new CombatStats(40, 7, 1, 8, 2, 2), 40, new WorldPosition(1.5, 1.5), new WorldPosition(1, 0));
        var perception = new PerceptionService();
        var pursuit = new EnemyPursuitService(new GridPathfinder());
        var frame = perception.Update(map, new[] { enemy, target });
        var intent = pursuit.UpdateIntent(map, enemy, frame.Observers[enemy.Entity], Array.Empty<PursuitEndNotification>());
        if (!intent.IsPursuing || intent.Memory.Target != target.Entity || intent.Route.Last() != new CellCoord(3, 1))
            throw new Exception("Acquisition failed.");
        target.SetMovement(new MovementPlan(new[] { new CellCoord(3, 1), new CellCoord(4, 1), new CellCoord(5, 1) }, 2));
        target.AdvanceMovement(1);
        frame = perception.Update(map, new[] { enemy, target });
        intent = pursuit.UpdateIntent(map, enemy, frame.Observers[enemy.Entity], Array.Empty<PursuitEndNotification>());
        if (intent.Memory.LastSeenCell != new CellCoord(3, 1)) throw new Exception("Invisible position leaked into memory.");
        enemy.SetMovement(new MovementPlan(intent.Route, 2)); enemy.AdvanceMovement(0.1);
        var position = enemy.Position;
        intent = pursuit.UpdateIntent(map, enemy, frame.Observers[enemy.Entity],
            new[] { new PursuitEndNotification(target.Entity, PursuitEndReason.EnteredSafe) });
        if (intent.IsPursuing || enemy.Pursuit != null || enemy.Movement != null || enemy.Position != position)
            throw new Exception("Identity-only termination did not cancel without teleporting.");
        target.SetHP(0);
        if (perception.Update(map, new[] { enemy, target }).PartyVisibleCells.Count != 0 || !map.GetCell(new CellCoord(3, 1)).Explored)
            throw new Exception("Current visibility/exploration separation failed.");
        Debug.Log("TK-008 smoke PASS: visible acquisition, last-seen-only pursuit, identity-only Safe termination, no teleport, persistent exploration/current fog.");
    }
}
