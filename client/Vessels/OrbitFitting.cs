using System;

namespace Kessleract {
    public static class OrbitFitting {
        public static Pb.VesselSpec Fit(Pb.UniqueVesselSpec uniqueVessel, CelestialBody body) {
            var fittedVessel = uniqueVessel.Vessel.Clone();
            fittedVessel.OrbitSpec = Fit(uniqueVessel.Vessel.OrbitSpec, uniqueVessel.BodySpec, body);
            return fittedVessel;
        }

        // Maps the range between the minimum orbit and the sphere of influence of the original body to that of the given body
        private static Pb.OrbitSpec Fit(Pb.OrbitSpec orbit, Pb.BodySpec originalBody, CelestialBody body) {
            var periapsis = FitDistance(orbit.SemiMajorAxis * (1 - orbit.Eccentricity), originalBody, body);
            var apoapsis = FitDistance(orbit.SemiMajorAxis * (1 + orbit.Eccentricity), originalBody, body);
            var fittedOrbit = orbit.Clone();
            fittedOrbit.SemiMajorAxis = (apoapsis + periapsis) / 2;
            fittedOrbit.Eccentricity = (apoapsis - periapsis) / (apoapsis + periapsis);
            return fittedOrbit;
        }

        private static double FitDistance(double distance, Pb.BodySpec originalBody, CelestialBody body) {
            // The sphere of influence of the sun is infinite
            if (double.IsInfinity(originalBody.SphereOfInfluence) || double.IsInfinity(body.sphereOfInfluence)) {
                return Math.Max(distance * body.minOrbitalDistance / originalBody.MinOrbitalDistance, body.minOrbitalDistance);
            }

            var fraction = UtilMath.InverseLerp(originalBody.MinOrbitalDistance, originalBody.SphereOfInfluence, distance);
            return UtilMath.Lerp(body.minOrbitalDistance, body.sphereOfInfluence, fraction);
        }
    }
}
