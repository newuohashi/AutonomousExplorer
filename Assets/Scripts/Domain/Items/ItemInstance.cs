using System;

namespace AutonomousExplorer.Domain.Items
{
    public enum ExpeditionOrigin { Brought, Found }

    /// <summary>Exists only in an expedition, including a saved expedition being resumed.</summary>
    public sealed class ExpeditionItemState
    {
        public ExpeditionItemState(ExpeditionOrigin origin)
        {
            if (!Enum.IsDefined(typeof(ExpeditionOrigin), origin))
                throw new ArgumentOutOfRangeException(nameof(origin));
            Origin = origin;
        }

        public ExpeditionOrigin Origin { get; }
    }

    /// <summary>One non-stacking item. Ownership is recorded only by inventory membership.</summary>
    public sealed class ItemInstance
    {
        public ItemInstance(long instanceId, string definitionId)
            : this(instanceId, definitionId, null) { }

        private ItemInstance(long instanceId, string definitionId, ExpeditionItemState expeditionState)
        {
            if (instanceId < 0) throw new ArgumentOutOfRangeException(nameof(instanceId));
            if (string.IsNullOrWhiteSpace(definitionId))
                throw new ArgumentException("An item definition ID is required.", nameof(definitionId));
            InstanceId = instanceId;
            DefinitionId = definitionId;
            ExpeditionState = expeditionState;
        }

        public long InstanceId { get; }
        public string DefinitionId { get; }
        public ExpeditionItemState ExpeditionState { get; }
        public ExpeditionOrigin? Origin => ExpeditionState?.Origin;

        /// <summary>Create expedition state at departure, generation, or expedition restoration.</summary>
        public ItemInstance ForExpedition(ExpeditionOrigin origin) =>
            new ItemInstance(InstanceId, DefinitionId, new ExpeditionItemState(origin));

        /// <summary>Discard expedition-only state when carry-home settlement is committed.</summary>
        public ItemInstance AsOwnedItem() => new ItemInstance(InstanceId, DefinitionId);
    }
}
