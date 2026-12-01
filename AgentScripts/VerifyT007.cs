using System;
using System.Linq;
using AutonomousExplorer.Domain.Common;
using AutonomousExplorer.Domain.Definitions;
using AutonomousExplorer.Domain.Generation;
using AutonomousExplorer.Domain.Navigation;
using AutonomousExplorer.Domain.World;
using AutonomousExplorer.Infrastructure.Random;
using UnityEngine;
using Terrain = AutonomousExplorer.Domain.World.Terrain;

public static class VerifyT007
{
    public static void Run()
    {
        if (!Application.isPlaying) throw new InvalidOperationException("Play Mode is required.");
        var stats = new CombatStats(40, 7, 1, 8, 2, 4);
        var catalog = new GameDefinitionCatalog(null, new[] { new EnemyDefinition("Enemy", stats) },
            null, null, null, null, null, new[] { new MapDefinition("Map", 21, 21, 6, 4, 6, 20, 2, 1) },
            new[] { new GenerationRuleDefinition("Initial", "Map", "Enemy", 2, 12345, 0, 2, 6, 12, 12, null, null, null, null) }, null, null);
        var generator = new MapGenerator(catalog, "Initial", seed => new SystemRandomSource(seed));
        var first = generator.Generate(12345); var second = generator.Generate(12345);
        if (!first.Success || !second.Success || !first.Map.Doors.SequenceEqual(second.Map.Doors) ||
            !first.Map.Enemies.Select(e => e.Cell).SequenceEqual(second.Map.Enemies.Select(e => e.Cell)))
            throw new Exception("Seed reproducibility failed.");
        var map = first.Map.Map;
        var destination = first.Map.Enemies[0].Cell;
        var finder = new GridPathfinder();
        var path = finder.FindPath(map, first.Map.Entrance, destination, c => map.GetCell(c).Terrain != Terrain.Wall);
        if (!path.Success || path.Cells.Last() != destination || first.Map.Containers.Count != 5 || first.Map.Enemies.Count != 6)
            throw new Exception("Connected placement/path failed.");
        var corridor = new GridMap(new[,] { { new MapCell(Terrain.Floor) }, { new MapCell(Terrain.Floor, safe: true) }, { new MapCell(Terrain.Floor) } });
        if (finder.FindPath(corridor, new CellCoord(0, 0), new CellCoord(2, 0), GridTraversal.ForEnemy(corridor)).Success)
            throw new Exception("Enemy Safe restriction failed.");
        Debug.Log("TK-007 smoke PASS: seeded 21x21 generation, connected placement, deterministic path, enemy Safe restriction.");
    }
}
