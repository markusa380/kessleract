using UnityEngine;

namespace Kessleract {
    public static class TerrainDetail {
        // KSP only applies the preset to a body once its terrain has been started, so the preset is read directly
        public static Pb.TerrainDetail Of(CelestialBody body) {
            var terrain = body.pqsController;
            var preset = PQSCache.PresetList.GetPreset(terrain.gameObject.name);
            return preset == null
                ? Limited(terrain.minLevel, terrain.maxLevel)
                : Limited(preset.minSubdivision, preset.maxSubdivision);
        }

        // The same limits KSP applies
        private static Pb.TerrainDetail Limited(int minSubdivision, int maxSubdivision) {
            var min = Mathf.Max(Mathf.Min(minSubdivision, maxSubdivision - 1), 2);
            return new Pb.TerrainDetail { MinSubdivision = min, MaxSubdivision = Mathf.Max(maxSubdivision, min + 1) };
        }
    }
}
