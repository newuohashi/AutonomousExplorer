using System;
using System.Collections.Generic;
using System.Linq;
using AutonomousExplorer.Domain.Actors;
using AutonomousExplorer.Domain.AI;
using AutonomousExplorer.Domain.Combat;
using AutonomousExplorer.Domain.Common;
using AutonomousExplorer.Domain.Definitions;
using AutonomousExplorer.Domain.Events;
using AutonomousExplorer.Domain.Expeditions;
using AutonomousExplorer.Domain.Items;
using AutonomousExplorer.Domain.Logging;
using AutonomousExplorer.Domain.Navigation;
using AutonomousExplorer.Domain.Requests;
using AutonomousExplorer.Domain.Results;
using AutonomousExplorer.Domain.Session;
using AutonomousExplorer.Domain.World;
using NUnit.Framework;

namespace AutonomousExplorer.Tests.EditMode.Tasks
{
    [TestFixture, Category("AE.T006")]
    public sealed class T006WorldTests
    {
        private static readonly EntityRef A = EntityRef.Character("10000000000000000000000000000001");
        private static readonly EntityRef B = EntityRef.Character("10000000000000000000000000000002");
        private static readonly CombatStats Stats = new CombatStats(100, 12, 3, 10, 2.5, 5);

        [Test]
        public void ProvisionalResultOwnsAllInputCollectionsAndNeverSettlesPlayer()
        {
            var characters = new List<CharacterResult> { Row(A), Row(B) };
            var survived = new List<ResultItem> { Item(10, A) };
            var guaranteed = new List<ResultItem> { Item(20) };
            var lost = new List<ResultItem> { Item(30, B) };
            var result = new ExpeditionResult("run", ExpeditionEndReason.Exit, characters, survived, guaranteed, lost);
            var player = new PlayerState(Array.Empty<AutonomousExplorer.Domain.Characters.OwnedCharacter>(),
                new[] { new Inventory("warehouse", InventoryKind.Warehouse, items: new long[] { 99 }) },
                new[] { new ItemInstance(99, "Heal") }, 42);
            characters.Clear(); survived.Clear(); guaranteed[0] = Item(40); lost.Clear();
            for (int i = 0; i < 3; i++)
            {
                Assert.That(result.Characters.Select(x => x.Character), Is.EqualTo(new[] { A, B }));
                Assert.That(result.SurvivedItems.Single().Item.InstanceId, Is.EqualTo(10));
                Assert.That(result.GuaranteedItems.Single().Item.InstanceId, Is.EqualTo(20));
                Assert.That(result.LostItems.Single().Owner, Is.EqualTo(B));
            }
            Assert.Throws<NotSupportedException>(() => ((IList<ResultItem>)result.GuaranteedItems).Clear());
            Assert.That(player.Items.Keys, Is.EqualTo(new long[] { 99 }));
            Assert.That(player.Balance, Is.EqualTo(42));
            Assert.That(player.SettledExpeditionIds, Is.Empty);
        }

        [TestCase(0)] [TestCase(1)] [TestCase(2)]
        public void EveryResultCategoryRejectsRepeatedItemIds(int duplicateCategory)
        {
            var lists = new[] { new List<ResultItem>(), new List<ResultItem>(), new List<ResultItem>() };
            lists[duplicateCategory].Add(Item(1, A)); lists[duplicateCategory].Add(Item(1, A));
            Assert.Throws<ArgumentException>(() => new ExpeditionResult("run", ExpeditionEndReason.Exit,
                new[] { Row(A) }, lists[0], lists[1], lists[2]));
        }

        [TestCase(0, 1)] [TestCase(0, 2)] [TestCase(1, 2)]
        public void CrossCategoryCollisionIsRejectedRatherThanSilentlyDeduplicated(int first, int second)
        {
            var lists = new[] { new List<ResultItem>(), new List<ResultItem>(), new List<ResultItem>() };
            lists[first].Add(Item(10, A)); lists[second].Add(Item(10, A));
            Assert.Throws<ArgumentException>(() => new ExpeditionResult("run", ExpeditionEndReason.Exit,
                new[] { Row(A) }, lists[0], lists[1], lists[2]));
        }

