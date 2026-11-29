using System;
using System.Collections.Generic;
using System.Linq;
using AutonomousExplorer.Domain.Actions;
using AutonomousExplorer.Domain.Actors;
using AutonomousExplorer.Domain.AI;
using AutonomousExplorer.Domain.Common;
using AutonomousExplorer.Domain.Definitions;
using AutonomousExplorer.Domain.Items;
using AutonomousExplorer.Domain.Navigation;
using AutonomousExplorer.Domain.World;
using NUnit.Framework;

namespace AutonomousExplorer.Tests.EditMode.Tasks
{
    [TestFixture, Category("AE.T005")]
    public sealed class T005SpatialTests
    {
        private static readonly CombatStats Stats = new CombatStats(100, 12, 3, 10, 2.5, 5);
        private static readonly CellCoord[] Route = { new CellCoord(0, 0), new CellCoord(1, 0), new CellCoord(1, 1), new CellCoord(2, 1) };

        [Test]
        public void ContinuousMovementCrossesBoundaryBeforeArrivalAndCarriesAcrossTurns()
        {
            var actor = Actor();
            actor.SetMovement(new MovementPlan(Route, 2));
            actor.AdvanceMovement(0.245);
            Assert.That(actor.Position.X, Is.EqualTo(0.99).Within(1e-12));
            Assert.That(actor.Position.ToCell(), Is.EqualTo(new CellCoord(0, 0)));
            actor.AdvanceMovement(0.01);
            Assert.That(actor.Position.X, Is.EqualTo(1.01).Within(1e-12));
            Assert.That(actor.Position.ToCell(), Is.EqualTo(new CellCoord(1, 0)));
            var trace = actor.AdvanceMovement(0.995);
            Assert.That(trace.Count, Is.EqualTo(3));
            Assert.That(actor.Position, Is.EqualTo(new WorldPosition(2, 1.5)));
            Assert.That(trace.Last().EndTime, Is.EqualTo(0.995).Within(1e-12));
            Assert.That(actor.Forward, Is.EqualTo(new WorldPosition(1, 0)));
            actor.AdvanceMovement(100);
            Assert.That(actor.Position, Is.EqualTo(new WorldPosition(2.5, 1.5)));
            Assert.That(actor.ActionState, Is.EqualTo(ActorActionState.Idle));
        }

        [Test]
        public void RestoreMidSegmentAndCopyReproduceProgressWithoutAliasing()
        {
            var plan = new MovementPlan(Route, 2);
            plan.Advance(0.625);
            var restored = MovementPlan.Restore(Route, plan.Speed, plan.SegmentIndex, plan.SegmentDistance, plan.Elapsed);
            plan.Advance(0.1);
            Assert.That(restored.Position, Is.EqualTo(new WorldPosition(1.5, 0.75)));
            restored.Advance(0.1);
            Assert.That(restored.Position, Is.EqualTo(plan.Position));
            Assert.That(restored.RemainingDistance, Is.EqualTo(plan.RemainingDistance));
            var actor = Actor(position: restored.Position);
            actor.SetMovement(restored);
            restored.Advance(0.2);
            actor.Movement.Advance(0.4);
            Assert.That(actor.Position, Is.EqualTo(plan.Position));
            actor.AdvanceMovement(0.1);
            Assert.That(WorldPosition.Distance(actor.Position, new WorldPosition(1.5, 1.15)), Is.LessThan(1e-10));
        }

        [TestCase(-1)] [TestCase(double.NaN)] [TestCase(double.PositiveInfinity)]
        public void InvalidElapsedDoesNotChangePosition(double seconds)
        {
            var plan = new MovementPlan(Route, 2);
            Assert.Throws<ArgumentOutOfRangeException>(() => plan.Advance(seconds));
            Assert.That(plan.Position, Is.EqualTo(new WorldPosition(0.5, 0.5)));
        }

