using System;
using System.Collections.Generic;
using System.Linq;
using AutonomousExplorer.Domain.Common;

namespace AutonomousExplorer.Domain.Navigation
{
    /// <summary>A timed portion of a logical path. Consumers can find cell residency without physics.</summary>
    public readonly struct MovementSegment
    {
        public MovementSegment(WorldPosition from, WorldPosition to, double startTime, double endTime)
        { From = from; To = to; StartTime = startTime; EndTime = endTime; }
        public WorldPosition From { get; }
        public WorldPosition To { get; }
        public double StartTime { get; }
        public double EndTime { get; }
    }

    /// <summary>Grid-center route and restorable continuous progress; does not own an actor or index.</summary>
    public sealed class MovementPlan
    {
        private readonly WorldPosition[] points;

        public MovementPlan(IEnumerable<CellCoord> route, double speed)
            : this((route ?? throw new ArgumentNullException(nameof(route)))
                .Select(c => new WorldPosition(c.X + 0.5, c.Z + 0.5)).ToArray(), speed, 0, 0, 0) { }

        private MovementPlan(WorldPosition[] points, double speed, int segmentIndex,
            double segmentDistance, double elapsed)
        {
            if (points.Length == 0) throw new ArgumentException("A route needs at least one cell.");
            RequireNonnegativeFinite(speed, nameof(speed));
            if (speed == 0) throw new ArgumentOutOfRangeException(nameof(speed));
            for (int i = 1; i < points.Length; i++)
                if (Math.Abs(points[i].X - points[i - 1].X) + Math.Abs(points[i].Z - points[i - 1].Z) != 1)
                    throw new ArgumentException("Route cells must be orthogonally adjacent.");
            if (segmentIndex < 0 || segmentIndex >= points.Length)
                throw new ArgumentOutOfRangeException(nameof(segmentIndex));
            RequireNonnegativeFinite(segmentDistance, nameof(segmentDistance));
            if (segmentDistance >= 1 || (segmentIndex == points.Length - 1 && segmentDistance != 0))
                throw new ArgumentOutOfRangeException(nameof(segmentDistance));
            RequireNonnegativeFinite(elapsed, nameof(elapsed));
            this.points = (WorldPosition[])points.Clone();
            Waypoints = Array.AsReadOnly(this.points);
            Speed = speed; SegmentIndex = segmentIndex; SegmentDistance = segmentDistance; Elapsed = elapsed;
        }

        public IReadOnlyList<WorldPosition> Waypoints { get; }
        public double Speed { get; }
        public int SegmentIndex { get; private set; }
        public double SegmentDistance { get; private set; }
        public double Elapsed { get; private set; }
        public bool IsComplete => SegmentIndex == points.Length - 1;
        public double RemainingDistance => points.Length - 1 - SegmentIndex - SegmentDistance;
        public WorldPosition Position => IsComplete ? points[SegmentIndex] :
            WorldPosition.Lerp(points[SegmentIndex], points[SegmentIndex + 1], SegmentDistance);

        public static MovementPlan Restore(IEnumerable<CellCoord> route, double speed, int segmentIndex,
            double segmentDistance, double elapsed) => new MovementPlan(
                (route ?? throw new ArgumentNullException(nameof(route)))
                    .Select(c => new WorldPosition(c.X + 0.5, c.Z + 0.5)).ToArray(),
                speed, segmentIndex, segmentDistance, elapsed);

        public MovementPlan Copy() => new MovementPlan(points, Speed, SegmentIndex, SegmentDistance, Elapsed);

        /// <summary>Relative times start at zero. Unused time after arrival is not added to movement elapsed.</summary>
        public IReadOnlyList<MovementSegment> Advance(double seconds)
        {
            RequireNonnegativeFinite(seconds, nameof(seconds));
            if (double.IsInfinity(Elapsed + seconds)) throw new ArgumentOutOfRangeException(nameof(seconds));
            var trace = new List<MovementSegment>();
            double remainingTime = seconds, time = 0;
            while (remainingTime > 0 && !IsComplete)
            {
                var from = Position;
                double untilEnd = (1 - SegmentDistance) / Speed;
                double used = Math.Min(remainingTime, untilEnd);
                if (remainingTime >= untilEnd)
                { SegmentIndex++; SegmentDistance = 0; }
                else SegmentDistance += Speed * used;
                trace.Add(new MovementSegment(from, Position, time, time + used));
                time += used; remainingTime -= used;
            }
            Elapsed += time;
            return trace.AsReadOnly();
        }

        internal static void RequireNonnegativeFinite(double value, string name)
        {
            if (double.IsNaN(value) || double.IsInfinity(value) || value < 0)
                throw new ArgumentOutOfRangeException(name);
        }
    }
}
