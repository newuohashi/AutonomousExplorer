using System;
using AutonomousExplorer.Domain.Characters;
using AutonomousExplorer.Domain.Definitions;
using AutonomousExplorer.Infrastructure.Definitions;
using AutonomousExplorer.Infrastructure.Identity;
using AutonomousExplorer.Infrastructure.Random;
using NUnit.Framework;
using UnityEngine;

namespace AutonomousExplorer.Tests.EditMode.Definitions
{
    [TestFixture, Category("AE.T004")]
    public sealed class T004CatalogIntegrationTests
    {
        [Test]
        public void AdoptedAssetCatalogGeneratesAndRestoresWithoutChangingSharedDefinitions()
        {
            var asset = PrototypeDefinitionFixture.Create();
            try
            {
                Assert.That(new DefinitionAssetMapper().TryMap(asset, PrototypeDefinitionFixture.Registrations(),
                    out var catalog, out var errors), Is.True, string.Join("\n", errors));
                string before = JsonUtility.ToJson(asset);
                var factory = new CharacterFactory(catalog, new SystemRandomSource(57), new GuidInstanceIdGenerator());
                var first = factory.Generate("Initial", DateTime.UtcNow);
                var second = factory.Generate("Initial", DateTime.UtcNow);
                var restored = factory.RehydrateRoster(new[] { first.ToRecord(), second.ToRecord() });
                for (int i = 0; i < restored.Count; i++)
                {
                    var character = restored[i];
                    var stats = catalog.GetJob(character.JobId).Stats;
                    Assert.That(character.BaselineHP, Is.EqualTo(stats.MaxHP));
                    Assert.That(character.Stats.Attack, Is.EqualTo(character.JobId == "Engineer" ? 12 : 16));
                    Assert.That(character.Stats.MoveSpeed, Is.EqualTo(character.JobId == "Engineer" ? 2.5 : 2));
                    Assert.That(character.TemplateId, Is.EqualTo(character.JobId));
                }
                Assert.That(restored[0].InstanceId, Is.EqualTo(first.InstanceId));
                Assert.That(restored[1].InstanceId, Is.EqualTo(second.InstanceId));
                Assert.That(JsonUtility.ToJson(asset), Is.EqualTo(before));
            }
            finally { UnityEngine.Object.DestroyImmediate(asset); }
        }
    }
}
