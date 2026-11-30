using System;
using AutonomousExplorer.Domain.AI;
using AutonomousExplorer.Domain.Common;
using AutonomousExplorer.Domain.Navigation;

namespace AutonomousExplorer.Domain.Requests
{
    public enum TransferRequestStatus { Requested, Approaching, Suspended, Completed, Cancelled }

    /// <summary>Immutable request progress. The transfer service commits inventory reservations and moves separately.</summary>
    public sealed class TransferRequest
    {
        public TransferRequest(long requestId, EntityRef requester, EntityRef owner, long itemId,
            ActionCandidate goal, string missingToolTag = null,
            TransferRequestStatus status = TransferRequestStatus.Requested, double elapsed = 0)
        {
            if (requestId < 0 || itemId < 0) throw new ArgumentOutOfRangeException(nameof(requestId));
            if (requester.Kind != EntityKind.Character || owner.Kind != EntityKind.Character || requester == owner)
                throw new ArgumentException("Distinct character requester and owner are required.");
            if (!goal.Key.IsValid) throw new ArgumentException("Original goal is required.", nameof(goal));
            if (!Enum.IsDefined(typeof(TransferRequestStatus), status)) throw new ArgumentOutOfRangeException(nameof(status));
            MovementPlan.RequireNonnegativeFinite(elapsed, nameof(elapsed));
            if (status == TransferRequestStatus.Requested && elapsed != 0)
                throw new ArgumentException("An unapproved request has no approach time.");
            RequestId = requestId; Requester = requester; Owner = owner; ItemId = itemId;
            Goal = goal; MissingToolTag = missingToolTag; Status = status; Elapsed = elapsed;
        }
        public long RequestId { get; }
        public EntityRef Requester { get; }
        public EntityRef Owner { get; }
        public long ItemId { get; }
        public ActionCandidate Goal { get; }
        public string MissingToolTag { get; }
        public TransferRequestStatus Status { get; }
        public double Elapsed { get; }
        public bool IsTerminal => Status == TransferRequestStatus.Completed || Status == TransferRequestStatus.Cancelled;
        public long? ReservedItemId => Status == TransferRequestStatus.Approaching || Status == TransferRequestStatus.Suspended ? ItemId : (long?)null;
        public TransferRequest Approaching()
        {
            if (Status != TransferRequestStatus.Requested && Status != TransferRequestStatus.Suspended)
                throw new InvalidOperationException("Only a new or suspended request can approach.");
            return With(TransferRequestStatus.Approaching, Elapsed);
        }
        public TransferRequest Suspend()
        {
            if (Status != TransferRequestStatus.Approaching) throw new InvalidOperationException("Only an approaching request can suspend.");
            return With(TransferRequestStatus.Suspended, Elapsed);
        }
        /// <summary>Caller supplies only active, non-paused approach time. Timeout policy belongs to the service.</summary>
        public TransferRequest AddApproachTime(double seconds)
        {
            MovementPlan.RequireNonnegativeFinite(seconds, nameof(seconds));
            return Status == TransferRequestStatus.Approaching ? With(Status, Elapsed + seconds) : this;
        }
        public TransferRequest Complete()
        {
            if (Status != TransferRequestStatus.Approaching) throw new InvalidOperationException("Only an approaching request can complete.");
            return With(TransferRequestStatus.Completed, Elapsed);
        }
        public TransferRequest Cancel() => IsTerminal ? this : With(TransferRequestStatus.Cancelled, Elapsed);
        private TransferRequest With(TransferRequestStatus status, double elapsed) =>
            new TransferRequest(RequestId, Requester, Owner, ItemId, Goal, MissingToolTag, status, elapsed);
    }
}
