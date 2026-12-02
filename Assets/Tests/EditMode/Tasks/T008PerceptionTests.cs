using System;
using System.Collections.Generic;
using System.Linq;
using AutonomousExplorer.Domain.Actors;
using AutonomousExplorer.Domain.Common;
using AutonomousExplorer.Domain.Definitions;
using AutonomousExplorer.Domain.Enemies;
using AutonomousExplorer.Domain.Expeditions;
using AutonomousExplorer.Domain.Items;
using AutonomousExplorer.Domain.Navigation;
using AutonomousExplorer.Domain.Perception;
using AutonomousExplorer.Domain.World;
using NUnit.Framework;

namespace AutonomousExplorer.Tests.EditMode.Tasks
{
    [TestFixture, Category("AE.T008")]
    public sealed class T008PerceptionTests
    {
        private static readonly PursuitEndNotification[] NoNotifications = Array.Empty<PursuitEndNotification>();
        private readonly PerceptionService perception = new PerceptionService();
        private static EntityRef Character(int id) => EntityRef.Character(id.ToString("x32"));
        private static ActorState Actor(EntityRef id, int x, int z, int vision = 6) =>
            new ActorState(id, "Definition", id.Kind == EntityKind.Character ? "Job" : null,
                id.Kind == EntityKind.Character ? "Profile" : null,
                new CombatStats(100, 12, 3, 10, 2, vision), 100, new WorldPosition(x + 0.5, z + 0.5), new WorldPosition(0, 1));
        private static GridMap Map(int width = 13, int height = 13, params (int x, int z, Terrain terrain, bool safe)[] overrides)
        {
            var cells = new MapCell[width, height];
            for (int x = 0; x < width; x++) for (int z = 0; z < height; z++) cells[x, z] = new MapCell(Terrain.Floor);
            foreach (var item in overrides) cells[item.x, item.z] = new MapCell(item.terrain, item.safe);
            return new GridMap(cells);
        }
        private PursuitIntent Intent(GridMap map, ActorState enemy, params ActorState[] targets)
        {
            var view = perception.Update(map, targets.Concat(new[] { enemy }));
            return new EnemyPursuitService(new GridPathfinder()).UpdateIntent(map, enemy, view.Observers[enemy.Entity], NoNotifications);
        }
        private static void Move(ActorState actor, params CellCoord[] route)
        { actor.SetMovement(new MovementPlan(route, actor.Stats.MoveSpeed)); actor.AdvanceMovement(route.Length); }

        [TestCase(Terrain.Wall), TestCase(Terrain.ClosedDoor)]
        public void OpaqueEndpointVisibleButHidesTheCellsBeyondIt(Terrain blocker)
        {
            var map = Map(9, 3, (3, 1, blocker, false));
            Assert.That(perception.IsVisible(map, new CellCoord(1, 1), new CellCoord(3, 1), 6), Is.True);
            Assert.That(perception.IsVisible(map, new CellCoord(1, 1), new CellCoord(4, 1), 6), Is.False);
            // Starting on an opaque cell does not self-occlude.
            Assert.That(perception.IsVisible(map, new CellCoord(3, 1), new CellCoord(4, 1), 6), Is.True);
        }

        [Test]
        public void OpenDoorAndManhattanRadiusUseTheConfiguredVision()
        {
            var map = Map(10, 10, (3, 1, Terrain.ClosedDoor, false));
            map.SetDoorState(new CellCoord(3, 1), DoorOutcome.Opened);
            var enemy = Actor(EntityRef.Enemy(1), 1, 1, 4);
            var character = Actor(Character(1), 7, 1, 6);
            var frame = perception.Update(map, new[] { enemy, character });
            Assert.That(frame.Observers[enemy.Entity].IsVisible(new CellCoord(5, 1)), Is.True);
            Assert.That(frame.Observers[enemy.Entity].IsVisible(new CellCoord(5, 2)), Is.False);
            Assert.That(frame.Observers[enemy.Entity].VisibleActors, Is.Empty);
            Assert.That(frame.Observers[character.Entity].VisibleActors.Single().Entity, Is.EqualTo(enemy.Entity));
            Assert.That(perception.IsVisible(map, new CellCoord(-1, 0), new CellCoord(0, 0), 6), Is.False);
        }

