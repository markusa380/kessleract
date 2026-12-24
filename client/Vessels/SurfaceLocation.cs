using System;
using System.Linq;

namespace Kessleract {
    public struct SurfaceLocation {
        private const double LaunchSiteRadiusMeters = 5000;

        public readonly CelestialBody Body;
        public readonly double Latitude;
        public readonly double Longitude;

        public SurfaceLocation(CelestialBody body, double latitude, double longitude) {
            Body = body;
            Latitude = latitude;
            Longitude = UtilMath.ClampDegrees180(longitude);
        }

        public static SurfaceLocation Of(Vessel vessel) {
            return new SurfaceLocation(vessel.mainBody, vessel.latitude, vessel.longitude);
        }

        // Independent of the terrain detail setting, and available without the terrain being loaded
        public double TerrainHeight => Body.TerrainAltitude(Latitude, Longitude, allowNegative: true);

        public double DistanceTo(SurfaceLocation other) {
            var angle = Vector3d.Angle(
                Body.GetRelSurfaceNVector(Latitude, Longitude),
                other.Body.GetRelSurfaceNVector(other.Latitude, other.Longitude)
            );
            return angle * UtilMath.Deg2Rad * Body.Radius;
        }

        public bool IsNearLaunchSite() {
            var location = this;
            var spaceCenter = SpaceCenter.Instance;
            var launchSites = PSystemSetup.Instance.LaunchSites
                .Where(site => site.IsSetup && site.Body == location.Body)
                .SelectMany(site => site.spawnPoints.Select(spawnPoint => LocationOf(site, spawnPoint)));

            return launchSites.Any(site => location.DistanceTo(site) < LaunchSiteRadiusMeters)
                || spaceCenter != null
                && spaceCenter.cb == Body
                && DistanceTo(new SurfaceLocation(Body, spaceCenter.Latitude, spaceCenter.Longitude)) < LaunchSiteRadiusMeters;
        }

        private static SurfaceLocation LocationOf(LaunchSite site, LaunchSite.SpawnPoint spawnPoint) {
            spawnPoint.GetSpawnPointLatLonAlt(out var latitude, out var longitude, out _);
            return new SurfaceLocation(site.Body, latitude, longitude);
        }

        // The orbit of a vessel that rotates with the surface
        public Orbit ToOrbit() {
            var position = Body.GetWorldSurfacePosition(Latitude, Longitude, TerrainHeight);
            var orbit = new Orbit();
            orbit.UpdateFromStateVectors(
                (position - Body.position).xzy,
                Body.getRFrmVel(position).xzy,
                Body,
                Planetarium.GetUniversalTime()
            );
            return orbit;
        }
    }
}
