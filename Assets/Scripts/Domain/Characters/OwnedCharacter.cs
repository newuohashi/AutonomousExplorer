using System;
using AutonomousExplorer.Domain.Common;
using AutonomousExplorer.Domain.Definitions;

namespace AutonomousExplorer.Domain.Characters
{
    /// <summary>Persistence boundary values. No definition lookup or generation happens here.</summary>
    public sealed class CharacterRecord
    {
        public CharacterRecord(string instanceId, string templateId, string jobId, string personalityProfileId,
            int baselineHP, DateTime recoveryBaselineUtc, DateTime unavailableUntilUtc,
            string personalInventoryId, string sharedInventoryId)
        {
            InstanceId = instanceId; TemplateId = templateId; JobId = jobId;
            PersonalityProfileId = personalityProfileId; BaselineHP = baselineHP;
            RecoveryBaselineUtc = recoveryBaselineUtc; UnavailableUntilUtc = unavailableUntilUtc;
            PersonalInventoryId = personalInventoryId; SharedInventoryId = sharedInventoryId;
        }

        public string InstanceId { get; }
        public string TemplateId { get; }
        public string JobId { get; }
        public string PersonalityProfileId { get; }
        public int BaselineHP { get; }
        public DateTime RecoveryBaselineUtc { get; }
        public DateTime UnavailableUntilUtc { get; }
        public string PersonalInventoryId { get; }
        public string SharedInventoryId { get; }
    }

    /// <summary>Fixed identity and assignments, with separately committed recovery baseline state.</summary>
    public sealed class OwnedCharacter
    {
        internal OwnedCharacter(CharacterRecord record, CombatStats stats)
        {
            InstanceId = record.InstanceId; TemplateId = record.TemplateId; JobId = record.JobId;
            PersonalityProfileId = record.PersonalityProfileId; Stats = stats;
            PersonalInventoryId = record.PersonalInventoryId; SharedInventoryId = record.SharedInventoryId;
            SetRecoveryBaseline(record.BaselineHP, record.RecoveryBaselineUtc, record.UnavailableUntilUtc);
        }

        public string InstanceId { get; }
        public EntityRef Entity => EntityRef.Character(InstanceId);
        public string TemplateId { get; }
        public string JobId { get; }
        public string PersonalityProfileId { get; }
        public CombatStats Stats { get; }
        public int BaselineHP { get; private set; }
        public DateTime RecoveryBaselineUtc { get; private set; }
        public DateTime UnavailableUntilUtc { get; private set; }
        public string PersonalInventoryId { get; }
        public string SharedInventoryId { get; }

        // Time evaluation belongs to RecoveryService; this method commits an already evaluated state.
        public void SetRecoveryBaseline(int hp, DateTime baselineUtc, DateTime unavailableUntilUtc)
        {
            if (hp < 0 || hp > Stats.MaxHP) throw new ArgumentOutOfRangeException(nameof(hp));
            if (baselineUtc.Kind != DateTimeKind.Utc || unavailableUntilUtc.Kind != DateTimeKind.Utc)
                throw new ArgumentException("Recovery timestamps must be UTC.");
            BaselineHP = hp; RecoveryBaselineUtc = baselineUtc; UnavailableUntilUtc = unavailableUntilUtc;
        }

        public CharacterRecord ToRecord() => new CharacterRecord(InstanceId, TemplateId, JobId,
            PersonalityProfileId, BaselineHP, RecoveryBaselineUtc, UnavailableUntilUtc,
            PersonalInventoryId, SharedInventoryId);

        internal OwnedCharacter Copy() => new OwnedCharacter(ToRecord(), Stats);
    }
}
