using System.Linq;

namespace Kessleract {
    public static class Seats {
        // Like KSP's rescue contracts, only considers parts with an interior
        public static bool Exist(AvailablePart part) {
            return part.partPrefab.CrewCapacity > 0 && part.internalConfig.HasValue("name");
        }

        public static void Assign(ProtoCrewMember kerbal, ProtoVessel vessel) {
            var part = vessel.protoPartSnapshots.First(candidate => Exist(candidate.partInfo));
            kerbal.seatIdx = 0;
            part.protoModuleCrew.Add(kerbal);
            part.protoCrewNames.Add(kerbal.name);
            vessel.AddCrew(kerbal);
        }
    }
}
