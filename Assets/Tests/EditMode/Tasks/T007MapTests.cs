using System;
using System.Collections.Generic;
using System.Linq;
using AutonomousExplorer.Domain.Common;
using AutonomousExplorer.Domain.Definitions;
using AutonomousExplorer.Domain.Generation;
using AutonomousExplorer.Domain.Navigation;
using AutonomousExplorer.Domain.World;
using AutonomousExplorer.Infrastructure.Random;
using NUnit.Framework;

namespace AutonomousExplorer.Tests.EditMode.Tasks
{
    [TestFixture, Category("AE.T007")]
    public sealed class T007MapTests
    {
        internal static GameDefinitionCatalog Catalog(int width = 21, int height = 21, int doors = 6,
            int containers = 4, int enemies = 6, int attempts = 20)
        {
            var stats = new CombatStats(40, 7, 1, 8, 2, 4);
            return new GameDefinitionCatalog(
                new[] { new JobDefinition("Engineer", stats), new JobDefinition("Breacher", stats), new JobDefinition("Other", stats) },
                new[] { new EnemyDefinition("Enemy", stats) }, new[] { new ItemDefinition("Material", null, 0, false, 1, 10, null) },
                new[] { Action("Unlock"), Action("Break") },
                new[] { new RequirementDefinition("Unlock", new[] { "Engineer" }, new[] { "Lockpick" }, null),
                    new RequirementDefinition("Break", new[] { "Breacher" }, new[] { "BreachTool" }, null) },
                null, null, new[] { new MapDefinition("Map", width, height, doors, containers, enemies, attempts, 2, 1) },
                new[] { new GenerationRuleDefinition("Initial", "Map", "Enemy", 2, 12345, 0, 2, 6, 12, 12,
                    null, null, null, new[] { new ItemQuantity("Material", 2) }) }, null, new[] { "Lockpick", "BreachTool" });
        }
        private static ActionDefinition Action(string id) => new ActionDefinition(id, "Door", "Door", id, 3, null);
        internal static MapGenerator Generator(GameDefinitionCatalog catalog) => new MapGenerator(catalog, "Initial", seed => new SystemRandomSource(seed));
        private static IEnumerable<CellCoord> Cells(GridMap map)
        { for (int z = 0; z < map.Height; z++) for (int x = 0; x < map.Width; x++) yield return new CellCoord(x, z); }
        internal static string Fingerprint(GeneratedMap value)
        {
            var map = value.Map;
            return string.Join("", Cells(map).Select(c => ((int)map.GetCell(c).Terrain) + (map.GetCell(c).Safe ? "S" : "."))) +
                "|" + string.Join(";", value.Doors) + "|" + string.Join(";", value.Containers.Select(c => c.Cell)) +
                "|" + string.Join(";", value.Enemies.Select(c => c.Cell));
        }

