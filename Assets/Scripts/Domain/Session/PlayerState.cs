using System;
using System.Collections.Generic;
using System.Linq;
using AutonomousExplorer.Domain.Characters;
using AutonomousExplorer.Domain.Common;
using AutonomousExplorer.Domain.Items;

namespace AutonomousExplorer.Domain.Session
{
    /// <summary>A committed-data working aggregate; publish this copy only after persistence succeeds.</summary>
    public sealed class PlayerState
    {
        private readonly HashSet<string> handledRequestIds;
        private readonly HashSet<string> settledExpeditionIds;

        public PlayerState(IEnumerable<OwnedCharacter> roster, IEnumerable<Inventory> inventories,
            IEnumerable<ItemInstance> items, long balance = 0, bool initialSupplyGranted = false,
            IEnumerable<string> handledRequestIds = null, IEnumerable<string> settledExpeditionIds = null)
        {
            if (roster == null) throw new ArgumentNullException(nameof(roster));
            var characters = roster.ToArray();
            var seen = new HashSet<EntityRef>();
            foreach (var character in characters)
                if (character == null || !seen.Add(character.Entity))
                    throw new ArgumentException($"Duplicate or null character InstanceId '{character?.InstanceId}'.", nameof(roster));
            Storage = new InventoryService(InventoryPhase.Preparation, inventories, items);
            if (Storage.Items.Values.Any(x => x.ExpeditionState != null))
                throw new ArgumentException("Player items cannot contain expedition state.", nameof(items));
            if (Storage.Inventories.Values.Count(x => x.Kind == InventoryKind.Warehouse) != 1)
                throw new ArgumentException("Player state requires exactly one warehouse.", nameof(inventories));
            foreach (var character in characters)
            {
                ValidateSlot(character, character.PersonalInventoryId, InventoryKind.Personal);
                ValidateSlot(character, character.SharedInventoryId, InventoryKind.Shared);
            }
            if (Storage.Inventories.Values.Any(x => x.Kind != InventoryKind.Warehouse &&
                !characters.Any(c => (x.Id == c.PersonalInventoryId || x.Id == c.SharedInventoryId) && x.Owner == c.Entity)))
                throw new ArgumentException("Player inventories must belong to the roster.", nameof(inventories));
            Roster = Array.AsReadOnly(characters.Select(x => x.Copy()).ToArray());
            SetBalance(balance);
            InitialSupplyGranted = initialSupplyGranted;
            this.handledRequestIds = CopyIds(handledRequestIds);
            this.settledExpeditionIds = CopyIds(settledExpeditionIds);
        }

        public IReadOnlyList<OwnedCharacter> Roster { get; }
        public InventoryService Storage { get; }
        public IReadOnlyDictionary<long, ItemInstance> Items => Storage.Items;
        public IReadOnlyDictionary<string, Inventory> Inventories => Storage.Inventories;
        public long Balance { get; private set; }
        public bool InitialSupplyGranted { get; }
        public IReadOnlyList<string> HandledRequestIds => handledRequestIds.OrderBy(x => x, StringComparer.Ordinal).ToList().AsReadOnly();
        public IReadOnlyList<string> SettledExpeditionIds => settledExpeditionIds.OrderBy(x => x, StringComparer.Ordinal).ToList().AsReadOnly();

        public void SetBalance(long value)
        {
            if (value < 0) throw new ArgumentOutOfRangeException(nameof(value));
            Balance = value;
        }

        public bool MarkRequestHandled(string id) => AddId(handledRequestIds, id);
        public bool MarkExpeditionSettled(string id) => AddId(settledExpeditionIds, id);
        public PlayerState CreateWorkingCopy() => new PlayerState(Roster, Inventories.Values, Items.Values,
            Balance, InitialSupplyGranted, handledRequestIds, settledExpeditionIds);

        private void ValidateSlot(OwnedCharacter character, string id, InventoryKind kind)
        {
            if (!Inventories.TryGetValue(id, out var inventory) || inventory.Kind != kind || inventory.Owner != character.Entity)
                throw new ArgumentException($"Character '{character.InstanceId}': {kind} inventory '{id}' is invalid.");
        }

        private static HashSet<string> CopyIds(IEnumerable<string> values)
        {
            var result = new HashSet<string>(StringComparer.Ordinal);
            foreach (var id in values ?? Enumerable.Empty<string>()) AddId(result, id);
            return result;
        }

        private static bool AddId(HashSet<string> target, string id)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("An operation ID is required.", nameof(id));
            return target.Add(id);
        }
    }
}
