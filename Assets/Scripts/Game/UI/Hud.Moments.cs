using Crosswind.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Crosswind.Game
{
    /// <summary>
    /// Moments worth a photograph (Core/Sim.Moments.cs). The first jet to park at an airport raises a card: TAKE ITS
    /// PHOTO goes to photo mode on that stand with the moment written on the picture's plate. The sale card's LAST
    /// PHOTO does the same for the airport's final departure. Either picture becomes the one the airport is remembered
    /// by, and its note is shown on the airport's line in the hall of fame.
    /// </summary>
    public sealed partial class Hud
    {
        RectTransform _moment;
        float _momentT;
        string _photoCaption, _photoNote;
        System.Action _afterPhoto;

        void OnMoment(string kind, FlightState f)
        {
            if (kind != Sim.MomentFirstJet || TutStep != Tut.Done) return;
            string no = _sim.FlightNo(f), from = Content.Routes[f.route].Destination;
            int stand = f.stand;
            ShowMoment("FIRST JET AT " + _sim.Map.Name.ToUpper(), no + " from " + from + " is the first jet to land here. Its photo goes on this airport's line in the hall of fame.", "TAKE ITS PHOTO", () =>
                MomentPhoto("FIRST JET  ·  " + no, "First jet: " + no + " from " + from, stand >= 0 ? Layout.Stand(stand) : (Vector3?)null, 118, null));
            Sfx.Play("claim", 0.6f);
            Telemetry.Feature("moment", "first_jet");
        }

        void ShowMoment(string title, string body, string button, System.Action act)
        {
            if (_moment != null) Destroy(_moment.gameObject);
            _moment = Ui.ArtImg("Moment", _safe, "panel", Color.white).rectTransform;
            _moment.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 118), new Vector2(980, 150));
            _moment.GetComponent<Image>().raycastTarget = true;
            var bar = Ui.Img("Bar", _moment, Ui.Gold, true).rectTransform;
            bar.anchorMin = new Vector2(0, 0); bar.anchorMax = new Vector2(0, 1); bar.pivot = new Vector2(0, 0.5f); bar.offsetMin = new Vector2(10, 14); bar.offsetMax = new Vector2(18, -14);
            var ic = Ui.Img("Icon", _moment, Ui.Gold); ic.sprite = Ui.Ic("camera"); ic.preserveAspect = true;
            ic.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(36, 0), new Vector2(64, 64));
            var t = Ui.Label("Text", _moment, "<color=#FFC83D>" + title + "</color>\n<size=24><color=#FFFFFFC8>" + body + "</color></size>", 34, Color.white, TextAnchor.MiddleLeft);
            t.rectTransform.Fill(); t.rectTransform.offsetMin = new Vector2(116, 10); t.rectTransform.offsetMax = new Vector2(-330, -10);
            t.resizeTextForBestFit = true; t.resizeTextMinSize = 18; t.resizeTextMaxSize = 34; t.verticalOverflow = VerticalWrapMode.Truncate;
            var go = Ui.Button("Go", _moment, button, Ui.Gold, () => { CloseMoment(); act(); }, 28);
            ((RectTransform)go.transform).Place(new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-70, 0), new Vector2(240, 96));
            go.GetComponentInChildren<Text>().color = Ui.Ink;
            var x = Ui.Button("Close", _moment, "X", new Color(0, 0, 0, 0), CloseMoment, 30);
            ((RectTransform)x.transform).Place(new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-8, 0), new Vector2(56, 96));
            _momentT = 40;
        }

        void CloseMoment() { if (_moment != null) Destroy(_moment.gameObject); _moment = null; }

        /// <summary>Every frame: the card steps aside for sheets and goes by itself after a while.</summary>
        void UpdateMoment()
        {
            if (_moment == null) return;
            if ((_momentT -= Time.unscaledDeltaTime) <= 0) { CloseMoment(); return; }
            bool show = _tab < 0 && !PhotoMode && _confirm == null;
            if (_moment.gameObject.activeSelf != show) _moment.gameObject.SetActive(show);
        }

        /// <summary>
        /// Photo mode for a moment: the airfield, the camera on a spot (null: where it is), the moment's words on the
        /// plate and its note kept with the picture. <paramref name="after"/> runs when photo mode is left.
        /// </summary>
        void MomentPhoto(string caption, string note, Vector3? at, float distance, System.Action after)
        {
            if (CameraRig.Inside) GoInside(false);
            SetPhotoMode(true);
            _photoCaption = caption; _photoNote = note; _afterPhoto = after;
            if (at.HasValue) { CameraRig.Instance.Focus = new Vector3(at.Value.x, 0, at.Value.z); CameraRig.Instance.Distance = distance; }
        }

        /// <summary>The sale card's LAST PHOTO: the final departure, from low beside the runway.</summary>
        void FinalPhoto(MapDef to)
        {
            // The aircraft nearest to leaving, else the end of the runway it would leave from.
            Vector3 at = new Vector3(Layout.RunwayX + 10, 0, Layout.LineUpZ(_sim) + 30);
            if (AirportView.Instance != null)
                foreach (var plane in AirportView.Instance.Planes)
                    if (plane.Flight.phase == Phase.TaxiOut || plane.Flight.phase == Phase.Takeoff) { at = plane.transform.position; break; }
            MomentPhoto("FINAL DEPARTURE  ·  " + _sim.Map.Name.ToUpper(), "The final departure", at, 150, () => ConfirmSell(to));
            Telemetry.Feature("moment", "final_departure");
        }
    }
}
