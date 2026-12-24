using System.Collections;
using System.Linq;
using Contracts;
using Contracts.Parameters;
using Contracts.Templates;
using FinePrint.Utilities;
using UnityEngine;

namespace Kessleract {
    // Replaces the pod of KSP's rescue contracts with an abandoned vessel. If there is none, the contract keeps its pod
    [KSPAddon(KSPAddon.Startup.SpaceCentre, false)]
    public class RescueContracts : MonoBehaviour {
        public void Awake() {
            GameEvents.Contract.onAccepted.Add(OnContractAccepted);
        }

        public void OnDestroy() {
            GameEvents.Contract.onAccepted.Remove(OnContractAccepted);
        }

        private void OnContractAccepted(Contract contract) {
            if (!KessleractConfig.Instance.DownloadForRescueContractsEnabled || !(contract is RecoverAsset rescue) || RequiresPart(rescue)) {
                return;
            }
            var kerbal = rescue.RecoveryKerbal;
            var pod = FlightGlobals.Vessels.FirstOrDefault(vessel => !vessel.isEVA && vessel.GetVesselCrew().Contains(kerbal));
            if (pod != null) {
                StartCoroutine(ReplacePodCoroutine(pod, kerbal));
            }
        }

        // The required part only exists in KSP's own vessel
        private static bool RequiresPart(RecoverAsset rescue) {
            return rescue.GetParameter<AcquirePart>() != null;
        }

        private static IEnumerator ReplacePodCoroutine(Vessel pod, ProtoCrewMember kerbal) {
            Log.Info($"Downloading an abandoned vessel to replace {pod.vesselName}");
            return Request.DownloadVesselCoroutine(
                DownloadRequests.ForOrbitingWithSeats(pod.mainBody),
                response => {
                    // The contract may have been cancelled in the meantime, which removes the pod
                    if (pod != null && !response.Vessels.Any(vessel => ReplacePod(pod, kerbal, vessel))) {
                        Log.Info($"Found no abandoned vessel to replace {pod.vesselName}");
                    }
                },
                failure => { }
            );
        }

        private static bool ReplacePod(Vessel pod, ProtoCrewMember kerbal, Pb.UniqueVesselSpec uniqueVessel) {
            if (!FromProtobuf.From(uniqueVessel.Vessel, pod.mainBody, out var wreck)) {
                return false;
            }

            TakeIdentity(wreck, pod.protoVessel);
            ResourceLevels.Empty(wreck);
            Seats.Assign(kerbal, wreck);
            KessleractVessel.LoadAbandoned(wreck, uniqueVessel.Hash);

            // KSP kills the crew of removed vessels
            pod.protoVessel.RemoveCrew(kerbal);
            SystemUtilities.ExpungeVessel(pod);
            Log.Info($"Replaced {wreck.vesselName} with abandoned vessel {uniqueVessel.Hash}");
            return true;
        }

        private static void TakeIdentity(ProtoVessel wreck, ProtoVessel pod) {
            wreck.vesselName = pod.vesselName;
            wreck.vesselType = pod.vesselType;
            wreck.orbitSnapShot = pod.orbitSnapShot;
            wreck.discoveryInfo = pod.discoveryInfo;
            wreck.persistent = pod.persistent;
        }
    }
}
