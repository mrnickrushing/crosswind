using UnityEngine;

namespace Crosswind.Game
{
    /// <summary>The view over the airport: a three-quarter angle, dragged to pan and pinched (or scrolled) to zoom.</summary>
    public sealed class CameraRig : MonoBehaviour
    {
        public static CameraRig Instance { get; private set; }
        public Camera Cam { get; private set; }

        /// <summary>The point on the ground the camera looks at, and how far back it stands.</summary>
        public Vector3 Focus = new Vector3(6, 0, -40);
        public float Distance = 230f;
        const float MinDistance = 34f, MaxDistance = 700f, InsideMin = 40f, InsideMax = 320f;
        /// <summary>Over the airfield the view is three-quarter; inside it faces the hall square on from the doors, a little steeper, so the hall fills the screen.</summary>
        float Pitch { get { return Angle.HasValue ? Angle.Value.x : Inside ? 55f : Mathf.Lerp(LowPitch, 40f, Near); } }
        /// <summary>Close to an aircraft the camera comes down beside it, as on a console: 0 at the closest, 1 from the usual height up.</summary>
        float Near { get { return Mathf.SmoothStep(0, 1, Mathf.InverseLerp(MinDistance, 210f, _shown)); } }
        const float LowPitch = 14f;
        /// <summary>The lens: long from above, wide down among the aircraft, with the town and the sky behind them. Photo mode and the hall keep the long one.</summary>
        float Lens { get { return Inside || Angle.HasValue ? 22f : Mathf.Lerp(44f, 22f, Near); } }
        static float Yaw { get { return Angle.HasValue ? Angle.Value.y : Inside ? 90f : 128f; } }
        /// <summary>Photo mode's angle (pitch, yaw), eased into; null: the game's own view.</summary>
        public static Vector2? Angle;
        float _pitchShown = 40f, _yawShown = 128f;
        Vector3 _focusV;
        float _shown;

        /// <summary>Looking inside the terminal (the camera sits over <see cref="Interior.Origin"/>) or over the airfield.</summary>
        public static bool Inside { get; private set; }
        Vector3 _outFocus; float _outDistance;

        public void SetInside(bool inside)
        {
            if (inside == Inside) return;
            Inside = inside;
            Cam.fieldOfView = Lens;      // the hall is measured with it
            if (inside) { _outFocus = Focus; _outDistance = Distance; Focus = InsideFocus(); Distance = CloseInside(); }
            else { Focus = _outFocus; Distance = _outDistance; }
            _shown = Distance;
        }

        /// <summary>
        /// How far back the hall fills the screen from wall to wall. On a wide phone that leaves the doors and the far
        /// end of the gate lounges a short drag away; on a tablet the whole hall is in view.
        /// </summary>
        public float FitInside()
        {
            // From the rules, not the hall as last built: it may not have caught up with an upgrade made outside.
            var sim = GameRoot.Sim;
            float across = sim != null ? sim.TerminalLength : 60, deep = sim != null ? sim.TerminalDepth : 66;
            float t = Mathf.Tan(Cam.fieldOfView * 0.5f * Mathf.Deg2Rad), aspect = Mathf.Max(0.5f, Cam.aspect);
            float wide = (across + 3) / (2 * t * aspect), whole = (deep + 4) * Mathf.Sin(Pitch * Mathf.Deg2Rad) / (2 * t);
            // Wall to wall; where that would show less than about two thirds of the hall's depth, a little further back.
            return Mathf.Clamp(wide >= whole ? wide : Mathf.Max(wide, whole * 0.62f), InsideMin, InsideMax);
        }

        /// <summary>
        /// How far back the hall is first seen from: close enough that its shops and people read at a glance, about
        /// about sixty metres of it across the screen, the rest a drag away (pinch out for all of it, see <see cref="FitInside"/>).
        /// </summary>
        public float CloseInside()
        {
            var sim = GameRoot.Sim;
            float across = Mathf.Min(sim != null ? sim.TerminalLength : 60, 64f);
            float t = Mathf.Tan(Cam.fieldOfView * 0.5f * Mathf.Deg2Rad), aspect = Mathf.Max(0.5f, Cam.aspect);
            return Mathf.Clamp(Mathf.Min(across / (2 * t * aspect), FitInside()), InsideMin, InsideMax);
        }

        /// <summary>Where the hall is first seen: the open floor just past security, across the middle of the hall.</summary>
        public static Vector3 InsideFocus()
        {
            float x = Interior.Instance != null ? Interior.Instance.FloorCorner.x : -10;
            return Interior.Origin + new Vector3(x + Core.Sim.FreeBayCols * Core.Sim.BayCols * Core.Sim.Cell * 0.42f, 0, 0);
        }

