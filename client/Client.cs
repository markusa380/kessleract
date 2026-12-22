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

        private const int MAX_REQUESTS_PER_INTERVAL = 5;

        public static Vessel.Situations[] allowableSituations = new Vessel.Situations[] {
          Vessel.Situations.ORBITING
        };

        public void Start() {
            Instance = this;
            partsList = PartLoader.LoadedPartsList.Select(part => part.name).ToList();
        }

        double timeToUpload = 10.0;
        double timeToDownload = 10.0;
        private int downloadIndex = 0;

        public void Update() {
            timeToUpload -= Time.deltaTime;
            timeToDownload -= Time.deltaTime;

            if (KessleractConfig.Instance.UploadEnabled) {
                if (timeToUpload <= 0.0) {
                    timeToUpload = KessleractConfig.Instance.UploadIntervalSeconds;
                    var vessel = FlightGlobals.ActiveVessel;
                    if (vessel != null) {
                        if (allowableSituations.Contains(vessel.situation)) {
                            StartUploadCurrentVehicle();
                        }
                        else {
                            LastUpload = new UploadStatus.Skipped(vessel.situation);
                        }
                    }
                }
            }

            if (KessleractConfig.Instance.DownloadEnabled) {
                if (timeToDownload <= 0.0) {
                    timeToDownload = KessleractConfig.Instance.DownloadIntervalSeconds;
                    StartDownloadAbandonedVehicles();
                }
            }

            if (FlightGlobals.ActiveVessel != null) {
                if (Naming.GetVesselHash(FlightGlobals.ActiveVessel) != -1) {
                    if (FlightGlobals.ActiveVessel.DiscoveryInfo.Level != DiscoveryLevels.Owned) {
                        Log.Info($"Taking ownership over abandoned vessel ({FlightGlobals.ActiveVessel.vesselName}): {FlightGlobals.ActiveVessel.DiscoveryInfo.Level} => Owned");
                        FlightGlobals.ActiveVessel.DiscoveryInfo.SetLevel(DiscoveryLevels.Owned);
                    }
                }
            }
        }

        public void StartUploadCurrentVehicle() {
            StartCoroutine(UploadCurrentVehicleCoroutine());
        }

        public void StartDownloadAbandonedVehicles() {
            StartCoroutine(DownloadAbandonedVehiclesCoroutine());
        }

        public void StartVoteOnVessel(Vessel vessel, bool upvote, Action onSuccess, Action<string> onFailure) {
            var vesselHash = Naming.GetVesselHash(vessel);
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
            Log.Info("Downloading abandoned vehicles");

            var loadedVessels = 0;
            string failure = null;
            var startDownloadIndex = downloadIndex;
            var numBodies = FlightGlobals.Bodies.Count;

            for (var requestCount = 0;
                requestCount < MAX_REQUESTS_PER_INTERVAL &&
                    downloadIndex < startDownloadIndex + numBodies;
                downloadIndex++
            ) {
                var bodyIndex = downloadIndex % numBodies;
                var body = FlightGlobals.Bodies[bodyIndex];

                Log.Info($"Downloading abandoned vessels for body {body.name} ({body.flightGlobalsIndex})");

                // Include all vessels, not just the same body, important if the downloaded orbit happens
                // to actually drop into the sphere of influence of another body
                List<AbandonedVessel> abandonedVessels = ExistingAbandonedVesselHashes();
                int bodyAbandonedVesselsCount = abandonedVessels.Count(v => v.vessel.mainBody == body);
                List<int> abandonedVesselsHashes = abandonedVessels.Select(v => v.hash).ToList();

                var take = KessleractConfig.Instance.MaxAbandonedVehiclesPerBody - bodyAbandonedVesselsCount;

                if (take <= 0) {
                    Log.Info($"Skipping download for body {body.name} ({body.flightGlobalsIndex}) because we already have {bodyAbandonedVesselsCount} abandoned vessels and the max is {KessleractConfig.Instance.MaxAbandonedVehiclesPerBody}");
                    continue;
                }

                var allowableParts = PartLoader.LoadedPartsList
                    .Where(part => part.amountAvailable > 0)
                    .Select(part => part.name)
                    .ToList();

                var requestBody = new Pb.DownloadRequest {
                    BodySpec = ToProtobuf.To(body),
                    Take = take,
                };

                requestBody.ExcludedHashes.AddRange(abandonedVesselsHashes);
                requestBody.AllowableParts.AddRange(allowableParts);

                yield return Request.DownloadVesselCoroutine(
                    requestBody,
                    downloadResponse => {
                        foreach (var uniqueVessel in downloadResponse.Vessels) {
                            if (LoadProtoVesselFromSpec(uniqueVessel, body, true)) {
                                loadedVessels++;
                            }
                        }
                    },
                    downloadFailure => failure = downloadFailure
                );

                requestCount++;
            }

            LastDownload = failure == null ? (DownloadStatus)new DownloadStatus.Succeeded(loadedVessels) : new DownloadStatus.Failed(failure);
        }

        class AbandonedVessel {
            public Vessel vessel;
            public int hash;
        }

        private static List<AbandonedVessel> ExistingAbandonedVesselHashes() {
            List<AbandonedVessel> abandonedVesselsHashes = new List<AbandonedVessel>();
            foreach (var vessel in FlightGlobals.Vessels) {
                var hash = Naming.GetVesselHash(vessel);
                if (hash != -1) {
                    abandonedVesselsHashes.Add(
                        new AbandonedVessel {
                            vessel = vessel,
                            hash = hash
                        }
                    );
                }
            }
            return abandonedVesselsHashes;
        }

        public bool LoadProtoVesselFromSpec(
                Pb.UniqueVesselSpec uniqueVessel,
                CelestialBody body,
                bool safetyChecks
            ) {
            var vesselSpec = uniqueVessel.Vessel;

            if (!FromProtobuf.From(vesselSpec, body, uniqueVessel.Hash, out var protoVessel)) {
                return false;
            }

            var orbit = protoVessel.orbitSnapShot.Load();
            var relativePos = orbit.getRelativePositionAtUT(Planetarium.GetUniversalTime());

            if (safetyChecks && !OrbitSafetyCheck(uniqueVessel, body, relativePos)) {
                return false;
            }

            if (KessleractConfig.Instance.DiscoveryModeEnabled) {
                protoVessel.discoveryInfo = ProtoVessel.CreateDiscoveryNode(
                    DiscoveryLevels.Presence,
                    UntrackedObjectClass.A,
                    KessleractConfig.Instance.LifeTime,
                    KessleractConfig.Instance.MaxLifeTime
                );
            }

            Log.Info($"Loading abandoned vessel {uniqueVessel.Hash} into the game, orbit: {OrbitSnapshotToString(protoVessel.orbitSnapShot)}");

            protoVessel.Load(HighLogic.CurrentGame.flightState);
            return true;
        }

        private static bool OrbitSafetyCheck(Pb.UniqueVesselSpec uniqueVessel, CelestialBody body, Vector3d relativePos) {
            var isSafeOrbit = true;

            foreach (var vessel in FlightGlobals.Vessels) {
                if (vessel.orbit.referenceBody != body) {
                    continue;
                }

                var vesselRelativePos = vessel.orbit.getRelativePositionAtUT(Planetarium.GetUniversalTime());

                var distance = (relativePos - vesselRelativePos).magnitude;

                if (distance < 1000) {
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
