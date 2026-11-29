using System;
using System.Collections.Generic;
using System.Linq;
using AutonomousExplorer.Domain.Common;

namespace AutonomousExplorer.Domain.AI
{
    /// <summary>Structural, ordinal identity; argument IDs are compared as separate values.</summary>
    public readonly struct CandidateKey : IEquatable<CandidateKey>, IComparable<CandidateKey>
    {
        private readonly IReadOnlyList<string> argumentIds;
        internal CandidateKey(string actionId, EntityRef? target, IReadOnlyList<string> arguments)
        { ActionId = actionId; Target = target; argumentIds = Array.AsReadOnly(arguments.ToArray()); }
        public string ActionId { get; }
        public EntityRef? Target { get; }
        public bool IsValid => !string.IsNullOrWhiteSpace(ActionId);
        public int CompareTo(CandidateKey other)
        {
            int order = string.CompareOrdinal(ActionId, other.ActionId);
            if (order != 0) return order;
            order = Nullable.Compare(Target, other.Target);
            if (order != 0) return order;
            var left = argumentIds ?? Array.Empty<string>();
            var right = other.argumentIds ?? Array.Empty<string>();
            for (int i = 0; i < Math.Min(left.Count, right.Count); i++)
            {
                order = string.CompareOrdinal(left[i], right[i]);
                if (order != 0) return order;
            }
            return left.Count.CompareTo(right.Count);
        }
        public bool Equals(CandidateKey other) => CompareTo(other) == 0;
        public override bool Equals(object obj) => obj is CandidateKey other && Equals(other);
        public override int GetHashCode()
        {
            unchecked
            {
                int hash = (ActionId == null ? 0 : StringComparer.Ordinal.GetHashCode(ActionId)) * 397 ^ Target.GetHashCode();
                foreach (var id in argumentIds ?? Array.Empty<string>()) hash = hash * 397 ^ StringComparer.Ordinal.GetHashCode(id);
                return hash;
            }
        }
        public override string ToString() => $"{ActionId}|{Target}|" + string.Concat((argumentIds ?? Array.Empty<string>())
            .Select(x => x.Length.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + x));
        public static bool operator ==(CandidateKey a, CandidateKey b) => a.Equals(b);
        public static bool operator !=(CandidateKey a, CandidateKey b) => !a.Equals(b);
    }

    public readonly struct ActionCandidate
    {
        private readonly IReadOnlyList<string> arguments;
        public ActionCandidate(string actionId, EntityRef? target = null, IEnumerable<string> argumentIds = null,
            CandidateKey? parentGoalKey = null, string missingToolTag = null, long? requestedItemId = null)
        {
            if (string.IsNullOrWhiteSpace(actionId)) throw new ArgumentException("Action ID is required.", nameof(actionId));
            if (target.HasValue && !target.Value.IsValid) throw new ArgumentException("Invalid target.", nameof(target));
            var ids = (argumentIds ?? Enumerable.Empty<string>()).ToArray();
            if (ids.Any(string.IsNullOrWhiteSpace)) throw new ArgumentException("Argument IDs must be nonempty.", nameof(argumentIds));
            Array.Sort(ids, StringComparer.Ordinal);
            arguments = Array.AsReadOnly(ids);
            ActionId = actionId; Target = target; Key = new CandidateKey(actionId, target, arguments);
            if (parentGoalKey.HasValue && !parentGoalKey.Value.IsValid) throw new ArgumentException("Invalid parent goal.");
            if (requestedItemId < 0) throw new ArgumentOutOfRangeException(nameof(requestedItemId));
            ParentGoalKey = parentGoalKey; MissingToolTag = missingToolTag; RequestedItemId = requestedItemId;
        }
        public string ActionId { get; }
        public EntityRef? Target { get; }
        public IReadOnlyList<string> Arguments => arguments ?? Array.Empty<string>();
        public CandidateKey Key { get; }
        public CandidateKey? ParentGoalKey { get; }
        public string MissingToolTag { get; }
        public long? RequestedItemId { get; }
    }
}
