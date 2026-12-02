using System;
using System.Collections.Generic;
using System.Linq;
using AutonomousExplorer.Domain.Common;
using AutonomousExplorer.Domain.Definitions;
using AutonomousExplorer.Domain.World;

namespace AutonomousExplorer.Domain.Generation
{
    /// <summary>Pure generation: a fresh seeded source per attempt, with no session or player mutations.</summary>
    public sealed class MapGenerator
    {
        private readonly GameDefinitionCatalog catalog;
        private readonly GenerationRuleDefinition rule;
        private readonly MapDefinition settings;
        private readonly Func<int, IRandomSource> randomFactory;
        private static readonly CellCoord Entrance = new CellCoord(1, 1);

        public MapGenerator(GameDefinitionCatalog catalog, string ruleId, Func<int, IRandomSource> randomFactory)
        {
            this.catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            this.randomFactory = randomFactory ?? throw new ArgumentNullException(nameof(randomFactory));
            rule = catalog.GetGenerationRule(ruleId); settings = catalog.GetMap(rule.MapId);
            if (settings.Width < 7 || settings.Height < 7 || settings.Width % 2 == 0 || settings.Height % 2 == 0 ||
                settings.DoorCount < 0 || settings.ContainerCount < 0 || settings.EnemyCount < 0 ||
                settings.MaxAttempts <= 0 || settings.SafeRadius < 0 || settings.CellWidth != 1 ||
                rule.InitialCharacterCount <= 0 || rule.ContainerCapacity < 0 || rule.ReturnContainerCapacity < 0)
                throw new ArgumentException("Map '" + settings.Id + "' has invalid generation settings.");
            catalog.GetEnemy(rule.EnemyId);
            long count = 0;
            foreach (var item in rule.ContainerContents)
            {
                if (item == null || item.Count < 0) throw new ArgumentException("Invalid container contents.");
                catalog.GetItem(item.ItemId); count += item.Count;
            }
            if (count > rule.ContainerCapacity) throw new ArgumentException("Container contents exceed capacity.");
        }

        public MapGenerationResult Generate(int seed)
        {
            for (int attempt = 0; attempt < settings.MaxAttempts; attempt++)
            {
                int currentSeed = unchecked(seed + attempt);
                var random = randomFactory(currentSeed) ?? throw new InvalidOperationException("Random source is required per seed.");
                var map = Carve(random);
                var generated = Place(map, random, currentSeed);
                if (generated != null) return new MapGenerationResult(generated, attempt + 1, currentSeed);
            }
            return new MapGenerationResult(null, settings.MaxAttempts, unchecked(seed + settings.MaxAttempts - 1));
        }

        private GridMap Carve(IRandomSource random)
        {
            var cells = new MapCell[settings.Width, settings.Height];
            cells[1, 1] = new MapCell(Terrain.Floor);
            var stack = new Stack<CellCoord>(); stack.Push(Entrance);
            while (stack.Count > 0)
            {
                var current = stack.Peek();
                var options = current.Neighbors4().Select(n => new CellCoord(current.X + 2 * (n.X - current.X), current.Z + 2 * (n.Z - current.Z)))
                    .Where(n => n.X > 0 && n.Z > 0 && n.X < settings.Width - 1 && n.Z < settings.Height - 1 &&
                        cells[n.X, n.Z].Terrain == Terrain.Wall).ToArray();
                if (options.Length == 0) { stack.Pop(); continue; }
                var next = options[Draw(random, options.Length)];
                cells[(current.X + next.X) / 2, (current.Z + next.Z) / 2] = new MapCell(Terrain.Floor);
                cells[next.X, next.Z] = new MapCell(Terrain.Floor); stack.Push(next);
            }
            for (int z = 0; z < settings.Height; z++)
                for (int x = 0; x < settings.Width; x++)
                    if (cells[x, z].Terrain == Terrain.Floor && Distance(new CellCoord(x, z)) <= settings.SafeRadius)
                        cells[x, z] = new MapCell(Terrain.Floor, safe: true);
            return new GridMap(cells);
        }

        private GeneratedMap Place(GridMap map, IRandomSource random, int seed)
        {
            var floors = new List<CellCoord>();
            for (int z = 0; z < map.Height; z++)
                for (int x = 0; x < map.Width; x++)
                    if (map.GetCell(new CellCoord(x, z)).Terrain == Terrain.Floor) floors.Add(new CellCoord(x, z));
            var safe = floors.Where(c => map.GetCell(c).Safe).OrderByDescending(Distance).ThenBy(c => c.Z).ThenBy(c => c.X).ToArray();
            if (safe.Length == 0) return null;
            var available = floors.Where(c => !map.GetCell(c).Safe).ToList();
            for (int i = available.Count - 1; i > 0; i--)
            { int j = Draw(random, i + 1); var old = available[i]; available[i] = available[j]; available[j] = old; }
            // Measure door eligibility before replacing any floors, so neighboring doors do not alter it.
            var doors = available.Where(c => c.Neighbors4().Count(n => map.Contains(n) && map.GetCell(n).Terrain == Terrain.Floor) >= 2)
                .Take(settings.DoorCount).ToArray();
            if (doors.Length != settings.DoorCount) return null;
            var used = new HashSet<CellCoord>(doors);
            var remaining = available.Where(c => !used.Contains(c)).ToArray();
            if ((long)settings.ContainerCount + settings.EnemyCount > remaining.Length) return null;
            var containers = new List<ContainerSpawn> {
                new ContainerSpawn(safe[0], true, rule.ReturnContainerCapacity, Array.Empty<ItemQuantity>())
            };
            containers.AddRange(remaining.Take(settings.ContainerCount)
                .Select(c => new ContainerSpawn(c, false, rule.ContainerCapacity, rule.ContainerContents)));
            var enemies = remaining.Skip(settings.ContainerCount).Take(settings.EnemyCount)
                .Select(c => new EnemySpawn(c, catalog.GetEnemy(rule.EnemyId))).ToArray();
            var cells = new MapCell[map.Width, map.Height];
            for (int z = 0; z < map.Height; z++)
                for (int x = 0; x < map.Width; x++)
                { var c = new CellCoord(x, z); cells[x, z] = used.Contains(c) ? new MapCell(Terrain.ClosedDoor) : map.GetCell(c); }
            return new GeneratedMap(new GridMap(cells), seed, Entrance, rule.InitialCharacterCount, doors, containers, enemies);
        }

        private static int Distance(CellCoord cell) => Math.Abs(cell.X - Entrance.X) + Math.Abs(cell.Z - Entrance.Z);
        private static int Draw(IRandomSource random, int maximum)
        {
            int value = random.NextInt(maximum);
            if (value < 0 || value >= maximum) throw new InvalidOperationException("Random source returned an out-of-range index.");
            return value;
        }
    }
}
