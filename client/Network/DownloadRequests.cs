using System.Linq;

namespace Kessleract {
    public static class DownloadRequests {
        public static Pb.DownloadRequest For(DownloadTarget target) {
            var request = Create(target.Body, target.MissingVessels);
            if (target.Landed) {
                request.Landed = new Pb.Landed { TerrainDetail = TerrainDetail.Of(target.Body) };
            }
            else {
                request.Orbiting = new Pb.Orbiting { Lenient = KessleractConfig.Instance.AllowLenientDownloadForAmbientOrbital };
            }
            return request;
        }

        public static Pb.DownloadRequest ForOrbitingWithSeats(CelestialBody body) {
            var request = Create(body, 1);
            // The orbit comes from the contract, so the properties of the original body do not matter
            request.Orbiting = new Pb.Orbiting { Lenient = true };
            request.RequiredAnyParts.AddRange(PartLoader.LoadedPartsList.Where(Seats.Exist).Select(part => part.name));
            return request;
        }

        private static Pb.DownloadRequest Create(CelestialBody body, int take) {
            var request = new Pb.DownloadRequest {
                BodySpec = ToProtobuf.To(body),
                Take = take
            };
            // Vessels of all bodies, because a vessel may have left the body it was downloaded for
            request.ExcludedHashes.AddRange(FlightGlobals.Vessels.Select(KessleractVessel.Of).Where(vessel => vessel.IsAbandoned).Select(vessel => vessel.Hash.Value));
            request.AllowableParts.AddRange(PartLoader.LoadedPartsList.Where(part => part.amountAvailable > 0).Select(part => part.name));
            return request;
        }
    }
}
