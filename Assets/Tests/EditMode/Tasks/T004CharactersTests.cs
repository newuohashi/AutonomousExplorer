using System;
using System.Collections.Generic;
using System.Linq;
using AutonomousExplorer.Domain.Characters;
using AutonomousExplorer.Domain.Definitions;
using AutonomousExplorer.Domain.Generation;
using AutonomousExplorer.Domain.Items;
using AutonomousExplorer.Domain.Session;
using AutonomousExplorer.Infrastructure.Identity;
using AutonomousExplorer.Infrastructure.Random;
using NUnit.Framework;

namespace AutonomousExplorer.Tests.EditMode.Tasks
{
    [TestFixture, Category("AE.T004")]
    public sealed class T004CharactersTests
    {
        private const string A = "e84410c28b164b4fab9e95708237ad01";
        private const string B = "e84410c28b164b4fab9e95708237ad02";
        private static readonly DateTime Now = new DateTime(2026, 11, 29, 0, 0, 0, DateTimeKind.Utc);

        [TestCase(0, 0, "Breacher", "Cautious", 140)]
        [TestCase(0.5, 0.5, "Engineer", "Collector", 100)]
        [TestCase(0.499999, 0.999999, "Breacher", "Collector", 140)]
        [TestCase(0.999999, 0.499999, "Engineer", "Cautious", 100)]
        public void DrawsUseOrdinalHalfOpenIndependentTables(double job, double profile, string expectedJob,
            string expectedProfile, int maxHP)
        {
            var random = new FixedRandom(job, profile);
            var ids = new FixedIds(A);
            var character = new CharacterFactory(Catalog(), random, ids).Generate("Initial", Now);
            Assert.That(character.JobId, Is.EqualTo(expectedJob));
            Assert.That(character.TemplateId, Is.EqualTo(expectedJob));
            Assert.That(character.PersonalityProfileId, Is.EqualTo(expectedProfile));
            Assert.That(character.BaselineHP, Is.EqualTo(maxHP));
            Assert.That(character.UnavailableUntilUtc, Is.EqualTo(Now));
            Assert.That(random.Calls, Is.EqualTo(2));
            Assert.That(ids.Calls, Is.EqualTo(1));
        }

        [Test]
        public void SameAssignmentsRemainDifferentIndividualsWithIndependentHPAndStorage()
        {
            var factory = new CharacterFactory(Catalog(), new FixedRandom(0.9, 0, 0.9, 0), new FixedIds(A, B));
            var a = factory.Generate("Initial", Now);
            var b = factory.Generate("Initial", Now);
            var state = State(a, b);
            state.Roster[0].SetRecoveryBaseline(40, Now, Now);
            Assert.That(state.Storage.Transfer("warehouse", a.PersonalInventoryId, 1, a.Entity).Success, Is.True);
            Assert.That(state.Roster[1].BaselineHP, Is.EqualTo(100));
            Assert.That(state.Inventories[b.PersonalInventoryId].Used, Is.Zero);
            Assert.That(state.Inventories[a.PersonalInventoryId].Items, Is.EqualTo(new long[] { 1 }));
            Assert.That(a.BaselineHP, Is.EqualTo(100), "The constructor must not borrow the caller's mutable character.");
        }

        [Test]
        public void RestoreRoundTripKeepsAllFourIdsHPTimeAndSlotIdsWithoutGeneration()
        {
            var factory = new CharacterFactory(Catalog(), new FixedRandom(), new FixedIds());
            var record = Record();
            var restored = factory.Rehydrate(record).ToRecord();
            Assert.That(restored.InstanceId, Is.EqualTo(A));
            Assert.That(restored.TemplateId, Is.EqualTo(record.TemplateId));
            Assert.That(restored.JobId, Is.EqualTo(record.JobId));
            Assert.That(restored.PersonalityProfileId, Is.EqualTo(record.PersonalityProfileId));
            Assert.That(restored.BaselineHP, Is.EqualTo(40));
            Assert.That(restored.RecoveryBaselineUtc, Is.EqualTo(Now));
            Assert.That(restored.UnavailableUntilUtc, Is.EqualTo(Now.AddSeconds(120)));
            Assert.That(restored.PersonalInventoryId, Is.EqualTo("saved-personal"));
            Assert.That(restored.SharedInventoryId, Is.EqualTo("saved-shared"));
        }

        [TestCase(null, "Engineer", "TemplateId")]
        [TestCase("", "Engineer", "TemplateId")]
        [TestCase("engineer", "Engineer", "TemplateId")]
        [TestCase(" Engineer", "Engineer", "TemplateId")]
        [TestCase("Missing", "Engineer", "TemplateId")]
        [TestCase("Engineer", null, "JobId")]
        [TestCase("Engineer", "", "JobId")]
        [TestCase("Engineer", "Missing", "JobId")]
        [TestCase("Engineer", "Breacher", "TemplateId/JobId")]
        public void RestoreRejectsMissingUnknownOrInconsistentDefinitionIds(string template, string job, string field)
        {
            var error = Assert.Throws<ArgumentException>(() => Factory().Rehydrate(Record(template: template, job: job)));
            Assert.That(error.Message, Does.Contain(A).And.Contain(field));
            Assert.That(error.Message, Does.Contain((field == "JobId" ? job : template) ?? "<null>"));
        }