        [TestCase(1, 1), TestCase(-1, 1), TestCase(1, -1), TestCase(-1, -1)]
        public void BresenhamUsesIndependentStrictUpdatesInEveryQuadrant(int sx, int sz)
        {
            var origin = new CellCoord(6, 6);
            // For dx=4,dz=2, strict equality skips the diagonal cell at the first step.
            var target = new CellCoord(6 + 4 * sx, 6 + 2 * sz);
            var map = Map(13, 13, (6 + sx, 6 + sz, Terrain.Wall, false));
            Assert.That(perception.IsVisible(map, origin, target, 6), Is.True);
            map = Map(13, 13, (6 + sx, 6, Terrain.Wall, false));
            Assert.That(perception.IsVisible(map, origin, target, 6), Is.False);
            // Both branches must use the original e2, also for a steep ray.
            var steepTarget = new CellCoord(6 + 2 * sx, 6 + 4 * sz);
            map = Map(13, 13, (6, 6 + sz, Terrain.ClosedDoor, false));
            Assert.That(perception.IsVisible(map, origin, steepTarget, 6), Is.False);
        }

        [Test]
        public void SharedExplorationPersistsWhileCurrentVisibilityAndEnemyPositionsDoNot()
        {
            var map = Map();
            var a = Actor(Character(1), 1, 1, 1); var b = Actor(Character(2), 10, 10, 1);
            var enemy = Actor(EntityRef.Enemy(1), 2, 1, 4);
            var first = perception.Update(map, new[] { enemy, b, a });
            Assert.That(first.IsPartyVisible(new CellCoord(2, 1)), Is.True);
            Assert.That(first.IsPartyVisible(new CellCoord(11, 10)), Is.True);
            Assert.That(map.GetCell(new CellCoord(2, 1)).Explored, Is.True);
            Assert.That(map.GetCell(new CellCoord(6, 6)).Explored, Is.False);
            Assert.That(map.GetCell(new CellCoord(5, 1)).Explored, Is.False, "Enemy vision never reveals the party's map.");
            Move(a, new CellCoord(1, 1), new CellCoord(0, 1), new CellCoord(0, 2));
            var second = perception.Update(map, new[] { a, b, enemy });
            Assert.That(second.IsPartyVisible(new CellCoord(2, 1)), Is.False);
            Assert.That(map.GetCell(new CellCoord(2, 1)).Explored, Is.True);
            Assert.That(second.Observers[a.Entity].VisibleActors.Any(v => v.Entity == enemy.Entity), Is.False);
            Assert.That(first.Observers[a.Entity].VisibleActors.Single().Cell, Is.EqualTo(new CellCoord(2, 1)));
            a.SetHP(0); b.SetHP(0);
            Assert.That(perception.Update(map, new[] { a, b, enemy }).PartyVisibleCells, Is.Empty);
            Assert.That(map.GetCell(new CellCoord(2, 1)).Explored, Is.True);
        }

        [Test]
        public void UpdateUsesExpeditionOwnedMapAndIsIndependentAcrossRuns()
        {
            var source = Map(); var actor = Actor(Character(1), 1, 1);
            var world = new ExpeditionState("Run", 1, source, new[] { actor }, Array.Empty<Inventory>(), Array.Empty<ItemInstance>());
            perception.Update(world);
            Assert.That(world.Map.GetCell(new CellCoord(1, 1)).Explored, Is.True);
            Assert.That(source.GetCell(new CellCoord(1, 1)).Explored, Is.False);
            var other = new ExpeditionState("Other", 1, source, new[] { actor }, Array.Empty<Inventory>(), Array.Empty<ItemInstance>());
            Assert.That(other.Map.GetCell(new CellCoord(1, 1)).Explored, Is.False);
        }

        [Test]
        public void AcquisitionUsesVisibleDistanceThenIdentityAndRetainsAStillVisibleTarget()
        {
            var map = Map(); var enemy = Actor(EntityRef.Enemy(10), 5, 5, 4);
            var a = Actor(Character(1), 7, 5); var b = Actor(Character(2), 5, 7);
            Assert.That(Intent(map, enemy, b, a).Memory.Target, Is.EqualTo(a.Entity));
            Move(b, new CellCoord(5, 7), new CellCoord(5, 6));
            Assert.That(Intent(map, enemy, b, a).Memory.Target, Is.EqualTo(a.Entity), "A visible target is retained even when B becomes closer.");
            a.SetHP(0);
            var frame = perception.Update(map, new[] { enemy, b, a });
            var result = new EnemyPursuitService(new GridPathfinder()).UpdateIntent(map, enemy, frame.Observers[enemy.Entity],
                new[] { new PursuitEndNotification(a.Entity, PursuitEndReason.Incapacitated) });
            Assert.That(result.Memory.Target, Is.EqualTo(b.Entity));
        }

