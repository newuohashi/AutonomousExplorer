using System;
using System.Collections.Generic;
using AutonomousExplorer.Domain.Actions;
using AutonomousExplorer.Domain.Common;
using AutonomousExplorer.Domain.Definitions;
using AutonomousExplorer.Domain.Enemies;
using AutonomousExplorer.Domain.Navigation;

namespace AutonomousExplorer.Domain.Actors
{
    public enum ActorActionState { Idle, Moving, Executing, InBattle, Incapacitated }

    /// <summary>Expedition-only state. No Cell, GridMap, Transform or permanent character references.</summary>
    public sealed class ActorState
    {
        private MovementPlan movement;
        public ActorState(EntityRef entity, string definitionId, string jobId, string profileId,
            CombatStats stats, int hp, WorldPosition position, WorldPosition forward)
        {
            if (entity.Kind != EntityKind.Character && entity.Kind != EntityKind.Enemy)
                throw new ArgumentException("Only characters and enemies are actors.", nameof(entity));
            if (string.IsNullOrWhiteSpace(definitionId)) throw new ArgumentException("Definition ID is required.");
            if (entity.Kind == EntityKind.Character && (string.IsNullOrWhiteSpace(jobId) || string.IsNullOrWhiteSpace(profileId)))
                throw new ArgumentException("Characters need fixed job and profile IDs.");
            Stats = stats ?? throw new ArgumentNullException(nameof(stats));
            if (stats.MaxHP <= 0) throw new ArgumentException("Max HP must be positive.");
            if (hp < 0 || hp > stats.MaxHP) throw new ArgumentOutOfRangeException(nameof(hp));
            position.ToCell();
            Entity = entity; DefinitionId = definitionId; JobId = jobId; ProfileId = profileId;
            HP = hp; Position = position; SetForward(forward);
            ActionState = hp == 0 ? ActorActionState.Incapacitated : ActorActionState.Idle;
        }
        public EntityRef Entity { get; }
        public string DefinitionId { get; }
        public string JobId { get; }
        public string ProfileId { get; }
        public CombatStats Stats { get; }
        public int HP { get; private set; }
        public bool IsAlive => HP > 0;
        public WorldPosition Position { get; private set; }
        public WorldPosition Forward { get; private set; }
        public ActorActionState ActionState { get; private set; }
        public long? BattleId { get; private set; }
        public double BattleElapsed { get; private set; }
        public double ReevaluationElapsed { get; private set; }
        public MovementPlan Movement => movement?.Copy();
        public ActionExecutionState Execution { get; private set; }
        public EnemyPursuitState Pursuit { get; private set; }

        public void SetPursuit(EnemyPursuitState pursuit)
        {
            RequireAvailable();
            if (Entity.Kind != EntityKind.Enemy) throw new InvalidOperationException("Only enemies have pursuit memory.");
            Pursuit = pursuit ?? throw new ArgumentNullException(nameof(pursuit));
        }

        /// <summary>Cancel a pursuit route at its current logical position, without affecting battle state.</summary>
        public void ClearPursuit()
        {
            if (Pursuit == null) return;
            Pursuit = null;
            if (ActionState == ActorActionState.Moving)
            { movement = null; ActionState = IsAlive ? ActorActionState.Idle : ActorActionState.Incapacitated; }
        }

        /// <summary>Independent expedition working state, including in-flight movement progress.</summary>
        public ActorState Copy()
        {
            var copy = (ActorState)MemberwiseClone();
            copy.movement = movement?.Copy();
            // Stats and Execution are immutable values shared safely between working copies.
            return copy;
        }

