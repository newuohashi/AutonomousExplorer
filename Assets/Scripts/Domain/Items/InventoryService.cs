using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using AutonomousExplorer.Domain.Common;

namespace AutonomousExplorer.Domain.Items
{
    public enum InventoryPhase { Inactive, Preparation, Exploration, Settlement }

    public readonly struct InventoryTransferDelta
    {
        internal InventoryTransferDelta(long itemId, string sourceId, string destinationId)
        { ItemId = itemId; SourceId = sourceId; DestinationId = destinationId; }

        public long ItemId { get; }
        public string SourceId { get; }
        public string DestinationId { get; }
    }

    /// <summary>
    /// A phase-scoped working inventory aggregate. All operations run on the simulation thread.
    /// Inputs are copied, so another working state cannot mutate this state's ownership.
    /// Application services validate the live session phase before invoking this working state.
    /// </summary>
    public sealed class InventoryService
    {
        private readonly Dictionary<string, Inventory> inventories;
        private readonly Dictionary<long, ItemInstance> items;
        private readonly Dictionary<long, long> reservations;

        public InventoryService(InventoryPhase phase, IEnumerable<Inventory> inventories,
            IEnumerable<ItemInstance> items, IReadOnlyDictionary<long, long> reservations = null)
        {
            if (!Enum.IsDefined(typeof(InventoryPhase), phase)) throw new ArgumentOutOfRangeException(nameof(phase));
            if (inventories == null) throw new ArgumentNullException(nameof(inventories));
            if (items == null) throw new ArgumentNullException(nameof(items));
            Phase = phase;
            this.inventories = new Dictionary<string, Inventory>(StringComparer.Ordinal);
            this.items = new Dictionary<long, ItemInstance>();
            this.reservations = new Dictionary<long, long>();
            foreach (var inventory in inventories)
            {
                if (inventory == null || this.inventories.ContainsKey(inventory.Id))
                    throw new ArgumentException("Inventories must have unique IDs and be non-null.", nameof(inventories));
                this.inventories.Add(inventory.Id, inventory.Copy());
            }
            foreach (var item in items)
            {
                if (item == null || this.items.ContainsKey(item.InstanceId))
                    throw new ArgumentException("Items must have unique IDs and be non-null.", nameof(items));
                this.items.Add(item.InstanceId, item);
            }
            ValidateInitialOwnership();
            if (reservations != null)
            {
                foreach (var entry in reservations)
                {
                    if (phase != InventoryPhase.Exploration || !this.items.ContainsKey(entry.Key) || entry.Value < 0)
                        throw new ArgumentException("Invalid expedition reservation.", nameof(reservations));
                    this.reservations.Add(entry.Key, entry.Value);
                }
            }
            Inventories = new ReadOnlyDictionary<string, Inventory>(this.inventories);
            Items = new ReadOnlyDictionary<long, ItemInstance>(this.items);
            Reservations = new ReadOnlyDictionary<long, long>(this.reservations);
        }

        public InventoryPhase Phase { get; }
        public IReadOnlyDictionary<string, Inventory> Inventories { get; }
        public IReadOnlyDictionary<long, ItemInstance> Items { get; }
        public IReadOnlyDictionary<long, long> Reservations { get; }

        public OperationResult CanTransfer(string sourceId, string destinationId, long itemId,
            EntityRef? selectedCharacter = null, long? requestId = null)
        {
            if (Phase == InventoryPhase.Inactive) return Fail(OperationErrorCode.InvalidPhase, itemId);
            if (sourceId == null || destinationId == null || sourceId == destinationId ||
                !inventories.TryGetValue(sourceId, out var source) ||
                !inventories.TryGetValue(destinationId, out var destination))
                return Fail(OperationErrorCode.InvalidTarget, itemId);
            var route = ValidateRoute(source, destination, selectedCharacter);
            if (!route.Success) return route;
            if (itemId < 0 || !items.TryGetValue(itemId, out var item) || !source.Contains(itemId))
                return Fail(OperationErrorCode.NotFound, itemId);
            if (reservations.TryGetValue(itemId, out var reservedBy) &&
                (!requestId.HasValue || requestId.Value != reservedBy))
                return Fail(OperationErrorCode.Reserved, itemId);
            if (!destination.HasSpace) return Fail(OperationErrorCode.NoSpace, itemId);
            if (Phase == InventoryPhase.Exploration && destination.Kind == InventoryKind.Personal &&
                item.Origin != ExpeditionOrigin.Brought)
                return Fail(OperationErrorCode.InvalidOrigin, itemId);
            return OperationResult.Succeeded();
        }

