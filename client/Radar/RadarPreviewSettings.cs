using UnityEngine;

namespace Kessleract {
    public class RadarPreviewSettings {
        private const string NodeName = "RADAR_PREVIEW";

        public bool Enabled = true;
        public float RefreshIntervalSeconds = 1;
        public int MaximumResolution = 200;
        public int MinimumResolution = 20;
        public float MaximumResolutionDistanceKilometers = 300;
        public float MinimumResolutionDistanceKilometers = 100000;
        public float ReferenceFrameSizeMeters = 10;
        public float MarginFraction = 0.1f;
        public float MinimumReturn = 0.3f;
        public float MaximumReturn = 0.9f;
        public float NoiseMean = 0.15f;
        public float BloomStrength = 0.6f;
        public float BloomSigmaPixels = 3f;
        public float ScanlineBrightness = 0.75f;

        public float ClampedRefreshIntervalSeconds => Mathf.Max(RefreshIntervalSeconds, 0.1f);
        public float ClampedMarginFraction => Mathf.Clamp(MarginFraction, 0, 0.45f);
        public float ClampedBloomStrength => Mathf.Clamp01(BloomStrength);
        public float ClampedBloomSigmaPixels => Mathf.Max(BloomSigmaPixels, 0.1f);

        public int ResolutionAt(double distanceMeters) {
            return ResolutionAt(distanceMeters, ReferenceFrameSizeMeters);
        }

        // Each doubling of the distance reduces the resolution by the same factor.
        // Only the apparent size matters, so a frame twice as large is treated as if it was half as far away.
        public int ResolutionAt(double distanceMeters, float frameSizeMeters) {
            var apparentDistanceMeters = distanceMeters * Mathf.Max(ReferenceFrameSizeMeters, 0.1f) / frameSizeMeters;
            var near = Mathf.Max(MaximumResolutionDistanceKilometers, 1);
            var far = Mathf.Max(MinimumResolutionDistanceKilometers, near + 1);
            var distance = Mathf.Clamp((float)(apparentDistanceMeters / 1000), near, far);
            var remoteness = Mathf.Log(distance / near) / Mathf.Log(far / near);
            var maximum = ClampedResolution(MaximumResolution);
            var minimum = ClampedResolution(MinimumResolution);
            return Mathf.RoundToInt(maximum * Mathf.Pow((float)minimum / maximum, remoteness));
        }

        private static int ClampedResolution(int resolution) {
            return Mathf.Clamp(resolution, 8, 256);
        }

        public void Load(ConfigNode parent) {
            var node = parent.GetNode(NodeName);
            if (node == null) {
                return;
            }
            node.TryGetValue(nameof(Enabled), ref Enabled);
            node.TryGetValue(nameof(RefreshIntervalSeconds), ref RefreshIntervalSeconds);
            node.TryGetValue(nameof(MaximumResolution), ref MaximumResolution);
            node.TryGetValue(nameof(MinimumResolution), ref MinimumResolution);
            node.TryGetValue(nameof(MaximumResolutionDistanceKilometers), ref MaximumResolutionDistanceKilometers);
            node.TryGetValue(nameof(MinimumResolutionDistanceKilometers), ref MinimumResolutionDistanceKilometers);
            node.TryGetValue(nameof(ReferenceFrameSizeMeters), ref ReferenceFrameSizeMeters);
            node.TryGetValue(nameof(MarginFraction), ref MarginFraction);
            node.TryGetValue(nameof(MinimumReturn), ref MinimumReturn);
            node.TryGetValue(nameof(MaximumReturn), ref MaximumReturn);
            node.TryGetValue(nameof(NoiseMean), ref NoiseMean);
            node.TryGetValue(nameof(BloomStrength), ref BloomStrength);
            node.TryGetValue(nameof(BloomSigmaPixels), ref BloomSigmaPixels);
            node.TryGetValue(nameof(ScanlineBrightness), ref ScanlineBrightness);
        }

        public void Save(ConfigNode parent) {
            var node = parent.AddNode(NodeName);
            node.AddValue(nameof(Enabled), Enabled);
            node.AddValue(nameof(RefreshIntervalSeconds), RefreshIntervalSeconds);
            node.AddValue(nameof(MaximumResolution), MaximumResolution);
            node.AddValue(nameof(MinimumResolution), MinimumResolution);
            node.AddValue(nameof(MaximumResolutionDistanceKilometers), MaximumResolutionDistanceKilometers);
            node.AddValue(nameof(MinimumResolutionDistanceKilometers), MinimumResolutionDistanceKilometers);
            node.AddValue(nameof(ReferenceFrameSizeMeters), ReferenceFrameSizeMeters);
            node.AddValue(nameof(MarginFraction), MarginFraction);
            node.AddValue(nameof(MinimumReturn), MinimumReturn);
            node.AddValue(nameof(MaximumReturn), MaximumReturn);
            node.AddValue(nameof(NoiseMean), NoiseMean);
            node.AddValue(nameof(BloomStrength), BloomStrength);
            node.AddValue(nameof(BloomSigmaPixels), BloomSigmaPixels);
            node.AddValue(nameof(ScanlineBrightness), ScanlineBrightness);
        }
    }
}
