using System;
using AutonomousExplorer.Domain.Actors;
using AutonomousExplorer.Domain.Common;
using AutonomousExplorer.Domain.Definitions;
using AutonomousExplorer.Domain.Navigation;
using AutonomousExplorer.Domain.World;
using UnityEngine;

public static class VerifyT005
{
    public static void Run()
    {
        if (!Application.isPlaying) throw new InvalidOperationException("Play Mode is required.");
        var stats = new CombatStats(100, 12, 3, 10, 2.5, 5);
        var a = new ActorState(EntityRef.Character("e84410c28b164b4fab9e95708237ad01"),
            "Engineer", "Engineer", "Cautious", stats, 100, new WorldPosition(0.5,0.5), new WorldPosition(1,0));
        var b = new ActorState(EntityRef.Enemy(1), "Enemy", null, null, stats, 100,
            new WorldPosition(0.5,0.5), new WorldPosition(1,0));
        var index = new OccupancyIndex(); index.Rebuild(new[] { a,b });
        if (index.Query(new CellCoord(0,0)).Count != 2) throw new Exception("Shared occupancy failed.");
        a.SetMovement(new MovementPlan(new[] { new CellCoord(0,0), new CellCoord(1,0), new CellCoord(2,0) }, 2));
        a.AdvanceMovement(0.3);
        index.Move(a.Entity, new CellCoord(0,0), a.Position.ToCell());
        if (a.Position.ToCell() != new CellCoord(1,0) || index.Query(new CellCoord(1,0)).Count != 1)
            throw new Exception("Continuous boundary crossing failed.");
        var restored = MovementPlan.Restore(new[] { new CellCoord(0,0), new CellCoord(1,0), new CellCoord(2,0) },
            2, a.Movement.SegmentIndex, a.Movement.SegmentDistance, a.Movement.Elapsed);
        if (restored.Position != a.Position) throw new Exception("Progress restore failed.");
        var stopped = a.Position; a.EnterBattle(1); a.AdvanceMovement(1);
        if (a.Position != stopped || b.HP != 100) throw new Exception("Battle stop or actor isolation failed.");
        Debug.Log("TK-005 smoke PASS: continuous crossing, shared/derived occupancy, progress restore, battle stop, independent actors.");
    }
}