        [TestCase("not-guid", "Cautious", 40, "InstanceId")]
        [TestCase("00000000000000000000000000000000", "Cautious", 40, "InstanceId")]
        [TestCase(A, "missing", 40, "PersonalityProfileId")]
        [TestCase(A, "Cautious", -1, "BaselineHP")]
        [TestCase(A, "Cautious", 101, "BaselineHP")]
        public void RestoreRejectsInvalidSavedIndividual(string id, string profile, int hp, string field)
        {
            var error = Assert.Throws<ArgumentException>(() => Factory().Rehydrate(Record(id, profile: profile, hp: hp)));
            Assert.That(error.Message, Does.Contain(id).And.Contain(field));
        }

        [Test]
        public void DuplicateRosterIsRejectedEvenWhenGuidLetterCaseDiffers()
        {
            var factory = Factory();
            Assert.Throws<ArgumentException>(() => factory.RehydrateRoster(new[] { Record(), Record(A.ToUpperInvariant()) }));
            var a = factory.Rehydrate(Record());
            Assert.Throws<ArgumentException>(() => State(a, a));
        }

        [Test]
        public void GenerationWithDuplicateIssuedIdsCannotPublishPlayerState()
        {
            var factory = new CharacterFactory(Catalog(), new FixedRandom(0, 0, 0, 0), new FixedIds(A, A));
            var a = factory.Generate("Initial", Now);
            var b = factory.Generate("Initial", Now);
            Assert.Throws<ArgumentException>(() => State(a, b));
        }

        [Test]
        public void WorkingCopySeparatesRecoveryMoneyInventoryAndIdempotenceState()
        {
            var a = Factory().Rehydrate(Record());
            var original = State(a);
            var copy = original.CreateWorkingCopy();
            copy.Roster[0].SetRecoveryBaseline(80, Now.AddSeconds(40), Now.AddSeconds(120));
            copy.SetBalance(50);
            Assert.That(copy.MarkRequestHandled("request"), Is.True);
            Assert.That(copy.MarkRequestHandled("request"), Is.False);
            Assert.That(copy.MarkExpeditionSettled("expedition"), Is.True);
            Assert.That(copy.Storage.Transfer("warehouse", a.SharedInventoryId, 1, a.Entity).Success, Is.True);
            Assert.That(original.Roster[0].BaselineHP, Is.EqualTo(40));
            Assert.That(original.Balance, Is.Zero);
            Assert.That(original.HandledRequestIds, Is.Empty);
            Assert.That(original.SettledExpeditionIds, Is.Empty);
            Assert.That(original.Inventories["warehouse"].Items, Is.EqualTo(new long[] { 1 }));
            Assert.That(original.Inventories[a.SharedInventoryId].Used, Is.Zero);
            Assert.Throws<ArgumentOutOfRangeException>(() => copy.SetBalance(-1));
            Assert.That(copy.Balance, Is.EqualTo(50));
        }

        [TestCase(-1)]
        [TestCase(double.NaN)]
        [TestCase(double.PositiveInfinity)]
        public void InvalidWeightFailsBeforeRandomnessOrIdIssuance(double weight)
        {
            var factory = new CharacterFactory(Catalog(new[] { new WeightedDefinition("Engineer", weight) }),
                new FixedRandom(), new FixedIds());
            Assert.Throws<ArgumentException>(() => factory.Generate("Initial", Now));
        }

        [Test]
        public void EmptyZeroDuplicateAndUnknownTablesFailBeforeGeneration()
        {
            foreach (var table in new[] { Array.Empty<WeightedDefinition>(), new[] { new WeightedDefinition("Engineer", 0) },
                new[] { new WeightedDefinition("Engineer", 1), new WeightedDefinition("Engineer", 1) },
                new[] { new WeightedDefinition("Missing", 1) } })
                Assert.Throws<ArgumentException>(() => new CharacterFactory(Catalog(table), new FixedRandom(), new FixedIds())
                    .Generate("Initial", Now));
        }

        [Test]
        public void ZeroWeightIsNeverDrawnAndDefinitionsRemainUnchanged()
        {
            var catalog = Catalog(new[] { new WeightedDefinition("Engineer", 1), new WeightedDefinition("Breacher", 0) });
            var character = new CharacterFactory(catalog, new FixedRandom(0, 0), new FixedIds(A)).Generate("Initial", Now);
            character.SetRecoveryBaseline(20, Now, Now);
            Assert.That(character.JobId, Is.EqualTo("Engineer"));
            Assert.That(catalog.GetJob("Engineer").Stats.MaxHP, Is.EqualTo(100));
            Assert.That(catalog.GetGenerationRule("Initial").Jobs[1].Weight, Is.Zero);
        }

