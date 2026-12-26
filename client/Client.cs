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

        private const double MAX_LANDED_SPEED_METERS_PER_SECOND = 0.5;

        public void Start() {
            Instance = this;
            partsList = PartLoader.LoadedPartsList.Select(part => part.name).ToList();
        }

        double timeToUpload = 10.0;

        public void Update() {
            timeToUpload -= Time.deltaTime;

            if (KessleractConfig.Settings.General.UploadEnabled) {
                if (timeToUpload <= 0.0) {
                    timeToUpload = KessleractConfig.Settings.General.UploadIntervalSeconds;
                    var vessel = FlightGlobals.ActiveVessel;
                    if (vessel != null) {
                        var problem = CheckForUploadProblem(vessel);
                        if (problem == null) {
                            StartUploadCurrentVessel();
                        }
                        else {
                            LastUpload = new UploadStatus.Skipped(problem);
                            timeToUpload = KessleractConfig.Settings.General.BlockedUploadCheckIntervalSeconds;
                        }
                    }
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
                if (SurfaceLocation.Of(vessel).IsNearLaunchSite()) {
                    return "it is too close to a launch site";
                }
                if (vessel.srfSpeed > MAX_LANDED_SPEED_METERS_PER_SECOND) {
                    return "it is moving";
                }
                return null;
            }
            return $"situation {vessel.situation} is not allowed";
        }

        public void StartUploadCurrentVessel() {
            StartCoroutine(UploadCurrentVesselCoroutine());
        }

        public void StartVoteOnVessel(Vessel vessel, bool upvote, Action onSuccess, Action<string> onFailure) {
            var kessleractVessel = KessleractVessel.Of(vessel);
            var vesselHash = kessleractVessel.Hash.Value;
            Log.Info($"Voting on abandoned vessel {vesselHash}, upvote: {upvote}");
            var requestBody = new Pb.VoteRequest {
                VesselHash = vesselHash,
                Upvote = upvote
            };
            if (kessleractVessel.BodyId.HasValue) {
                requestBody.Body = kessleractVessel.BodyId.Value;
            }
            StartCoroutine(Request.VoteCoroutine(requestBody, _ => onSuccess(), onFailure));
        }

        private IEnumerator UploadCurrentVesselCoroutine() {
            Log.Info("Uploading current vessel");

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
    }
}