        [Test]
        public void InvalidResultIdentityAndLossOwnerAreRejected()
        {
            Assert.Throws<ArgumentException>(() => Result("run", new[] { Row(A), Row(A) }));
            Assert.Throws<ArgumentException>(() => new ExpeditionResult("run", ExpeditionEndReason.Abandon,
                new[] { Row(A) }, Array.Empty<ResultItem>(), Array.Empty<ResultItem>(), new[] { Item(1) }));
            Assert.Throws<ArgumentException>(() => new ResultItem(new ItemInstance(1, "Heal")));
            Assert.Throws<ArgumentException>(() => new CharacterResult(A, CharacterOutcome.Incapacitated, 1, 100, 120));
        }

        [Test]
        public void AllIncapacitatedResultStillContainsGuaranteedItemsAndOriginalOrigins()
        {
            var result = new ExpeditionResult("run", ExpeditionEndReason.AllIncapacitated,
                new[] { new CharacterResult(A, CharacterOutcome.Incapacitated, 0, 100, 120) },
                Array.Empty<ResultItem>(), new[] { Item(2) }, new[] { Item(1, A, ExpeditionOrigin.Brought) });
            Assert.That(result.SurvivedItems, Is.Empty);
            Assert.That(result.GuaranteedItems.Single().Item.Origin, Is.EqualTo(ExpeditionOrigin.Found));
            Assert.That(result.LostItems.Single().Item.Origin, Is.EqualTo(ExpeditionOrigin.Brought));
            Assert.That(result.Characters.Single().UnavailableSeconds, Is.EqualTo(120));
        }

        [Test]
        public void ExpeditionCopiesInputsIncludingMovingActorsTerrainAndStorage()
        {
            var map = Map(); var actor = Actor(A);
            actor.SetMovement(new MovementPlan(new[] { new CellCoord(0, 0), new CellCoord(1, 0), new CellCoord(2, 0) }, 2));
            actor.AdvanceMovement(0.25);
            var actors = new List<ActorState> { actor, Actor(B) };
            var inventories = new List<Inventory> { new Inventory("a", InventoryKind.Shared, A, new long[] { 1 }), new Inventory("b", InventoryKind.Shared, B) };
            var items = new List<ItemInstance> { Item(1, A).Item };
            var first = new ExpeditionState("first", 9, map, actors, inventories, items);
            var second = new ExpeditionState("second", 9, map, actors, inventories, items);
            actors.Clear(); inventories.Clear(); items.Clear();
            actor.SetHP(1); actor.AdvanceMovement(0.2); map.SetExplored(new CellCoord(0, 0));
            first.Actors[A].SetHP(30); first.Actors[A].AdvanceMovement(0.1);
            Assert.That(second.Actors[A].HP, Is.EqualTo(100));
            Assert.That(second.Actors[A].Position, Is.EqualTo(new WorldPosition(1, 0.5)));
            Assert.That(first.Map.GetCell(new CellCoord(0, 0)).Explored, Is.False);
            Assert.That(first.Storage.Transfer("a", "b", 1).Success, Is.True);
            Assert.That(second.Storage.Inventories["a"].Items, Is.EqualTo(new long[] { 1 }));
            Assert.That(second.Actors[B].HP, Is.EqualTo(100));
            Assert.That(second.Actors[A].Movement.SegmentDistance, Is.EqualTo(0.5));
        }

        [Test]
        public void ActorCopyPreservesBattleAndExecutionWithoutSharingMutableMovement()
        {
            var actor = Actor(A); actor.EnterBattle(9); actor.SetBattleElapsed(0.8); actor.SetReevaluationElapsed(0.4);
            var copy = actor.Copy(); actor.SetHP(0);
            Assert.That(copy.HP, Is.EqualTo(100)); Assert.That(copy.BattleId, Is.EqualTo(9));
            Assert.That(copy.BattleElapsed, Is.EqualTo(0.8)); Assert.That(copy.ReevaluationElapsed, Is.EqualTo(0.4));
            Assert.That(copy.ActionState, Is.EqualTo(ActorActionState.InBattle));
        }

