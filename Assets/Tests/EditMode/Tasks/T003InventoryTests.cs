using System;
using System.Collections.Generic;
using System.Linq;
using AutonomousExplorer.Domain.Common;
using AutonomousExplorer.Domain.Items;
using NUnit.Framework;

namespace AutonomousExplorer.Tests.EditMode.Tasks
{
    [TestFixture, Category("AE.T003")]
    public sealed class T003InventoryTests
    {
        private static readonly EntityRef A = EntityRef.Character("e84410c28b164b4fab9e95708237ad01");
        private static readonly EntityRef B = EntityRef.Character("e84410c28b164b4fab9e95708237ad02");

        [TestCase(InventoryKind.Personal, 2)]
        [TestCase(InventoryKind.Shared, 6)]
        [TestCase(InventoryKind.Container, 12)]
        [TestCase(InventoryKind.CarryHomeContainer, 12)]
        public void EachFiniteStorageRefusesOneMoreWithoutChangingEitherEnd(InventoryKind kind, int capacity)
        {
            var ids = Enumerable.Range(1, capacity).Select(x => (long)x).ToArray();
            var inventories = new[] { Store("source", InventoryKind.Shared, new long[] { 100 }, B),
                Store("target", kind, ids, kind == InventoryKind.Personal || kind == InventoryKind.Shared ? A : (EntityRef?)null) };
            var state = new InventoryService(InventoryPhase.Exploration, inventories,
                ids.Concat(new long[] { 100 }).Select(x => Item(x, ExpeditionOrigin.Brought)));
            string before = Snapshot(state);

            AssertFailure(state.Transfer("source", "target", 100), OperationErrorCode.NoSpace);
            Assert.That(Snapshot(state), Is.EqualTo(before));
            Assert.That(state.Inventories["target"].Capacity, Is.EqualTo(capacity));
            AssertUnique(state, capacity + 1);
        }

        [TestCase(InventoryKind.Personal)]
        [TestCase(InventoryKind.Shared)]
        public void PreparationAllocatesAndReturnsWithoutOriginOrChangingTheSelection(InventoryKind kind)
        {
            var state = new InventoryService(InventoryPhase.Preparation,
                new[] { Store("warehouse", InventoryKind.Warehouse, new long[] { 1, 2 }), Store("slot", kind, owner: A) },
                new[] { new ItemInstance(1, "Heal"), new ItemInstance(2, "Heal") });
            var selectedCharacter = A;
            Assert.That(state.Transfer("warehouse", "slot", 1, selectedCharacter).Success, Is.True);
            Assert.That(state.Transfer("warehouse", "slot", 2, selectedCharacter).Success, Is.True);
            Assert.That(state.Inventories["slot"].Items, Is.EqualTo(new long[] { 1, 2 }));
            Assert.That(state.Items.Values.All(x => x.ExpeditionState == null), Is.True);
            Assert.That(state.ReturnToWarehouse("slot", "warehouse", 1, selectedCharacter).Success, Is.True);
            Assert.That(state.Inventories["slot"].Items, Is.EqualTo(new long[] { 2 }));
            Assert.That(state.Inventories["warehouse"].Items, Is.EqualTo(new long[] { 1 }));
            Assert.That(selectedCharacter, Is.EqualTo(A));
            AssertUnique(state, 2);
        }

        [Test]
        public void PreparationRejectsMissingOrDifferentSelectedCharacterAndNonPreparationRoutes()
        {
            var state = Preparation();
            string before = Snapshot(state);
            AssertFailure(state.Transfer("warehouse", "a", 1), OperationErrorCode.InvalidTarget);
            AssertFailure(state.Transfer("warehouse", "a", 1, B), OperationErrorCode.InvalidTarget);
            AssertFailure(state.Transfer("warehouse", "a", 1, EntityRef.Enemy(1)), OperationErrorCode.InvalidTarget);
            AssertFailure(state.Transfer("warehouse", "container", 1, A), OperationErrorCode.InvalidTarget);
            Assert.That(Snapshot(state), Is.EqualTo(before));
            Assert.That(state.Transfer("warehouse", "a", 1, A).Success, Is.True);
            before = Snapshot(state);
            AssertFailure(state.Transfer("a", "b", 1, A), OperationErrorCode.InvalidTarget);
            AssertFailure(state.ReturnToWarehouse("a", "warehouse", 1, B), OperationErrorCode.InvalidTarget);
            Assert.That(Snapshot(state), Is.EqualTo(before));
        }

