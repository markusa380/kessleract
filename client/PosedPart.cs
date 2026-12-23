using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Kessleract {
    // Lets KSP's own modules pose a clone of a part's prefab as the part's saved state describes.
    // The clone only exists during the call, so neither physics nor Part.Start ever see it, and it never claims an ID or joins a vessel.
    public static class PosedPart {
        public static T[] With<T>(ProtoPartSnapshot snapshot, Func<Part, IEnumerable<T>> read) {
            if (snapshot.partInfo?.partPrefab == null) {
                return new T[0];
            }
            var part = UnityEngine.Object.Instantiate(snapshot.partInfo.partPrefab, snapshot.position, snapshot.rotation);
            try {
                part.partInfo = snapshot.partInfo;
                part.gameObject.SetActive(true);
                foreach (var module in part.Modules.OfType<IMultipleDragCube>().OfType<PartModule>()) {
                    Pose(module, snapshot.FindModule(module, part.Modules.IndexOf(module))?.moduleValues);
                }
                foreach (var animation in part.GetComponentsInChildren<Animation>()) {
                    animation.Sample();
                }
                return read(part).ToArray();
            }
            catch (Exception e) {
                Log.Error($"Could not pose part {snapshot.partName}", e);
                return new T[0];
            }
            finally {
                UnityEngine.Object.DestroyImmediate(part.gameObject);
            }
        }

        // KSP marks modules that change a part's shape with IMultipleDragCube.
        // Without a vessel KSP would start them with StartState.None, for which deployable parts skip their pose.
        private static void Pose(PartModule module, ConfigNode savedState) {
            try {
                if (savedState != null) {
                    module.Load(savedState);
                }
                module.OnStart(PartModule.StartState.Orbital);
            }
            catch (Exception e) {
                // Some modules, such as landing gear, need a vessel after they have already set their pose
                Log.Info($"{module.moduleName} on {module.part.partInfo.name} did not start completely: {e.Message}");
            }
        }
    }
}
