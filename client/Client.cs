using System.Linq;
using UnityEngine;
using System;
using System.Collections;
using System.Collections.Generic;

namespace Kessleract {

    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class Client : MonoBehaviour {

        public static Client Instance { get; private set; }

        public List<string> partsList = new List<string>();

        public static event Action<Vessel, int> ActiveVesselUploaded;

        public UploadStatus LastUpload { get; private set; }
        public DownloadStatus LastDownload { get; private set; }

        private const double MIN_VESSEL_DISTANCE_METERS = 1000;
        private const double MAX_LANDED_SPEED_METERS_PER_SECOND = 0.5;
        private const double MAX_TERRAIN_HEIGHT_DIFFERENCE_METERS = 1;

        public void Start() {
            Instance = this;
            partsList = PartLoader.LoadedPartsList.Select(part => part.name).ToList();
        }

        double timeToUpload = 10.0;
        double timeToDownload = 10.0;
        private readonly IEnumerator<DownloadTarget> downloadTargets = DownloadTarget.Cycle();
        public CelestialBody DownloadingBody { get; private set; }

        public void Update() {
            timeToUpload -= Time.deltaTime;
            timeToDownload -= Time.deltaTime;

            if (KessleractConfig.Instance.UploadEnabled) {
                if (timeToUpload <= 0.0) {
                    timeToUpload = KessleractConfig.Instance.UploadIntervalSeconds;
                    var vessel = FlightGlobals.ActiveVessel;
                    if (vessel != null) {
                        var problem = CheckForUploadProblem(vessel);
                        if (problem == null) {
                            StartUploadCurrentVehicle();
                        }
                        else {
                            LastUpload = new UploadStatus.Skipped(problem);
                            timeToUpload = KessleractConfig.Instance.BlockedUploadCheckIntervalSeconds;
                        }
                    }
                }
            }

            if (KessleractConfig.Instance.AnyAmbientDownloadEnabled && DownloadingBody == null) {
                if (timeToDownload <= 0.0) {
                    timeToDownload = KessleractConfig.Instance.DownloadIntervalSeconds;
                    StartDownloadAbandonedVehicles();
                }
            }

            if (FlightGlobals.ActiveVessel != null) {
                KessleractVessel.Of(FlightGlobals.ActiveVessel).MakeOwned();
            }
        }

        private static string CheckForUploadProblem(Vessel vessel) {
            if (vessel.situation == Vessel.Situations.ORBITING) {
                return null;
            }
            if (vessel.situation == Vessel.Situations.LANDED) {
                if (LocationOf(vessel).IsNearLaunchSite()) {
                    return "it is too close to a launch site";
                }
                if (vessel.srfSpeed > MAX_LANDED_SPEED_METERS_PER_SECOND) {
                    return "it is moving";
                }
                return null;
            }
            return $"situation {vessel.situation} is not allowed";
        }

        private static SurfaceLocation LocationOf(Vessel vessel) {
            return new SurfaceLocation(vessel.mainBody, vessel.latitude, vessel.longitude);
        }

        public void StartUploadCurrentVehicle() {
            StartCoroutine(UploadCurrentVehicleCoroutine());
        }

        public void StartDownloadAbandonedVehicles() {
            StartCoroutine(DownloadAbandonedVehiclesCoroutine());
        }

        public void StartDownloadFor(CelestialBody body) {
            StartCoroutine(DownloadForBodyCoroutine(body));
        }

        public void StartVoteOnVessel(Vessel vessel, bool upvote, Action onSuccess, Action<string> onFailure) {
            var vesselHash = KessleractVessel.Of(vessel).Hash.Value;
            Log.Info($"Voting on abandoned vessel {vesselHash}, upvote: {upvote}");
            var requestBody = new Pb.VoteRequest {
                BodySpec = ToProtobuf.To(vessel.mainBody),
                VesselHash = vesselHash,
                Upvote = upvote
            };
            StartCoroutine(Request.VoteCoroutine(requestBody, _ => onSuccess(), onFailure));
        }

        private IEnumerator UploadCurrentVehicleCoroutine() {
            Log.Info("Uploading current vehicle");

            if (FlightGlobals.ActiveVessel == null) {
                Log.Info("No active vessel to upload");
                yield break;
            }

            var vessel = FlightGlobals.ActiveVessel;
            var requestBody = new Pb.UploadRequest {
                BodySpec = ToProtobuf.To(vessel.mainBody),
                Vessel = ToProtobuf.To(vessel.BackupVessel())
            };

            yield return Request.UploadVesselCoroutine(
                requestBody,
                response => {
                    Log.Info("Upload of active vessel complete");
                    LastUpload = new UploadStatus.Succeeded();
                    ActiveVesselUploaded?.Invoke(vessel, response.Tally);
                },
                failure => LastUpload = new UploadStatus.Failed(failure)
            );
        }

        private IEnumerator DownloadAbandonedVehiclesCoroutine() {
            downloadTargets.MoveNext();
            var target = downloadTargets.Current;
            if (target != null) {
                yield return DownloadCoroutine(target);
            }
        }

        private IEnumerator DownloadForBodyCoroutine(CelestialBody body) {
            DownloadingBody = body;
            foreach (var target in DownloadTarget.MissingFor(body)) {
                yield return DownloadCoroutine(target);
                yield return new WaitForSeconds((float)KessleractConfig.Instance.DownloadIntervalSeconds);
            }
            DownloadingBody = null;
        }

        private IEnumerator DownloadCoroutine(DownloadTarget target) {
            Log.Info($"Downloading {target}");
            yield return Request.DownloadVesselCoroutine(
                DownloadRequests.For(target),
                response => LastDownload = new DownloadStatus.Succeeded(
                    response.Vessels.Count(vessel => LoadProtoVesselFromSpec(vessel, target.Body))
                ),
                failure => LastDownload = new DownloadStatus.Failed(failure)
            );
        }

        public bool LoadProtoVesselFromSpec(
                Pb.UniqueVesselSpec uniqueVessel,
                CelestialBody body
            ) {
            var vesselSpec = uniqueVessel.Vessel;

            if (!FromProtobuf.From(vesselSpec, body, KessleractVessel.VesselName(uniqueVessel.Hash), out var protoVessel)) {
                return false;
            }

            if (!SafetyCheck(uniqueVessel, body, protoVessel)) {
                return false;
            }

            var location = protoVessel.landed
                ? $"latitude: {protoVessel.latitude}, longitude: {protoVessel.longitude}, altitude: {protoVessel.altitude}"
                : $"orbit: {OrbitSnapshotToString(protoVessel.orbitSnapShot)}";
            Log.Info($"Loading abandoned vessel {uniqueVessel.Hash} into the game on {body.name}, {location}");
            ResourceLevels.Deplete(protoVessel, uniqueVessel.Hash);
            LoadIntoGame(protoVessel, uniqueVessel.Hash);
            return true;
        }

        private static bool SafetyCheck(Pb.UniqueVesselSpec uniqueVessel, CelestialBody body, ProtoVessel protoVessel) {
            return protoVessel.landed
                ? LandingSafetyCheck(uniqueVessel, body)
                : OrbitSafetyCheck(uniqueVessel, body, protoVessel.orbitSnapShot.Load().getRelativePositionAtUT(Planetarium.GetUniversalTime()));
        }

        private static bool LandingSafetyCheck(Pb.UniqueVesselSpec uniqueVessel, CelestialBody body) {
            var problem = LandingProblem(uniqueVessel.Vessel.LandedSpec, body);
            if (problem != null) {
                Log.Info($"Not loading abandoned vessel {uniqueVessel.Hash} because {problem}");
            }
            return problem == null;
        }

        private static string LandingProblem(Pb.LandedSpec landedSpec, CelestialBody body) {
            var location = FromProtobuf.From(landedSpec, body);
            var heightDifference = Math.Abs(location.TerrainHeight - landedSpec.TerrainHeight);
            if (heightDifference > MAX_TERRAIN_HEIGHT_DIFFERENCE_METERS) {
                return $"the terrain height differs by {heightDifference:F2} m";
            }
            if (location.IsNearLaunchSite()) {
                return "it is too close to a launch site";
            }
            var closeVessel = FlightGlobals.Vessels.FirstOrDefault(vessel =>
                vessel.LandedOrSplashed && vessel.mainBody == body && location.DistanceTo(LocationOf(vessel)) < MIN_VESSEL_DISTANCE_METERS
            );
            return closeVessel == null ? null : $"it is too close to another vessel ({closeVessel.vesselName})";
        }

        private static void LoadIntoGame(ProtoVessel protoVessel, int hash) {
            if (KessleractConfig.Instance.DiscoveryModeEnabled) {
                protoVessel.discoveryInfo = ProtoVessel.CreateDiscoveryNode(
                    DiscoveryLevels.Presence | DiscoveryLevels.Name,
                    UntrackedObjectClass.A,
                    KessleractConfig.Instance.LifeTime,
                    KessleractConfig.Instance.MaxLifeTime
                );
            }

            KessleractVessel.LoadAbandoned(protoVessel, hash);
        }

        private static bool OrbitSafetyCheck(Pb.UniqueVesselSpec uniqueVessel, CelestialBody body, Vector3d relativePos) {
            var isSafeOrbit = true;

            foreach (var vessel in FlightGlobals.Vessels) {
                if (vessel.orbit.referenceBody != body) {
                    continue;
                }

                var vesselRelativePos = vessel.orbit.getRelativePositionAtUT(Planetarium.GetUniversalTime());

                var distance = (relativePos - vesselRelativePos).magnitude;

                if (distance < MIN_VESSEL_DISTANCE_METERS) {
                    Log.Info($"Not loading abandoned vessel {uniqueVessel.Hash} because it is too close to another vessel ({vessel.vesselName} - {distance}m)");
                    isSafeOrbit = false;
                    break;
                }
            }

            return isSafeOrbit;
        }

        private string OrbitSnapshotToString(OrbitSnapshot orbitSnap) {
            return $"SMA: {orbitSnap.semiMajorAxis}, ECC: {orbitSnap.eccentricity}, INC: {orbitSnap.inclination}, AOP: {orbitSnap.argOfPeriapsis}, LAN: {orbitSnap.LAN}, MAAE: {orbitSnap.meanAnomalyAtEpoch}, EPOCH: {orbitSnap.epoch}, REFIDX: {orbitSnap.ReferenceBodyIndex}";
        }
    }
}
