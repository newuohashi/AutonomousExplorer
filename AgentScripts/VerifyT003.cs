using System;
using System.Linq;
using AutonomousExplorer.Domain.Common;
using AutonomousExplorer.Domain.Items;
using UnityEngine;

/// <summary>Scene-free Play Mode smoke check; creates no GameObjects, assets, or persistent game state.</summary>
public static class VerifyT003
{
    public static string Run()
    {
        if (!Application.isPlaying) throw new InvalidOperationException("Run this check in Play Mode.");
        var character = EntityRef.Character("e84410c28b164b4fab9e95708237ad01");
        var preparation = new InventoryService(InventoryPhase.Preparation,
            new[] { new Inventory("warehouse", InventoryKind.Warehouse, items: new long[] { 1 }),
                new Inventory("personal", InventoryKind.Personal, character) },
            new[] { new ItemInstance(1, "Heal") });
        Require(preparation.Transfer("warehouse", "personal", 1, character).Success, "Preparation allocation failed.");
        var expedition = preparation.CreateExpeditionCopy();
        Require(expedition.Items[1].Origin == ExpeditionOrigin.Brought, "Departure origin missing.");
        Require(preparation.Items[1].Origin == null, "Preparation state was modified.");
        var exploration = new InventoryService(InventoryPhase.Exploration,
            new[] { new Inventory("container", InventoryKind.Container, items: new long[] { 2 }),
                new Inventory("shared", InventoryKind.Shared, character),
                new Inventory("personal", InventoryKind.Personal, character) },
            new[] { new ItemInstance(2, "Material").ForExpedition(ExpeditionOrigin.Found) });
        Require(exploration.Transfer("container", "personal", 2).ErrorCode == OperationErrorCode.InvalidOrigin,
            "Found item entered personal storage.");
        Require(exploration.Reserve(2, 10).Success, "Reservation failed.");
        Require(exploration.Transfer("container", "shared", 2).ErrorCode == OperationErrorCode.Reserved,
            "Reserved item moved without its request.");
        Require(exploration.Transfer("container", "shared", 2, requestId: 10).Success, "Approved transfer failed.");
        Require(exploration.Inventories.Values.Sum(x => x.Used) == 1 &&
            exploration.Inventories["container"].Used == 0 && exploration.Inventories["shared"].Used == 1,
            "Ownership was not conserved.");
        const string result = "TK-003 smoke PASS: preparation, departure copy, Found restriction, reservation, unique ownership.";
        Debug.Log(result);
        return result;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
