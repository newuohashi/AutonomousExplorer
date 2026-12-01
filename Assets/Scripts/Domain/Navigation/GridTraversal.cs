using System;
using System.Collections.Generic;
using System.Linq;
using AutonomousExplorer.Domain.Common;
using AutonomousExplorer.Domain.Definitions;
using AutonomousExplorer.Domain.World;

namespace AutonomousExplorer.Domain.Navigation
{
    /// <summary>Path eligibility only. Executors must revalidate authority and open a door before entry.</summary>
    public static class GridTraversal
    {
        public static Func<CellCoord, bool> ForCharacter(GridMap map, GameDefinitionCatalog catalog,
            string jobId, IEnumerable<string> ownedToolTags)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            if (catalog == null) throw new ArgumentNullException(nameof(catalog));
            catalog.GetJob(jobId);
            var tags = new HashSet<string>(ownedToolTags ?? throw new ArgumentNullException(nameof(ownedToolTags)), StringComparer.Ordinal);
            bool allowed = new[] { "Unlock", "Break" }.Any(action =>
            {
                var requirement = catalog.GetRequirement(catalog.GetAction(action).RequirementId);
                return requirement.AnyJobIds.Contains(jobId, StringComparer.Ordinal) || requirement.AnyToolTags.Any(tags.Contains);
            });
            return cell => map.CanEnter(cell, EntityKind.Character, allowed);
        }

        public static Func<CellCoord, bool> ForEnemy(GridMap map)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            return cell => map.CanEnter(cell, EntityKind.Enemy);
        }
    }
}
