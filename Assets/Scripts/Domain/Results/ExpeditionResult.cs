using System;
using System.Collections.Generic;
using System.Linq;
using AutonomousExplorer.Domain.Common;
using AutonomousExplorer.Domain.Items;
using AutonomousExplorer.Domain.Navigation;

namespace AutonomousExplorer.Domain.Results
{
    public enum ExpeditionEndReason { Exit, AllIncapacitated, Abandon }
    public enum CharacterOutcome { Survived, Incapacitated, Abandoned }

    public sealed class CharacterResult
    {
        public CharacterResult(EntityRef character, CharacterOutcome outcome, int hp, int maxHP, double unavailableSeconds)
        {
            if (character.Kind != EntityKind.Character) throw new ArgumentException("A character is required.");
            if (!Enum.IsDefined(typeof(CharacterOutcome), outcome)) throw new ArgumentOutOfRangeException(nameof(outcome));
            if (maxHP <= 0 || hp < 0 || hp > maxHP) throw new ArgumentOutOfRangeException(nameof(hp));
            if ((outcome == CharacterOutcome.Incapacitated) != (hp == 0)) throw new ArgumentException("Outcome and HP disagree.");
            MovementPlan.RequireNonnegativeFinite(unavailableSeconds, nameof(unavailableSeconds));
            Character = character; Outcome = outcome; HP = hp; MaxHP = maxHP; UnavailableSeconds = unavailableSeconds;
        }
        public EntityRef Character { get; }
        public CharacterOutcome Outcome { get; }
        public int HP { get; }
        public int MaxHP { get; }
        public double UnavailableSeconds { get; }
    }

    /// <summary>Immutable item ledger entry; Owner records the character at loss or return, not current ownership.</summary>
    public sealed class ResultItem
    {
        public ResultItem(ItemInstance item, EntityRef? owner = null)
        {
            Item = item ?? throw new ArgumentNullException(nameof(item));
            if (!item.Origin.HasValue) throw new ArgumentException("An expedition item with origin is required.");
            if (owner.HasValue && owner.Value.Kind != EntityKind.Character) throw new ArgumentException("Invalid character owner.");
            Owner = owner;
        }
        public ItemInstance Item { get; }
        public EntityRef? Owner { get; }
    }

    /// <summary>Provisional, immutable result. Constructing or displaying it never settles PlayerState.</summary>
    public sealed class ExpeditionResult
    {
        public ExpeditionResult(string expeditionId, ExpeditionEndReason reason, IEnumerable<CharacterResult> characters,
            IEnumerable<ResultItem> survivedItems, IEnumerable<ResultItem> guaranteedItems, IEnumerable<ResultItem> lostItems)
        {
            if (string.IsNullOrWhiteSpace(expeditionId)) throw new ArgumentException("Expedition ID is required.");
            if (!Enum.IsDefined(typeof(ExpeditionEndReason), reason)) throw new ArgumentOutOfRangeException(nameof(reason));
            var rows = (characters ?? throw new ArgumentNullException(nameof(characters))).ToArray();
            if (rows.Any(x => x == null) || rows.Select(x => x.Character).Distinct().Count() != rows.Length)
                throw new ArgumentException("Character results must be non-null and unique.");
            ExpeditionId = expeditionId; Reason = reason;
            Characters = Array.AsReadOnly(rows.OrderBy(x => x.Character).ToArray());
            SurvivedItems = Copy(survivedItems); GuaranteedItems = Copy(guaranteedItems); LostItems = Copy(lostItems);
            var all = SurvivedItems.Concat(GuaranteedItems).Concat(LostItems).ToArray();
            if (all.Select(x => x.Item.InstanceId).Distinct().Count() != all.Length)
                throw new ArgumentException("Item IDs must be unique across all result categories.");
            var characterIds = new HashSet<EntityRef>(rows.Select(x => x.Character));
            if (all.Any(x => x.Owner.HasValue && !characterIds.Contains(x.Owner.Value)) ||
                SurvivedItems.Concat(LostItems).Any(x => !x.Owner.HasValue))
                throw new ArgumentException("Returned and lost items must reference a result character.");
        }
        public string ExpeditionId { get; }
        public ExpeditionEndReason Reason { get; }
        public IReadOnlyList<CharacterResult> Characters { get; }
        public IReadOnlyList<ResultItem> SurvivedItems { get; }
        public IReadOnlyList<ResultItem> GuaranteedItems { get; }
        public IReadOnlyList<ResultItem> LostItems { get; }
        private static IReadOnlyList<ResultItem> Copy(IEnumerable<ResultItem> source)
        {
            var entries = (source ?? throw new ArgumentNullException(nameof(source))).ToArray();
            if (entries.Any(x => x == null)) throw new ArgumentException("Null result item.");
            return Array.AsReadOnly(entries.OrderBy(x => x.Item.InstanceId).ToArray());
        }
    }
}