        [Test]
        public void DepartureCreatesBroughtStateOnlyInTheExpeditionCopy()
        {
            var preparation = Preparation();
            Assert.That(preparation.Transfer("warehouse", "a", 1, A).Success, Is.True);
            string before = Snapshot(preparation);
            var expedition = preparation.CreateExpeditionCopy();
            Assert.That(expedition.Items[1].Origin, Is.EqualTo(ExpeditionOrigin.Brought));
            Assert.That(expedition.Items[2].ExpeditionState, Is.Null, "Uncarried warehouse item has no expedition state.");
            Assert.That(Snapshot(preparation), Is.EqualTo(before), "Generation failure or cancellation can discard the copy.");
            Assert.That(expedition.Transfer("a", "b", 1).Success, Is.True);
            Assert.That(preparation.Inventories["a"].Items, Is.EqualTo(new long[] { 1 }));
            Assert.That(preparation.Items[1].Origin, Is.Null);
            AssertUnique(expedition, 2);
        }

        [Test]
        public void FoundItemCannotEnterPersonalStorageEvenAfterChangingCharacters()
        {
            var state = Exploration();
            Assert.That(state.Transfer("container", "a", 1).Success, Is.True);
            Assert.That(state.Transfer("a", "b", 1).Success, Is.True);
            string before = Snapshot(state);
            AssertFailure(state.Transfer("b", "personal", 1), OperationErrorCode.InvalidOrigin);
            Assert.That(Snapshot(state), Is.EqualTo(before));
            Assert.That(state.Items[1].Origin, Is.EqualTo(ExpeditionOrigin.Found));
            Assert.That(state.Transfer("b", "carry", 1).Success, Is.True);
            Assert.That(state.Items[1].Origin, Is.EqualTo(ExpeditionOrigin.Found));
            AssertUnique(state, 2);
        }

        [Test]
        public void BroughtItemKeepsOriginAcrossCharacterAndContainerTransfers()
        {
            var state = Exploration();
            Assert.That(state.Transfer("a", "personal", 2).Success, Is.True);
            Assert.That(state.Transfer("personal", "b", 2).Success, Is.True);
            Assert.That(state.Transfer("b", "container", 2).Success, Is.True);
            Assert.That(state.Items[2].Origin, Is.EqualTo(ExpeditionOrigin.Brought));
            AssertUnique(state, 2);
        }

        [TestCase(null, "a", 1, OperationErrorCode.InvalidTarget)]
        [TestCase("container", null, 1, OperationErrorCode.InvalidTarget)]
        [TestCase("missing", "a", 1, OperationErrorCode.InvalidTarget)]
        [TestCase("container", "missing", 1, OperationErrorCode.InvalidTarget)]
        [TestCase("container", "container", 1, OperationErrorCode.InvalidTarget)]
        [TestCase("container", "a", 999, OperationErrorCode.NotFound)]
        [TestCase("container", "a", -1, OperationErrorCode.NotFound)]
        [TestCase("container", "a", 2, OperationErrorCode.NotFound)]
        public void InvalidAndStaleInputsReturnFailureWithoutMutation(string source, string destination, long id, OperationErrorCode code)
        {
            var state = Exploration();
            string before = Snapshot(state);
            AssertFailure(state.CanTransfer(source, destination, id), code);
            AssertFailure(state.Transfer(source, destination, id), code);
            Assert.That(Snapshot(state), Is.EqualTo(before));
        }

        [Test]
        public void TransferDeltaIsReturnedOnlyForTheCommittedMove()
        {
            var state = Exploration();
            Assert.That(state.Transfer("container", "a", 1, out var change).Success, Is.True);
            Assert.That(change.HasValue, Is.True);
            Assert.That(change.Value.ItemId, Is.EqualTo(1));
            Assert.That(change.Value.SourceId, Is.EqualTo("container"));
            Assert.That(change.Value.DestinationId, Is.EqualTo("a"));
            string before = Snapshot(state);
            AssertFailure(state.Transfer("container", "b", 1, out change), OperationErrorCode.NotFound);
            Assert.That(change.HasValue, Is.False);
            Assert.That(Snapshot(state), Is.EqualTo(before));
        }

        [Test]
        public void StaleCanTransferCannotMoveAnItemTwice()
        {
            var state = Exploration();
            Assert.That(state.CanTransfer("container", "a", 1).Success, Is.True);
            Assert.That(state.Transfer("container", "b", 1).Success, Is.True);
            string before = Snapshot(state);
            AssertFailure(state.Transfer("container", "a", 1), OperationErrorCode.NotFound);
            Assert.That(Snapshot(state), Is.EqualTo(before));
            AssertUnique(state, 2);
        }

