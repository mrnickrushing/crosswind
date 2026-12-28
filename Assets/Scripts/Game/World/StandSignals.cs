using System.Collections.Generic;
using Crosswind.Core;
using UnityEngine;

namespace Crosswind.Game
{
    /// <summary>
    /// What the apron says at a glance, in lights that carry through night, rain, fog and snow (unlit, drawn after
    /// the weather): a bar across the head of every stand in the colour of the job it wants next, with that job's
    /// symbol on a disc beside it (breathing while it waits for a crew to be sent, steady while one is on its way or
    /// at work, green when the aircraft only has to board and go, dark when the stand is empty); the amber guard
    /// lights that flash either side of the runway's two holding points; and the pool of light under every working
    /// vehicle in its department's colour (<see cref="Halo"/>).
    /// </summary>
    public sealed class StandSignals : MonoBehaviour
    {
        sealed class Signal { public Transform Post; public SpriteRenderer Bar, Glow, Disc, Icon; }

        readonly List<Signal> _signals = new List<Signal>();
        readonly List<SpriteRenderer> _guards = new List<SpriteRenderer>();
        string _key; float _keyIn;
        Transform _cam;

        static Sprite _square, _disc, _glow;
        static readonly Dictionary<string, Sprite> _icons = new Dictionary<string, Sprite>();
        static readonly Color Ready = new Color(0.3f, 0.92f, 0.5f), Off = new Color(0.16f, 0.19f, 0.23f, 0.7f), Guard = new Color(1f, 0.72f, 0.1f);

        public static StandSignals Create(Transform parent)
        {
            var go = new GameObject("Stand signals");
            go.transform.SetParent(parent, false);
            return go.AddComponent<StandSignals>();
        }

        public static Color Tint(Service s)
        {
            switch (s)
            {
                case Service.Fuel: return Palette.Fuel;
                case Service.Baggage: return Palette.Baggage;
                case Service.Catering: return Palette.Catering;
                case Service.Pushback: return Palette.Pushback;
                case Service.Deice: return Palette.Deice;
                default: return Palette.Cleaning;
            }
        }

        static string IconName(Service s)
        {
            switch (s)
            {
                case Service.Fuel: return "fuel";
                case Service.Baggage: return "baggage";
                case Service.Catering: return "catering";
                case Service.Pushback: return "pushback";
                case Service.Deice: return "deice";
                default: return "cleaning";
            }
        }

        static Sprite Square
        {
            get
            {
                if (_square != null) return _square;
                var t = new Texture2D(4, 4, TextureFormat.RGBA32, false); var px = new Color32[16];
                for (int i = 0; i < 16; i++) px[i] = new Color32(255, 255, 255, 255);
                t.SetPixels32(px); t.Apply();
                return _square = Sprite.Create(t, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4);
            }
        }

