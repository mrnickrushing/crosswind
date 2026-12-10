using UnityEngine;

namespace Crosswind.Game
{
    /// <summary>
    /// Frees a mesh made for one object when that object goes. Unity never frees a Mesh made in code by itself, and
    /// every aircraft, service vehicle and rebuilt airport makes new ones: without this a long session kept every
    /// aircraft that ever landed in memory.
    /// </summary>
    public sealed class OwnedMesh : MonoBehaviour
    {
        public Mesh Mesh;

        void OnDestroy() { if (Mesh != null) Destroy(Mesh); }
    }
}
