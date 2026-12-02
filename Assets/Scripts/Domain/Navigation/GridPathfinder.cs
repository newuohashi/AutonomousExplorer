using System;
using System.Collections.Generic;
using System.Linq;
using AutonomousExplorer.Domain.Common;
using AutonomousExplorer.Domain.World;

namespace AutonomousExplorer.Domain.Navigation
{
    /// <summary>Shortest orthogonal route including both endpoints; ties use north/east/south/west.</summary>
    public sealed class GridPathfinder : IPathfinder
    {
        public PathResult FindPath(GridMap map, CellCoord start, CellCoord goal, Func<CellCoord, bool> canTraverse)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            if (canTraverse == null) throw new ArgumentNullException(nameof(canTraverse));
            if (!map.Contains(start) || !map.Contains(goal) || map.GetCell(start).Terrain == Terrain.Wall ||
                !canTraverse(start) || !canTraverse(goal)) return new PathResult(Array.Empty<CellCoord>());
            var parents = new Dictionary<CellCoord, CellCoord> { [start] = start };
            var queue = new Queue<CellCoord>();
            queue.Enqueue(start);
            while (queue.Count > 0)
            {
                var cell = queue.Dequeue();
                if (cell == goal)
                {
                    var path = new List<CellCoord> { cell };
                    while (cell != start) { cell = parents[cell]; path.Add(cell); }
                    path.Reverse(); return new PathResult(path);
                }
                foreach (var next in cell.Neighbors4())
                    if (map.Contains(next) && map.GetCell(next).Terrain != Terrain.Wall &&
                        !parents.ContainsKey(next) && canTraverse(next))
                    { parents.Add(next, cell); queue.Enqueue(next); }
            }
            return new PathResult(Array.Empty<CellCoord>());
        }

        /// <summary>Choose the target cell or adjacent floor by distance, then Z/X (sheet Y/X).</summary>
        public PathResult FindPathToObject(GridMap map, CellCoord start, CellCoord target, Func<CellCoord, bool> canTraverse)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            if (canTraverse == null) throw new ArgumentNullException(nameof(canTraverse));
            if (!map.Contains(target)) return new PathResult(Array.Empty<CellCoord>());
            return new[] { target }.Concat(target.Neighbors4())
                .Where(c => map.Contains(c) && (c == target || map.GetCell(c).Terrain == Terrain.Floor))
                .Select(c => FindPath(map, start, c, canTraverse)).Where(p => p.Success)
                .OrderBy(p => p.Distance).ThenBy(p => p.Cells[p.Cells.Count - 1].Z)
                .ThenBy(p => p.Cells[p.Cells.Count - 1].X).FirstOrDefault()
                ?? new PathResult(Array.Empty<CellCoord>());
        }
    }
}