        [Test]
        public void PauseBitsAreIndependentAndDoNotAdvanceTheClock()
        {
            var state = World();
            state.SetPause(PauseReasons.Manual | PauseReasons.Event, true);
            Assert.That(state.AdvanceClock(0.1), Is.False);
            state.SetPause(PauseReasons.Event, false);
            Assert.That(state.Pauses, Is.EqualTo(PauseReasons.Manual)); Assert.That(state.AdvanceClock(0.1), Is.False);
            state.SetPause(PauseReasons.Manual, false); Assert.That(state.AdvanceClock(0.1), Is.True);
            Assert.That(state.Tick, Is.EqualTo(1)); Assert.That(state.Elapsed, Is.EqualTo(0.1));
        }

        [TestCase(-1)] [TestCase(double.NaN)] [TestCase(double.PositiveInfinity)]
        public void InvalidClockDeltaDoesNotPartiallyAdvance(double seconds)
        {
            var state = World(); Assert.Throws<ArgumentOutOfRangeException>(() => state.AdvanceClock(seconds));
            Assert.That(state.Elapsed, Is.Zero); Assert.That(state.Tick, Is.Zero);
        }

        [Test]
        public void FinishingIsOneTimeRejectsForeignResultsAndLeavesNextExpeditionClean()
        {
            var state = World(); state.PutEvent(new ImportantEvent(1, 1, A, ReturnReasons.LowHP));
            state.BeginReturning(); state.SetRejectedReasons(A, ReturnReasons.NoTargets); state.SetUnavailableSeconds(A, 120);
            state.RecordLoss(Item(1, A));
            Assert.Throws<ArgumentException>(() => state.TryFinish(Result("other")));
            Assert.That(state.ExpeditionEnded, Is.False); Assert.That(state.Events.Count, Is.EqualTo(1));
            Assert.That(state.TryFinish(Result("run")), Is.True);
            Assert.That(state.TryFinish(Result("run")), Is.False); Assert.That(state.Events, Is.Empty);
            Assert.That(state.AdvanceClock(1), Is.False); Assert.That(state.Phase, Is.EqualTo(GamePhase.Result));
            Assert.Throws<InvalidOperationException>(() => state.BeginReturning());
            var next = World("next");
            Assert.That(next.PartyReturning, Is.False); Assert.That(next.Pauses, Is.EqualTo(PauseReasons.None));
            Assert.That(next.Battles, Is.Empty); Assert.That(next.Requests, Is.Empty); Assert.That(next.Events, Is.Empty);
            Assert.That(next.RejectedReasons, Is.Empty); Assert.That(next.LostItems, Is.Empty); Assert.That(next.UnavailableSeconds, Is.Empty);
        }

        [Test]
        public void DuplicateLossIsIdempotentButConflictingLossIsRejected()
        {
            var state = World(); state.RecordLoss(Item(3, A)); state.RecordLoss(Item(3, A));
            Assert.That(state.LostItems.Count, Is.EqualTo(1));
            Assert.Throws<ArgumentException>(() => state.RecordLoss(Item(3, B)));
            Assert.That(state.LostItems[3].Owner, Is.EqualTo(A));
        }

        [Test]
        public void BattleCopiesInputAndLateJoinDoesNotRewritePriorCommandOrElapsed()
        {
            var command = new ActionCandidate("Attack", EntityRef.Enemy(1));
            var participants = new List<BattleParticipant> { new BattleParticipant(A, 0, command, true) };
            var initial = new BattleState(1, new CellCoord(0, 0), participants);
            participants.Clear(); var later = initial.WithElapsed(0.7).Join(B);
            var changed = later.SetCommand(A, null, false);
            Assert.That(initial.Participants.Count, Is.EqualTo(1)); Assert.That(initial.Elapsed, Is.Zero);
            Assert.That(later.Participants.Single(x => x.Actor == B).JoinedAt, Is.EqualTo(0.7));
            Assert.That(later.Participants.Single(x => x.Actor == A).Command.Value.Key, Is.EqualTo(command.Key));
            Assert.That(changed.Participants.Single(x => x.Actor == A).AttackBuffActive, Is.False);
            Assert.That(later.Participants.Single(x => x.Actor == A).AttackBuffActive, Is.True);
        }

