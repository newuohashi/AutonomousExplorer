using System;
using System.Collections.Generic;
using AutonomousExplorer.Domain.Common;

namespace AutonomousExplorer.Domain.Events
{
    [Flags]
    public enum ReturnReasons { None = 0, LowHP = 1, CriticalHP = 2, NoSpace = 4, NoTargets = 8 }
    public enum ImportantEventType { ReturnProposal }
    public enum ImportantEventChoice { ReturnAll, Continue }

    /// <summary>Immutable event identity and payload. Queue validity and answers belong to the event service.</summary>
    public sealed class ImportantEvent : IComparable<ImportantEvent>
    {
        private static readonly IReadOnlyList<ImportantEventChoice> returnChoices =
            Array.AsReadOnly(new[] { ImportantEventChoice.ReturnAll, ImportantEventChoice.Continue });

        public ImportantEvent(long id, long createdTick, EntityRef actor, ReturnReasons reasons)
        {
            if (id < 0 || createdTick < 0) throw new ArgumentOutOfRangeException(nameof(id));
            if (actor.Kind != EntityKind.Character) throw new ArgumentException("A character is required.", nameof(actor));
            ValidateReasons(reasons);
            if (reasons == ReturnReasons.None) throw new ArgumentException("A proposal needs at least one reason.");
            Id = id; CreatedTick = createdTick; Actor = actor; Reasons = reasons;
        }
        public long Id { get; }
        public long CreatedTick { get; }
        public EntityRef Actor { get; }
        public ImportantEventType Type => ImportantEventType.ReturnProposal;
        public ReturnReasons Reasons { get; }
        public IReadOnlyList<ImportantEventChoice> Choices => returnChoices;
        public ImportantEvent WithReasons(ReturnReasons reasons) => new ImportantEvent(Id, CreatedTick, Actor, reasons);
        public int CompareTo(ImportantEvent other)
        {
            if (other == null) return 1;
            int order = CreatedTick.CompareTo(other.CreatedTick);
            if (order == 0) order = Actor.CompareTo(other.Actor);
            return order == 0 ? Id.CompareTo(other.Id) : order;
        }
        internal static void ValidateReasons(ReturnReasons reasons)
        {
            const ReturnReasons all = ReturnReasons.LowHP | ReturnReasons.CriticalHP | ReturnReasons.NoSpace | ReturnReasons.NoTargets;
            if ((reasons & ~all) != 0) throw new ArgumentOutOfRangeException(nameof(reasons));
        }
    }
}
