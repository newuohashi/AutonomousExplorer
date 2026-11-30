using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using AutonomousExplorer.Domain.Actors;
using AutonomousExplorer.Domain.Combat;
using AutonomousExplorer.Domain.Common;
using AutonomousExplorer.Domain.Events;
using AutonomousExplorer.Domain.Items;
using AutonomousExplorer.Domain.Navigation;
using AutonomousExplorer.Domain.Requests;
using AutonomousExplorer.Domain.Results;
using AutonomousExplorer.Domain.World;

namespace AutonomousExplorer.Domain.Expeditions
{
    public enum GamePhase { Preparation, Generating, Exploring, Result }
    [Flags]
    public enum PauseReasons { None = 0, Manual = 1, Event = 2, AbandonConfirm = 4, FocusLost = 8 }

    /// <summary>Location/definition binding only. Door state belongs to GridMap, contents to inventory storage.</summary>
    public sealed class ExpeditionObject
    {
        public ExpeditionObject(EntityRef entity, string definitionId, CellCoord cell, string inventoryId = null)
        {
            if (entity.Kind != EntityKind.Environment || string.IsNullOrWhiteSpace(definitionId))
                throw new ArgumentException("Environment identity and definition are required.");
            if (inventoryId != null && string.IsNullOrWhiteSpace(inventoryId)) throw new ArgumentException("Invalid inventory ID.");
            Entity = entity; DefinitionId = definitionId; Cell = cell; InventoryId = inventoryId;
        }
        public EntityRef Entity { get; }
        public string DefinitionId { get; }
        public CellCoord Cell { get; }
        public string InventoryId { get; }
    }

    /// <summary>One generated expedition's owned working models. No PlayerState, UI or service orchestration.</summary>
    public sealed class ExpeditionState
    {
        private readonly Dictionary<long, BattleState> battles = new Dictionary<long, BattleState>();
        private readonly Dictionary<long, TransferRequest> requests = new Dictionary<long, TransferRequest>();
        private readonly Dictionary<long, ImportantEvent> events = new Dictionary<long, ImportantEvent>();
        private readonly Dictionary<long, ResultItem> lostItems = new Dictionary<long, ResultItem>();
        private readonly Dictionary<EntityRef, ReturnReasons> rejectedReasons = new Dictionary<EntityRef, ReturnReasons>();
        private readonly Dictionary<EntityRef, double> unavailableSeconds = new Dictionary<EntityRef, double>();