        [Test]
        public void OneBattlePerCellAndOneBattlePerActorAreEnforcedAtomically()
        {
            var state = World();
            var first = new BattleState(1, new CellCoord(0, 0), new[] { new BattleParticipant(A, 0) }); state.PutBattle(first);
            Assert.Throws<ArgumentException>(() => state.PutBattle(new BattleState(2, first.Cell, new[] { new BattleParticipant(B, 0) })));
            Assert.Throws<ArgumentException>(() => state.PutBattle(new BattleState(2, new CellCoord(1, 0), first.Participants)));
            Assert.That(state.Battles.Count, Is.EqualTo(1)); Assert.That(state.Battles[1], Is.SameAs(first));
            state.RemoveBattle(1); state.PutBattle(new BattleState(2, first.Cell, new[] { new BattleParticipant(B, 0) }));
            Assert.That(state.Battles.Keys, Is.EqualTo(new long[] { 2 }));
        }

        [Test]
        public void RequestRetainsGoalAndReservationThroughSuspendAndClearsTerminalReservation()
        {
            var original = new ActionCandidate("OpenDoor", EntityRef.Environment(5), new[] { "Tool:9" });
            var requested = new TransferRequest(4, A, B, 9, original, "Lockpick");
            var approaching = requested.Approaching().AddApproachTime(3);
            var suspended = approaching.Suspend().AddApproachTime(20);
            var resumed = suspended.Approaching().AddApproachTime(2);
            Assert.That(requested.ReservedItemId, Is.Null); Assert.That(approaching.ReservedItemId, Is.EqualTo(9));
            Assert.That(suspended.ReservedItemId, Is.EqualTo(9)); Assert.That(suspended.Elapsed, Is.EqualTo(3));
            Assert.That(resumed.Elapsed, Is.EqualTo(5)); Assert.That(resumed.Goal.Key, Is.EqualTo(original.Key));
            Assert.That(resumed.MissingToolTag, Is.EqualTo("Lockpick"));
            Assert.That(resumed.Complete().ReservedItemId, Is.Null); Assert.That(resumed.Cancel().ReservedItemId, Is.Null);
            Assert.That(requested.Status, Is.EqualTo(TransferRequestStatus.Requested));
            Assert.Throws<InvalidOperationException>(() => resumed.Complete().Approaching());
            Assert.Throws<InvalidOperationException>(() => requested.Complete());
        }

        [Test]
        public void RequestProgressCopiesDoNotMutateOtherExpeditions()
        {
            var first = World(); var second = World("second");
            var request = new TransferRequest(1, A, B, 2, new ActionCandidate("Heal", A));
            first.PutRequest(request); second.PutRequest(request); first.PutRequest(request.Approaching().AddApproachTime(2));
            Assert.That(second.Requests[1].Status, Is.EqualTo(TransferRequestStatus.Requested));
            first.PutRequest(first.Requests[1].Cancel());
            Assert.Throws<ArgumentException>(() => first.PutRequest(request));
            Assert.That(second.Requests[1].Elapsed, Is.Zero);
        }

        [Test]
        public void EventSnapshotOrderAndReasonUpdatesPreserveIdentity()
        {
            var state = World(); state.PutEvent(new ImportantEvent(2, 3, B, ReturnReasons.LowHP));
            state.PutEvent(new ImportantEvent(3, 3, A, ReturnReasons.NoSpace));
            state.PutEvent(new ImportantEvent(1, 2, B, ReturnReasons.NoTargets));
            var before = state.Events;
            state.PutEvent(state.Events[1].WithReasons(ReturnReasons.NoSpace | ReturnReasons.CriticalHP));
            Assert.That(state.Events.Select(x => x.Id), Is.EqualTo(new long[] { 1, 3, 2 }));
            Assert.That(before[1].Reasons, Is.EqualTo(ReturnReasons.NoSpace));
            Assert.That(state.Events[1].Reasons.HasFlag(ReturnReasons.CriticalHP), Is.True);
            Assert.That(before[1].Choices, Is.EqualTo(new[] { ImportantEventChoice.ReturnAll, ImportantEventChoice.Continue }));
            Assert.Throws<ArgumentException>(() => state.PutEvent(new ImportantEvent(1, 4, B, ReturnReasons.LowHP)));
            Assert.Throws<NotSupportedException>(() => ((IList<ImportantEventChoice>)before[0].Choices).Clear());
        }

