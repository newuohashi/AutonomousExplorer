using System;
using System.Collections.Generic;
using System.Linq;
using AutonomousExplorer.Domain.Actors;
using AutonomousExplorer.Domain.Common;
using AutonomousExplorer.Domain.Navigation;
using AutonomousExplorer.Domain.Perception;
using AutonomousExplorer.Domain.World;

namespace AutonomousExplorer.Domain.Enemies
{
    public enum PursuitEndReason { Removed, Incapacitated, EnteredSafe }

    /// <summary>Simulation emits this when it commits a target's removal, incapacitation or Safe entry.</summary>
    public readonly struct PursuitEndNotification
    {
        public PursuitEndNotification(EntityRef target, PursuitEndReason reason)
        {
            if (target.Kind != EntityKind.Character || !Enum.IsDefined(typeof(PursuitEndReason), reason))
                throw new ArgumentException("A character identity and a valid end reason are required.");
            Target = target; Reason = reason;
        }
        public EntityRef Target { get; }
        public PursuitEndReason Reason { get; }
    }

    /// <summary>Immutable expedition memory. Contains no target ActorState or current-position resolver.</summary>
    public sealed class EnemyPursuitState
    {
        public EnemyPursuitState(EntityRef target, CellCoord lastSeenCell)
        {
            if (target.Kind != EntityKind.Character) throw new ArgumentException("Only characters are pursued.", nameof(target));
            Target = target; LastSeenCell = lastSeenCell;
        }
        public EntityRef Target { get; }
        public CellCoord LastSeenCell { get; }
    }

    /// <summary>Grid route intent for the movement executor; creating it never advances or teleports the enemy.</summary>
    public sealed class PursuitIntent
    {
        internal PursuitIntent(EnemyPursuitState memory, IEnumerable<CellCoord> route)
        { Memory = memory; Route = Array.AsReadOnly(route.ToArray()); }
        public EnemyPursuitState Memory { get; }
        public IReadOnlyList<CellCoord> Route { get; }
        public bool IsPursuing => Memory != null;
    }

    public sealed class EnemyPursuitService
    {
        private readonly IPathfinder pathfinder;
        public EnemyPursuitService(IPathfinder pathfinder)
        { this.pathfinder = pathfinder ?? throw new ArgumentNullException(nameof(pathfinder)); }

        /// <summary>
        /// Call after perception and battle-start arbitration. Supply only this enemy's current observations.
        /// The simulation passes battleEndedThisTick on the end tick so acquisition resumes next tick.
        /// No world actor collection is accepted: invisible positions cannot be queried here.
        /// </summary>
        public PursuitIntent UpdateIntent(GridMap map, ActorState enemy, ObserverPerception perception,
            IEnumerable<PursuitEndNotification> notifications, bool battleEndedThisTick = false)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            if (enemy == null) throw new ArgumentNullException(nameof(enemy));
            if (enemy.Entity.Kind != EntityKind.Enemy) throw new ArgumentException("An enemy is required.", nameof(enemy));
            var ended = new HashSet<EntityRef>((notifications ?? throw new ArgumentNullException(nameof(notifications))).Select(n => n.Target));
            if (!enemy.IsAlive || enemy.BattleId.HasValue || battleEndedThisTick)
                return Stop(enemy);
            if (perception == null || perception.Observer != enemy.Entity || perception.Origin != enemy.Position.ToCell())
                throw new ArgumentException("Current observations for this enemy are required.", nameof(perception));
            if (enemy.Pursuit != null && ended.Contains(enemy.Pursuit.Target)) enemy.ClearPursuit();

            var candidates = perception.VisibleActors.Where(a => a.Entity.Kind == EntityKind.Character &&
                !ended.Contains(a.Entity) && map.Contains(a.Cell) && !map.GetCell(a.Cell).Safe).ToArray();
            VisibleActor? selected = null;
            if (enemy.Pursuit != null)
                foreach (var candidate in candidates)
                    if (candidate.Entity == enemy.Pursuit.Target) { selected = candidate; break; }
            if (!selected.HasValue && candidates.Length > 0)
                selected = candidates.OrderBy(a => Distance(perception.Origin, a.Cell)).ThenBy(a => a.Entity).First();
            if (selected.HasValue)
            {
                if (enemy.Pursuit != null && enemy.Pursuit.Target != selected.Value.Entity) enemy.ClearPursuit();
                enemy.SetPursuit(new EnemyPursuitState(selected.Value.Entity, selected.Value.Cell));
            }
            if (enemy.Pursuit == null) return Stop(enemy);
            var destination = enemy.Pursuit.LastSeenCell;
            if (!selected.HasValue && enemy.Position.ToCell() == destination) return Stop(enemy);
            var route = pathfinder.FindPath(map, enemy.Position.ToCell(), destination, GridTraversal.ForEnemy(map));
            if (!route.Success) return Stop(enemy);
            return new PursuitIntent(enemy.Pursuit, route.Cells);
        }

        /// <summary>Also called by the simulation before removing an enemy from its actor collection.</summary>
        public void RemoveEnemy(ActorState enemy)
        {
            if (enemy == null) throw new ArgumentNullException(nameof(enemy));
            if (enemy.Entity.Kind != EntityKind.Enemy) throw new ArgumentException("An enemy is required.", nameof(enemy));
            enemy.ClearPursuit();
        }

        private static long Distance(CellCoord a, CellCoord b) => Math.Abs((long)a.X - b.X) + Math.Abs((long)a.Z - b.Z);
        private static PursuitIntent Stop(ActorState enemy)
        { enemy.ClearPursuit(); return new PursuitIntent(null, Array.Empty<CellCoord>()); }
    }
}
