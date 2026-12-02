using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using AutonomousExplorer.Domain.Actors;
using AutonomousExplorer.Domain.Common;
using AutonomousExplorer.Domain.Expeditions;
using AutonomousExplorer.Domain.World;

namespace AutonomousExplorer.Domain.Perception
{
    /// <summary>A visible actor's cell value, never a reference to its mutable execution state.</summary>
    public readonly struct VisibleActor
    {
        internal VisibleActor(EntityRef entity, CellCoord cell) { Entity = entity; Cell = cell; }
        public EntityRef Entity { get; }
        public CellCoord Cell { get; }
    }

    public sealed class ObserverPerception
    {
        private readonly HashSet<CellCoord> visible;
        internal ObserverPerception(EntityRef observer, CellCoord origin, IEnumerable<CellCoord> cells,
            IEnumerable<VisibleActor> actors)
        {
            Observer = observer; Origin = origin;
            visible = new HashSet<CellCoord>(cells);
            VisibleCells = Array.AsReadOnly(visible.OrderBy(c => c.Z).ThenBy(c => c.X).ToArray());
            VisibleActors = Array.AsReadOnly(actors.OrderBy(a => a.Entity).ToArray());
        }
        public EntityRef Observer { get; }
        public CellCoord Origin { get; }
        public IReadOnlyList<CellCoord> VisibleCells { get; }
        public IReadOnlyList<VisibleActor> VisibleActors { get; }
        public bool IsVisible(CellCoord cell) => visible.Contains(cell);
    }

    /// <summary>One update's current visibility. Retaining an old frame cannot reveal later positions.</summary>
    public sealed class PerceptionFrame
    {
        private readonly HashSet<CellCoord> partyVisible;
        internal PerceptionFrame(IEnumerable<ObserverPerception> observers)
        {
            Observers = new ReadOnlyDictionary<EntityRef, ObserverPerception>(observers.ToDictionary(p => p.Observer));
            partyVisible = new HashSet<CellCoord>(Observers.Values.Where(p => p.Observer.Kind == EntityKind.Character)
                .SelectMany(p => p.VisibleCells));
            PartyVisibleCells = Array.AsReadOnly(partyVisible.OrderBy(c => c.Z).ThenBy(c => c.X).ToArray());
        }
        public IReadOnlyDictionary<EntityRef, ObserverPerception> Observers { get; }
        public IReadOnlyList<CellCoord> PartyVisibleCells { get; }
        public bool IsPartyVisible(CellCoord cell) => partyVisible.Contains(cell);
    }

    /// <summary>Authoritative LOS and shared exploration. No pursuit or display side effects.</summary>
    public sealed class PerceptionService
    {
        public PerceptionFrame Update(ExpeditionState world)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            return Update(world.Map, world.Actors.Values);
        }

        public PerceptionFrame Update(GridMap map, IEnumerable<ActorState> actors)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            var list = (actors ?? throw new ArgumentNullException(nameof(actors))).ToArray();
            if (list.Any(a => a == null || !map.Contains(a.Position.ToCell()) || a.Stats.Vision < 0) ||
                list.Select(a => a.Entity).Distinct().Count() != list.Length)
                throw new ArgumentException("Observers need unique identities, valid cells and nonnegative vision.", nameof(actors));
            var alive = list.Where(a => a.IsAlive).OrderBy(a => a.Entity).ToArray();
            var observers = new List<ObserverPerception>();
            foreach (var actor in alive)
            {
                var origin = actor.Position.ToCell();
                var cells = new HashSet<CellCoord>();
                int radius = actor.Stats.Vision;
                for (int z = (int)Math.Max(0L, (long)origin.Z - radius); z <= Math.Min(map.Height - 1L, (long)origin.Z + radius); z++)
                    for (int x = (int)Math.Max(0L, (long)origin.X - radius); x <= Math.Min(map.Width - 1L, (long)origin.X + radius); x++)
                    {
                        var cell = new CellCoord(x, z);
                        if (IsVisible(map, origin, cell, radius)) cells.Add(cell);
                    }
                observers.Add(new ObserverPerception(actor.Entity, origin, cells,
                    alive.Where(a => a.Entity != actor.Entity && cells.Contains(a.Position.ToCell()))
                        .Select(a => new VisibleActor(a.Entity, a.Position.ToCell()))));
            }
            var frame = new PerceptionFrame(observers);
            foreach (var cell in frame.PartyVisibleCells) map.SetExplored(cell);
            return frame;
        }

        public bool IsVisible(GridMap map, CellCoord observer, CellCoord target, int vision)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            if (vision < 0) throw new ArgumentOutOfRangeException(nameof(vision));
            if (!map.Contains(observer) || !map.Contains(target)) return false;
            long dx = Math.Abs((long)target.X - observer.X), dz = Math.Abs((long)target.Z - observer.Z);
            if (dx + dz > vision) return false;
            int x = observer.X, z = observer.Z;
            int sx = x < target.X ? 1 : -1, sz = z < target.Z ? 1 : -1;
            long error = dx - dz;
            while (true)
            {
                // The endpoint itself is visible even if opaque; the start never occludes its own ray.
                if (x == target.X && z == target.Z) return true;
                if (x != observer.X || z != observer.Z)
                {
                    var terrain = map.GetCell(new CellCoord(x, z)).Terrain;
                    if (terrain == Terrain.Wall || terrain == Terrain.ClosedDoor) return false;
                }
                long twiceError = 2 * error;
                if (twiceError > -dz) { error -= dz; x += sx; }
                if (twiceError < dx) { error += dx; z += sz; }
            }
        }
    }
}
