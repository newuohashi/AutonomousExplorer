using System;
using AutonomousExplorer.Domain.Actors;
using AutonomousExplorer.Domain.AI;
using AutonomousExplorer.Domain.Common;
using AutonomousExplorer.Domain.Definitions;
using AutonomousExplorer.Domain.Events;
using AutonomousExplorer.Domain.Expeditions;
using AutonomousExplorer.Domain.Items;
using AutonomousExplorer.Domain.Requests;
using AutonomousExplorer.Domain.Results;
using AutonomousExplorer.Domain.World;
using UnityEngine;

public static class VerifyT006
{
    public static void Run()
    {
        if (!Application.isPlaying) throw new InvalidOperationException("Play Mode is required.");
        var id = EntityRef.Character("10000000000000000000000000000001");
        var other = EntityRef.Character("10000000000000000000000000000002");
        var actor = new ActorState(id, "Engineer", "Engineer", "Cautious", new CombatStats(100, 12, 3, 10, 2.5, 5),
            100, new WorldPosition(0.5, 0.5), new WorldPosition(1, 0));
        var map = new GridMap(new MapCell[2, 2]);
        var world = new ExpeditionState("smoke", 123, map, new[] { actor }, Array.Empty<Inventory>(), Array.Empty<ItemInstance>());
        actor.SetHP(1);
        if (world.Actors[id].HP != 100) throw new Exception("Actor input isolation failed.");
        world.SetPause(PauseReasons.Manual | PauseReasons.Event, true); world.SetPause(PauseReasons.Event, false);
        if (world.AdvanceClock(0.1) || world.Tick != 0) throw new Exception("Independent pause failed.");
        world.SetPause(PauseReasons.Manual, false);
        if (!world.AdvanceClock(0.1) || world.Tick != 1) throw new Exception("Clock advance failed.");
        var request = new TransferRequest(1, id, other, 3, new ActionCandidate("Heal", id)).Approaching().AddApproachTime(2);
        if (request.Suspend().AddApproachTime(10).Elapsed != 2 || request.Complete().ReservedItemId.HasValue)
            throw new Exception("Request suspension/terminal reservation failed.");
        var items = new[] { new ResultItem(new ItemInstance(3, "Heal").ForExpedition(ExpeditionOrigin.Found)) };
        var result = new ExpeditionResult("smoke", ExpeditionEndReason.Exit,
            new[] { new CharacterResult(id, CharacterOutcome.Survived, 100, 100, 0) },
            Array.Empty<ResultItem>(), items, Array.Empty<ResultItem>());
        items[0] = null;
        world.PutEvent(new ImportantEvent(1, 1, id, ReturnReasons.LowHP));
        if (!world.TryFinish(result) || world.TryFinish(result) || world.AdvanceClock(1) || world.Events.Count != 0 ||
            result.GuaranteedItems[0].Item.InstanceId != 3)
            throw new Exception("Immutable result/end guard failed.");
        Debug.Log("TK-006 smoke PASS: actor isolation, independent pause/clock, suspended request, immutable result, one-time end.");
    }
}
