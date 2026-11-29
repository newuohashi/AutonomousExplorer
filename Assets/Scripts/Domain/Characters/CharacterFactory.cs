using System;
using System.Collections.Generic;
using System.Linq;
using AutonomousExplorer.Domain.Common;
using AutonomousExplorer.Domain.Definitions;
using AutonomousExplorer.Domain.Generation;

namespace AutonomousExplorer.Domain.Characters
{
    public sealed class CharacterFactory
    {
        private readonly GameDefinitionCatalog definitions;
        private readonly IRandomSource random;
        private readonly IInstanceIdGenerator ids;

        public CharacterFactory(GameDefinitionCatalog definitions, IRandomSource generationRandom, IInstanceIdGenerator ids)
        {
            this.definitions = definitions ?? throw new ArgumentNullException(nameof(definitions));
            random = generationRandom ?? throw new ArgumentNullException(nameof(generationRandom));
            this.ids = ids ?? throw new ArgumentNullException(nameof(ids));
        }

        public OwnedCharacter Generate(string ruleId, DateTime nowUtc)
        {
            if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("Generation time must be UTC.", nameof(nowUtc));
            var rule = Resolve(definitions.GenerationRules, ruleId, "generation", "RuleId");
            // Validate both tables before consuming randomness or issuing an identity.
            var jobs = ValidateTable(rule.Jobs, definitions.Jobs, ruleId, "Jobs");
            foreach (var job in jobs) ValidateStats(Resolve(definitions.Jobs, job.DefinitionId, ruleId, "JobId"), ruleId);
            var profiles = ValidateTable(rule.Profiles, definitions.Profiles, ruleId, "Profiles");
            string jobId = Draw(jobs), profileId = Draw(profiles);
            string instanceId = ids.NewCharacterId();
            return Rehydrate(new CharacterRecord(instanceId, jobId, jobId, profileId,
                Resolve(definitions.Jobs, jobId, instanceId, "JobId").Stats.MaxHP,
                nowUtc, nowUtc, instanceId + "/personal", instanceId + "/shared"));
        }

        /// <summary>Restores saved values exactly; it never issues IDs or consumes randomness.</summary>
        public OwnedCharacter Rehydrate(CharacterRecord record)
        {
            if (record == null) throw new ArgumentNullException(nameof(record));
            string id = record.InstanceId;
            if (!Guid.TryParseExact(id, "N", out var guid) || guid == Guid.Empty)
                throw Invalid(id, "InstanceId", id);
            var template = Resolve(definitions.Jobs, record.TemplateId, id, "TemplateId");
            var job = Resolve(definitions.Jobs, record.JobId, id, "JobId");
            if (!string.Equals(template.Id, job.Id, StringComparison.Ordinal))
                throw Invalid(id, "TemplateId/JobId", record.TemplateId + "/" + record.JobId);
            Resolve(definitions.Profiles, record.PersonalityProfileId, id, "PersonalityProfileId");
            ValidateStats(job, id);
            if (record.BaselineHP < 0 || record.BaselineHP > job.Stats.MaxHP)
                throw Invalid(id, "BaselineHP", record.BaselineHP);
            if (record.RecoveryBaselineUtc.Kind != DateTimeKind.Utc)
                throw Invalid(id, "RecoveryBaselineUtc", record.RecoveryBaselineUtc);
            if (record.UnavailableUntilUtc.Kind != DateTimeKind.Utc)
                throw Invalid(id, "UnavailableUntilUtc", record.UnavailableUntilUtc);
            if (string.IsNullOrWhiteSpace(record.PersonalInventoryId))
                throw Invalid(id, "PersonalInventoryId", record.PersonalInventoryId);
            if (string.IsNullOrWhiteSpace(record.SharedInventoryId) || record.SharedInventoryId == record.PersonalInventoryId)
                throw Invalid(id, "SharedInventoryId", record.SharedInventoryId);
            return new OwnedCharacter(record, job.Stats);
        }

        /// <summary>Materialize and validate all records before exposing any roster.</summary>
        public IReadOnlyList<OwnedCharacter> RehydrateRoster(IEnumerable<CharacterRecord> records)
        {
            if (records == null) throw new ArgumentNullException(nameof(records));
            var restored = new List<OwnedCharacter>();
            var seen = new HashSet<EntityRef>();
            foreach (var record in records)
            {
                var character = Rehydrate(record);
                if (!seen.Add(character.Entity)) throw Invalid(character.InstanceId, "InstanceId", character.InstanceId);
                restored.Add(character);
            }
            return restored.AsReadOnly();
        }

        private static T Resolve<T>(IEnumerable<T> definitions, string value, string instanceId, string field) where T : Definition
        {
            var matches = definitions.Where(x => x != null && string.Equals(x.Id, value, StringComparison.Ordinal)).ToArray();
            if (string.IsNullOrEmpty(value) || matches.Length != 1) throw Invalid(instanceId, field, value);
            return matches[0];
        }

        private static WeightedDefinition[] ValidateTable<T>(IEnumerable<WeightedDefinition> table,
            IEnumerable<T> definitions, string ruleId, string field) where T : Definition
        {
            var entries = table.ToArray();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            double total = 0;
            foreach (var entry in entries)
            {
                if (entry == null || !seen.Add(entry.DefinitionId) || !Finite(entry.Weight) || entry.Weight < 0)
                    throw Invalid(ruleId, field, entry?.DefinitionId);
                Resolve(definitions, entry.DefinitionId, ruleId, field);
                total += entry.Weight;
            }
            if (!Finite(total) || total <= 0) throw Invalid(ruleId, field + ".TotalWeight", total);
            return entries.Where(x => x.Weight > 0).OrderBy(x => x.DefinitionId, StringComparer.Ordinal).ToArray();
        }

        private string Draw(WeightedDefinition[] table)
        {
            double value = random.NextDouble();
            if (!Finite(value) || value < 0 || value >= 1) throw Invalid("generation", "NextDouble", value);
            double point = value * table.Sum(x => x.Weight), cumulative = 0;
            foreach (var entry in table)
            {
                cumulative += entry.Weight;
                if (point < cumulative) return entry.DefinitionId;
            }
            // Floating-point multiplication can round a sub-unit draw up to the total.
            return table[table.Length - 1].DefinitionId;
        }

        private static void ValidateStats(JobDefinition job, string instanceId)
        {
            var s = job.Stats;
            if (s == null || s.MaxHP <= 0 || s.Attack < 0 || s.Defense < 0 || s.Vision < 0 ||
                !Finite(s.CombatSpeed) || s.CombatSpeed <= 0 || !Finite(s.MoveSpeed) || s.MoveSpeed <= 0)
                throw Invalid(instanceId, "JobId.Stats", job.Id);
        }

        private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
        private static ArgumentException Invalid(string instanceId, string field, object value) =>
            new ArgumentException($"Character '{instanceId ?? "<null>"}': {field}='{value ?? "<null>"}' is invalid.");
    }
}