        [Test]
        public void LostTargetSwitchesToAnotherVisibleCandidate()
        {
            var map = Map(); var enemy = Actor(EntityRef.Enemy(1), 1, 1, 2);
            var a = Actor(Character(1), 3, 1); var b = Actor(Character(2), 1, 2);
            Intent(map, enemy, a);
            Move(a, new CellCoord(3, 1), new CellCoord(4, 1));
            Assert.That(Intent(map, enemy, a, b).Memory.Target, Is.EqualTo(b.Entity));
        }

        [Test]
        public void InvisibleMotionCannotUpdateMemoryAndArrivalCancelsMovementAtTheActualPosition()
        {
            var map = Map(); var enemy = Actor(EntityRef.Enemy(1), 1, 1, 2);
            var a = Actor(Character(1), 3, 1);
            var acquired = Intent(map, enemy, a);
            Move(a, new CellCoord(3, 1), new CellCoord(4, 1), new CellCoord(5, 1), new CellCoord(6, 1));
            var lost = Intent(map, enemy, a);
            Assert.That(lost.Memory.LastSeenCell, Is.EqualTo(new CellCoord(3, 1)));
            Assert.That(lost.Route.Last(), Is.EqualTo(new CellCoord(3, 1)));
            // Enter the remembered half-open cell but do not reach its center.
            enemy.SetMovement(new MovementPlan(acquired.Route, enemy.Stats.MoveSpeed));
            enemy.AdvanceMovement(0.8);
            var position = enemy.Position;
            Assert.That(position.ToCell(), Is.EqualTo(new CellCoord(3, 1)));
            Assert.That(Intent(map, enemy, a).IsPursuing, Is.False);
            Assert.That(enemy.Pursuit, Is.Null); Assert.That(enemy.Movement, Is.Null);
            Assert.That(enemy.Position, Is.EqualTo(position));
            Assert.That(enemy.ActionState, Is.EqualTo(ActorActionState.Idle));
        }

        [Test]
        public void ReacquisitionRefreshesLastSeenCell()
        {
            var map = Map(); var enemy = Actor(EntityRef.Enemy(1), 1, 1, 2); var a = Actor(Character(1), 3, 1);
            Intent(map, enemy, a);
            Move(a, new CellCoord(3, 1), new CellCoord(4, 1)); Intent(map, enemy, a);
            Move(a, new CellCoord(4, 1), new CellCoord(3, 1), new CellCoord(2, 1));
            Assert.That(Intent(map, enemy, a).Memory.LastSeenCell, Is.EqualTo(new CellCoord(2, 1)));
        }

        [TestCase(PursuitEndReason.Removed), TestCase(PursuitEndReason.Incapacitated), TestCase(PursuitEndReason.EnteredSafe)]
        public void IdentityOnlyNotificationsCancelEvenWhenNoTargetObjectIsAvailable(PursuitEndReason reason)
        {
            var map = Map(); var enemy = Actor(EntityRef.Enemy(1), 1, 1, 2); var a = Actor(Character(1), 3, 1);
            var route = Intent(map, enemy, a).Route;
            enemy.SetMovement(new MovementPlan(route, enemy.Stats.MoveSpeed)); enemy.AdvanceMovement(0.1);
            var position = enemy.Position;
            // No target ActorState enters this frame or the pursuit API.
            var frame = perception.Update(map, new[] { enemy });
            var result = new EnemyPursuitService(new GridPathfinder()).UpdateIntent(map, enemy, frame.Observers[enemy.Entity],
                new[] { new PursuitEndNotification(a.Entity, reason) });
            Assert.That(result.IsPursuing, Is.False); Assert.That(result.Route, Is.Empty);
            Assert.That(enemy.Pursuit, Is.Null); Assert.That(enemy.Movement, Is.Null);
            Assert.That(enemy.Position, Is.EqualTo(position));
        }

