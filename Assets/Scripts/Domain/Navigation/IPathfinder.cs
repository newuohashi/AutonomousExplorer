using System;
using System.Collections.Generic;
using AutonomousExplorer.Domain.Common;
using AutonomousExplorer.Domain.World;

namespace AutonomousExplorer.Domain.Navigation
{
    public interface IPathfinder
    {
        PathResult FindPath(GridMap map, CellCoord start, CellCoord goal, Func<CellCoord, bool> canTraverse);
    }

    public sealed class PathResult
    {
        internal PathResult(IEnumerable<CellCoord> cells)
        { Cells = Array.AsReadOnly(new List<CellCoord>(cells).ToArray()); }
        public IReadOnlyList<CellCoord> Cells { get; }
        public bool Success => Cells.Count > 0;
        public int Distance => Success ? Cells.Count - 1 : -1;
    }
}
