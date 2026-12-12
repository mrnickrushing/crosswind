using System.Collections.Generic;
using Crosswind.Core;
using UnityEngine;

namespace Crosswind.Game
{
    /// <summary>
    /// The floor map over the hall, lit by a tap on one of the passengers' ratings (and while something is being
    /// placed). For a want: every open cell tinted by whether passengers there have it within reach (green) or not
    /// (red), the cells a new item would bring into reach in gold, and a bar across the front of every gate lounge
    /// that has none in reach (red) or no floor opened in front of it (grey). For the queues: the three parts of the
    /// hall the crowd passes through, the one holding the flow back in red. One mesh of quads a few centimetres over
    /// the floor, rebuilt only when what it shows changes; the red breathes so it is found at a glance.
    /// </summary>
    public sealed class FloorMap : MonoBehaviour
    {
        static FloorMap _instance;
        MeshFilter _mf;
        MeshRenderer _mr;
        Mesh _mesh;

        void OnDestroy()
        {
            if (_mesh != null) Destroy(_mesh);
            if (_mr != null && _mr.sharedMaterial != null) Destroy(_mr.sharedMaterial);    // made for this map alone
        }
        int _key = int.MinValue;

        static readonly Color Reached = new Color(0.25f, 0.85f, 0.45f, 0.42f), Missing = new Color(0.95f, 0.3f, 0.25f, 0.5f), Gained = new Color(1f, 0.82f, 0.25f, 0.7f);
        static readonly Color GateBad = new Color(1f, 0.25f, 0.2f, 0.9f), GateShut = new Color(0.7f, 0.74f, 0.8f, 0.55f), GateGood = new Color(0.3f, 0.9f, 0.5f, 0.75f);
        static readonly Color PartSlow = new Color(1f, 0.28f, 0.22f, 0.55f), PartFine = new Color(0.25f, 0.85f, 0.45f, 0.26f);

        /// <summary>Shows the map for a want (null: hides it), with a ghost item's reach when one is being placed; or,
        /// with <paramref name="queues"/>, the parts of the hall and which of them hold the queues up.</summary>
        public static void Show(Want? want, PlacedAmenity ghost = null, IList<string> queues = null)
        {
            var inside = Interior.Instance;
            if (inside == null) return;
            if (_instance == null || _instance.transform.parent != inside.transform)
            {
                if (!want.HasValue && queues == null) return;
                var go = new GameObject("Floor map");
                go.transform.SetParent(inside.transform, false);
                _instance = go.AddComponent<FloorMap>();
                _instance._mf = go.AddComponent<MeshFilter>();
                var mr = _instance._mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = new Material(Shader.Find("Sprites/Default"));
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
                _instance._mesh = new Mesh { name = "Floor map" };
                _instance._mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                _instance._mf.sharedMesh = _instance._mesh;
            }
            _instance.Set(want, ghost, queues);
        }

        void Set(Want? want, PlacedAmenity ghost, IList<string> queues)
        {
            var s = GameRoot.Sim;
            bool wantOn = want.HasValue && Sim.HasReach(want.Value) && s != null, queuesOn = !wantOn && queues != null && s != null;
            bool on = wantOn || queuesOn;
            if (gameObject.activeSelf != on) gameObject.SetActive(on);
            if (!on) { _key = int.MinValue; return; }
            int key;
            if (queuesOn)
            {
                key = 77 + s.FloorCols * 31 + s.FloorRows * 8191 + s.GateLounges * 13;
                foreach (var p in queues) key = key * 31 + p.GetHashCode();
            }
            else
            {
                key = (int)want.Value * 7 + s.State.terminal.Count * 131 + s.State.bays.Count * 977 + s.FloorCols * 31 + s.FloorRows * 8191 + Mathf.RoundToInt(s.Coverage(want.Value) * 100000) + s.GateLounges * 13;
                if (ghost != null) key = key * 31 + ghost.x * 1000 + ghost.z * 7 + ghost.rot * 3 + 1;
            }
            if (key == _key) return;
            _key = key;
            _verts.Clear(); _colors.Clear(); _tris.Clear();
            if (queuesOn) BuildQueues(queues); else Build(s, want.Value, ghost);
            _mesh.Clear();
            _mesh.SetVertices(_verts); _mesh.SetColors(_colors); _mesh.SetTriangles(_tris, 0);
            _mesh.RecalculateBounds();
        }