        public OperationResult Transfer(string sourceId, string destinationId, long itemId,
            EntityRef? selectedCharacter = null, long? requestId = null)
            => Transfer(sourceId, destinationId, itemId, out _, selectedCharacter, requestId);

        /// <summary>Failure produces no change record; success describes exactly the committed item move.</summary>
        public OperationResult Transfer(string sourceId, string destinationId, long itemId,
            out InventoryTransferDelta? change, EntityRef? selectedCharacter = null, long? requestId = null)
        {
            change = null;
            // Never trust an earlier CanTransfer: capacity, ownership and reservations may have changed.
            var result = CanTransfer(sourceId, destinationId, itemId, selectedCharacter, requestId);
            if (!result.Success) return result;
            var source = inventories[sourceId];
            var destination = inventories[destinationId];
            var committedItem = Phase == InventoryPhase.Settlement ? items[itemId].AsOwnedItem() : items[itemId];
            // Allocate the destination slot before removal; no observer is notified between these updates.
            destination.Append(itemId);
            source.Remove(itemId);
            items[itemId] = committedItem;
            reservations.Remove(itemId);
            change = new InventoryTransferDelta(itemId, sourceId, destinationId);
            return result;
        }

        /// <summary>Preparation requires the selected character; settlement selection is supplied by the result service.</summary>
        public OperationResult ReturnToWarehouse(string sourceId, string warehouseId, long itemId,
            EntityRef? selectedCharacter = null)
        {
            if (Phase != InventoryPhase.Preparation && Phase != InventoryPhase.Settlement)
                return Fail(OperationErrorCode.InvalidPhase, itemId);
            if (warehouseId == null || !inventories.TryGetValue(warehouseId, out var warehouse) ||
                warehouse.Kind != InventoryKind.Warehouse)
                return Fail(OperationErrorCode.InvalidTarget, itemId);
            return Transfer(sourceId, warehouseId, itemId, selectedCharacter);
        }

        public OperationResult Reserve(long itemId, long requestId)
        {
            if (Phase != InventoryPhase.Exploration) return Fail(OperationErrorCode.InvalidPhase, itemId);
            if (requestId < 0) return Fail(OperationErrorCode.InvalidTarget, itemId);
            if (!items.ContainsKey(itemId)) return Fail(OperationErrorCode.NotFound, itemId);
            if (reservations.TryGetValue(itemId, out var reservedBy))
                return reservedBy == requestId ? OperationResult.Succeeded() : Fail(OperationErrorCode.Reserved, itemId);
            reservations.Add(itemId, requestId);
            return OperationResult.Succeeded();
        }

        public OperationResult ReleaseReservation(long itemId, long requestId)
        {
            if (Phase != InventoryPhase.Exploration) return Fail(OperationErrorCode.InvalidPhase, itemId);
            if (!reservations.TryGetValue(itemId, out var reservedBy)) return Fail(OperationErrorCode.NotFound, itemId);
            if (reservedBy != requestId) return Fail(OperationErrorCode.Reserved, itemId);
            reservations.Remove(itemId);
            return OperationResult.Succeeded();
        }

        /// <summary>A snapshot for the executor: descending recovery value, then ascending numeric instance ID.
        /// Each entry must still be transferred individually and revalidated at execution time.</summary>
        public IReadOnlyList<long> GetTransferOrder(string sourceId, IReadOnlyDictionary<string, long> recoveryValues)
        {
            if (sourceId == null || !inventories.TryGetValue(sourceId, out var source))
                throw new ArgumentException("Unknown source inventory.", nameof(sourceId));
            if (recoveryValues == null) throw new ArgumentNullException(nameof(recoveryValues));
            return Array.AsReadOnly(source.Items.OrderByDescending(id => recoveryValues[items[id].DefinitionId])
                .ThenBy(id => id).ToArray());
        }

