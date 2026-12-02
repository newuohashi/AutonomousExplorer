using System;
using System.Linq;
using AutonomousExplorer.Domain.Generation;
using AutonomousExplorer.Infrastructure.Definitions;
using AutonomousExplorer.Infrastructure.Random;
using NUnit.Framework;
using UnityEngine;

namespace AutonomousExplorer.Tests.EditMode.Definitions
{
    [TestFixture, Category("AE.T007")]
    public sealed class T007MapCatalogTests
    {
        [Test]
        public void AdoptedAssetMapsToDeterministic21By21GenerationAndContainerContents()
        {
            var asset = PrototypeDefinitionFixture.Create();
            try
            {
                Assert.That(new DefinitionAssetMapper().TryMap(asset, PrototypeDefinitionFixture.Registrations(),
                    out var catalog, out var errors), Is.True, string.Join("\n", errors));
                string before = JsonUtility.ToJson(asset);
                var generator = new MapGenerator(catalog, "Initial", seed => new SystemRandomSource(seed));
                var first = generator.Generate(catalog.GetGenerationRule("Initial").InitialSeed);
                var again = generator.Generate(first.Map.Seed);
                Assert.That(first.Success && again.Success, Is.True);
                Assert.That(first.Map.Map.Width, Is.EqualTo(21)); Assert.That(first.Map.Map.Height, Is.EqualTo(21));
                Assert.That(first.Map.Doors, Is.EqualTo(again.Map.Doors));
                Assert.That(first.Map.Enemies.Select(e => e.Cell), Is.EqualTo(again.Map.Enemies.Select(e => e.Cell)));
                foreach (var container in first.Map.Containers.Where(c => !c.IsCarryHome))
                {
                    Assert.That(container.Contents.Select(i => i.ItemId + ":" + i.Count),
                        Is.EqualTo(new[] { "HealingPotion:1", "BuffPotion:1", "Material:2" }));
                    Assert.That(container.Capacity, Is.EqualTo(12));
                }
                Assert.That(JsonUtility.ToJson(asset), Is.EqualTo(before));
            }
            finally { UnityEngine.Object.DestroyImmediate(asset); }
        }
    }
}