        public ExpeditionState(string expeditionId, int seed, GridMap map, IEnumerable<ActorState> actors,
            IEnumerable<Inventory> inventories, IEnumerable<ItemInstance> items, IEnumerable<ExpeditionObject> objects = null,
            IReadOnlyDictionary<long, long> reservations = null, long tick = 0, double elapsed = 0)
        {
            if (string.IsNullOrWhiteSpace(expeditionId)) throw new ArgumentException("Expedition ID is required.");
            if (tick < 0) throw new ArgumentOutOfRangeException(nameof(tick));
            MovementPlan.RequireNonnegativeFinite(elapsed, nameof(elapsed));
            Map = (map ?? throw new ArgumentNullException(nameof(map))).Copy();
            var actorList = (actors ?? throw new ArgumentNullException(nameof(actors))).ToArray();
            if (actorList.Any(x => x == null || !Map.Contains(x.Position.ToCell())) ||
                actorList.Select(x => x.Entity).Distinct().Count() != actorList.Length)
                throw new ArgumentException("Actors must be unique and inside the map.");
            Actors = new ReadOnlyDictionary<EntityRef, ActorState>(actorList.ToDictionary(x => x.Entity, x => x.Copy()));
            Storage = new InventoryService(InventoryPhase.Exploration, inventories, items, reservations);
            if (Storage.Inventories.Values.Any(x => x.Kind == InventoryKind.Warehouse ||
                (x.Owner.HasValue && !Actors.ContainsKey(x.Owner.Value))))
                throw new ArgumentException("Expedition storage cannot contain a warehouse or an absent character's slots.");
            var objectList = (objects ?? Enumerable.Empty<ExpeditionObject>()).ToArray();
            if (objectList.Any(x => x == null || !Map.Contains(x.Cell) ||
                (x.InventoryId != null && (!Storage.Inventories.TryGetValue(x.InventoryId, out var inventory) ||
                    (inventory.Kind != InventoryKind.Container && inventory.Kind != InventoryKind.CarryHomeContainer)))) ||
                objectList.Select(x => x.Entity).Distinct().Count() != objectList.Length ||
                objectList.Where(x => x.InventoryId != null).Select(x => x.InventoryId).Distinct(StringComparer.Ordinal).Count() !=
                    objectList.Count(x => x.InventoryId != null))
                throw new ArgumentException("Invalid or duplicate environment object binding.");
            Objects = new ReadOnlyDictionary<EntityRef, ExpeditionObject>(objectList.ToDictionary(x => x.Entity));
            Battles = new ReadOnlyDictionary<long, BattleState>(battles);
            Requests = new ReadOnlyDictionary<long, TransferRequest>(requests);
            LostItems = new ReadOnlyDictionary<long, ResultItem>(lostItems);
            RejectedReasons = new ReadOnlyDictionary<EntityRef, ReturnReasons>(rejectedReasons);
            UnavailableSeconds = new ReadOnlyDictionary<EntityRef, double>(unavailableSeconds);
            ExpeditionId = expeditionId; Seed = seed; Tick = tick; Elapsed = elapsed;
        }
        public string ExpeditionId { get; }
        public int Seed { get; }
        public GridMap Map { get; }
        public IReadOnlyDictionary<EntityRef, ActorState> Actors { get; }
        public InventoryService Storage { get; }
        public IReadOnlyDictionary<EntityRef, ExpeditionObject> Objects { get; }
        public IReadOnlyDictionary<long, BattleState> Battles { get; }
        public IReadOnlyDictionary<long, TransferRequest> Requests { get; }
        public IReadOnlyList<ImportantEvent> Events => Array.AsReadOnly(events.Values.OrderBy(x => x).ToArray());
        public IReadOnlyDictionary<long, ResultItem> LostItems { get; }
        public IReadOnlyDictionary<EntityRef, ReturnReasons> RejectedReasons { get; }
        public IReadOnlyDictionary<EntityRef, double> UnavailableSeconds { get; }
        public GamePhase Phase => Result == null ? GamePhase.Exploring : GamePhase.Result;
        public PauseReasons Pauses { get; private set; }
        public bool PartyReturning { get; private set; }
        public long Tick { get; private set; }
        public double Elapsed { get; private set; }
        public ExpeditionResult Result { get; private set; }
        public bool ExpeditionEnded => Result != null;