        [TestCase(12345), TestCase(0), TestCase(-1), TestCase(int.MaxValue)]
        public void SeedReproducesCompleteMapAndDisjointSafePlacements(int seed)
        {
            var generator = Generator(Catalog());
            var result = generator.Generate(seed); Assert.That(result.Success, Is.True);
            var generated = result.Map; var map = generated.Map;
            Assert.That(Fingerprint(generator.Generate(seed).Map), Is.EqualTo(Fingerprint(generated)));
            Assert.That(map.Width, Is.EqualTo(21)); Assert.That(map.Height, Is.EqualTo(21));
            var floors = Cells(map).Where(c => map.GetCell(c).Terrain != Terrain.Wall).ToArray();
            Assert.That(floors.Length, Is.EqualTo(199)); // 100 odd rooms joined by 99 passages.
            Assert.That(Cells(map).Where(c => c.X == 0 || c.Z == 0 || c.X == 20 || c.Z == 20)
                .All(c => map.GetCell(c).Terrain == Terrain.Wall), Is.True);
            var visited = new HashSet<CellCoord> { generated.Entrance }; var queue = new Queue<CellCoord>(); queue.Enqueue(generated.Entrance);
            while (queue.Count > 0)
                foreach (var c in queue.Dequeue().Neighbors4())
                    if (map.Contains(c) && map.GetCell(c).Terrain != Terrain.Wall && visited.Add(c)) queue.Enqueue(c);
            Assert.That(visited.Count, Is.EqualTo(floors.Length));
            foreach (var c in floors)
                Assert.That(map.GetCell(c).Safe, Is.EqualTo(Math.Abs(c.X - 1) + Math.Abs(c.Z - 1) <= 2));
            Assert.That(generated.PartyStarts, Is.EqualTo(new[] { new CellCoord(1, 1), new CellCoord(1, 1) }));
            Assert.That(generated.Doors.Count, Is.EqualTo(6)); Assert.That(generated.Enemies.Count, Is.EqualTo(6));
            Assert.That(generated.Containers.Count, Is.EqualTo(5));
            var positions = generated.Doors.Concat(generated.Enemies.Select(e => e.Cell)).Concat(generated.Containers.Select(c => c.Cell)).ToArray();
            Assert.That(positions.Distinct().Count(), Is.EqualTo(positions.Length));
            foreach (var c in generated.Doors)
            {
                Assert.That(map.GetCell(c).Terrain, Is.EqualTo(Terrain.ClosedDoor)); Assert.That(map.GetCell(c).Safe, Is.False);
                Assert.That(c.Neighbors4().Count(n => map.Contains(n) && map.GetCell(n).Terrain != Terrain.Wall), Is.GreaterThanOrEqualTo(2));
            }
            Assert.That(generated.Enemies.All(e => !map.GetCell(e.Cell).Safe && e.Definition.Stats.MaxHP == 40), Is.True);
            var carryHome = generated.Containers.Single(c => c.IsCarryHome);
            var expected = floors.Where(c => map.GetCell(c).Safe).OrderByDescending(c => Math.Abs(c.X - 1) + Math.Abs(c.Z - 1))
                .ThenBy(c => c.Z).ThenBy(c => c.X).First();
            Assert.That(carryHome.Cell, Is.EqualTo(expected)); Assert.That(carryHome.Contents, Is.Empty);
            Assert.That(generated.Containers.Where(c => !c.IsCarryHome).All(c => !map.GetCell(c.Cell).Safe &&
                c.Contents.Sum(i => i.Count) == 2 && c.Capacity == 12), Is.True);
            Assert.That(generated.NextSeed, Is.EqualTo(unchecked(generated.Seed + 1)));
        }

        [Test]
        public void GenerationDoesNotShareMutableMapAndDifferentSeedsProduceDifferentLayouts()
        {
            var generated = Generator(Catalog()).Generate(12345).Map; string before = Fingerprint(generated);
            var copy = generated.Map; copy.SetExplored(generated.Entrance); copy.SetDoorState(generated.Doors[0], DoorOutcome.Opened);
            Assert.That(Fingerprint(generated), Is.EqualTo(before));
            Assert.That(Fingerprint(Generator(Catalog()).Generate(12346).Map), Is.Not.EqualTo(before));
        }

        [Test]
        public void ImpossiblePlacementUsesExactlyTwentyFreshUncheckedSeedsAndRetainsPreviousResult()
        {
            var existing = Generator(Catalog()).Generate(3).Map; string before = Fingerprint(existing);
            var seeds = new List<int>();
            var generator = new MapGenerator(Catalog(7, 7), "Initial", seed => { seeds.Add(seed); return new SystemRandomSource(seed); });
            var result = generator.Generate(int.MaxValue);
            Assert.That(result.Success, Is.False); Assert.That(result.Map, Is.Null); Assert.That(result.Attempts, Is.EqualTo(20));
            Assert.That(seeds, Is.EqualTo(Enumerable.Range(0, 20).Select(i => unchecked(int.MaxValue + i))));
            Assert.That(result.LastSeed, Is.EqualTo(unchecked(int.MaxValue + 19)));
            Assert.That(result.FailureReason, Does.Contain("20")); Assert.That(Fingerprint(existing), Is.EqualTo(before));
        }

