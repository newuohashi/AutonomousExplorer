using System;
using AutonomousExplorer.Domain.Characters;
using AutonomousExplorer.Domain.Definitions;
using AutonomousExplorer.Domain.Generation;
using AutonomousExplorer.Domain.Items;
using AutonomousExplorer.Domain.Session;
using AutonomousExplorer.Infrastructure.Identity;
using AutonomousExplorer.Infrastructure.Random;
using UnityEngine;

/// <summary>Scene-free runtime smoke check. Does not write game saves or create Unity objects.</summary>
public static class VerifyT004
{
    public static string Run()
    {
        if (!Application.isPlaying) throw new InvalidOperationException("Run in Play Mode.");
        var catalog = new GameDefinitionCatalog(
            new[] { new JobDefinition("Engineer", new CombatStats(100, 12, 3, 10, 2.5, 5)) },
            null, null, null, null, new[] { new ProfileDefinition("Cautious", null) }, null, null,
            new[] { new GenerationRuleDefinition("Smoke", "map", "enemy", 2, 12345, 0, 2, 6, 12, 12,
                new[] { new WeightedDefinition("Engineer", 1) }, new[] { new WeightedDefinition("Cautious", 1) }, null, null) },
            null, null);
        var factory = new CharacterFactory(catalog, new SystemRandomSource(31), new GuidInstanceIdGenerator());
        var a = factory.Generate("Smoke", DateTime.UtcNow);
        var b = factory.Generate("Smoke", DateTime.UtcNow);
        Require(a.InstanceId != b.InstanceId && a.JobId == b.JobId, "Individual identity lost.");
        var state = new PlayerState(new[] { a, b }, new[] {
            new Inventory("warehouse", InventoryKind.Warehouse, items: new long[] { 1 }),
            new Inventory(a.PersonalInventoryId, InventoryKind.Personal, a.Entity),
            new Inventory(a.SharedInventoryId, InventoryKind.Shared, a.Entity),
            new Inventory(b.PersonalInventoryId, InventoryKind.Personal, b.Entity),
            new Inventory(b.SharedInventoryId, InventoryKind.Shared, b.Entity) },
            new[] { new ItemInstance(1, "HealingPotion") });
        var working = state.CreateWorkingCopy();
        working.Roster[0].SetRecoveryBaseline(30, a.RecoveryBaselineUtc, a.UnavailableUntilUtc);
        Require(working.Storage.Transfer("warehouse", a.PersonalInventoryId, 1, a.Entity).Success, "Allocation failed.");
        Require(state.Roster[0].BaselineHP == 100 && state.Roster[1].BaselineHP == 100 &&
            state.Inventories["warehouse"].Used == 1 && working.Inventories[b.PersonalInventoryId].Used == 0,
            "Working state or individual storage leaked.");
        var restored = new CharacterFactory(catalog, new NoGeneration(), new NoGeneration())
            .Rehydrate(working.Roster[0].ToRecord());
        Require(restored.InstanceId == a.InstanceId && restored.TemplateId == "Engineer" &&
            restored.PersonalityProfileId == "Cautious" && restored.BaselineHP == 30, "Restore changed saved values.");
        const string result = "TK-004 smoke PASS: unique fixed assignments, independent HP/storage, isolated working copy, restore without generation.";
        Debug.Log(result);
        return result;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private sealed class NoGeneration : IRandomSource, IInstanceIdGenerator
    {
        public int NextInt(int maxExclusive) => throw new InvalidOperationException("Unexpected random draw.");
        public double NextDouble() => throw new InvalidOperationException("Unexpected random draw.");
        public string NewCharacterId() => throw new InvalidOperationException("Unexpected identity issuance.");
    }
}
