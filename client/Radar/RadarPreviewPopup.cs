using System;
using System.Diagnostics;
using System.Reflection;
using KSP.UI.Screens.Mapview;
using UnityEngine;

namespace Kessleract {
    // KSP offers no hook into the map context menu, so the menu the orbit targeter currently shows is read through reflection
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class RadarPreviewPopup : MonoBehaviour {
        private static readonly FieldInfo contextMenuField = typeof(OrbitTargeter).GetField("ContextMenu", BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly FieldInfo screenCasterField = typeof(MapContextMenu).GetField("sc", BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly FieldInfo dialogField = typeof(MapContextMenu).GetField("dialog", BindingFlags.NonPublic | BindingFlags.Instance);

        private MapContextMenu handledMenu;
        private RadarPreviewDisplay display;
        private float nextRefreshTime;

        public void Update() {
            var menu = MapView.MapIsEnabled && KessleractConfig.Instance.RadarPreview.Enabled ? CurrentContextMenu() : null;
            try {
                if (menu != handledMenu) {
                    handledMenu = menu;
                    CloseDisplay();
                    OpenDisplay(menu);
                }
                else if (display != null && Time.unscaledTime >= nextRefreshTime) {
                    Refresh();
                }
            }
            catch (Exception e) {
                Log.Error("Could not show radar preview", e);
                CloseDisplay();
            }
        }

        public void OnDestroy() {
            CloseDisplay();
        }

        private void OpenDisplay(MapContextMenu menu) {
            var vessel = menu == null ? null : TargetedVessel(menu);
            if (vessel == null || !KessleractVessel.Of(vessel).IsAbandoned) {
                return;
            }
            display = new RadarPreviewDisplay((PopupDialog)dialogField.GetValue(menu), vessel);
            var stopwatch = Stopwatch.StartNew();
            Refresh();
            Log.Info($"Refreshed the radar preview in {stopwatch.ElapsedMilliseconds} ms");
        }

        private void Refresh() {
            if (display.CanRefresh) {
                display.Refresh();
            }
            nextRefreshTime = Time.unscaledTime + KessleractConfig.Instance.RadarPreview.ClampedRefreshIntervalSeconds;
        }

        private void CloseDisplay() {
            display?.Dispose();
            display = null;
        }

        private static MapContextMenu CurrentContextMenu() {
            var targeter = FlightGlobals.ActiveVessel?.orbitTargeter;
            return targeter == null ? null : contextMenuField.GetValue(targeter) as MapContextMenu;
        }

        private static Vessel TargetedVessel(MapContextMenu menu) {
            return screenCasterField.GetValue(menu) is OrbitRendererBase.OrbitCastHit hit ? hit.driver?.vessel : null;
        }
    }
}
