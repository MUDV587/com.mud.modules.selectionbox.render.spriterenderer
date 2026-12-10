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

        private static readonly Sprite RingSprite = MakeRingSprite();

        private SelectionBoxSnapshot _snapshot;
        private bool _visible;
        private SelectionBoxLayering _layering = SelectionBoxLayering.Default;
        private Sprite _nineSliceSprite;
        private Vector4 _nineSliceBorder;

        public bool IsSupported => true;
        public bool IsVisible => _visible;
        public bool Supports(SelectionBoxFeature feature) => (Features & feature) == feature;

        public void ConfigureWorld(Camera worldCamera, float worldY = 0f) { targetCamera = worldCamera; this.worldY = worldY; }
        public void ConfigureScreenOverlay(Canvas canvas)
        {
            if (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay && canvas.worldCamera != null)
            { targetCamera = canvas.worldCamera; }
        }

        public void SetLayering(SelectionBoxLayering layering) { _layering = layering; ApplyLayering(); }

        public void SetNineSlice(Sprite sprite, Vector4 border)
        {
            _nineSliceSprite = sprite;
            _nineSliceBorder = border;
            outlineRenderer.sprite = sprite != null ? sprite : RingSprite;
            outlineRenderer.drawMode = SpriteDrawMode.Sliced;
        }

        public void SetStyle(SelectionBoxStyle style) { _snapshot.Style = style; ApplyVisuals(); }
        public void SetVisible(bool visible) { _visible = visible; ApplyVisibility(); }

        public void Apply(in SelectionBoxSnapshot snapshot)
        {
            _snapshot = snapshot;
            _visible = snapshot.IsVisible;
            _layering = snapshot.Layering;
            ApplyLayering();
            ApplyVisibility();
            if (!_visible) return;
            ApplyTransform();
            ApplyVisuals();
        }

        public void Dispose() { if (this != null) Destroy(gameObject); }

        private void ApplyVisibility()
        {
            fillRenderer.enabled = _visible && _snapshot.Style.FillEnabled;
            outlineRenderer.enabled = _visible && _snapshot.Style.StrokeEnabled;
        }

        private void ApplyLayering()
        {
            fillRenderer.sortingLayerID = _layering.Fill.SortingLayerId;
            fillRenderer.sortingOrder = _layering.Fill.SortingOrder;
            outlineRenderer.sortingLayerID = _layering.Outline.SortingLayerId;
            outlineRenderer.sortingOrder = _layering.Outline.SortingOrder + 1; // stroke over fill
        }

        private void ApplyTransform()
        {
            var cam = targetCamera;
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
                transform.rotation = Quaternion.LookRotation(cam.transform.forward, cam.transform.up);
            }

            SetSize(sizeX, sizeY);
        }

        private void SetSize(float w, float h)
        {
            var size = new Vector2(w, h);
            fillRenderer.size = size;
            outlineRenderer.size = size;
        }

        private void ApplyVisuals()
        {
            var style = _snapshot.Style;
            float opacity = SelectionBoxRenderMath.ResolveOpacity(style);
            fillRenderer.color = SelectionBoxRenderMath.WithOpacity(style.FillColor, opacity);
            outlineRenderer.color = SelectionBoxRenderMath.WithOpacity(style.StrokeColor, opacity);
        }

        // transparent center + white border; sliced border keeps stroke inside
        private static Sprite MakeRingSprite()
        {
            const int B = 2;
            int size = B * 2 + 1;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point, hideFlags = HideFlags.HideAndDontSave };
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    bool border = x < B || x >= size - B || y < B || y >= size - B;
                    tex.SetPixel(x, y, border ? Color.white : Color.clear);
                }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(B, B, B, B));
        }
    }
}