        [Test]
        public void PlacementRetryCanSucceedOnNextSeedAndRecordsSuccessfulSeed()
        {
            // Small mazes have a variable number of eligible door cells. Find a deterministic boundary.
            int? first = null; int threshold = 0;
            var layouts = Generator(Catalog(9, 9, 0, 0, 0, 1));
            Func<int, int> eligible = seed =>
            {
                var map = layouts.Generate(seed).Map.Map;
                return Cells(map).Count(c => map.GetCell(c).Terrain == Terrain.Floor && !map.GetCell(c).Safe &&
                    c.Neighbors4().Count(n => map.Contains(n) && map.GetCell(n).Terrain == Terrain.Floor) >= 2);
            };
            for (int seed = 0; seed < 200; seed++)
                if (eligible(seed) < eligible(seed + 1)) { first = seed; threshold = eligible(seed + 1); break; }
            Assert.That(first.HasValue, Is.True, "Fixture must contain a failure followed by success.");
            var result = Generator(Catalog(9, 9, threshold, 0, 0)).Generate(first.Value);
            Assert.That(result.Success, Is.True); Assert.That(result.Attempts, Is.EqualTo(2));
            Assert.That(result.Map.Seed, Is.EqualTo(first.Value + 1)); Assert.That(result.Map.NextSeed, Is.EqualTo(first.Value + 2));
        }

        private sealed class ZeroRandom : IRandomSource
        { public int NextInt(int maxExclusive) => 0; public double NextDouble() => throw new InvalidOperationException(); }
        [Test]
        public void DfsUsesOrderedCandidatesAndHandlesRectangularConfiguredDimensions()
        {
            var generated = new MapGenerator(Catalog(7, 7, 0, 0, 0), "Initial", _ => new ZeroRandom()).Generate(0).Map;
            var map = generated.Map;
            var rows = Enumerable.Range(0, 7).Select(z => string.Concat(Enumerable.Range(0, 7).Select(x => map.GetCell(new CellCoord(x, z)).Terrain == Terrain.Wall ? '#' : '.'))).ToArray();
            Assert.That(rows, Is.EqualTo(new[] { "#######", "#.#...#", "#.#.#.#", "#.#.#.#", "#.###.#", "#.....#", "#######" }));
            var rectangle = Generator(Catalog(15, 9)).Generate(31).Map.Map;
            Assert.That(rectangle.Width, Is.EqualTo(15)); Assert.That(rectangle.Height, Is.EqualTo(9));
        }

        [Test]
        public void FisherYatesConsumesDescendingBoundsAndPlacementsFollowShuffledOrder()
        {
            var value = new MapGenerator(Catalog(7, 7, 0, 3, 2), "Initial", _ => new ZeroRandom()).Generate(0).Map;
            Assert.That(value.Containers.Single(c => c.IsCarryHome).Cell, Is.EqualTo(new CellCoord(3, 1)));
            Assert.That(value.Containers.Where(c => !c.IsCarryHome).Select(c => c.Cell),
                Is.EqualTo(new[] { new CellCoord(5, 1), new CellCoord(3, 2), new CellCoord(5, 2) }));
            Assert.That(value.Enemies.Select(e => e.Cell), Is.EqualTo(new[] { new CellCoord(3, 3), new CellCoord(5, 3) }));
        }

        [TestCase(6, 7), TestCase(7, 8), TestCase(5, 7)]
        public void InvalidDimensionsFailBeforeIssuingRandomSource(int width, int height)
        {
            int calls = 0;
            Assert.Throws<ArgumentException>(() => new MapGenerator(Catalog(width, height), "Initial", _ => { calls++; return new ZeroRandom(); }));
            Assert.That(calls, Is.Zero);
        }

