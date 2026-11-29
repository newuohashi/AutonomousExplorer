using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using AutonomousExplorer.Domain.Actors;
using AutonomousExplorer.Domain.Actions;
using AutonomousExplorer.Domain.Common;
using AutonomousExplorer.Domain.Definitions;
using AutonomousExplorer.Domain.Items;
using AutonomousExplorer.Domain.World;

namespace AutonomousExplorer.Domain.AI
{
    public readonly struct ActorSnapshot
    {
        public ActorSnapshot(ActorState actor)
        {
            if (actor == null) throw new ArgumentNullException(nameof(actor));
            Entity = actor.Entity; Position = actor.Position; Forward = actor.Forward;
            HP = actor.HP; Stats = actor.Stats; JobId = actor.JobId; ProfileId = actor.ProfileId;
            ActionState = actor.ActionState; BattleId = actor.BattleId; Execution = actor.Execution;
        }
        public EntityRef Entity { get; }
        public WorldPosition Position { get; }
        public WorldPosition Forward { get; }
        public int HP { get; }
        public CombatStats Stats { get; }
        public string JobId { get; }
        public string ProfileId { get; }
        public ActorActionState ActionState { get; }
        public long? BattleId { get; }
        public ActionExecutionState Execution { get; }
    }

    public readonly struct KnownCell
    {
        public KnownCell(CellCoord coordinate, MapCell cell, bool visible)
        {
            if (!cell.Explored) throw new ArgumentException("Unknown terrain cannot enter an evaluation snapshot.");
            Coordinate = coordinate; Cell = cell; Visible = visible;
        }
        public CellCoord Coordinate { get; }
        public MapCell Cell { get; }
        public bool Visible { get; }
    }

    public sealed class InventorySnapshot
    {
        public InventorySnapshot(Inventory inventory)
        {
            if (inventory == null) throw new ArgumentNullException(nameof(inventory));
            Id = inventory.Id; Kind = inventory.Kind; Owner = inventory.Owner; Capacity = inventory.Capacity;
            Items = Array.AsReadOnly(inventory.Items.ToArray());
        }
        public string Id { get; }
        public InventoryKind Kind { get; }
        public EntityRef? Owner { get; }
        public int? Capacity { get; }
        public IReadOnlyList<long> Items { get; }
    }

    /// <summary>Capture once per decision. Supply perception-filtered terrain/items, never the live world store.</summary>
    public sealed class DecisionContext
    {
        public DecisionContext(ActorState actor, IEnumerable<ActorState> observedActors,
            IEnumerable<KnownCell> knownCells, IEnumerable<Inventory> knownInventories,
            IEnumerable<ItemInstance> knownItems, GameDefinitionCatalog catalog, EntityRef? target = null)
        {
            if (catalog == null) throw new ArgumentNullException(nameof(catalog));
            Actor = new ActorSnapshot(actor);
            var cells = (knownCells ?? throw new ArgumentNullException(nameof(knownCells))).ToArray();
            if (cells.Any(c => !c.Cell.Explored)) throw new ArgumentException("Unknown terrain in context.");
            KnownWorld = new ReadOnlyDictionary<CellCoord, KnownCell>(cells.ToDictionary(x => x.Coordinate));
            var snapshots = (observedActors ?? throw new ArgumentNullException(nameof(observedActors)))
                .Select(x => new ActorSnapshot(x))
                .Where(x => x.Entity == Actor.Entity || (KnownWorld.TryGetValue(x.Position.ToCell(), out var cell) && cell.Visible))
                .ToDictionary(x => x.Entity);
            snapshots[Actor.Entity] = Actor;
            KnownActors = new ReadOnlyDictionary<EntityRef, ActorSnapshot>(snapshots);
            if (target.HasValue && snapshots.TryGetValue(target.Value, out var found)) Target = found;
            Inventories = Array.AsReadOnly((knownInventories ?? throw new ArgumentNullException(nameof(knownInventories)))
                .Select(x => new InventorySnapshot(x)).ToArray());
            Items = new ReadOnlyDictionary<long, ItemInstance>((knownItems ?? throw new ArgumentNullException(nameof(knownItems)))
                .ToDictionary(x => x.InstanceId));
            if (actor.Entity.Kind == EntityKind.Character)
            {
                Job = catalog.GetJob(Actor.JobId); Profile = catalog.GetProfile(Actor.ProfileId);
            }
        }
        public ActorSnapshot Actor { get; }
        public ActorSnapshot? Target { get; }
        public IReadOnlyDictionary<CellCoord, KnownCell> KnownWorld { get; }
        public IReadOnlyDictionary<EntityRef, ActorSnapshot> KnownActors { get; }
        public IReadOnlyList<InventorySnapshot> Inventories { get; }
        public IReadOnlyDictionary<long, ItemInstance> Items { get; }
        public JobDefinition Job { get; }
        public ProfileDefinition Profile { get; }
    }
}