        public void SetPause(PauseReasons reasons, bool enabled)
        {
            RequireExploring();
            const PauseReasons all = PauseReasons.Manual | PauseReasons.Event | PauseReasons.AbandonConfirm | PauseReasons.FocusLost;
            if ((reasons & ~all) != 0) throw new ArgumentOutOfRangeException(nameof(reasons));
            Pauses = enabled ? Pauses | reasons : Pauses & ~reasons;
        }
        public bool AdvanceClock(double seconds)
        {
            MovementPlan.RequireNonnegativeFinite(seconds, nameof(seconds));
            if (ExpeditionEnded || Pauses != PauseReasons.None) return false;
            MovementPlan.RequireNonnegativeFinite(Elapsed + seconds, nameof(seconds));
            long nextTick = checked(Tick + 1);
            Elapsed += seconds; Tick = nextTick; return true;
        }
        public void BeginReturning() { RequireExploring(); PartyReturning = true; }
        public void SetRejectedReasons(EntityRef actor, ReturnReasons reasons)
        {
            RequireExploring(); RequireCharacter(actor); ImportantEvent.ValidateReasons(reasons);
            if (reasons == ReturnReasons.None) rejectedReasons.Remove(actor); else rejectedReasons[actor] = reasons;
        }
        public void SetUnavailableSeconds(EntityRef actor, double seconds)
        {
            RequireExploring(); RequireCharacter(actor); MovementPlan.RequireNonnegativeFinite(seconds, nameof(seconds));
            unavailableSeconds[actor] = seconds;
        }
        public void PutBattle(BattleState battle)
        {
            RequireExploring();
            if (battle == null || !Map.Contains(battle.Cell) || battle.Participants.Any(x => !Actors.ContainsKey(x.Actor)) ||
                battles.Values.Any(x => x.BattleId != battle.BattleId && (x.Cell == battle.Cell ||
                    x.Participants.Any(p => battle.Participants.Any(q => q.Actor == p.Actor)))) ||
                (battles.TryGetValue(battle.BattleId, out var old) && old.Cell != battle.Cell))
                throw new ArgumentException("Battle must have known actors, a fixed cell and exclusive cell/participants.");
            battles[battle.BattleId] = battle;
        }
        public bool RemoveBattle(long id) { RequireExploring(); return battles.Remove(id); }
        public void PutRequest(TransferRequest request)
        {
            RequireExploring();
            if (request == null) throw new ArgumentNullException(nameof(request));
            RequireCharacter(request.Requester); RequireCharacter(request.Owner);
            if (requests.TryGetValue(request.RequestId, out var old) && (old.Requester != request.Requester ||
                old.Owner != request.Owner || old.ItemId != request.ItemId || old.Goal.Key != request.Goal.Key ||
                old.MissingToolTag != request.MissingToolTag || old.IsTerminal))
                throw new ArgumentException("Request identity is fixed and terminal requests cannot be replaced.");
            requests[request.RequestId] = request;
        }
        public void PutEvent(ImportantEvent entry)
        {
            RequireExploring();
            if (entry == null) throw new ArgumentNullException(nameof(entry));
            RequireCharacter(entry.Actor);
            if (events.TryGetValue(entry.Id, out var old) && (old.Actor != entry.Actor || old.CreatedTick != entry.CreatedTick))
                throw new ArgumentException("Event identity cannot change.");
            events[entry.Id] = entry;
        }
        public bool RemoveEvent(long id) { RequireExploring(); return events.Remove(id); }
        public void RecordLoss(ResultItem item)
        {
            RequireExploring();
            if (item == null || !item.Owner.HasValue) throw new ArgumentException("A loss needs its former owner.");
            RequireCharacter(item.Owner.Value);
            if (lostItems.TryGetValue(item.Item.InstanceId, out var old))
            {
                if (old.Owner != item.Owner || old.Item.DefinitionId != item.Item.DefinitionId || old.Item.Origin != item.Item.Origin)
                    throw new ArgumentException("Conflicting loss ledger entry.");
                return;
            }
            lostItems.Add(item.Item.InstanceId, item);
        }
        /// <summary>Caller has already resolved end priority, cleanup and classification. No permanent settlement here.</summary>
        public bool TryFinish(ExpeditionResult result)
        {
            if (ExpeditionEnded) return false;
            if (result == null || result.ExpeditionId != ExpeditionId ||
                !Actors.Keys.Where(x => x.Kind == EntityKind.Character).OrderBy(x => x)
                    .SequenceEqual(result.Characters.Select(x => x.Character)))
                throw new ArgumentException("Result must belong to this expedition and its characters.");
            Result = result; events.Clear(); return true;
        }
        private void RequireCharacter(EntityRef actor)
        { if (actor.Kind != EntityKind.Character || !Actors.ContainsKey(actor)) throw new ArgumentException("Unknown expedition character."); }
        private void RequireExploring()
        { if (ExpeditionEnded) throw new InvalidOperationException("Expedition has ended."); }
    }
}