        public static CameraRig Create()
        {
            var go = new GameObject("Camera");
            var rig = go.AddComponent<CameraRig>();
            rig.Cam = go.AddComponent<Camera>();
            rig.Cam.fieldOfView = 22;
            rig.Cam.nearClipPlane = 1f; rig.Cam.farClipPlane = 2200f;
            rig.Cam.clearFlags = CameraClearFlags.Skybox;
            rig.Cam.backgroundColor = new Color(0.72f, 0.82f, 0.9f);
            go.tag = "MainCamera";
            go.AddComponent<AudioListener>();
            rig._shown = rig.Distance; rig._pitchShown = rig.Pitch; rig._yawShown = Yaw;
            rig.Focus = HomeFocus; rig.Distance = rig._shown = HomeDistance; rig._pitchShown = rig.Pitch;
            rig.Place();
            Instance = rig;
            return rig;
        }

        /// <summary>Drag by screen pixels: the ground moves with the finger.</summary>
        public void Pan(Vector2 pixels)
        {
            Touched = Time.unscaledTime; _home = false;
            float perPixel = 2f * Distance * Mathf.Tan(Cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Screen.height;
            var right = Quaternion.Euler(0, Yaw, 0) * Vector3.right;
            var fwd = Quaternion.Euler(0, Yaw, 0) * Vector3.forward;
            Focus -= right * pixels.x * perPixel + fwd * pixels.y * perPixel / Mathf.Sin(Pitch * Mathf.Deg2Rad);
            if (Inside)
            {
                float half = GameRoot.Sim != null ? GameRoot.Sim.TerminalLength * 0.5f : 40, deep = GameRoot.Sim != null ? GameRoot.Sim.TerminalDepth * 0.5f : 33;
                Focus.x = Mathf.Clamp(Focus.x, Interior.Origin.x - deep, Interior.Origin.x + deep);
                Focus.z = Mathf.Clamp(Focus.z, -half, half);
                return;
            }
            Focus.x = Mathf.Clamp(Focus.x, -90, 110);
            Focus.z = Mathf.Clamp(Focus.z, -140, 140);
        }

        /// <summary>Glides after something (the first aircraft on its way in), whatever the finger does meanwhile.</summary>
        public void Follow(Vector3 at, float distance)
        {
            if (Inside) return;
            float k = 1 - Mathf.Exp(-3f * Time.unscaledDeltaTime);
            Focus = Vector3.Lerp(Focus, new Vector3(at.x, 0, at.z), k); Distance = Mathf.Lerp(Distance, distance, k);
        }
        /// <summary>When the player last moved the view themselves.</summary>
        public static float Touched { get; private set; }
        bool _home;
        /// <summary>Glides back over the stands (after following an aircraft away), unless the player takes the view first.</summary>
        public void GoHome() { _home = !Inside; }
        public void StartAt(Vector3 at, float distance) { _home = false; Focus = new Vector3(at.x, 0, at.z); Distance = _shown = distance; Place(); }
        public static Vector3 HomeFocus { get { return Small ? new Vector3(6, 0, -40) : new Vector3(1, 0, -10); } }
        static bool Small { get { var s = GameRoot.Sim; return s != null && s.Level("stands") <= 2; } } 
        /// <summary>A field with one or two stands is seen from closer by than a whole airport; either way low enough for the town behind it.</summary>
        public static float HomeDistance { get { return Small ? 105f : 135f; } }

        /// <summary>Zoom by a factor (over 1 = closer).</summary>
        public void Zoom(float factor) { Distance = Mathf.Clamp(Distance / Mathf.Max(0.01f, factor), Inside ? InsideMin : MinDistance, Inside ? InsideMax : MaxDistance); Touched = Time.unscaledTime; _home = false; }

        /// <summary>Swings the camera to a point with a little ceremony (a milestone): it glides there and closes in.</summary>
        public void Showcase(Vector3 at, float distance) { Focus = new Vector3(at.x, 0, at.z); Distance = Mathf.Clamp(distance, Inside ? InsideMin : MinDistance, Inside ? InsideMax : MaxDistance); }

        void LateUpdate()
        {
            if (_home)
            {
                Follow(HomeFocus, HomeDistance);
                if (Inside || (Focus - HomeFocus).sqrMagnitude < 1f && Mathf.Abs(Distance - HomeDistance) < 2f) _home = false;
            }
            float k = 1 - Mathf.Exp(-12 * Time.unscaledDeltaTime);
            _shown = Mathf.Lerp(_shown, Distance, k);
            // A change of angle (photo mode) swings round rather than cutting; going in or out of the hall cuts.
            _pitchShown = Mathf.Lerp(_pitchShown, Pitch, Angle.HasValue ? k * 0.5f : 1);
            _yawShown = Mathf.LerpAngle(_yawShown, Yaw, Angle.HasValue ? k * 0.5f : 1);
            Place();
        }

        void Place()
        {
            var rot = Quaternion.Euler(_pitchShown, _yawShown, 0);
            Cam.fieldOfView = Mathf.Lerp(Cam.fieldOfView, Lens, Angle.HasValue ? 0.1f : 1);
            transform.rotation = rot;
            transform.position = Focus - rot * Vector3.forward * _shown;
        }
    }
}
