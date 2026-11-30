using System;
using AutonomousExplorer.Domain.Common;

namespace AutonomousExplorer.Domain.World
{
    public enum Terrain { Wall, Floor, ClosedDoor, OpenDoor }
    public enum DoorOutcome { None, Opened, Broken }

    public readonly struct MapCell
    {
        public MapCell(Terrain terrain, bool safe = false, bool explored = false, DoorOutcome doorOutcome = DoorOutcome.None)
        {
            if (!Enum.IsDefined(typeof(Terrain), terrain) || !Enum.IsDefined(typeof(DoorOutcome), doorOutcome))
                throw new ArgumentOutOfRangeException(nameof(terrain));
            if (terrain != Terrain.OpenDoor && doorOutcome != DoorOutcome.None)
                throw new ArgumentException("Only open doors have an outcome.");
            Terrain = terrain; Safe = safe; Explored = explored; DoorOutcome = doorOutcome;
        }
        public Terrain Terrain { get; }
        public bool Safe { get; }
        public bool Explored { get; }
        public DoorOutcome DoorOutcome { get; }
    }

    /// <summary>Terrain only. Actor occupancy, objects and visibility are separate stores.</summary>
    public sealed class GridMap
    {
        private readonly MapCell[,] cells;
        public GridMap(MapCell[,] cells)
        {
            if (cells == null) throw new ArgumentNullException(nameof(cells));
            if (cells.GetLength(0) == 0 || cells.GetLength(1) == 0) throw new ArgumentException("A nonempty map is required.");
            this.cells = (MapCell[,])cells.Clone();
        }
        public int Width => cells.GetLength(0);
        public int Height => cells.GetLength(1);
        public GridMap Copy() => new GridMap(cells);
        public bool Contains(CellCoord cell) => cell.X >= 0 && cell.Z >= 0 && cell.X < Width && cell.Z < Height;
        public MapCell GetCell(CellCoord cell)
        {
            if (!Contains(cell)) throw new ArgumentOutOfRangeException(nameof(cell));
            return cells[cell.X, cell.Z];
        }
        /// <summary>Path eligibility. Actual entry into a closed door still requires opening it.</summary>
        public bool CanEnter(CellCoord cell, EntityKind actorKind, bool canHandleClosedDoor = false, bool requireExplored = true)
        {
            if (actorKind != EntityKind.Character && actorKind != EntityKind.Enemy) throw new ArgumentOutOfRangeException(nameof(actorKind));
            if (!Contains(cell)) return false;
            var value = GetCell(cell);
            if (value.Terrain == Terrain.Wall) return false;
            if (actorKind == EntityKind.Enemy) return !value.Safe && value.Terrain != Terrain.ClosedDoor;
            return (!requireExplored || value.Explored) && (value.Terrain != Terrain.ClosedDoor || canHandleClosedDoor);
        }
        public void SetExplored(CellCoord cell)
        {
            var old = GetCell(cell);
            cells[cell.X, cell.Z] = new MapCell(old.Terrain, old.Safe, true, old.DoorOutcome);
        }
        public void SetDoorState(CellCoord cell, DoorOutcome outcome)
        {
            if (outcome != DoorOutcome.Opened && outcome != DoorOutcome.Broken) throw new ArgumentOutOfRangeException(nameof(outcome));
            var old = GetCell(cell);
            if (old.Terrain != Terrain.ClosedDoor && old.Terrain != Terrain.OpenDoor) throw new InvalidOperationException("Cell is not a door.");
            if (old.Terrain == Terrain.OpenDoor) return;
            cells[cell.X, cell.Z] = new MapCell(Terrain.OpenDoor, old.Safe, old.Explored, outcome);
        }
    }
}
