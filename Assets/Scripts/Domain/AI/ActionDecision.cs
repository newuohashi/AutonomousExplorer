using System;
using System.Collections.Generic;
using System.Linq;

namespace AutonomousExplorer.Domain.AI
{
    public readonly struct MetricBreakdown
    {
        public MetricBreakdown(string metricId, string curveId, double metric, double curvedValue, double weight)
        {
            if (string.IsNullOrWhiteSpace(metricId) || string.IsNullOrWhiteSpace(curveId)) throw new ArgumentException("Metric and curve IDs are required.");
            RequireFinite(metric); RequireFinite(curvedValue); RequireFinite(weight);
            if (weight < 0) throw new ArgumentOutOfRangeException(nameof(weight));
            MetricId = metricId; CurveId = curveId; Metric = metric; CurvedValue = curvedValue; Weight = weight;
        }
        public string MetricId { get; }
        public string CurveId { get; }
        public double Metric { get; }
        public double CurvedValue { get; }
        public double Weight { get; }
        internal static void RequireFinite(double value)
        { if (double.IsNaN(value) || double.IsInfinity(value)) throw new ArgumentOutOfRangeException(nameof(value)); }
    }

    public sealed class CandidateEvaluation
    {
        public CandidateEvaluation(ActionCandidate candidate, bool authorized, string permissionReason,
            bool executable, string validationReason, string profileId, double score,
            IEnumerable<MetricBreakdown> metrics, double multiplier = 1)
        {
            if (!candidate.Key.IsValid) throw new ArgumentException("Candidate is required.");
            MetricBreakdown.RequireFinite(score); MetricBreakdown.RequireFinite(multiplier);
            if (score < 0 || multiplier < 0) throw new ArgumentOutOfRangeException(nameof(score));
            Candidate = candidate; Authorized = authorized; PermissionReason = permissionReason;
            Executable = executable; ValidationReason = validationReason; ProfileId = profileId; Score = score;
            Metrics = Array.AsReadOnly((metrics ?? Enumerable.Empty<MetricBreakdown>()).ToArray()); Multiplier = multiplier;
        }
        public ActionCandidate Candidate { get; }
        public bool Authorized { get; }
        public string PermissionReason { get; }
        public bool Executable { get; }
        public string ValidationReason { get; }
        public string ProfileId { get; }
        public double Score { get; }
        public double Multiplier { get; }
        public IReadOnlyList<MetricBreakdown> Metrics { get; }
    }

    /// <summary>Selection is supplied by the selector. A zero score is distinct from no selected candidate.</summary>
    public readonly struct ActionDecision
    {
        private readonly IReadOnlyList<CandidateEvaluation> breakdown;
        private readonly IReadOnlyList<string> reasons;
        public ActionDecision(ActionCandidate? selectedCandidate, double? score, IEnumerable<string> reasons,
            IEnumerable<CandidateEvaluation> breakdown)
        {
            if (selectedCandidate.HasValue != score.HasValue) throw new ArgumentException("Selection and score must both be present or absent.");
            if (selectedCandidate.HasValue && !selectedCandidate.Value.Key.IsValid) throw new ArgumentException("Invalid selection.");
            if (score.HasValue) { MetricBreakdown.RequireFinite(score.Value); if (score.Value < 0) throw new ArgumentOutOfRangeException(nameof(score)); }
            var entries = (breakdown ?? Enumerable.Empty<CandidateEvaluation>()).ToArray();
            if (entries.Any(x => x == null) || entries.Select(x => x.Candidate.Key).Distinct().Count() != entries.Length)
                throw new ArgumentException("Breakdown entries must be non-null and unique.");
            SelectedCandidate = selectedCandidate; Score = score;
            this.reasons = Array.AsReadOnly((reasons ?? Enumerable.Empty<string>()).ToArray());
            this.breakdown = Array.AsReadOnly(entries);
        }
        public ActionCandidate? SelectedCandidate { get; }
        public double? Score { get; }
        public IReadOnlyList<string> Reasons => reasons ?? Array.Empty<string>();
        public IReadOnlyList<CandidateEvaluation> Breakdown => breakdown ?? Array.Empty<CandidateEvaluation>();
    }
}