        [Test]
        public void EndNotificationPrecedesAcquisitionEvenWithAnOldVisibleTargetSnapshot()
        {
            var map = Map(); var enemy = Actor(EntityRef.Enemy(1), 1, 1, 4);
            var a = Actor(Character(1), 2, 1); var b = Actor(Character(2), 3, 1);
            Intent(map, enemy, a);
            var frame = perception.Update(map, new[] { enemy, a, b });
            var result = new EnemyPursuitService(new GridPathfinder()).UpdateIntent(map, enemy, frame.Observers[enemy.Entity],
                new[] { new PursuitEndNotification(a.Entity, PursuitEndReason.EnteredSafe) });
            Assert.That(result.Memory.Target, Is.EqualTo(b.Entity));
        }

        [Test]
        public void SafeTargetsAreNotAcquiredAndSafeCannotBeUsedAsARouteShortcut()
        {
            var map = Map(5, 1, (1, 0, Terrain.Floor, true));
            var enemy = Actor(EntityRef.Enemy(1), 0, 0, 4);
            var safe = Actor(Character(1), 1, 0); var other = Actor(Character(2), 3, 0);
            Assert.That(Intent(map, enemy, safe).IsPursuing, Is.False);
            Assert.That(Intent(map, enemy, other).IsPursuing, Is.False, "Safe blocks the only route to an otherwise visible candidate.");
            Assert.That(enemy.Pursuit, Is.Null);
        }

        [TestCase(Terrain.ClosedDoor), TestCase(Terrain.Wall)]
        public void UnreachableLastSeenCellEndsPursuit(Terrain blockage)
        {
            var map = Map(5, 1); var enemy = Actor(EntityRef.Enemy(1), 0, 0, 4); var a = Actor(Character(1), 4, 0);
            Intent(map, enemy, a);
            var blocked = Map(5, 1, (2, 0, blockage, false));
            Assert.That(Intent(blocked, enemy, a).IsPursuing, Is.False);
            Assert.That(enemy.Pursuit, Is.Null);
        }

        [Test]
        public void PursuitStateCopiesIndependentlyAndBattleOrIncapacitationClearsMemoryImmediately()
        {
            var map = Map(); var enemy = Actor(EntityRef.Enemy(1), 1, 1, 4); var a = Actor(Character(1), 3, 1);
            var route = Intent(map, enemy, a).Route;
            enemy.SetMovement(new MovementPlan(route, enemy.Stats.MoveSpeed));
            var copy = enemy.Copy(); var position = enemy.Position;
            enemy.EnterBattle(1);
            Assert.That(enemy.Pursuit, Is.Null); Assert.That(enemy.Movement, Is.Null);
            Assert.That(enemy.Position, Is.EqualTo(position));
            Assert.That(copy.Pursuit, Is.Not.Null); Assert.That(copy.Movement, Is.Not.Null);
            var service = new EnemyPursuitService(new GridPathfinder());
            Assert.That(service.UpdateIntent(map, enemy, null, NoNotifications).IsPursuing, Is.False);
            enemy.LeaveBattle();
            var view = perception.Update(map, new[] { enemy, a }).Observers[enemy.Entity];
            Assert.That(service.UpdateIntent(map, enemy, view, NoNotifications, battleEndedThisTick: true).IsPursuing, Is.False);
            Assert.That(service.UpdateIntent(map, enemy, view, NoNotifications).IsPursuing, Is.True);
            copy.SetHP(0);
            Assert.That(copy.Pursuit, Is.Null); Assert.That(copy.Movement, Is.Null);
            Assert.That(service.UpdateIntent(map, copy, null, NoNotifications).IsPursuing, Is.False);
            service.RemoveEnemy(enemy); Assert.That(enemy.Pursuit, Is.Null);
        }

        [Test]
        public void IndependentEnemiesDoNotShareMemoryAndUnknownObserverInputIsRejected()
        {
            var map = Map(); var first = Actor(EntityRef.Enemy(1), 1, 1, 2); var second = Actor(EntityRef.Enemy(2), 10, 10, 2);
            var a = Actor(Character(1), 2, 1); Intent(map, first, a);
            Assert.That(Intent(map, second, a).IsPursuing, Is.False);
            Assert.That(first.Pursuit.Target, Is.EqualTo(a.Entity));
            var frame = perception.Update(map, new[] { first, second, a });
            Assert.Throws<ArgumentException>(() => new EnemyPursuitService(new GridPathfinder())
                .UpdateIntent(map, first, frame.Observers[second.Entity], NoNotifications));
        }
    }
}