        [Test]
        public void LogHistoryRetainsStableIdentityAndDefensiveAIDetailBeyondDisplayBuffer()
        {
            var candidate = new ActionCandidate("Collect", EntityRef.Environment(5));
            var metrics = new List<MetricBreakdown> { new MetricBreakdown("Value", "Linear", 1, 1, 2) };
            var evaluations = new List<CandidateEvaluation> { new CandidateEvaluation(candidate, true, "ok", true, "ok", "Cautious", 2, metrics) };
            var reasons = new List<string> { "selected" };
            var decision = new ActionDecision(candidate, 2, reasons, evaluations);
            var history = Enumerable.Range(0, 1001).Select(i => new ExplorationLogEntry("run", i, i * 0.1,
                "Decision", "choose", A, EntityRef.Environment(5), decision)).ToArray();
            metrics.Clear(); evaluations.Clear(); reasons.Clear(); var visible = history.Skip(801).ToArray(); visible[0] = default;
            Assert.That(history[0].Sequence, Is.Zero); Assert.That(history[1000].Sequence, Is.EqualTo(1000));
            Assert.That(history[801].ExpeditionId, Is.EqualTo("run"));
            Assert.That(history[0].Decision.Value.Breakdown.Single().Metrics.Single().Weight, Is.EqualTo(2));
            Assert.That(history[0].Decision.Value.Reasons.Single(), Is.EqualTo("selected"));
            Assert.That(history[0].Actor, Is.EqualTo(A)); Assert.That(history[0].Target, Is.EqualTo(EntityRef.Environment(5)));
            // Storage/paging and display retention policy are later tasks; this checks immutable records only.
        }

        [Test]
        public void InvalidWorldBindingsAndLogValuesAreRejected()
        {
            Assert.Throws<ArgumentException>(() => new ExpeditionState("run", 0, Map(), new[] { Actor(A), Actor(A) }, Array.Empty<Inventory>(), Array.Empty<ItemInstance>()));
            Assert.Throws<ArgumentException>(() => new ExpeditionState("run", 0, Map(), new[] { Actor(A) }, new[] { new Inventory("warehouse", InventoryKind.Warehouse) }, Array.Empty<ItemInstance>()));
            Assert.Throws<ArgumentException>(() => new ExplorationLogEntry("run", 1, 0, "Battle", "message", default(EntityRef)));
            Assert.Throws<ArgumentOutOfRangeException>(() => new ExplorationLogEntry("run", 1, double.NaN, "Battle", "message"));
            Assert.Throws<ArgumentOutOfRangeException>(() => new ImportantEvent(1, 1, A, (ReturnReasons)16));
        }

        private static GridMap Map() => new GridMap(new MapCell[3, 3]);
        private static ActorState Actor(EntityRef entity) => new ActorState(entity, "Engineer", "Engineer", "Cautious", Stats, 100, new WorldPosition(0.5, 0.5), new WorldPosition(1, 0));
        private static CharacterResult Row(EntityRef entity) => new CharacterResult(entity, CharacterOutcome.Survived, 100, 100, 0);
        private static ResultItem Item(long id, EntityRef? owner = null, ExpeditionOrigin origin = ExpeditionOrigin.Found) => new ResultItem(new ItemInstance(id, "Heal").ForExpedition(origin), owner);
        private static ExpeditionResult Result(string id, IEnumerable<CharacterResult> characters = null) => new ExpeditionResult(id, ExpeditionEndReason.Exit,
            characters ?? new[] { Row(A), Row(B) }, Array.Empty<ResultItem>(), Array.Empty<ResultItem>(), Array.Empty<ResultItem>());
        private static ExpeditionState World(string id = "run") => new ExpeditionState(id, 123, Map(), new[] { Actor(A), Actor(B) }, Array.Empty<Inventory>(), Array.Empty<ItemInstance>());
    }
}
