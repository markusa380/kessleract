using System;
using System.Linq;
using UnityEngine;

namespace Kessleract {
    public static class ResourceLevels {
        private const double MeanLevel = 0.1;
        private const double WavelengthPerVesselSize = 0.5;
        private const double MinimumWavelengthMeters = 1;
        private const double NoiseOffsetRange = 1000;

        // Part of the heat shield rather than a supply
        private const string HeatShieldResource = "Ablator";

        public static void Empty(ProtoVessel vessel) {
            foreach (var resource in vessel.protoPartSnapshots.SelectMany(part => part.resources)) {
                resource.amount = 0;
            }
        }

        // Most vessels are almost empty, with areas that contain more than others
        public static void Deplete(ProtoVessel vessel, int seed) {
            var random = new System.Random(seed);
            var vesselLevel = NextExponential(random, MeanLevel);
            var noiseOffset = new Vector3d(random.NextDouble(), random.NextDouble(), random.NextDouble()) * NoiseOffsetRange;
            var wavelength = Math.Max(SizeOf(vessel) * WavelengthPerVesselSize, MinimumWavelengthMeters);

            foreach (var part in vessel.protoPartSnapshots) {
                var variation = 1 + SimplexNoise.noise(part.position / wavelength + noiseOffset);
                var partLevel = UtilMath.Clamp01(vesselLevel * variation);
                foreach (var resource in part.resources.Where(resource => resource.resourceName != HeatShieldResource)) {
                    resource.amount *= partLevel;
                }
            }
        }

        private static double NextExponential(System.Random random, double mean) {
            return -mean * Math.Log(1 - random.NextDouble());
        }

        private static double SizeOf(ProtoVessel vessel) {
            var bounds = new Bounds(vessel.protoPartSnapshots[0].position, Vector3.zero);
            vessel.protoPartSnapshots.ForEach(part => bounds.Encapsulate(part.position));
            return bounds.size.magnitude;
        }
    }
}
