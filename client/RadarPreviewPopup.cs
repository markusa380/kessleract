using System;
using System.Collections.Generic;
using System.Reflection;
using KSP.UI.Screens.Mapview;
using UnityEngine;
using UnityEngine.UI;

namespace Kessleract {
    // KSP offers no hook into the map context menu, so the menu the orbit targeter currently shows is read through reflection
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class RadarPreviewPopup : MonoBehaviour {
        private const float DisplaySize = 192;

        private static readonly FieldInfo contextMenuField = typeof(OrbitTargeter).GetField("ContextMenu", BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly FieldInfo screenCasterField = typeof(MapContextMenu).GetField("sc", BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly FieldInfo dialogField = typeof(MapContextMenu).GetField("dialog", BindingFlags.NonPublic | BindingFlags.Instance);

        private MapContextMenu handledMenu;
        private Texture2D preview;

        public void Update() {
            var menu = MapView.MapIsEnabled && KessleractConfig.Instance.RadarPreview.Enabled ? CurrentContextMenu() : null;
            if (menu == handledMenu) {
                return;
            }
            handledMenu = menu;
            DestroyPreview();

            var vessel = menu == null ? null : TargetedVessel(menu);
            if (vessel == null || Naming.GetVesselHash(vessel) == -1) {
                return;
            }
            try {
                var image = vessel.LandedOrSplashed ? RenderFromAbove(vessel) : RenderFromHomeBody(vessel);
                preview = image.Texture;
                AddToMenu(menu, image);
            }
            catch (Exception e) {
                Log.Error($"Could not show radar preview of {vessel.vesselName}", e);
            }
        }

        public void OnDestroy() {
            DestroyPreview();
        }

        private static MapContextMenu CurrentContextMenu() {
            var targeter = FlightGlobals.ActiveVessel?.orbitTargeter;
            return targeter == null ? null : contextMenuField.GetValue(targeter) as MapContextMenu;
        }

        private static Vessel TargetedVessel(MapContextMenu menu) {
            return screenCasterField.GetValue(menu) is OrbitRendererBase.OrbitCastHit hit ? hit.driver?.vessel : null;
        }

        private static RadarPreview.Image RenderFromAbove(Vessel vessel) {
            var down = -(Vector3)vessel.mainBody.GetSurfaceNVector(vessel.latitude, vessel.longitude);
            var north = vessel.mainBody.transform.up;
            return RadarPreview.Render(vessel, down, north, KessleractConfig.Instance.RadarPreview);
        }

        private static RadarPreview.Image RenderFromHomeBody(Vessel vessel) {
            var home = FlightGlobals.GetHomeBody();
            var viewDirection = (Vector3)(vessel.GetWorldPos3D() - home.position);
            var up = home.transform.up;
            return RadarPreview.Render(vessel, viewDirection.sqrMagnitude > 0 ? viewDirection : Vector3.forward, up, KessleractConfig.Instance.RadarPreview);
        }

        private static void AddToMenu(MapContextMenu menu, RadarPreview.Image image) {
            var dialog = (PopupDialog)dialogField.GetValue(menu);
            var firstOption = dialog.dialogToDisplay.Options[0].uiItem.transform;
            var optionsLayout = firstOption.parent;
            var firstOptionIndex = firstOption.GetSiblingIndex();

            // The menu's layout stretches its children to the menu width, so the image keeps its square shape inside a stretched slot
            var slot = new GameObject("KessleractRadarPreview", typeof(RectTransform)) { layer = optionsLayout.gameObject.layer };
            slot.transform.SetParent(optionsLayout, false);
            slot.transform.SetSiblingIndex(firstOptionIndex);
            var slotLayout = slot.AddComponent<LayoutElement>();
            slotLayout.minWidth = slotLayout.preferredWidth = DisplaySize;
            slotLayout.minHeight = slotLayout.preferredHeight = DisplaySize;

            var picture = new GameObject("Image", typeof(RectTransform)) { layer = slot.layer };
            picture.transform.SetParent(slot.transform, false);
            var imageRect = (RectTransform)picture.transform;
            imageRect.anchorMin = Vector2.zero;
            imageRect.anchorMax = Vector2.one;
            imageRect.offsetMin = imageRect.offsetMax = Vector2.zero;
            picture.AddComponent<RawImage>().texture = image.Texture;
            var squareFitter = picture.AddComponent<AspectRatioFitter>();
            squareFitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            squareFitter.aspectRatio = 1;

            var layouts = new Stack<Transform>();
            layouts.Push(optionsLayout);
            var caption = new DialogGUILabel($"Radar cross section: {WithTwoSignificantDigits(image.CrossSectionSquareMeters)} m²");
            caption.Create(ref layouts, MapView.OrbitIconsTextSkinDef);
            caption.uiItem.transform.SetSiblingIndex(firstOptionIndex + 1);
        }

        private static string WithTwoSignificantDigits(double value) {
            if (value <= 0) {
                return "0";
            }
            var step = Math.Pow(10, Math.Floor(Math.Log10(value)) - 1);
            return (Math.Round(value / step) * step).ToString("0.##########");
        }

        private void DestroyPreview() {
            if (preview != null) {
                Destroy(preview);
                preview = null;
            }
        }
    }
}
