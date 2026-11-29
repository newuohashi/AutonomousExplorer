using System;
using System.Collections.Generic;
using System.Linq;
using AutonomousExplorer.Domain.Common;

namespace AutonomousExplorer.Domain.Items
{
    public enum InventoryKind { Personal, Shared, Container, CarryHomeContainer, Warehouse }

    /// <summary>Ordered item IDs; only InventoryService mutates its private working copies.</summary>
    public sealed class Inventory
    {
        private readonly List<long> items;

        public Inventory(string id, InventoryKind kind, EntityRef? owner = null, IEnumerable<long> items = null)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("An inventory ID is required.", nameof(id));
            if (!Enum.IsDefined(typeof(InventoryKind), kind)) throw new ArgumentOutOfRangeException(nameof(kind));
            bool characterStorage = kind == InventoryKind.Personal || kind == InventoryKind.Shared;
            if (characterStorage && (!owner.HasValue || owner.Value.Kind != EntityKind.Character))
                throw new ArgumentException("Character storage requires a character owner.", nameof(owner));
            if (!characterStorage && owner.HasValue)
                throw new ArgumentException("Only character storage has a character owner.", nameof(owner));

            Id = id;
            Kind = kind;
            Owner = owner;
            Capacity = GetCapacity(kind);
            this.items = items == null ? new List<long>() : new List<long>(items);
            if (this.items.Any(x => x < 0) || this.items.Distinct().Count() != this.items.Count)
                throw new ArgumentException("Item IDs must be non-negative and unique.", nameof(items));
            if (Capacity.HasValue && this.items.Count > Capacity.Value)
                throw new ArgumentException("Initial contents exceed capacity.", nameof(items));
            Items = this.items.AsReadOnly();
        }

        public string Id { get; }
        public InventoryKind Kind { get; }
        public EntityRef? Owner { get; }
        /// <summary>Null denotes the unlimited warehouse; it is not a large finite limit.</summary>
        public int? Capacity { get; }
        public int Used => items.Count;
        public bool HasSpace => !Capacity.HasValue || Used < Capacity.Value;
        public IReadOnlyList<long> Items { get; }
        public bool Contains(long itemId) => items.Contains(itemId);

        internal Inventory Copy() => new Inventory(Id, Kind, Owner, items);
        internal void Append(long itemId) => items.Add(itemId);
        internal void Remove(long itemId) => items.Remove(itemId);

        private static int? GetCapacity(InventoryKind kind)
        {
            switch (kind)
            {
                case InventoryKind.Personal: return 2;
                case InventoryKind.Shared: return 6;
                case InventoryKind.Container:
                case InventoryKind.CarryHomeContainer: return 12;
                default: return null;
            }
        }
    }
}