        public void SetForward(WorldPosition forward)
        {
            double length = WorldPosition.Distance(default, forward);
            if (length == 0 || double.IsInfinity(length)) throw new ArgumentException("Forward must be a finite nonzero vector.");
            Forward = new WorldPosition(forward.X / length, forward.Z / length);
        }
        public void SetMovement(MovementPlan plan)
        {
            RequireAvailable();
            if (Execution != null) throw new InvalidOperationException("Cancel the current execution before moving.");
            if (plan == null || plan.Position != Position) throw new ArgumentException("Movement must start at the actor's position.");
            movement = plan.Copy();
            ActionState = movement.IsComplete ? ActorActionState.Idle : ActorActionState.Moving;
        }
        public IReadOnlyList<MovementSegment> AdvanceMovement(double seconds)
        {
            MovementPlan.RequireNonnegativeFinite(seconds, nameof(seconds));
            if (ActionState != ActorActionState.Moving) return Array.Empty<MovementSegment>();
            var trace = movement.Advance(seconds);
            Position = movement.Position;
            if (trace.Count > 0)
            {
                var last = trace[trace.Count - 1];
                if (last.To != last.From) SetForward(new WorldPosition(last.To.X - last.From.X, last.To.Z - last.From.Z));
            }
            if (movement.IsComplete) { movement = null; ActionState = ActorActionState.Idle; }
            return trace;
        }
        public void StartExecution(ActionExecutionState execution)
        {
            RequireAvailable();
            if (Execution != null) throw new InvalidOperationException("Cancel the current execution first.");
            if (execution == null || execution.IsTerminal) throw new ArgumentException("A live execution is required.");
            movement = null; Execution = execution; ActionState = ActorActionState.Executing;
        }
        public void UpdateExecution(ActionExecutionState execution)
        {
            if (Execution == null || execution == null || execution.CandidateKey != Execution.CandidateKey ||
                execution.ExecutorId != Execution.ExecutorId)
                throw new InvalidOperationException("Execution identity cannot change during an update.");
            Execution = execution.IsTerminal ? null : execution;
            ActionState = Execution == null ? ActorActionState.Idle : ActorActionState.Executing;
        }
        public string CancelCurrentAction(string reason)
        {
            string reservation = null;
            if (Execution != null) Execution.Cancel(reason, out reservation);
            movement = null; Execution = null;
            ActionState = !IsAlive ? ActorActionState.Incapacitated : BattleId.HasValue ? ActorActionState.InBattle : ActorActionState.Idle;
            return reservation;
        }
        /// <summary>Returns the reservation to release; loss ledgers and inventories belong to the incapacitation service.</summary>
        public string SetHP(int hp)
        {
            if (hp < 0 || hp > Stats.MaxHP) throw new ArgumentOutOfRangeException(nameof(hp));
            if (!IsAlive && hp > 0) throw new InvalidOperationException("Incapacitated actors cannot rejoin this expedition.");
            HP = hp;
            if (hp > 0) return null;
            ClearPursuit();
            BattleId = null; BattleElapsed = 0;
            return CancelCurrentAction("Incapacitated");
        }
        public string EnterBattle(long battleId)
        {
            if (!IsAlive || battleId < 0) throw new InvalidOperationException("A living actor and valid battle are required.");
            if (BattleId == battleId) return null;
            if (BattleId.HasValue) throw new InvalidOperationException("Actor already belongs to another battle.");
            ClearPursuit();
            var released = CancelCurrentAction("BattleStarted");
            BattleId = battleId; BattleElapsed = 0; ActionState = ActorActionState.InBattle;
            return released;
        }
        public void LeaveBattle()
        {
            if (!BattleId.HasValue) return;
            BattleId = null; BattleElapsed = 0;
            ActionState = IsAlive ? ActorActionState.Idle : ActorActionState.Incapacitated;
        }
        public void SetBattleElapsed(double elapsed)
        {
            MovementPlan.RequireNonnegativeFinite(elapsed, nameof(elapsed));
            if (!BattleId.HasValue) throw new InvalidOperationException("Not in battle.");
            BattleElapsed = elapsed;
        }
        public void SetReevaluationElapsed(double elapsed)
        { MovementPlan.RequireNonnegativeFinite(elapsed, nameof(elapsed)); ReevaluationElapsed = elapsed; }
        private void RequireAvailable()
        {
            if (!IsAlive || BattleId.HasValue) throw new InvalidOperationException("Actor is unavailable for exploration actions.");
        }
    }
}
