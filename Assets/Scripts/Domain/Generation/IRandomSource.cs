namespace AutonomousExplorer.Domain.Generation
{
    public interface IRandomSource
    {
        int NextInt(int maxExclusive);
        double NextDouble();
    }
}
