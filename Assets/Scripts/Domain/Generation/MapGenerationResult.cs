using System;
using System.Collections.Generic;
using AutonomousExplorer.Domain.Common;
using AutonomousExplorer.Domain.Definitions;
using AutonomousExplorer.Domain.World;

namespace AutonomousExplorer.Domain.Generation
{
    /// <summary>Immutable placement instructions. Expedition assembly assigns run-local instance IDs.</summary>
    public sealed class ContainerSpawn
    {
        internal ContainerSpawn(CellCoord cell, bool carryHome, int capacity, IEnumerable<ItemQuantity> contents)
        { Cell = cell; IsCarryHome = carryHome; Capacity = capacity; Contents = DefinitionCopy.List(contents); }
        public CellCoord Cell { get; }
        public bool IsCarryHome { get; }
        public int Capacity { get; }
        public IReadOnlyList<ItemQuantity> Contents { get; }
    }

    public sealed class EnemySpawn
    {
        internal EnemySpawn(CellCoord cell, EnemyDefinition definition) { Cell = cell; Definition = definition; }
        public CellCoord Cell { get; }
        public EnemyDefinition Definition { get; }
    }

    public sealed class GeneratedMap
    {
        private readonly GridMap map;
        internal GeneratedMap(GridMap map, int seed, CellCoord entrance, int partySize,
            IEnumerable<CellCoord> doors, IEnumerable<ContainerSpawn> containers, IEnumerable<EnemySpawn> enemies)
        {
            this.map = map.Copy(); Seed = seed; Entrance = entrance;
            var starts = new CellCoord[partySize];
            for (int i = 0; i < starts.Length; i++) starts[i] = entrance;
            PartyStarts = Array.AsReadOnly(starts);
            Doors = DefinitionCopy.List(doors); Containers = DefinitionCopy.List(containers); Enemies = DefinitionCopy.List(enemies);
        }
        public GridMap Map => map.Copy();
        public int Seed { get; }
        public int NextSeed => unchecked(Seed + 1);
        public CellCoord Entrance { get; }
        public IReadOnlyList<CellCoord> PartyStarts { get; }
        public IReadOnlyList<CellCoord> Doors { get; }
        public IReadOnlyList<ContainerSpawn> Containers { get; }
        public IReadOnlyList<EnemySpawn> Enemies { get; }
    }

    public sealed class MapGenerationResult
    {
        internal MapGenerationResult(GeneratedMap map, int attempts, int lastSeed)
        { Map = map; Attempts = attempts; LastSeed = lastSeed; }
        public bool Success => Map != null;
        public GeneratedMap Map { get; }
        public int Attempts { get; }
        public int LastSeed { get; }
        public string FailureReason => Success ? null : "Insufficient placement cells after " + Attempts + " generation attempts.";
    }
}
