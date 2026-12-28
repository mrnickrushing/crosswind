// App Store screenshot: renders the game camera plus the overlay HUD offscreen at an exact size, which the
// Editor Game view can't. Run it through Tools/store-shot.sh, which first sets the Game view to the same aspect so the
// HUD is laid out for it. Two passes: the world with its glow (URP only keeps HDR light for an HDR target), then the HUD
// over that picture, untouched by the grading, as on the phone.
int W = __W__, H = __H__;
var cam = Crosswind.Game.CameraRig.Instance.Cam;
var data = cam.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
var hud = new System.Collections.Generic.List<UnityEngine.Canvas>();
foreach (var c in UnityEngine.Object.FindObjectsByType<UnityEngine.Canvas>(UnityEngine.FindObjectsSortMode.None))
    if (c.isRootCanvas && c.renderMode == UnityEngine.RenderMode.ScreenSpaceOverlay && c.gameObject.activeInHierarchy) hud.Add(c);
var prev = cam.targetTexture;
var prevActive = UnityEngine.RenderTexture.active;
var world = new UnityEngine.RenderTexture(W, H, 24, UnityEngine.RenderTextureFormat.DefaultHDR, UnityEngine.RenderTextureReadWrite.Linear) { antiAliasing = 4 };
var rt = new UnityEngine.RenderTexture(W, H, 24, UnityEngine.RenderTextureFormat.ARGB32, UnityEngine.RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
cam.targetTexture = world;
cam.Render();
var back = new UnityEngine.GameObject("StoreShotBack");
var bc = back.AddComponent<UnityEngine.Canvas>();
bc.renderMode = UnityEngine.RenderMode.ScreenSpaceCamera; bc.worldCamera = cam; bc.planeDistance = cam.nearClipPlane + 0.3f; bc.sortingOrder = 19000;
var pic = new UnityEngine.GameObject("Picture").AddComponent<UnityEngine.UI.RawImage>();
pic.transform.SetParent(back.transform, false); pic.texture = world;
pic.rectTransform.anchorMin = UnityEngine.Vector2.zero; pic.rectTransform.anchorMax = UnityEngine.Vector2.one;
pic.rectTransform.offsetMin = pic.rectTransform.offsetMax = UnityEngine.Vector2.zero;
foreach (var c in hud) { c.renderMode = UnityEngine.RenderMode.ScreenSpaceCamera; c.worldCamera = cam; c.planeDistance = cam.nearClipPlane + 0.2f; c.sortingOrder += 20000; foreach (var l in c.GetComponentsInChildren<UnityEngine.UI.Text>()) l.SetAllDirty(); }   // the lettering at the picture's size
data.renderPostProcessing = false;
cam.targetTexture = rt;
for (int i = 0; i < 2; i++) { UnityEngine.Canvas.ForceUpdateCanvases(); cam.Render(); }
data.renderPostProcessing = true;
UnityEngine.RenderTexture.active = rt;
var tex = new UnityEngine.Texture2D(W, H, UnityEngine.TextureFormat.RGB24, false);
tex.ReadPixels(new UnityEngine.Rect(0, 0, W, H), 0, 0);
tex.Apply();
UnityEngine.RenderTexture.active = prevActive;
cam.targetTexture = prev;
foreach (var c in hud) { c.renderMode = UnityEngine.RenderMode.ScreenSpaceOverlay; c.sortingOrder -= 20000; }
UnityEngine.Object.DestroyImmediate(back);
System.IO.File.WriteAllBytes("__OUT__", tex.EncodeToPNG());
UnityEngine.Object.DestroyImmediate(tex); world.Release(); rt.Release();
return W + "x" + H;
