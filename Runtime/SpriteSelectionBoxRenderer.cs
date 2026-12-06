using UnityEngine;

namespace MUD.Modules.SelectionBox.Render.SpriteRendererBackend
{
    /// <summary>
    /// Thin <see cref="SpriteRenderer"/> adapter: a fill sprite + a ring outline sprite (9-sliced).
    /// Correct ordering (fill behind outline). Stroke width is best-effort; use the shader/URP backend for pixel-perfect stroke.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("MUD/SelectionBox/SpriteRenderer Selection Box Renderer")]
    public sealed class SpriteSelectionBoxRenderer : MonoBehaviour, ISelectionBoxRenderer, IWorldRectCapable, IScreenOverlayCapable, ISpriteLayeredCapable, INineSliceCapable, IStyleCapable
    {
        [SerializeField] private Camera targetCamera;
        [SerializeField] private float worldY = 0f;
        [SerializeField] private float screenDistance = 10f;
        [SerializeField] private SpriteRenderer fillRenderer;
        [SerializeField] private SpriteRenderer outlineRenderer;
        [SerializeField] private Sprite defaultSprite;

        private const SelectionBoxFeature Features =
            SelectionBoxFeature.Screen | SelectionBoxFeature.WorldXZ |
            SelectionBoxFeature.Fill | SelectionBoxFeature.Stroke |
            SelectionBoxFeature.Layering | SelectionBoxFeature.NineSlice;

        private SelectionBoxSnapshot _snapshot;
        private bool _visible;
        private SelectionBoxLayering _layering = SelectionBoxLayering.Default;
        private Sprite _ringSprite;
        private Texture2D _ringTex;
        private Sprite _nineSliceSprite;
        private Vector4 _nineSliceBorder;
        private Camera _cachedMainCamera;

        public bool IsSupported => fillRenderer != null && outlineRenderer != null;
        public bool IsVisible => _visible;
        public bool Supports(SelectionBoxFeature feature) => (Features & feature) == feature;

        private Camera Cam => targetCamera != null ? targetCamera : (_cachedMainCamera != null ? _cachedMainCamera : (_cachedMainCamera = Camera.main));

        private void Awake() { EnsureRenderers(); ApplyVisibility(); }

        private void OnDestroy()
        {
            if (_ringSprite != null) Destroy(_ringSprite);
            if (_ringTex != null) Destroy(_ringTex);
        }

        public void ConfigureWorld(Camera worldCamera, float worldY = 0f) { targetCamera = worldCamera; _cachedMainCamera = null; this.worldY = worldY; }
        public void ConfigureScreenOverlay(Canvas canvas)
        {
            if (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay && canvas.worldCamera != null)
            { targetCamera = canvas.worldCamera; _cachedMainCamera = null; }
        }

        public void SetLayering(SelectionBoxLayering layering) { _layering = layering; ApplyLayering(); }

        public void SetNineSlice(Sprite sprite, Vector4 border)
        {
            _nineSliceSprite = sprite;
            _nineSliceBorder = border;
            EnsureRenderers();
            if (outlineRenderer != null)
            {
                outlineRenderer.sprite = sprite != null ? sprite : _ringSprite;
                outlineRenderer.drawMode = SpriteDrawMode.Sliced;
            }
        }

        public void SetStyle(SelectionBoxStyle style) { _snapshot.Style = style; ApplyVisuals(); }
        public void SetVisible(bool visible) { _visible = visible; ApplyVisibility(); }

        public void Apply(in SelectionBoxSnapshot snapshot)
        {
            _snapshot = snapshot;
            _visible = snapshot.IsVisible;
            _layering = snapshot.Layering;
            EnsureRenderers();
            ApplyLayering();
            ApplyVisibility();
            if (!_visible) return;
            ApplyTransform();
            ApplyVisuals();
        }

        public void Dispose() { if (this != null) Destroy(gameObject); }

        private void EnsureRenderers()
        {
            if (fillRenderer == null) fillRenderer = Create("Fill", 0);
            if (outlineRenderer == null) outlineRenderer = Create("Outline", 1);
            if (defaultSprite == null) defaultSprite = MakeWhiteSprite();
            if (_ringSprite == null) _ringSprite = MakeRingSprite();

            if (fillRenderer.sprite == null) { fillRenderer.sprite = defaultSprite; fillRenderer.drawMode = SpriteDrawMode.Sliced; }
            if (outlineRenderer.sprite == null) { outlineRenderer.sprite = _nineSliceSprite != null ? _nineSliceSprite : _ringSprite; outlineRenderer.drawMode = SpriteDrawMode.Sliced; }
        }

