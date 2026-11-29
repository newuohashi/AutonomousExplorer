using System;
using AutonomousExplorer.Domain.Generation;

namespace AutonomousExplorer.Infrastructure.Identity
{
    public sealed class GuidInstanceIdGenerator : IInstanceIdGenerator
    {
        public string NewCharacterId() => Guid.NewGuid().ToString("N");
    }
}
