using System;
using System.Collections.Generic;
using System.Linq;
using AutonomousExplorer.Domain.AI;
using AutonomousExplorer.Domain.Common;
using AutonomousExplorer.Domain.Navigation;

namespace AutonomousExplorer.Domain.Combat
{
    /// <summary>Prepared command and battle-only buff. Per-actor action elapsed lives in ActorState.BattleElapsed.</summary>
    public sealed class BattleParticipant
    {
        public BattleParticipant(EntityRef actor, double joinedAt, ActionCandidate? command = null, bool attackBuffActive = false)
        {
            if (actor.Kind != EntityKind.Character && actor.Kind != EntityKind.Enemy) throw new ArgumentException("An actor is required.");
            MovementPlan.RequireNonnegativeFinite(joinedAt, nameof(joinedAt));
            if (command.HasValue && !command.Value.Key.IsValid) throw new ArgumentException("Invalid command.");
            Actor = actor; JoinedAt = joinedAt; Command = command; AttackBuffActive = attackBuffActive;
        }
        public EntityRef Actor { get; }
        public double JoinedAt { get; }
        public ActionCandidate? Command { get; }
        public bool AttackBuffActive { get; }
    }

    /// <summary>One cell's immutable battle data. Scheduling, HP changes and actor transitions belong to combat services.</summary>
    public sealed class BattleState
    {
        public BattleState(long battleId, CellCoord cell, IEnumerable<BattleParticipant> participants, double elapsed = 0)
        {
            if (battleId < 0) throw new ArgumentOutOfRangeException(nameof(battleId));
            MovementPlan.RequireNonnegativeFinite(elapsed, nameof(elapsed));
            var entries = (participants ?? throw new ArgumentNullException(nameof(participants))).ToArray();
            if (entries.Any(x => x == null || x.JoinedAt > elapsed) || entries.Select(x => x.Actor).Distinct().Count() != entries.Length)
                throw new ArgumentException("Participants must be unique and cannot join in the future.");
            BattleId = battleId; Cell = cell; Elapsed = elapsed;
            Participants = Array.AsReadOnly(entries.OrderBy(x => x.Actor).ToArray());
        }
        public long BattleId { get; }
        public CellCoord Cell { get; }
        public double Elapsed { get; }
        public IReadOnlyList<BattleParticipant> Participants { get; }
        public BattleState WithElapsed(double elapsed)
        {
            if (elapsed < Elapsed) throw new ArgumentOutOfRangeException(nameof(elapsed));
            return new BattleState(BattleId, Cell, Participants, elapsed);
        }
        public BattleState Join(EntityRef actor) => new BattleState(BattleId, Cell,
            Participants.Concat(new[] { new BattleParticipant(actor, Elapsed) }), Elapsed);
        public BattleState SetCommand(EntityRef actor, ActionCandidate? command, bool attackBuffActive)
        {
            if (!Participants.Any(x => x.Actor == actor)) throw new ArgumentException("Actor is not in this battle.");
            return new BattleState(BattleId, Cell, Participants.Select(x => x.Actor == actor
                ? new BattleParticipant(actor, x.JoinedAt, command, attackBuffActive) : x), Elapsed);
        }
    }
}