        [Test]
        public void CapacityIsRecheckedAfterCanTransfer()
        {
            var initialItems = Enumerable.Range(1, 7).Select(x => Item(x, ExpeditionOrigin.Brought)).ToArray();
            var state = new InventoryService(InventoryPhase.Exploration,
                new[] { Store("container", InventoryKind.Container, new long[] { 6, 7 }),
                    Store("a", InventoryKind.Shared, new long[] { 1, 2, 3, 4, 5 }, A) }, initialItems);
            Assert.That(state.CanTransfer("container", "a", 7).Success, Is.True);
            Assert.That(state.Transfer("container", "a", 6).Success, Is.True);
            string before = Snapshot(state);
            AssertFailure(state.Transfer("container", "a", 7), OperationErrorCode.NoSpace);
            Assert.That(Snapshot(state), Is.EqualTo(before));
            AssertUnique(state, 7);
        }

        [Test]
        public void ReservationAddedAfterCanTransferIsRecheckedAndOnlyItsRequestCanComplete()
        {
            var state = Exploration();
            Assert.That(state.CanTransfer("a", "b", 2).Success, Is.True);
            Assert.That(state.Reserve(2, 10).Success, Is.True);
            Assert.That(state.Reserve(2, 10).Success, Is.True);
            string before = Snapshot(state);
            AssertFailure(state.Reserve(2, 11), OperationErrorCode.Reserved);
            AssertFailure(state.Transfer("a", "b", 2), OperationErrorCode.Reserved);
            AssertFailure(state.Transfer("a", "b", 2, requestId: 11), OperationErrorCode.Reserved);
            AssertFailure(state.ReleaseReservation(2, 11), OperationErrorCode.Reserved);
            Assert.That(Snapshot(state), Is.EqualTo(before));
            Assert.That(state.Transfer("a", "b", 2, requestId: 10).Success, Is.True);
            Assert.That(state.Reservations, Is.Empty);
            Assert.That(state.Items[2].Origin, Is.EqualTo(ExpeditionOrigin.Brought));
            AssertUnique(state, 2);
        }

        [Test]
        public void FailedReservedTransferKeepsReservationAndCanBeRetriedAfterSpaceIsAvailable()
        {
            var state = new InventoryService(InventoryPhase.Exploration,
                new[] { Store("a", InventoryKind.Shared, new long[] { 1 }, A),
                    Store("b", InventoryKind.Shared, new long[] { 2, 3, 4, 5, 6, 7 }, B),
                    Store("carry", InventoryKind.CarryHomeContainer) },
                Enumerable.Range(1, 7).Select(x => Item(x, ExpeditionOrigin.Brought)));
            Assert.That(state.Reserve(1, 5).Success, Is.True);
            string before = Snapshot(state);
            AssertFailure(state.Transfer("a", "b", 1, requestId: 5), OperationErrorCode.NoSpace);
            Assert.That(Snapshot(state), Is.EqualTo(before));
            Assert.That(state.Transfer("b", "carry", 2).Success, Is.True);
            Assert.That(state.Transfer("a", "b", 1, requestId: 5).Success, Is.True);
            Assert.That(state.Reservations, Is.Empty);
            AssertUnique(state, 7);
        }

        [Test]
        public void CancellingReservationRestoresOrdinaryTransferWithoutOriginChanges()
        {
            var state = Exploration();
            Assert.That(state.Reserve(2, 0).Success, Is.True);
            Assert.That(state.ReleaseReservation(2, 0).Success, Is.True);
            Assert.That(state.Transfer("a", "b", 2).Success, Is.True);
            AssertFailure(state.ReleaseReservation(2, 0), OperationErrorCode.NotFound);
            AssertFailure(state.Reserve(999, 0), OperationErrorCode.NotFound);
            AssertFailure(state.Reserve(1, -1), OperationErrorCode.InvalidTarget);
            AssertUnique(state, 2);
        }