        /// <summary>A filled circle with a soft edge, one unit across.</summary>
        static Sprite Disc
        {
            get
            {
                if (_disc != null) return _disc;
                const int n = 96; var t = new Texture2D(n, n, TextureFormat.RGBA32, true); var px = new Color32[n * n];
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float d = Mathf.Sqrt((x - n * 0.5f + 0.5f) * (x - n * 0.5f + 0.5f) + (y - n * 0.5f + 0.5f) * (y - n * 0.5f + 0.5f));
                        px[y * n + x] = new Color32(255, 255, 255, (byte)(255 * Mathf.Clamp01((n * 0.5f - 1 - d) / 1.5f)));
                    }
                t.SetPixels32(px); t.Apply(); t.wrapMode = TextureWrapMode.Clamp;
                return _disc = Sprite.Create(t, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), n);
            }
        }

        /// <summary>The painted soft glow, one unit across (a disc when the art is missing).</summary>
        public static Sprite GlowSprite
        {
            get
            {
                if (_glow != null) return _glow;
                var t = Resources.Load<Texture2D>("UI/Fx/glow");
                return _glow = t != null ? Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), t.width) : Disc;
            }
        }

        static Sprite Icon(string name)
        {
            Sprite s;
            if (_icons.TryGetValue(name, out s)) return s;
            var t = Resources.Load<Texture2D>("UI/Ic/" + name);
            s = t != null ? Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), Mathf.Max(t.width, t.height)) : null;
            _icons[name] = s;
            return s;
        }

        static SpriteRenderer Make(string name, Transform parent, Sprite sprite, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var r = go.AddComponent<SpriteRenderer>();
            r.sprite = sprite; r.sortingOrder = order;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            return r;
        }

        void Rebuild(Sim s)
        {
            for (int i = transform.childCount - 1; i >= 0; i--) Destroy(transform.GetChild(i).gameObject);
            _signals.Clear(); _guards.Clear();
            for (int i = 0; i < s.StandCount; i++)
            {
                var p = Layout.Stand(i);
                var g = new Signal();
                // The bar lies across the head of the stand, between the nose and the service road.
                g.Glow = Make("Glow " + (i + 1), transform, GlowSprite, 1);
                g.Glow.transform.localPosition = new Vector3(p.x + 5.3f, 0.07f, p.z); g.Glow.transform.localRotation = Quaternion.Euler(90, 0, 0); g.Glow.transform.localScale = new Vector3(5.5f, 17f, 1);
                g.Bar = Make("Bar " + (i + 1), transform, Square, 2);
                g.Bar.transform.localPosition = new Vector3(p.x + 5.3f, 0.09f, p.z); g.Bar.transform.localRotation = Quaternion.Euler(90, 0, 0); g.Bar.transform.localScale = new Vector3(0.75f, 10.6f, 1);
                // The symbol stands on a short post at the bar's end and always faces the camera.
                var post = new GameObject("Post " + (i + 1)).transform;
                post.SetParent(transform, false); post.localPosition = new Vector3(p.x + 5.3f, 3.1f, p.z + 6.9f);
                g.Post = post;
                var rim = Make("Rim", post, Disc, 3); rim.color = new Color(0.05f, 0.07f, 0.1f, 0.95f); rim.transform.localScale = Vector3.one * 4.0f;
                g.Disc = Make("Disc", post, Disc, 4); g.Disc.transform.localScale = Vector3.one * 3.5f;
                g.Icon = Make("Icon", post, null, 5); g.Icon.transform.localScale = Vector3.one * 2.3f;
                _signals.Add(g);
            }
            // Guard lights: a pair either side of each holding point, flashing in turn.
            float w = Layout.RunwayWidth(s), x = Layout.RunwayX + w * 0.5f + 2.6f;
            foreach (float z in new[] { Layout.LineUpZ(s), Layout.ExitZ(s) })
                foreach (float side in new[] { -1f, 1f })
                    for (int k = 0; k < 2; k++)
                    {
                        var lamp = Make("Guard", transform, GlowSprite, 6);
                        lamp.transform.localPosition = new Vector3(x + 0.2f, 1.25f, z + side * (HoldHalf(s) + 0.9f) + (k == 0 ? -0.32f : 0.32f));
                        lamp.transform.localScale = Vector3.one * 2.4f; lamp.color = Guard;
                        _guards.Add(lamp);
                    }
        }

        /// <summary>Half the width of the taxiway where it meets the runway (as AirportView lays it).</summary>
        public static float HoldHalf(Sim s) { return (4.5f + Mathf.Min(6, s.Level("taxiways")) * 0.35f) * 0.5f; }

        void LateUpdate()
        {
            var s = GameRoot.Sim;
            if (s == null) return;
            if ((_keyIn -= Time.unscaledDeltaTime) <= 0)
            {
            _keyIn = 0.25f;
            string key = s.StandCount + "|" + s.Level("runway") + "|" + s.Level("taxiways") + "|" + s.State.map;
            if (key != _key) { _key = key; Rebuild(s); }
            }
            if (_cam == null && Camera.main != null) _cam = Camera.main.transform;
            float beat = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 5.2f);
            for (int i = 0; i < _signals.Count; i++)
            {
                var g = _signals[i];
                if (_cam != null) g.Post.rotation = _cam.rotation;
                Service svc; int state = StateOf(s, i, out svc);
                bool on = state != 0;
                var tint = state == 3 ? Ready : on ? Tint(svc) : Off;
                float a = state == 1 ? 0.55f + 0.45f * beat : state == 2 ? 0.8f : state == 3 ? 0.9f : 1f;
                g.Bar.color = on ? new Color(tint.r, tint.g, tint.b, a) : Off;
                g.Glow.color = new Color(tint.r, tint.g, tint.b, state == 1 ? 0.25f + 0.4f * beat : on ? 0.22f : 0f);
                if (g.Post.gameObject.activeSelf != on) g.Post.gameObject.SetActive(on);
                if (!on) continue;
                g.Disc.color = state == 2 ? Color.Lerp(tint, new Color(0.1f, 0.12f, 0.16f), 0.45f) : tint;
                g.Post.localScale = Vector3.one * (state == 1 ? 1f + 0.12f * beat : 0.86f);
                var icon = Icon(state == 3 ? "plane" : IconName(svc));
                if (g.Icon.sprite != icon) g.Icon.sprite = icon;
                g.Icon.color = state == 2 ? new Color(1, 1, 1, 0.8f) : Color.white;
            }
            bool flip = Mathf.Repeat(Time.unscaledTime * 1.6f, 1f) < 0.5f;
            for (int i = 0; i < _guards.Count; i++) { var c = Guard; c.a = (i % 2 == 0) == flip ? 1f : 0.12f; _guards[i].color = c; }
        }

        /// <summary>
        /// What a stand's signal shows: 0 nothing (empty), 1 this job is waiting for somebody to send a crew, 2 this
        /// job is in hand (a crew on its way or at work, on the dispatcher's list, a manager's to send, or still to
        /// come), 3 nothing left but to board and go.
        /// </summary>
        public static int StateOf(Sim s, int stand, out Service svc)
        {
            svc = Service.Fuel;
            FlightState f = null;
            foreach (var x in s.State.flights) if (x.stand == stand && x.phase >= Phase.TaxiIn && x.phase <= Phase.Board) { f = x; break; }
            if (f == null) return 0;
            // Waiting on the player first: of the jobs wanted this moment, the first nobody has in hand.
            var up = s.Upcoming(f);
            foreach (var u in up) if (s.WantedNow(f, u) && !s.Ordered(f, u) && !s.Managed(f, u)) { svc = u; return 1; }
            var busy = f.jobs.Find(j => j.dispatched && !j.done);
            if (busy != null) { svc = busy.service; return 2; }
            if (up.Count > 0) { svc = up[0]; return 2; }
            return 3;
        }
    }

    /// <summary>The pool of light under a working vehicle, in its department's colour: it breathes, so a crew at work is
    /// picked out from the default camera height by movement as much as by shape.</summary>
    public sealed class Halo : MonoBehaviour
    {
        SpriteRenderer _r; Color _tint; float _phase;

        public static void Under(GameObject vehicle, Service s, float size)
        {
            var go = new GameObject("Halo");
            go.transform.SetParent(vehicle.transform, false);
            go.transform.localPosition = new Vector3(0, 0.04f, 0); go.transform.localRotation = Quaternion.Euler(90, 0, 0); go.transform.localScale = new Vector3(size, size, 1);
            var h = go.AddComponent<Halo>();
            h._r = go.AddComponent<SpriteRenderer>(); h._r.sprite = StandSignals.GlowSprite; h._r.sortingOrder = 1;
            h._r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; h._r.receiveShadows = false;
            h._tint = StandSignals.Tint(s); h._phase = (int)s * 0.9f;
        }

        void Update() { _r.color = new Color(_tint.r, _tint.g, _tint.b, 0.5f + 0.3f * Mathf.Sin(Time.unscaledTime * 4.2f + _phase)); }
    }
}
