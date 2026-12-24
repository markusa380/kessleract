using System.Collections.Generic;
using System.Linq;

namespace Kessleract {
    public class DownloadTarget {
        public readonly CelestialBody Body;
        public readonly bool Landed;

        private DownloadTarget(CelestialBody body, bool landed) {
            Body = body;
            Landed = landed;
        }

        public int MissingVessels => Limit - FlightGlobals.Vessels.Count(IsExisting);

        private int Limit => Landed ? KessleractConfig.Instance.MaxLandedVesselsPerBody : KessleractConfig.Instance.MaxOrbitingVesselsPerBody;

        private bool IsEnabled => Landed ? KessleractConfig.Instance.DownloadLandedEnabled : KessleractConfig.Instance.DownloadOrbitalEnabled;

        private bool IsExisting(Vessel vessel) {
            return KessleractVessel.Of(vessel).IsAbandoned && vessel.mainBody == Body && vessel.LandedOrSplashed == Landed;
        }

        public override string ToString() {
            return $"{(Landed ? "landed" : "orbiting")} abandoned vessels for body {Body.name} ({Body.flightGlobalsIndex})";
        }

        // Endlessly cycles through the enabled targets with missing vessels.
        // Returns null after each round, as otherwise it would never return when no target has missing vessels.
        public static IEnumerator<DownloadTarget> Cycle() {
            while (true) {
                foreach (var target in FlightGlobals.Bodies.SelectMany(MissingFor).Where(target => target.IsEnabled)) {
                    yield return target;
                }
                yield return null;
            }
        }

        // Evaluated lazily, so vessels added while iterating are taken into account
        public static IEnumerable<DownloadTarget> MissingFor(CelestialBody body) {
            return TargetsFor(body).Where(target => target.MissingVessels > 0);
        }

        private static IEnumerable<DownloadTarget> TargetsFor(CelestialBody body) {
            yield return new DownloadTarget(body, landed: false);
            var hasSurface = body.pqsController != null;
            if (hasSurface) {
                yield return new DownloadTarget(body, landed: true);
            }
        }
    }
}
