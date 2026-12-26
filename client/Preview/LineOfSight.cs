using System.Linq;
using CommNet.Occluders;

namespace Kessleract {
    public static class LineOfSight {
        private const int TerrainSamples = 200;
        private const double TerrainSampleSpacingMeters = 500;

        public static bool IsBlocked(Vessel a, Vessel b) {
            return FlightGlobals.Bodies.Any(body => IsBlockedByBody(body, a.GetWorldPos3D(), b.GetWorldPos3D()))
                || a.Landed && IsBlockedByTerrain(a, b)
                || b.Landed && IsBlockedByTerrain(b, a);
        }

        public static bool IsInShadow(Vessel vessel) {
            var sun = Planetarium.fetch.Sun;
            return FlightGlobals.Bodies.Any(body => body != sun && IsBlockedByBody(body, vessel.GetWorldPos3D(), sun.position));
        }

        private static bool IsBlockedByBody(CelestialBody body, Vector3d start, Vector3d end) {
            var occluder = new OccluderHorizonCulling(body.transform, body.Radius, body.Radius, body.Radius);
            occluder.Update();
            return occluder.Raycast(start, end);
        }

        // KSP's own occlusion ignores terrain. Mountains can only block the view in the surroundings of a landed vessel.
        private static bool IsBlockedByTerrain(Vessel landed, Vessel other) {
            var start = landed.GetWorldPos3D();
            var line = other.GetWorldPos3D() - start;
            return Enumerable.Range(1, TerrainSamples)
                .Select(i => i * TerrainSampleSpacingMeters)
                .TakeWhile(distance => distance < line.magnitude)
                .Any(distance => IsUnderground(landed.mainBody, start + line.normalized * distance));
        }

        private static bool IsUnderground(CelestialBody body, Vector3d point) {
            body.GetLatLonAlt(point, out var latitude, out var longitude, out var altitude);
            return altitude < new SurfaceLocation(body, latitude, longitude).TerrainHeight;
        }
    }
}