        [Test]
        public void InvalidRoutesAndRestoreProgressAreRejected()
        {
            Assert.Throws<ArgumentException>(() => new MovementPlan(Array.Empty<CellCoord>(), 2));
            Assert.Throws<ArgumentException>(() => new MovementPlan(new[] {new CellCoord(0,0), new CellCoord(1,1)}, 2));
            Assert.Throws<ArgumentOutOfRangeException>(() => new MovementPlan(Route, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => MovementPlan.Restore(Route, 2, 1, 1, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => MovementPlan.Restore(Route, 2, 3, 0.1, 0));
            var stationary = new MovementPlan(new[] { new CellCoord(0,0) }, 2);
            Assert.That(stationary.Advance(100), Is.Empty);
            Assert.That(stationary.Elapsed, Is.Zero);
        }

        [Test]
        public void BattleStopsAtCurrentLogicalPositionAndReleasesReservationOnlyOnce()
        {
            var actor = Actor();
            actor.SetMovement(new MovementPlan(Route, 2)); actor.AdvanceMovement(0.3);
            var position = actor.Position;
            actor.EnterBattle(3); actor.AdvanceMovement(10);
            Assert.That(actor.Position, Is.EqualTo(position));
            Assert.That(actor.Movement, Is.Null);
            Assert.That(actor.ActionState, Is.EqualTo(ActorActionState.InBattle));
            actor.SetBattleElapsed(0.6); actor.EnterBattle(3);
            Assert.That(actor.BattleElapsed, Is.EqualTo(0.6), "Rejoining the same battle must not reset its timer.");
            actor.LeaveBattle();
            actor.StartExecution(new ActionExecutionState(new ActionCandidate("Unlock", EntityRef.Environment(1)), "Door", 3, "reservation"));
            Assert.That(actor.EnterBattle(4), Is.EqualTo("reservation"));
            Assert.That(actor.CancelCurrentAction("Again"), Is.Null);
            Assert.That(actor.Execution, Is.Null);
        }

        [Test]
        public void HPZeroClearsActionAndBattleWithoutRevivalOrAffectingAnotherActor()
        {
            var a = Actor(); var b = Actor(EntityRef.Enemy(1));
            a.StartExecution(new ActionExecutionState(new ActionCandidate("Loot"), "Transfer", 1, "r"));
            Assert.That(a.SetHP(0), Is.EqualTo("r"));
            Assert.That(a.SetHP(0), Is.Null);
            Assert.That(a.ActionState, Is.EqualTo(ActorActionState.Incapacitated));
            Assert.That(b.HP, Is.EqualTo(100));
            Assert.That(b.ActionState, Is.EqualTo(ActorActionState.Idle));
            Assert.Throws<InvalidOperationException>(() => a.SetHP(1));
            Assert.Throws<ArgumentOutOfRangeException>(() => b.SetHP(101));
            Assert.That(b.HP, Is.EqualTo(100));
        }

        [Test]
        public void TimerExpiryRequiresExplicitCompletionAndSuspensionDoesNotAdvance()
        {
            var original = new ActionExecutionState(new ActionCandidate("Unlock"), "Door", 3, "r");
            var paused = original.Advance(1).Suspend().Advance(10);
            Assert.That(paused.RemainingTime, Is.EqualTo(2));
            var ready = paused.Resume().Advance(3);
            Assert.That(ready.Status, Is.EqualTo(ExecutionStatus.Running));
            Assert.That(ready.RemainingTime, Is.Zero);
            Assert.That(original.RemainingTime, Is.EqualTo(3));
            var complete = ready.Complete(out var release);
            Assert.That(release, Is.EqualTo("r"));
            Assert.That(complete.Cancel("late", out release), Is.SameAs(complete));
            Assert.That(release, Is.Null);
            var cancelled = original.Cancel("Battle", out release);
            Assert.That(cancelled.RemainingTime, Is.Zero);
            Assert.That(cancelled.ReservationId, Is.Null);
            Assert.That(cancelled.InterruptionReason, Is.EqualTo("Battle"));
            Assert.Throws<InvalidOperationException>(() => original.Complete(out _));
        }

        [Test]
        public void RebuildMoveAndLoadSupportMultipleActorsWithoutOwningTheirPositions()
        {
            var a = Actor(); var b = Actor(EntityRef.Enemy(1));
            var index = new OccupancyIndex(); index.Rebuild(new[] { b, a });
            var oldQuery = index.Query(new CellCoord(0,0));
            Assert.That(oldQuery, Is.EqualTo(new[] { a.Entity, b.Entity }));
            a.SetMovement(new MovementPlan(Route, 2)); a.AdvanceMovement(0.3);
            index.Move(a.Entity, new CellCoord(0,0), a.Position.ToCell());
            Assert.That(index.Query(new CellCoord(0,0)), Is.EqualTo(new[] { b.Entity }));
            Assert.That(index.Query(new CellCoord(1,0)), Is.EqualTo(new[] { a.Entity }));
            Assert.That(oldQuery.Count, Is.EqualTo(2), "Queries are immutable snapshots.");
            Assert.Throws<InvalidOperationException>(() => index.Move(a.Entity, new CellCoord(0,0), new CellCoord(2,0)));
            Assert.Throws<InvalidOperationException>(() => index.Rebuild(new[] { a, a }));
            Assert.That(index.Query(new CellCoord(0,0)), Is.EqualTo(new[] { b.Entity }), "Invalid rebuild must be atomic.");
            index.Rebuild(new[] { a });
            Assert.That(index.Query(new CellCoord(0,0)), Is.Empty);
            Assert.That(b.Position, Is.EqualTo(new WorldPosition(0.5,0.5)));
            Assert.That(index.Remove(a.Entity), Is.True);
            Assert.That(index.Remove(a.Entity), Is.False);
        }

        [Test]
        public void MapCopiesTerrainAndSeparatesExplorationDoorsAndEnemySafeRules()
        {
            var cells = new MapCell[3,2];
            cells[0,0] = new MapCell(Terrain.Floor, true, true);
            cells[1,0] = new MapCell(Terrain.ClosedDoor, false, true);
            cells[2,0] = new MapCell(Terrain.Floor);
            var map = new GridMap(cells); cells[0,0] = default;
            Assert.That(map.CanEnter(new CellCoord(0,0), EntityKind.Character), Is.True);
            Assert.That(map.CanEnter(new CellCoord(0,0), EntityKind.Enemy), Is.False);
            Assert.That(map.CanEnter(new CellCoord(1,0), EntityKind.Character), Is.False);
            Assert.That(map.CanEnter(new CellCoord(1,0), EntityKind.Character, true), Is.True);
            Assert.That(map.CanEnter(new CellCoord(1,0), EntityKind.Enemy, true), Is.False);
            map.SetDoorState(new CellCoord(1,0), DoorOutcome.Broken);
            map.SetDoorState(new CellCoord(1,0), DoorOutcome.Opened);
            Assert.That(map.GetCell(new CellCoord(1,0)).DoorOutcome, Is.EqualTo(DoorOutcome.Broken));
            Assert.That(map.CanEnter(new CellCoord(1,0), EntityKind.Enemy), Is.True);
            Assert.That(map.CanEnter(new CellCoord(2,0), EntityKind.Character), Is.False);
            map.SetExplored(new CellCoord(2,0));
            Assert.That(map.CanEnter(new CellCoord(2,0), EntityKind.Character), Is.True);
            Assert.That(map.CanEnter(new CellCoord(-1,0), EntityKind.Character), Is.False);
            Assert.That(map.CanEnter(new CellCoord(3,0), EntityKind.Character), Is.False);
            Assert.Throws<InvalidOperationException>(() => map.SetDoorState(new CellCoord(0,0), DoorOutcome.Opened));
        }

        [Test]
        public void CandidateIdentitySortsArgumentsPreservesRequestLinksAndAvoidsCollisions()
        {
            var ids = new[] { "b", "a" };
            var a = new ActionCandidate("Unlock", EntityRef.Environment(1), ids);
            ids[0] = "mutated";
            var b = new ActionCandidate("Unlock", EntityRef.Environment(1), new[] { "a", "b" });
            Assert.That(a.Key, Is.EqualTo(b.Key));
            Assert.That(new HashSet<CandidateKey> { a.Key, b.Key }.Count, Is.EqualTo(1));
            Assert.That(a.Key, Is.Not.EqualTo(new ActionCandidate("Break", a.Target, b.Arguments).Key));
            Assert.That(new ActionCandidate("A", argumentIds:new[]{"a|b","c"}).Key,
                Is.Not.EqualTo(new ActionCandidate("A", argumentIds:new[]{"a","b|c"}).Key));
            Assert.That(new ActionCandidate("A", argumentIds:new[]{"aa"}).Key.CompareTo(new ActionCandidate("A", argumentIds:new[]{"z"}).Key), Is.LessThan(0));
            var request = new ActionCandidate("Request", EntityRef.Item(7), new[] { "7" }, a.Key, "Lockpick", 7);
            Assert.That(request.ParentGoalKey, Is.EqualTo(a.Key));
            Assert.That(request.MissingToolTag, Is.EqualTo("Lockpick"));
            Assert.That(request.RequestedItemId, Is.EqualTo(7));
        }

        [Test]
        public void ContextCopiesValuesAndFiltersHiddenActorsWithoutChangingLiveState()
        {
            var actor = Actor(); var hidden = Actor(EntityRef.Enemy(1), new WorldPosition(2.5,0.5));
            var visible = Actor(EntityRef.Enemy(2));
            var cells = new List<KnownCell> { new KnownCell(new CellCoord(0,0), new MapCell(Terrain.Floor, explored:true), true),
                new KnownCell(new CellCoord(2,0), new MapCell(Terrain.Floor, explored:true), false) };
            var inventory = new Inventory("s", InventoryKind.Shared, actor.Entity, new long[] { 1 });
            var inventories = new List<Inventory> { inventory };
            var items = new List<ItemInstance> { new ItemInstance(1,"Heal") };
            var context = new DecisionContext(actor, new[] { visible, hidden }, cells, inventories, items, Catalog(), hidden.Entity);
            double Evaluate() => 1 - context.Actor.HP / (double)context.Actor.Stats.MaxHP;
            Assert.That(Evaluate(), Is.EqualTo(Evaluate()));
            Assert.That(actor.HP, Is.EqualTo(100));
            Assert.That(inventory.Items.Count, Is.EqualTo(1));
            actor.SetHP(10); visible.SetHP(0); cells.Clear(); inventories.Clear(); items.Clear();
            Assert.That(context.Actor.HP, Is.EqualTo(100));
            Assert.That(context.KnownActors[visible.Entity].HP, Is.EqualTo(100));
            Assert.That(context.KnownActors.ContainsKey(hidden.Entity), Is.False);
            Assert.That(context.Target, Is.Null);
            Assert.That(context.KnownWorld.Count, Is.EqualTo(2));
            Assert.That(context.Inventories[0].Items, Is.EqualTo(new long[] { 1 }));
            Assert.That(context.Items.Count, Is.EqualTo(1));
            Assert.That(context.Job.Id, Is.EqualTo("Engineer"));
            Assert.That(context.Profile.Id, Is.EqualTo("Cautious"));
            Assert.Throws<ArgumentException>(() => new KnownCell(default, default, true));
        }

        [Test]
        public void NoSelectionDiffersFromZeroAndDiagnosticCollectionsAreImmutable()
        {
            var candidate = new ActionCandidate("Loot");
            var metrics = new List<MetricBreakdown> { new MetricBreakdown("H", "Linear", 0, 0, 1) };
            var evaluation = new CandidateEvaluation(candidate, true, "Allowed", true, "Ready", "Cautious", 0, metrics);
            var entries = new List<CandidateEvaluation> { evaluation };
            var reasons = new List<string> { "Maximum" };
            var decision = new ActionDecision(candidate, 0, reasons, entries);
            metrics.Clear(); entries.Clear(); reasons.Clear();
            Assert.That(decision.SelectedCandidate.Value.Key, Is.EqualTo(candidate.Key));
            Assert.That(decision.Score, Is.Zero);
            Assert.That(default(ActionDecision).SelectedCandidate, Is.Null);
            Assert.That(default(ActionDecision).Score, Is.Null);
            Assert.That(decision.Breakdown[0].Metrics.Count, Is.EqualTo(1));
            Assert.That(decision.Reasons.Count, Is.EqualTo(1));
            Assert.Throws<ArgumentException>(() => new ActionDecision(null, 0, null, null));
            Assert.Throws<ArgumentException>(() => new ActionDecision(candidate, 0, null, new[]{evaluation,evaluation}));
        }

        private static ActorState Actor(EntityRef? entity = null, WorldPosition? position = null) =>
            new ActorState(entity ?? EntityRef.Character("e84410c28b164b4fab9e95708237ad01"), "Engineer", "Engineer", "Cautious",
                Stats, 100, position ?? new WorldPosition(0.5,0.5), new WorldPosition(0,1));
        private static GameDefinitionCatalog Catalog() => new GameDefinitionCatalog(new[] { new JobDefinition("Engineer", Stats) },
            null, null, null, null, new[]{new ProfileDefinition("Cautious",null)}, null, null, null, null, null);
    }
}
