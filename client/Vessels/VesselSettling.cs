using System.Reflection;
using UnityEngine;

namespace Kessleract {
    // Stretches KSP's own easing, so that landed abandoned vessels do not break if they don't fit the ground perfectly,
    // e.g. because of colliders that only exist for this player
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class VesselSettling : MonoBehaviour {
        private const int SettlingPhysicsFrames = 15 * 50;

        // Impacts cause no crash damage while this counter is above zero, but KSP offers no public setter
        private static readonly FieldInfo ignoreCollisionsFramesField =
            typeof(Vessel).GetField("ignoreCollisionsFrames", BindingFlags.NonPublic | BindingFlags.Instance);

        public void Awake() {
            GameEvents.onVesselGoOffRails.Add(OnVesselGoOffRails);
        }

        public void OnDestroy() {
            GameEvents.onVesselGoOffRails.Remove(OnVesselGoOffRails);
        }

        private void OnVesselGoOffRails(Vessel vessel) {
            if (!KessleractVessel.Of(vessel).IsAbandoned || !vessel.Landed || vessel == FlightGlobals.ActiveVessel) {
                return;
            }

            Log.Info($"Settling {vessel.vesselName}, {(vessel.skipGroundPositioning ? "at its saved position" : "moved onto the ground by KSP")}");
            vessel.precalc.easingFrameIncrease = 1.0 / SettlingPhysicsFrames;
            vessel.IgnoreGForces(SettlingPhysicsFrames);
            ignoreCollisionsFramesField.SetValue(vessel, SettlingPhysicsFrames);
        }
    }
}