        [TestCase(-0.1)]
        [TestCase(1)]
        [TestCase(double.NaN)]
        public void InvalidRandomOutputCannotProduceAnIndividual(double value)
        {
            Assert.Throws<ArgumentException>(() => new CharacterFactory(Catalog(), new FixedRandom(value), new FixedIds())
                .Generate("Initial", Now));
        }

        [Test]
        public void RestoreRejectsNonUtcAndInvalidSlotsWithoutGenerating()
        {
            var r = Record();
            Assert.Throws<ArgumentException>(() => Factory().Rehydrate(new CharacterRecord(A, "Engineer", "Engineer",
                "Cautious", 40, DateTime.SpecifyKind(Now, DateTimeKind.Local), Now, "p", "s")));
            Assert.Throws<ArgumentException>(() => Factory().Rehydrate(new CharacterRecord(A, "Engineer", "Engineer",
                "Cautious", 40, Now, Now, "same", "same")));
            var a = Factory().Rehydrate(r);
            Assert.Throws<ArgumentException>(() => new PlayerState(new[] { a },
                new[] { new Inventory("warehouse", InventoryKind.Warehouse) }, Array.Empty<ItemInstance>()));
        }

        [Test]
        public void InfrastructureRandomStreamsAreSeededAndIndependentAndIdsAreNonemptyGuidN()
        {
            var expected = new SystemRandomSource(12345);
            var map = new SystemRandomSource(12345);
            var character = new SystemRandomSource(99);
            for (int i = 0; i < 20; i++)
            {
                character.NextDouble(); character.NextInt(100);
                Assert.That(map.NextInt(100), Is.EqualTo(expected.NextInt(100)));
                Assert.That(map.NextDouble(), Is.EqualTo(expected.NextDouble()));
            }
            var ids = new GuidInstanceIdGenerator();
            var first = ids.NewCharacterId();
            Assert.That(Guid.TryParseExact(first, "N", out var parsed), Is.True);
            Assert.That(parsed, Is.Not.EqualTo(Guid.Empty));
            Assert.That(ids.NewCharacterId(), Is.Not.EqualTo(first));
        }

        private static CharacterFactory Factory() => new CharacterFactory(Catalog(), new FixedRandom(), new FixedIds());

        private static CharacterRecord Record(string id = A, string template = "Engineer", string job = "Engineer",
            string profile = "Cautious", int hp = 40) => new CharacterRecord(id, template, job, profile, hp,
                Now, Now.AddSeconds(120), "saved-personal", "saved-shared");

        private static PlayerState State(params OwnedCharacter[] characters)
        {
            var inventories = new List<Inventory> { new Inventory("warehouse", InventoryKind.Warehouse, items: new long[] { 1 }) };
            foreach (var c in characters)
            {
                inventories.Add(new Inventory(c.PersonalInventoryId, InventoryKind.Personal, c.Entity));
                inventories.Add(new Inventory(c.SharedInventoryId, InventoryKind.Shared, c.Entity));
            }
            return new PlayerState(characters, inventories, new[] { new ItemInstance(1, "HealingPotion") });
        }

        private static GameDefinitionCatalog Catalog(IEnumerable<WeightedDefinition> jobs = null) => new GameDefinitionCatalog(
            new[] { new JobDefinition("Engineer", new CombatStats(100, 12, 3, 10, 2.5, 5)),
                new JobDefinition("Breacher", new CombatStats(140, 16, 5, 8, 2, 5)) }, null, null, null, null,
            new[] { new ProfileDefinition("Collector", null), new ProfileDefinition("Cautious", null) }, null, null,
            new[] { new GenerationRuleDefinition("Initial", "map", "enemy", 2, 12345, 0, 2, 6, 12, 12,
                jobs ?? new[] { new WeightedDefinition("Engineer", 1), new WeightedDefinition("Breacher", 1) },
                new[] { new WeightedDefinition("Collector", 1), new WeightedDefinition("Cautious", 1) }, null, null) }, null, null);

        private sealed class FixedRandom : IRandomSource
        {
            private readonly Queue<double> values;
            public FixedRandom(params double[] values) { this.values = new Queue<double>(values); }
            public int Calls { get; private set; }
            public double NextDouble() { Calls++; Assert.That(values.Count, Is.GreaterThan(0), "Unexpected random draw"); return values.Dequeue(); }
            public int NextInt(int maxExclusive) => throw new InvalidOperationException("Character generation must use weighted NextDouble draws.");
        }

        private sealed class FixedIds : IInstanceIdGenerator
        {
            private readonly Queue<string> values;
            public FixedIds(params string[] values) { this.values = new Queue<string>(values); }
            public int Calls { get; private set; }
            public string NewCharacterId() { Calls++; Assert.That(values.Count, Is.GreaterThan(0), "Unexpected ID issuance"); return values.Dequeue(); }
        }
    }
}
