using System;
using System.Collections.Generic;
using System.Linq;
using AutonomousExplorer.Domain.Actors;
using AutonomousExplorer.Domain.Common;

namespace AutonomousExplorer.Domain.World
{
    /// <summary>Derived lookup only. Rebuild atomically from authoritative logical positions after loading.</summary>
    public sealed class OccupancyIndex
    {
        private Dictionary<CellCoord, HashSet<EntityRef>> cells = new Dictionary<CellCoord, HashSet<EntityRef>>();
        private Dictionary<EntityRef, CellCoord> membership = new Dictionary<EntityRef, CellCoord>();
        public void Rebuild(IEnumerable<ActorState> actors)
        {
            if (actors == null) throw new ArgumentNullException(nameof(actors));
            var replacement = new OccupancyIndex();
            foreach (var actor in actors)
            {
                if (actor == null) throw new ArgumentException("Null actor.", nameof(actors));
                replacement.Add(actor.Entity, actor.Position.ToCell());
            }
            cells = replacement.cells; membership = replacement.membership;
        }
        public void Add(EntityRef entity, CellCoord cell)
        {
            if (entity.Kind != EntityKind.Character && entity.Kind != EntityKind.Enemy) throw new ArgumentException("An actor ID is required.");
            if (membership.ContainsKey(entity)) throw new InvalidOperationException("Duplicate actor ID.");
            membership.Add(entity, cell);
            if (!cells.TryGetValue(cell, out var set)) cells.Add(cell, set = new HashSet<EntityRef>());
            set.Add(entity);
        }
        public void Move(EntityRef entity, CellCoord oldCell, CellCoord newCell)
        {
            if (!membership.TryGetValue(entity, out var current) || current != oldCell)
                throw new InvalidOperationException("Stale occupancy update; rebuild from actor positions.");
            if (oldCell == newCell) return;
            cells[oldCell].Remove(entity);
            if (cells[oldCell].Count == 0) cells.Remove(oldCell);
            if (!cells.TryGetValue(newCell, out var set)) cells.Add(newCell, set = new HashSet<EntityRef>());
            set.Add(entity); membership[entity] = newCell;
        }
        public bool Remove(EntityRef entity)
        {
            if (!membership.TryGetValue(entity, out var cell)) return false;
            cells[cell].Remove(entity);
            if (cells[cell].Count == 0) cells.Remove(cell);
            membership.Remove(entity); return true;
        }
        public IReadOnlyList<EntityRef> Query(CellCoord cell) => cells.TryGetValue(cell, out var set)
            ? Array.AsReadOnly(set.OrderBy(x => x).ToArray()) : Array.Empty<EntityRef>();
    }
}