        /// <summary>Call only after generation/departure succeeds. The preparation state is never modified.</summary>
        public InventoryService CreateExpeditionCopy()
        {
            if (Phase != InventoryPhase.Preparation) throw new InvalidOperationException("Departure requires preparation.");
            var carried = new HashSet<long>(inventories.Values.Where(IsCharacterStorage).SelectMany(x => x.Items));
            return new InventoryService(InventoryPhase.Exploration, inventories.Values,
                items.Values.Select(x => carried.Contains(x.InstanceId) ? x.ForExpedition(ExpeditionOrigin.Brought) : x));
        }

        private OperationResult ValidateRoute(Inventory source, Inventory destination, EntityRef? selectedCharacter)
        {
            if (Phase == InventoryPhase.Exploration)
                return source.Kind == InventoryKind.Warehouse || destination.Kind == InventoryKind.Warehouse
                    ? OperationResult.Failed(OperationErrorCode.InvalidPhase) : OperationResult.Succeeded();
            if (Phase == InventoryPhase.Settlement)
                return destination.Kind == InventoryKind.Warehouse &&
                    (IsCharacterStorage(source) || source.Kind == InventoryKind.CarryHomeContainer)
                    ? OperationResult.Succeeded() : OperationResult.Failed(OperationErrorCode.InvalidTarget);
            bool allocation = source.Kind == InventoryKind.Warehouse && IsCharacterStorage(destination);
            bool returning = IsCharacterStorage(source) && destination.Kind == InventoryKind.Warehouse;
            if (!allocation && !returning) return OperationResult.Failed(OperationErrorCode.InvalidTarget);
            var character = allocation ? destination.Owner : source.Owner;
            return selectedCharacter.HasValue && selectedCharacter.Value.Kind == EntityKind.Character &&
                selectedCharacter == character ? OperationResult.Succeeded() : OperationResult.Failed(OperationErrorCode.InvalidTarget);
        }

        private void ValidateInitialOwnership()
        {
            var seen = new HashSet<long>();
            var characterSlots = new HashSet<string>(StringComparer.Ordinal);
            foreach (var inventory in inventories.Values)
            {
                if (IsCharacterStorage(inventory) && !characterSlots.Add(inventory.Owner + ":" + inventory.Kind))
                    throw new ArgumentException("A character cannot own duplicate inventory slots.");
                foreach (var id in inventory.Items)
                {
                    if (!items.TryGetValue(id, out var item) || !seen.Add(id))
                        throw new ArgumentException("Every inventory entry must resolve to one uniquely owned item.");
                    bool expeditionStorage = inventory.Kind != InventoryKind.Warehouse;
                    if (Phase == InventoryPhase.Preparation && item.ExpeditionState != null)
                        throw new ArgumentException("Preparation items must not retain expedition state.");
                    if ((Phase == InventoryPhase.Exploration || Phase == InventoryPhase.Settlement) && expeditionStorage &&
                        item.ExpeditionState == null)
                        throw new ArgumentException("Expedition items require restored Brought/Found state.");
                    if (Phase == InventoryPhase.Exploration && inventory.Kind == InventoryKind.Personal &&
                        item.Origin != ExpeditionOrigin.Brought)
                        throw new ArgumentException("Personal expedition storage accepts only Brought items.");
                }
            }
            if (seen.Count != items.Count) throw new ArgumentException("Every item must belong to exactly one inventory.");
        }

        private static bool IsCharacterStorage(Inventory inventory) =>
            inventory.Kind == InventoryKind.Personal || inventory.Kind == InventoryKind.Shared;

        private static OperationResult Fail(OperationErrorCode code, long itemId) =>
            OperationResult.Failed(code, relatedEntity: itemId >= 0 ? EntityRef.Item(itemId) : (EntityRef?)null);
    }
}