        [Test]
        public void RecoveryOrderUsesValueThenNumericIdAndLeavesOverflowAtSource()
        {
            var state = new InventoryService(InventoryPhase.Exploration,
                new[] { Store("container", InventoryKind.Container, new long[] { 10, 3, 2 }),
                    Store("a", InventoryKind.Shared, new long[] { 20, 21, 22, 23, 24 }, A) },
                new[] { Item(10, ExpeditionOrigin.Found, "Material"), Item(3, ExpeditionOrigin.Found, "Heal"),
                    Item(2, ExpeditionOrigin.Found, "Material") }.Concat(
                    Enumerable.Range(20, 5).Select(x => Item(x, ExpeditionOrigin.Brought, "Heal"))));
            var values = new Dictionary<string, long> { ["Material"] = 10, ["Heal"] = 5 };
            var order = state.GetTransferOrder("container", values);
            Assert.That(order, Is.EqualTo(new long[] { 2, 10, 3 }));
            Assert.That(state.Transfer("container", "a", order[0]).Success, Is.True);
            foreach (var id in order.Skip(1)) AssertFailure(state.Transfer("container", "a", id), OperationErrorCode.NoSpace);
            Assert.That(state.Inventories["container"].Items, Is.EqualTo(new long[] { 10, 3 }));
            Assert.That(order, Is.EqualTo(new long[] { 2, 10, 3 }), "Ordering returns an immutable snapshot.");
            AssertUnique(state, 8);
        }

        [Test]
        public void RecoverySkipsStaleEntryAndContinuesWithRemainingCandidates()
        {
            var state = Exploration();
            var order = state.GetTransferOrder("container", new Dictionary<string, long> { ["Heal"] = 5 });
            Assert.That(state.Transfer("container", "b", 1).Success, Is.True);
            AssertFailure(state.Transfer("container", "a", order[0]), OperationErrorCode.NotFound);
            Assert.That(state.Inventories["a"].Items, Is.EqualTo(new long[] { 2 }));
            AssertUnique(state, 2);
        }

        [Test]
        public void SettlementRecoversCarriedAndGuaranteedItemsOnlyAndDiscardsTheirExpeditionState()
        {
            var state = new InventoryService(InventoryPhase.Settlement,
                new[] { Store("a", InventoryKind.Personal, new long[] { 1 }, A),
                    Store("carry", InventoryKind.CarryHomeContainer, new long[] { 2 }),
                    Store("container", InventoryKind.Container, new long[] { 3 }), Store("warehouse", InventoryKind.Warehouse) },
                new[] { Item(1, ExpeditionOrigin.Brought), Item(2, ExpeditionOrigin.Found), Item(3, ExpeditionOrigin.Found) });
            Assert.That(state.ReturnToWarehouse("a", "warehouse", 1).Success, Is.True);
            Assert.That(state.ReturnToWarehouse("carry", "warehouse", 2).Success, Is.True);
            string before = Snapshot(state);
            AssertFailure(state.ReturnToWarehouse("container", "warehouse", 3), OperationErrorCode.InvalidTarget);
            AssertFailure(state.ReturnToWarehouse("carry", "warehouse", 2), OperationErrorCode.NotFound);
            Assert.That(Snapshot(state), Is.EqualTo(before));
            Assert.That(state.Items[1].ExpeditionState, Is.Null);
            Assert.That(state.Items[2].ExpeditionState, Is.Null);
            Assert.That(state.Items[3].Origin, Is.EqualTo(ExpeditionOrigin.Found));
            var nextPreparation = new InventoryService(InventoryPhase.Preparation,
                new[] { Store("warehouse", InventoryKind.Warehouse, new long[] { 1, 2 }), Store("a", InventoryKind.Personal, owner: A) },
                state.Items.Values.Where(x => x.ExpeditionState == null));
            Assert.That(nextPreparation.Transfer("warehouse", "a", 2, A).Success, Is.True);
            AssertUnique(state, 3);
        }

        [Test]
        public void ExplorationRestorePreservesFoundOriginAndReservationsWithoutReclassifyingItems()
        {
            var original = Exploration();
            Assert.That(original.Reserve(1, 12).Success, Is.True);
            var restored = new InventoryService(InventoryPhase.Exploration, original.Inventories.Values,
                original.Items.Values, original.Reservations);
            Assert.That(Snapshot(restored), Is.EqualTo(Snapshot(original)));
            Assert.That(restored.ReleaseReservation(1, 12).Success, Is.True);
            AssertFailure(restored.Transfer("container", "personal", 1), OperationErrorCode.InvalidOrigin);
            Assert.That(original.Reservations[1], Is.EqualTo(12));
            Assert.That(original.Items[1].Origin, Is.EqualTo(ExpeditionOrigin.Found));
        }

