using System;
using AutonomousExplorer.Domain.AI;
using AutonomousExplorer.Domain.Common;
using AutonomousExplorer.Domain.Navigation;

namespace AutonomousExplorer.Domain.Logging
{
    /// <summary>Persistent log value. Kind is a nonempty extensible identifier; AI detail is optional and immutable.</summary>
    public readonly struct ExplorationLogEntry
    {
        public ExplorationLogEntry(string expeditionId, long sequence, double time, string kind, string message,
            EntityRef? actor = null, EntityRef? target = null, ActionDecision? decision = null)
        {
            if (string.IsNullOrWhiteSpace(expeditionId) || string.IsNullOrWhiteSpace(kind)) throw new ArgumentException("Expedition and kind are required.");
            if (sequence < 0) throw new ArgumentOutOfRangeException(nameof(sequence));
            MovementPlan.RequireNonnegativeFinite(time, nameof(time));
            if ((actor.HasValue && !actor.Value.IsValid) || (target.HasValue && !target.Value.IsValid))
                throw new ArgumentException("Invalid entity reference.");
            ExpeditionId = expeditionId; Sequence = sequence; Time = time; Kind = kind;
            Message = message ?? throw new ArgumentNullException(nameof(message)); Actor = actor; Target = target; Decision = decision;
        }
        public string ExpeditionId { get; }
        public long Sequence { get; }
        public double Time { get; }
        public string Kind { get; }
        public EntityRef? Actor { get; }
        public EntityRef? Target { get; }
        public string Message { get; }
        public ActionDecision? Decision { get; }
    }
}
