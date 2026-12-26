using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Kessleract {
    [KSPAddon(KSPAddon.Startup.FlightAndKSC, false)]
    public class AmbientDownloads : MonoBehaviour {
        private const double MAX_TERRAIN_HEIGHT_DIFFERENCE_METERS = 1;
        private const double KERBIN_DAY_SECONDS = 6 * 60 * 60;

        public static AmbientDownloads Instance { get; private set; }

        public DownloadStatus LastDownload { get; private set; }
        public CelestialBody DownloadingBody { get; private set; }

        private double timeToDownload = 10.0;
        private readonly IEnumerator<DownloadTarget> downloadTargets = DownloadTarget.Cycle();

        public void Start() {
            Instance = this;
        }

        public void Update() {
            timeToDownload -= Time.deltaTime;
            if (timeToDownload <= 0.0 && DownloadingBody == null && KessleractConfig.Instance.AnyAmbientDownloadEnabled) {
                timeToDownload = KessleractConfig.Settings.General.DownloadIntervalSeconds;
                StartCoroutine(DownloadNextTargetCoroutine());
            }
        }

        public void StartDownloadFor(CelestialBody body) {
            StartCoroutine(DownloadForBodyCoroutine(body));
        }

        private IEnumerator DownloadNextTargetCoroutine() {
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
                yield return new WaitForSeconds((float)KessleractConfig.Settings.General.DownloadIntervalSeconds);
            }
            DownloadingBody = null;
        }

        private IEnumerator DownloadCoroutine(DownloadTarget target) {
            Log.Info($"Downloading {target}");
            yield return Request.DownloadVesselCoroutine(
                DownloadRequests.For(target),
                response => LastDownload = new DownloadStatus.Succeeded(LoadVessels(response, target.Body)),
                failure => LastDownload = new DownloadStatus.Failed(failure)
            );
        }

        private static int LoadVessels(Pb.DownloadResponse response, CelestialBody body) {
            return response.Vessels.Count(vessel => {
                var isFromResizedBody = IsFromResizedBody(vessel, response);
                return LoadProtoVesselFromSpec(vessel, body, isFromResizedBody);
            });
        }

        private static bool IsFromResizedBody(Pb.UniqueVesselSpec vessel, Pb.DownloadResponse response) {
            var isFromRequestedBody = response.HasBody && vessel.Body == response.Body;
            return !isFromRequestedBody;
        }

        private static bool LoadProtoVesselFromSpec(
                Pb.UniqueVesselSpec uniqueVessel,
                CelestialBody body,
                bool isFromResizedBody
            ) {
            var vesselSpec = isFromResizedBody ? OrbitFitting.Fit(uniqueVessel, body) : uniqueVessel.Vessel;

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
            FillWithResources(protoVessel, uniqueVessel.Hash);
            LoadIntoGame(protoVessel, uniqueVessel.Hash, uniqueVessel.Body);
            return true;
        }

        private static void FillWithResources(ProtoVessel protoVessel, int hash) {
            var settings = KessleractConfig.Settings;
            var random = new System.Random(hash);
            if (settings.ResourceLevels.DepletionEnabled) {
                ResourceLevels.Deplete(protoVessel, random, settings.ResourceLevels);
            }
            if (settings.Loot.LootEnabled) {
                Loot.AddTo(protoVessel, random, settings.Loot.LootChancePerSlotPercent / 100);
            }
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
                vessel.LandedOrSplashed && vessel.mainBody == body && location.DistanceTo(SurfaceLocation.Of(vessel)) < KessleractConfig.Settings.LandedVessels.MinDistanceMeters
            );
            return closeVessel == null ? null : $"it is too close to another vessel ({closeVessel.vesselName})";
        }

        private static void LoadIntoGame(ProtoVessel protoVessel, int hash, int bodyId) {
            if (KessleractConfig.Settings.Discovery.DiscoveryModeEnabled) {
                protoVessel.discoveryInfo = CreateDiscoveryInfo();
            }

            KessleractVessel.LoadAbandoned(protoVessel, hash, bodyId);
        }

        private static ConfigNode CreateDiscoveryInfo() {
            var lifeTimeSeconds = RandomLifeTimeSeconds();
            // The signal strength starts at the ratio of both life times, so equal values make it start at 100%
            return ProtoVessel.CreateDiscoveryNode(
                DiscoveryLevels.Presence | DiscoveryLevels.Name,
                UntrackedObjectClass.A,
                lifeTime: lifeTimeSeconds,
                maxLifeTime: lifeTimeSeconds
            );
        }

        private static double RandomLifeTimeSeconds() {
            var settings = KessleractConfig.Settings;
            var kerbinDays = UtilMath.Lerp(settings.Discovery.MinLifeTimeKerbinDays, settings.Discovery.MaxLifeTimeKerbinDays, UnityEngine.Random.value);
            return kerbinDays * KERBIN_DAY_SECONDS;
        }

        private static bool OrbitSafetyCheck(Pb.UniqueVesselSpec uniqueVessel, CelestialBody body, Vector3d relativePos) {
            var isSafeOrbit = true;

            foreach (var vessel in FlightGlobals.Vessels) {
                if (vessel.orbit.referenceBody != body) {
                    continue;
                }

                var vesselRelativePos = vessel.orbit.getRelativePositionAtUT(Planetarium.GetUniversalTime());

                var distance = (relativePos - vesselRelativePos).magnitude;

                if (distance < KessleractConfig.Settings.OrbitalVessels.MinDistanceMeters) {
                    Log.Info($"Not loading abandoned vessel {uniqueVessel.Hash} because it is too close to another vessel ({vessel.vesselName} - {distance}m)");
                    isSafeOrbit = false;
                    break;
                }
            }

            return isSafeOrbit;
        }

        private static string OrbitSnapshotToString(OrbitSnapshot orbitSnap) {
            return $"SMA: {orbitSnap.semiMajorAxis}, ECC: {orbitSnap.eccentricity}, INC: {orbitSnap.inclination}, AOP: {orbitSnap.argOfPeriapsis}, LAN: {orbitSnap.LAN}, MAAE: {orbitSnap.meanAnomalyAtEpoch}, EPOCH: {orbitSnap.epoch}, REFIDX: {orbitSnap.ReferenceBodyIndex}";
        }
    }

    // KSP only supports one startup option per class, and none of them covers all scenes with vessels
    [KSPAddon(KSPAddon.Startup.TrackingStation, false)]
    public class TrackingStationAmbientDownloads : AmbientDownloads { }
}
