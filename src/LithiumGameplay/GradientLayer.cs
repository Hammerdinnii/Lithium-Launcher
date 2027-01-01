using RRUI;
using RRUI.Theme;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace LithiumGameplay;

internal sealed class GradientLayer
{
    private const string LayerName = "Lithium UI gradient";
    private const float PageWidth = 1500f;
    private const float PageHeight = 800f;
    private const float SolidAlpha = 0.99f;

    private readonly Dictionary<int, (GameObject Layer, RectTransform? Page)> _layers = new();
    private readonly List<Graphic> _hidden = new();
    private Texture2D? _texture;
    private Sprite? _sprite;
    private MenuColors? _colors;

    public void Paint(MenuColors colors)
    {
        _colors = colors;
        var pixels = GradientImage.Pixels(colors.Start, colors.End, colors.Direction ?? default);
        _texture = new Texture2D(GradientImage.Size, GradientImage.Size, TextureFormat.RGBA32, false)
        {
            name = LayerName,
            hideFlags = HideFlags.HideAndDontSave,
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };
        _texture.SetPixels(pixels.Select(ThemePalette.To).ToArray());
        _texture.Apply(false, true);
        _sprite = Sprite.Create(_texture, new Rect(0f, 0f, GradientImage.Size, GradientImage.Size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
        _sprite.name = LayerName;
        _sprite.hideFlags = HideFlags.HideAndDontSave;
    }

    public void AddTo(PaletteTheme root)
    {
        if (_sprite == null || _colors is not { } colors)
        {
            return;
        }

        var hasGradient = colors.Direction is not null;
        foreach (var surface in root.GetComponentsInChildren<SurfaceTheme>())
        {
            if (surface.color != NGBJAKFDFHA.PrimarySolid || _layers.ContainsKey(surface.GetInstanceID()) || surface.image is not { } image || image == null || !image.enabled)
            {
                continue;
            }

            var area = surface.GetComponent<RectTransform>();
            if (area.rect.width < PageWidth)
            {
                continue;
            }

            if (area.rect.height >= PageHeight)
            {
                if (!hasGradient)
                {
                    continue;
                }

                _layers[surface.GetInstanceID()] = (Create(area, area.rect.size), null);
            }
            else if (surface.GetComponent<Mask>() != null)
            {
                if (!colors.IsLight && FindPage(area) is { } page)
                {
                    _layers[surface.GetInstanceID()] = (Create(area, page.rect.size), page);
                }
            }
            else if (hasGradient && surface.gradient != null && IsFade(surface.gradient.gradient))
            {
                Hide(image);
            }
        }

        Align();
    }

    public void Hide(Graphic graphic)
    {
        graphic.enabled = false;
        _hidden.Add(graphic);
    }

    public void Align()
    {
        foreach (var (layer, page) in _layers.Values)
        {
            if (page is not null && layer != null && page != null)
            {
                layer.transform.position = page.TransformPoint(page.rect.center);
            }
        }
    }

    public void Forget()
    {
        foreach (var surface in _layers.Where(entry => entry.Value.Layer == null).Select(entry => entry.Key).ToArray())
        {
            _layers.Remove(surface);
        }

        _hidden.RemoveAll(graphic => graphic == null);
    }

    public void Clear()
    {
        foreach (var (layer, _) in _layers.Values)
        {
            if (layer != null)
            {
                Object.DestroyImmediate(layer);
            }
        }

        foreach (var graphic in _hidden)
        {
            if (graphic != null)
            {
                graphic.enabled = true;
            }
        }

        _layers.Clear();
        _hidden.Clear();
        Destroy(_sprite);
        Destroy(_texture);
        (_sprite, _texture, _colors) = (null, null, null);
    }

    private static void Destroy(Object? created)
    {
        if (created != null)
        {
            Object.DestroyImmediate(created);
        }
    }

    private static bool IsFade(Gradient gradient) => gradient.alphaKeys.Any(key => key.alpha < SolidAlpha);

    private static RectTransform? FindPage(Transform part)
    {
        for (var parent = part.parent; parent != null; parent = parent.parent)
        {
            if (parent.GetComponent<SurfaceTheme>() is { } surface && surface != null && surface.color == NGBJAKFDFHA.PrimarySolid
                && parent.TryCast<RectTransform>() is { } area && area.rect.width >= PageWidth && area.rect.height >= PageHeight)
            {
                return area;
            }
        }

        return null;
    }

    private GameObject Create(RectTransform parent, Vector2 size)
    {
        var layer = new GameObject(LayerName) { layer = parent.gameObject.layer };
        var area = layer.AddComponent<RectTransform>();
        area.SetParent(parent, false);
        area.SetAsFirstSibling();
        if (size == parent.rect.size)
        {
            (area.anchorMin, area.anchorMax) = (Vector2.zero, Vector2.one);
            (area.offsetMin, area.offsetMax) = (Vector2.zero, Vector2.zero);
        }
        else
        {
            area.sizeDelta = size;
        }

        layer.AddComponent<LayoutElement>().ignoreLayout = true;
        var image = layer.AddComponent<Image>();
        image.raycastTarget = false;
        image.sprite = _sprite;
        if (parent.GetComponent<RoundedCorners>() is { } corners && corners != null)
        {
            var own = layer.AddComponent<RoundedCorners>();
            own.radius = corners.radius;
            own.customCorners = corners.customCorners;
        }

        return layer;
    }
}