        private SpriteRenderer Create(string name, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.drawMode = SpriteDrawMode.Sliced;
            sr.sortingOrder = order;
            sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            sr.receiveShadows = false;
            return sr;
        }

        private void ApplyVisibility()
        {
            bool fillOn = _visible && _snapshot.Style.FillEnabled;
            bool strokeOn = _visible && _snapshot.Style.StrokeEnabled;
            if (fillRenderer != null) fillRenderer.enabled = fillOn;
            if (outlineRenderer != null) outlineRenderer.enabled = strokeOn;
        }

        private void ApplyLayering()
        {
            if (fillRenderer != null)
            {
                fillRenderer.sortingLayerID = _layering.Fill.SortingLayerId;
                fillRenderer.sortingOrder = _layering.Fill.SortingOrder;
            }
            if (outlineRenderer != null)
            {
                outlineRenderer.sortingLayerID = _layering.Outline.SortingLayerId;
                outlineRenderer.sortingOrder = _layering.Outline.SortingOrder + 1; // stroke over fill
            }
        }

        private void ApplyTransform()
        {
            var cam = Cam;
            var rect = _snapshot.Rect.Rect;
            Rect world;
            float worldX = worldY;
            bool xz = _snapshot.Rect.Space == SelectionBoxSpace.WorldXZ;

            if (xz)
            {
                world = rect;
            }
            else
            {
                if (cam == null) return;
                var bl = cam.ScreenToWorldPoint(new Vector3(rect.xMin, rect.yMin, screenDistance));
                var tr = cam.ScreenToWorldPoint(new Vector3(rect.xMax, rect.yMax, screenDistance));
                world = Rect.MinMaxRect(Mathf.Min(bl.x, tr.x), Mathf.Min(bl.y, tr.y), Mathf.Max(bl.x, tr.x), Mathf.Max(bl.y, tr.y));
            }

            float sizeX = Mathf.Max(SelectionBoxRenderMath.MinSize, world.width);
            float sizeY = Mathf.Max(SelectionBoxRenderMath.MinSize, world.height);

            if (xz)
            {
                transform.position = new Vector3(world.center.x, worldX + _layering.Outline.ZOffset, world.center.y);
                transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            }
            else
            {
                transform.position = new Vector3(world.center.x, world.center.y, worldX);
                transform.rotation = cam != null ? Quaternion.LookRotation(cam.transform.forward, cam.transform.up) : Quaternion.identity;
            }

            // flatten to XZ for worldXZ, stay in local XY for screen
            if (xz) SetSize(sizeX, sizeY);
            else SetSize(sizeX, sizeY);
        }

        private void SetSize(float w, float h)
        {
            var size = new Vector2(w, h);
            if (fillRenderer != null) fillRenderer.size = size;
            if (outlineRenderer != null) outlineRenderer.size = size;
        }

        private void ApplyVisuals()
        {
            var style = _snapshot.Style;
            float opacity = SelectionBoxRenderMath.ResolveOpacity(style);
            if (fillRenderer != null) fillRenderer.color = SelectionBoxRenderMath.WithOpacity(style.FillColor, opacity);
            if (outlineRenderer != null) outlineRenderer.color = SelectionBoxRenderMath.WithOpacity(style.StrokeColor, opacity);
        }

        private static Sprite MakeWhiteSprite()
        {
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            tex.SetPixels(new[] { Color.white, Color.white, Color.white, Color.white });
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, 2, 2), new Vector2(0.5f, 0.5f), 1f, 0, SpriteMeshType.FullRect, new Vector4(1, 1, 1, 1));
        }

        // transparent center + 1px white border; sliced border keeps stroke inside
        private Sprite MakeRingSprite()
        {
            const int B = 2;
            int size = B * 2 + 1;
            _ringTex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point, hideFlags = HideFlags.HideAndDontSave };
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    bool border = x < B || x >= size - B || y < B || y >= size - B;
                    _ringTex.SetPixel(x, y, border ? Color.white : Color.clear);
                }
            _ringTex.Apply();
            return Sprite.Create(_ringTex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(B, B, B, B));
        }
    }
}

