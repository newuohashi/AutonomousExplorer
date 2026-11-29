using System;
using AutonomousExplorer.Domain.AI;
using AutonomousExplorer.Domain.Navigation;

namespace AutonomousExplorer.Domain.Actions
{
    public enum ExecutionStatus { Running, Suspended, Completed, Cancelled }

    /// <summary>Immutable progress. The executor owns effects and the reservation registry.</summary>
    public sealed class ActionExecutionState
    {
        public ActionExecutionState(ActionCandidate candidate, string executorId, double remainingTime,
            string reservationId = null) : this(candidate, executorId, remainingTime, reservationId, ExecutionStatus.Running, null) { }

        private ActionExecutionState(ActionCandidate candidate, string executorId, double time,
            string reservationId, ExecutionStatus status, string reason)
        {
            if (!candidate.Key.IsValid) throw new ArgumentException("A valid candidate is required.");
            if (string.IsNullOrWhiteSpace(executorId)) throw new ArgumentException("Executor ID is required.");
            MovementPlan.RequireNonnegativeFinite(time, nameof(time));
            Candidate = candidate; ExecutorId = executorId; RemainingTime = time;
            ReservationId = reservationId; Status = status; InterruptionReason = reason;
        }
        public ActionCandidate Candidate { get; }
        public CandidateKey CandidateKey => Candidate.Key;
        public string ExecutorId { get; }
        public ExecutionStatus Status { get; }
        public double RemainingTime { get; }
        public string ReservationId { get; }
        public string InterruptionReason { get; }
        public bool IsTerminal => Status == ExecutionStatus.Completed || Status == ExecutionStatus.Cancelled;
        public ActionExecutionState Advance(double seconds)
        {
            MovementPlan.RequireNonnegativeFinite(seconds, nameof(seconds));
            return Status != ExecutionStatus.Running ? this :
                new ActionExecutionState(Candidate, ExecutorId, Math.Max(0, RemainingTime - seconds), ReservationId, Status, null);
        }
        public ActionExecutionState Suspend() => IsTerminal ? this :
            new ActionExecutionState(Candidate, ExecutorId, RemainingTime, ReservationId, ExecutionStatus.Suspended, null);
        public ActionExecutionState Resume() => IsTerminal ? this :
            new ActionExecutionState(Candidate, ExecutorId, RemainingTime, ReservationId, ExecutionStatus.Running, null);
        /// <summary>Caller releases the returned registry key; cancelling never applies a pending effect.</summary>
        public ActionExecutionState Cancel(string reason, out string releasedReservationId)
        {
            releasedReservationId = IsTerminal ? null : ReservationId;
            return IsTerminal ? this : new ActionExecutionState(Candidate, ExecutorId, 0, null, ExecutionStatus.Cancelled, reason);
        }
        public ActionExecutionState Complete(out string releasedReservationId)
        {
            if (Status != ExecutionStatus.Running || RemainingTime != 0)
                throw new InvalidOperationException("Only a ready, running execution can complete after validation.");
            releasedReservationId = ReservationId;
            return new ActionExecutionState(Candidate, ExecutorId, 0, null, ExecutionStatus.Completed, null);
        }
    }
}