        [Test]
        public void WarehouseHasNoFiniteCapacityAndDoesNotStackEqualDefinitions()
        {
            var ids = Enumerable.Range(1, 30).Select(x => (long)x).ToArray();
            var state = new InventoryService(InventoryPhase.Preparation,
                new[] { Store("warehouse", InventoryKind.Warehouse, ids), Store("a", InventoryKind.Personal, owner: A) },
                ids.Select(x => new ItemInstance(x, "Heal")));
            Assert.That(state.Inventories["warehouse"].Capacity, Is.Null);
            Assert.That(state.Transfer("warehouse", "a", 1, A).Success, Is.True);
            Assert.That(state.ReturnToWarehouse("a", "warehouse", 1, A).Success, Is.True);
            Assert.That(state.Inventories["warehouse"].Items.Last(), Is.EqualTo(1));
            AssertUnique(state, 30);
        }

        [Test]
        public void ReadOnlyViewsAndInputCopiesPreventExternalOwnershipMutation()
        {
            var ids = new List<long> { 1 };
            var inventory = Store("warehouse", InventoryKind.Warehouse, ids);
            var source = new[] { inventory, Store("a", InventoryKind.Personal, owner: A) };
            var state = new InventoryService(InventoryPhase.Preparation, source, new[] { new ItemInstance(1, "Heal") });
            var other = new InventoryService(InventoryPhase.Preparation, source, state.Items.Values);
            ids.Clear();
            Assert.Throws<NotSupportedException>(() => ((IList<long>)state.Inventories["warehouse"].Items).Add(2));
            Assert.Throws<NotSupportedException>(() => ((IDictionary<string, Inventory>)state.Inventories).Clear());
            Assert.Throws<NotSupportedException>(() => ((IDictionary<long, ItemInstance>)state.Items).Clear());
            Assert.Throws<NotSupportedException>(() => ((IDictionary<long, long>)state.Reservations).Add(1, 2));
            Assert.That(state.Transfer("warehouse", "a", 1, A).Success, Is.True);
            Assert.That(inventory.Items, Is.EqualTo(new long[] { 1 }));
            Assert.That(other.Inventories["warehouse"].Items, Is.EqualTo(new long[] { 1 }));
            AssertUnique(state, 1);
        }

        [Test]
        public void DuplicateOwnershipMissingItemsAndDuplicateDefinitionsOfAnInstanceAreRejectedAtLoad()
        {
            var item = Item(1, ExpeditionOrigin.Brought);
            Assert.Throws<ArgumentException>(() => new InventoryService(InventoryPhase.Exploration,
                new[] { Store("a", InventoryKind.Shared, new long[] { 1 }, A), Store("b", InventoryKind.Shared, new long[] { 1 }, B) }, new[] { item }));
            Assert.Throws<ArgumentException>(() => new InventoryService(InventoryPhase.Exploration,
                new[] { Store("a", InventoryKind.Shared, new long[] { 1 }, A) }, new ItemInstance[0]));
            Assert.Throws<ArgumentException>(() => new InventoryService(InventoryPhase.Exploration,
                new[] { Store("a", InventoryKind.Shared, new long[] { 1 }, A) }, new[] { item, Item(1, ExpeditionOrigin.Found) }));
            Assert.Throws<ArgumentException>(() => new InventoryService(InventoryPhase.Exploration,
                new Inventory[0], new[] { item }));
            Assert.Throws<ArgumentException>(() => new InventoryService(InventoryPhase.Preparation,
                new[] { Store("a", InventoryKind.Shared, owner: A), Store("another-a", InventoryKind.Shared, owner: A) }, new ItemInstance[0]));
        }

        [Test]
        public void InvalidRestoredOriginCapacityAndIdsAreRejectedBeforePublishingState()
        {
            Assert.Throws<ArgumentException>(() => Store("a", InventoryKind.Personal, new long[] { 1, 2, 3 }, A));
            Assert.Throws<ArgumentException>(() => Store("container", InventoryKind.Container, new long[] { 1, 1 }));
            Assert.Throws<ArgumentException>(() => Store("container", InventoryKind.Container, new long[] { -1 }));
            Assert.Throws<ArgumentException>(() => Store("a", InventoryKind.Personal));
            Assert.Throws<ArgumentOutOfRangeException>(() => new ItemInstance(-1, "Heal"));
            Assert.Throws<ArgumentException>(() => new ItemInstance(1, ""));
            Assert.Throws<ArgumentOutOfRangeException>(() => Item(1, (ExpeditionOrigin)99));
            Assert.Throws<ArgumentException>(() => new InventoryService(InventoryPhase.Exploration,
                new[] { Store("a", InventoryKind.Personal, new long[] { 1 }, A) }, new[] { Item(1, ExpeditionOrigin.Found) }));
            Assert.Throws<ArgumentException>(() => new InventoryService(InventoryPhase.Exploration,
                new[] { Store("a", InventoryKind.Shared, new long[] { 1 }, A) }, new[] { new ItemInstance(1, "Heal") }));
            Assert.Throws<ArgumentException>(() => new InventoryService(InventoryPhase.Preparation,
                new[] { Store("warehouse", InventoryKind.Warehouse, new long[] { 1 }) }, new[] { Item(1, ExpeditionOrigin.Found) }));
        }

