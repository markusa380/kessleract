using System;
using System.Linq;
using UnityEngine;

namespace Kessleract {
    public static class ResourceLevels {
        private const double MinimumWavelengthMeters = 1;
        private const double NoiseOffsetRange = 1000;

        // Part of the heat shield rather than a supply
        private const string HeatShieldResource = "Ablator";

        public static void Empty(ProtoVessel vessel) {
            foreach (var resource in vessel.protoPartSnapshots.SelectMany(part => part.resources)) {
                resource.amount = 0;
            }
        }

        // With the default settings, most vessels are almost empty, with areas that contain more than others
        public static void Deplete(ProtoVessel vessel, System.Random random, ResourceLevelSettings settings) {
            var vesselLevel = NextWeibull(random, settings.AverageVesselLevelPercent / 100, settings.ClampedVesselLevelSkew);
            var noiseOffset = new Vector3d(random.NextDouble(), random.NextDouble(), random.NextDouble()) * NoiseOffsetRange;
            var wavelength = Math.Max(SizeOf(vessel) * settings.PartVariationWavelengthPercent / 100, MinimumWavelengthMeters);

            foreach (var part in vessel.protoPartSnapshots) {
                var noise = SimplexNoise.noise(part.position / wavelength + noiseOffset);
                var variation = 1 + noise * settings.PartVariationPercent / 100;
                var partLevel = UtilMath.Clamp01(vesselLevel * variation);
                foreach (var resource in part.resources.Where(resource => resource.resourceName != HeatShieldResource)) {
                    resource.amount *= partLevel;
                }
            }
        }

        // A skew of 0 always gives the mean, and 1 is the exponential distribution.
        // The higher the skew, the more values are close to 0, balanced by fewer but higher ones.
        private static double NextWeibull(System.Random random, double mean, double skew) {
            var exponential = -Math.Log(1 - random.NextDouble());
            return mean * Math.Pow(exponential, skew) / Gamma(1 + skew);
        }

        // Stirling's approximation, which is only accurate for larger values
        private static double Gamma(double x) {
            return x < 7
                ? Gamma(x + 1) / x
                : Math.Sqrt(2 * Math.PI / x) * Math.Pow(x / Math.E, x) * (1 + 1 / (12 * x) + 1 / (288 * x * x));
        }

        private static double SizeOf(ProtoVessel vessel) {
            var bounds = new Bounds(vessel.protoPartSnapshots[0].position, Vector3.zero);
            vessel.protoPartSnapshots.ForEach(part => bounds.Encapsulate(part.position));
            return bounds.size.magnitude;
        }
    }
}