        /// <summary>The whole map breathes a little, so red floor is seen even on a busy concourse.</summary>
        void Update()
        {
            if (_mr != null) _mr.sharedMaterial.color = new Color(1, 1, 1, 0.82f + 0.18f * Mathf.Sin(Time.unscaledTime * 3.2f));
        }

        readonly List<Vector3> _verts = new List<Vector3>(); readonly List<Color> _colors = new List<Color>(); readonly List<int> _tris = new List<int>();

        /// <summary>A quad on the floor from (x0, z0) to (x1, z1), in the hall's own space.</summary>
        void Quad(float x0, float z0, float x1, float z1, float y, Color col)
        {
            int i = _verts.Count;
            _verts.Add(new Vector3(x0, y, z0)); _verts.Add(new Vector3(x0, y, z1)); _verts.Add(new Vector3(x1, y, z1)); _verts.Add(new Vector3(x1, y, z0));
            _colors.Add(col); _colors.Add(col); _colors.Add(col); _colors.Add(col);
            _tris.Add(i); _tris.Add(i + 1); _tris.Add(i + 2); _tris.Add(i); _tris.Add(i + 2); _tris.Add(i + 3);
        }

        void Build(Sim s, Want w, PlacedAmenity ghost)
        {
            var inside = Interior.Instance;
            int cols = s.FloorCols, rows = s.FloorRows;
            int gx0 = 0, gz0 = 0, gx1 = -1, gz1 = -1;
            if (ghost != null) s.ReachRect(ghost, w, out gx0, out gz0, out gx1, out gz1);
            float c = Sim.Cell, pad = 0.12f, y = 0.09f;
            var corner = inside.FloorCorner;
            for (int x = 0; x < cols; x++)
                for (int z = 0; z < rows; z++)
                {
                    if (!s.CellOpen(x, z)) continue;
                    bool reached = s.Covered(w, x, z);
                    bool gain = !reached && x >= gx0 && x <= gx1 && z >= gz0 && z <= gz1;
                    var o = corner + new Vector3(x * c + pad, 0, z * c + pad);
                    Quad(o.x, o.z, o.x + c - 2 * pad, o.z + c - 2 * pad, y, gain ? Gained : reached ? Reached : Missing);
                }
            // The gates: a bar across the front of each lounge, so one with nothing in reach is found from across the hall.
            int n = s.GateLounges;
            float z0 = -inside.Length * 0.5f, L = inside.Length, edge = inside.Width * 0.5f - Sim.TerminalBack;
            for (int i = 0; i < n; i++)
            {
                int state = s.GateState(w, i);
                float a = z0 + L * i / n + 0.5f, b = z0 + L * (i + 1) / n - 0.5f;
                Quad(edge + 0.6f, a, edge + (state == Sim.GateUncovered ? 5.6f : 2.2f), b, 0.1f, state == Sim.GateUncovered ? GateBad : state == Sim.GateShut ? GateShut : GateGood);
            }
        }

        /// <summary>Check-in, security and the gates, as strips across the hall: the limiting ones red, the rest green.</summary>
        void BuildQueues(IList<string> slow)
        {
            var inside = Interior.Instance;
            float x0 = -inside.Width * 0.5f, z0 = -inside.Length * 0.5f + 0.6f, z1 = inside.Length * 0.5f - 0.6f, edge = inside.Width * 0.5f - Sim.TerminalBack;
            Quad(x0 + 2f, z0, x0 + 16.4f, z1, 0.1f, slow.Contains("checkin") ? PartSlow : PartFine);
            Quad(x0 + 17f, z0, x0 + Sim.TerminalFront - 0.4f, z1, 0.1f, slow.Contains("security") ? PartSlow : PartFine);
            Quad(edge + 0.4f, z0, inside.Width * 0.5f - 0.6f, z1, 0.1f, slow.Contains("gates") ? PartSlow : PartFine);
        }
    }
}