        private static GridMap OpenMap(int width, int height)
        {
            var cells = new MapCell[width, height];
            for (int x = 0; x < width; x++) for (int z = 0; z < height; z++) cells[x, z] = new MapCell(Terrain.Floor, explored: true);
            return new GridMap(cells);
        }
        [Test]
        public void BfsFindsShortestDetourWithNorthFirstTieAndNoStateMutation()
        {
            var cells = new MapCell[3, 3];
            for (int x = 0; x < 3; x++) for (int z = 0; z < 3; z++) cells[x, z] = new MapCell(Terrain.Floor, explored: true);
            cells[1, 1] = new MapCell(Terrain.Wall); var map = new GridMap(cells);
            var result = new GridPathfinder().FindPath(map, new CellCoord(0, 1), new CellCoord(2, 1), _ => true);
            Assert.That(result.Cells, Is.EqualTo(new[] { new CellCoord(0, 1), new CellCoord(0, 2), new CellCoord(1, 2), new CellCoord(2, 2), new CellCoord(2, 1) }));
            Assert.That(result.Distance, Is.EqualTo(4)); Assert.That(map.GetCell(new CellCoord(1, 1)).Terrain, Is.EqualTo(Terrain.Wall));
            Assert.That(new GridPathfinder().FindPath(map, new CellCoord(0, 0), new CellCoord(0, 0), _ => true).Distance, Is.Zero);
            Assert.That(new GridPathfinder().FindPath(map, new CellCoord(-1, 0), new CellCoord(0, 0), _ => true).Success, Is.False);
        }

        [TestCase("Engineer", null, true), TestCase("Breacher", null, true), TestCase("Other", null, false),
         TestCase("Other", "Lockpick", true), TestCase("Other", "BreachTool", true), TestCase("Other", "OtherTool", false)]
        public void ClosedDoorAuthorityUsesCatalogJobsOrOwnedToolTags(string job, string tag, bool expected)
        {
            var map = new GridMap(new[,] { { new MapCell(Terrain.Floor, explored: true) },
                { new MapCell(Terrain.ClosedDoor, explored: true) }, { new MapCell(Terrain.Floor, explored: true) } });
            var tags = tag == null ? new List<string>() : new List<string> { tag };
            var canTraverse = GridTraversal.ForCharacter(map, Catalog(), job, tags); tags.Clear();
            var path = new GridPathfinder().FindPath(map, new CellCoord(0, 0), new CellCoord(2, 0), canTraverse);
            Assert.That(path.Success, Is.EqualTo(expected)); Assert.That(map.GetCell(new CellCoord(1, 0)).Terrain, Is.EqualTo(Terrain.ClosedDoor));
        }

        [Test]
        public void EnemyCannotCrossSafeOrClosedDoorAndCharactersCannotRevealUnexploredRoutes()
        {
            foreach (var middle in new[] { new MapCell(Terrain.Floor, safe: true, explored: true), new MapCell(Terrain.ClosedDoor, explored: true) })
            {
                var map = new GridMap(new[,] { { new MapCell(Terrain.Floor, explored: true) }, { middle }, { new MapCell(Terrain.Floor, explored: true) } });
                Assert.That(new GridPathfinder().FindPath(map, new CellCoord(0, 0), new CellCoord(2, 0), GridTraversal.ForEnemy(map)).Success, Is.False);
            }
            var hidden = new GridMap(new[,] { { new MapCell(Terrain.Floor, explored: true) }, { new MapCell(Terrain.Floor) }, { new MapCell(Terrain.Floor, explored: true) } });
            Assert.That(new GridPathfinder().FindPath(hidden, new CellCoord(0, 0), new CellCoord(2, 0), GridTraversal.ForCharacter(hidden, Catalog(), "Engineer", Array.Empty<string>())).Success, Is.False);
        }

        [Test]
        public void ObjectDestinationUsesNearestFloorThenZAndX()
        {
            var map = OpenMap(5, 5); var finder = new GridPathfinder();
            var path = finder.FindPathToObject(map, new CellCoord(0, 0), new CellCoord(2, 2), _ => true);
            Assert.That(path.Distance, Is.EqualTo(3)); Assert.That(path.Cells.Last(), Is.EqualTo(new CellCoord(2, 1)));
            var unreachable = finder.FindPath(map, new CellCoord(0, 0), new CellCoord(4, 4), c => c.X < 2);
            Assert.That(unreachable.Success, Is.False); Assert.That(unreachable.Cells, Is.Empty);
            Assert.That(finder.FindPathToObject(map, new CellCoord(0, 0), new CellCoord(-1, 2), _ => true).Success, Is.False);
        }
    }
}
