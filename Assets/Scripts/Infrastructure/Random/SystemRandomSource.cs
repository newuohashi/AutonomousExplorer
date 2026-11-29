using AutonomousExplorer.Domain.Generation;

namespace AutonomousExplorer.Infrastructure.Random
{
    /// <summary>Create separate instances for character generation and map generation.</summary>
    public sealed class SystemRandomSource : IRandomSource
    {
        private readonly System.Random random;
        public SystemRandomSource(int seed) { random = new System.Random(seed); }
        public int NextInt(int maxExclusive) => random.Next(maxExclusive);
        public double NextDouble() => random.NextDouble();
    }
}
