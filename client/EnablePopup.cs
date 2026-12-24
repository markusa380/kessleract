using System.Collections;
using UnityEngine;

namespace Kessleract {
    [KSPAddon(KSPAddon.Startup.SpaceCentre, false)]
    public class EnablePopup : MonoBehaviour {
        private static readonly Vector2 center = new Vector2(0.5f, 0.5f);

        public IEnumerator Start() {
            yield return new WaitUntil(() => KessleractConfig.Instance != null);
            if (!KessleractConfig.Instance.EnablingAnswered) {
                Show();
            }
        }

        private static void Show() {
            var dialog = new MultiOptionDialog(
                "KessleractEnablePopup",
                "This will activate uploading and downloading vessels from the server,\nas ambient vessels and for rescue contracts.",
                "Do you want to enable Kessleract?",
                HighLogic.UISkin,
                new DialogGUIButton("Yes", () => KessleractConfig.Instance.AnswerEnabling(true), true),
                new DialogGUIButton("No", () => KessleractConfig.Instance.AnswerEnabling(false), true)
            );
            PopupDialog.SpawnPopupDialog(center, center, dialog, persistAcrossScenes: false, HighLogic.UISkin, isModal: false);
        }
    }
}