        [Test]
        public void InactivePhaseAndExplorationWarehouseAccessFailWithoutChanges()
        {
            var inactive = new InventoryService(InventoryPhase.Inactive,
                new[] { Store("warehouse", InventoryKind.Warehouse, new long[] { 0 }), Store("a", InventoryKind.Personal, owner: A) },
                new[] { new ItemInstance(0, "Heal") });
            string before = Snapshot(inactive);
            AssertFailure(inactive.Transfer("warehouse", "a", 0, A), OperationErrorCode.InvalidPhase);
            AssertFailure(inactive.Reserve(0, 1), OperationErrorCode.InvalidPhase);
            Assert.That(Snapshot(inactive), Is.EqualTo(before));
            var exploration = Exploration();
            before = Snapshot(exploration);
            AssertFailure(exploration.ReturnToWarehouse("a", "warehouse", 2), OperationErrorCode.InvalidPhase);
            AssertFailure(exploration.Transfer("a", "warehouse", 2), OperationErrorCode.InvalidPhase);
            Assert.That(Snapshot(exploration), Is.EqualTo(before));
        }

        private static Inventory Store(string id, InventoryKind kind, IEnumerable<long> ids = null, EntityRef? owner = null) =>
            new Inventory(id, kind, owner, ids);
        private static ItemInstance Item(long id, ExpeditionOrigin origin, string definition = "Heal") =>
            new ItemInstance(id, definition).ForExpedition(origin);
        private static InventoryService Preparation() => new InventoryService(InventoryPhase.Preparation,
            new[] { Store("warehouse", InventoryKind.Warehouse, new long[] { 1, 2 }), Store("a", InventoryKind.Personal, owner: A),
                Store("b", InventoryKind.Shared, owner: B), Store("container", InventoryKind.Container) },
            new[] { new ItemInstance(1, "Heal"), new ItemInstance(2, "Heal") });
        private static InventoryService Exploration() => new InventoryService(InventoryPhase.Exploration,
            new[] { Store("container", InventoryKind.Container, new long[] { 1 }), Store("a", InventoryKind.Shared, new long[] { 2 }, A),
                Store("b", InventoryKind.Shared, owner: B), Store("personal", InventoryKind.Personal, owner: A),
                Store("carry", InventoryKind.CarryHomeContainer), Store("warehouse", InventoryKind.Warehouse) },
            new[] { Item(1, ExpeditionOrigin.Found), Item(2, ExpeditionOrigin.Brought) });
        private static void AssertFailure(OperationResult result, OperationErrorCode code)
        { Assert.That(result.Success, Is.False); Assert.That(result.ErrorCode, Is.EqualTo(code)); }
        private static string Snapshot(InventoryService state) =>
            string.Join("|", state.Inventories.OrderBy(x => x.Key).Select(x => x.Key + ":" + string.Join(",", x.Value.Items))) + ";" +
            string.Join("|", state.Items.OrderBy(x => x.Key).Select(x => x.Key + ":" + x.Value.DefinitionId + ":" + x.Value.Origin)) + ";" +
            string.Join("|", state.Reservations.OrderBy(x => x.Key).Select(x => x.Key + ":" + x.Value));
        private static void AssertUnique(InventoryService state, int expectedCount)
        {
            var ids = state.Inventories.Values.SelectMany(x => x.Items).ToArray();
            Assert.That(ids.Length, Is.EqualTo(expectedCount));
            Assert.That(ids.Distinct().Count(), Is.EqualTo(expectedCount));
            Assert.That(ids.OrderBy(x => x), Is.EqualTo(state.Items.Keys.OrderBy(x => x)));
        }
    }
}
