using System.Linq;

namespace Kessleract {
    public static class DownloadRequests {
        public static Pb.DownloadRequest For(DownloadTarget target) {
            var request = Create(target.Body, target.MissingVessels);
            if (target.Landed) {
                request.Landed = new Pb.Landed { TerrainDetail = TerrainDetail.Of(target.Body) };
            }
            else {
                request.Orbiting = new Pb.Orbiting();
            }
            return request;
        }

        public static Pb.DownloadRequest ForOrbitingWithSeats(CelestialBody body) {
            var request = Create(body, 1);
            request.Orbiting = new Pb.Orbiting();
            request.RequiredAnyParts.AddRange(PartLoader.LoadedPartsList.Where(Seats.Exist).Select(part => part.name));
            return request;
        }

        private static Pb.DownloadRequest Create(CelestialBody body, int take) {
            var request = new Pb.DownloadRequest {
                BodySpec = ToProtobuf.To(body),
                Take = take
            };
            // Include all vessels, not just the same body, important if the downloaded orbit happens
            // to actually drop into the sphere of influence of another body
            request.ExcludedHashes.AddRange(FlightGlobals.Vessels.Select(KessleractVessel.Of).Where(vessel => vessel.IsAbandoned).Select(vessel => vessel.hash));
            request.AllowableParts.AddRange(PartLoader.LoadedPartsList.Where(part => part.amountAvailable > 0).Select(part => part.name));
            return request;
        }
    }
}
