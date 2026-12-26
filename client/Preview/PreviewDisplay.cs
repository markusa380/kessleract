using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Kessleract {
    // The preview of one vessel inside a map context menu, seen from the active vessel
    public class PreviewDisplay : IDisposable {
        private const float DisplaySize = 200;

        private readonly Vessel vessel;
        private readonly Preview preview;
        private readonly RawImage picture;
        private readonly DialogGUILabel caption;
        private float? crossSectionSquareMeters;

        public PreviewDisplay(PopupDialog dialog, Vessel vessel) {
            this.vessel = vessel;
            preview = new Preview(vessel);

            var firstOption = dialog.dialogToDisplay.Options[0].uiItem.transform;
            var optionsLayout = firstOption.parent;
            var firstOptionIndex = firstOption.GetSiblingIndex();
            picture = AddPicture(optionsLayout, firstOptionIndex);
            caption = AddCaption(optionsLayout, firstOptionIndex + 1);
        }

        public bool CanRefresh => vessel != null && picture != null && FlightGlobals.ActiveVessel != null;

        public void Refresh() {
            var settings = KessleractConfig.Settings.Preview;
            var viewer = FlightGlobals.ActiveVessel;
            var line = vessel.GetWorldPos3D() - viewer.GetWorldPos3D();
            var image = LineOfSight.IsBlocked(viewer, vessel)
                ? Preview.Nothing(line.magnitude, settings)
                : preview.Render(line, UpDirection(), Sunlight(), settings);

            Show(image.Texture);
            crossSectionSquareMeters = image.CrossSectionSquareMeters;
            caption.Update();
        }

        public void Dispose() {
            preview.Dispose();
            if (picture != null) {
                Show(null);
            }
        }

        private Vector3 UpDirection() {
            var body = vessel.mainBody;
            return vessel.Landed ? (Vector3)(vessel.GetWorldPos3D() - body.position).normalized : body.transform.up;
        }

        private Vector3? Sunlight() {
            return LineOfSight.IsInShadow(vessel) ? (Vector3?)null : (Planetarium.fetch.Sun.position - vessel.GetWorldPos3D()).normalized;
        }

        private void Show(Texture2D texture) {
            UnityEngine.Object.Destroy(picture.texture);
            picture.texture = texture;
        }

        private static RawImage AddPicture(Transform layout, int index) {
            // The menu's layout stretches its children to the menu width, so the image keeps its square shape inside a stretched slot
            var slot = new GameObject("KessleractPreview", typeof(RectTransform)) { layer = layout.gameObject.layer };
            slot.transform.SetParent(layout, false);
            slot.transform.SetSiblingIndex(index);
            var slotLayout = slot.AddComponent<LayoutElement>();
            slotLayout.minWidth = slotLayout.preferredWidth = DisplaySize;
            slotLayout.minHeight = slotLayout.preferredHeight = DisplaySize;

            var image = new GameObject("Image", typeof(RectTransform)) { layer = slot.layer };
            image.transform.SetParent(slot.transform, false);
            var imageRect = (RectTransform)image.transform;
            imageRect.anchorMin = Vector2.zero;
            imageRect.anchorMax = Vector2.one;
            imageRect.offsetMin = imageRect.offsetMax = Vector2.zero;
            var squareFitter = image.AddComponent<AspectRatioFitter>();
            squareFitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            squareFitter.aspectRatio = 1;
            return image.AddComponent<RawImage>();
        }

        private DialogGUILabel AddCaption(Transform layout, int index) {
            var layouts = new Stack<Transform>();
            layouts.Push(layout);
            var caption = new DialogGUILabel(() => $"Cross section: {CrossSectionText(crossSectionSquareMeters)}");
            caption.Create(ref layouts, MapView.OrbitIconsTextSkinDef);
            caption.uiItem.transform.SetSiblingIndex(index);
            return caption;
        }

        private static string CrossSectionText(float? squareMeters) {
            return squareMeters is float value ? $"{WithTwoSignificantDigits(value)} m²" : "unknown";
        }

        private static string WithTwoSignificantDigits(double value) {
            if (value <= 0) {
                return "0";
            }
            var step = Math.Pow(10, Math.Floor(Math.Log10(value)) - 1);
            return (Math.Round(value / step) * step).ToString("0.##########");
        }
    }
}
