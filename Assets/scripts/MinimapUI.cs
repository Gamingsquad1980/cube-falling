using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Renders a radar/minimap at the bottom-left of the game screen,
// showing the arena boundaries, active apple locations (red pulsing dots),
// and the snake head position (green dot).
public class MinimapUI : MonoBehaviour
{
    [Header("Minimap Dimensions")]
    [SerializeField] private Vector2 mapSize = new Vector2(160f, 80f); // 2:1 aspect ratio matches 20x10 ground
    [SerializeField] private Vector2 screenOffset = new Vector2(24f, 24f); // offset from bottom-left
    [SerializeField] private float padding = 6f;

    [Header("Colors")]
    [SerializeField] private Color backgroundColor = new Color(0.06f, 0.08f, 0.12f, 0.82f);
    [SerializeField] private Color borderColor = new Color(0.28f, 0.45f, 0.65f, 0.75f);
    [SerializeField] private Color gridColor = new Color(1f, 1f, 1f, 0.06f);
    [SerializeField] private Color appleBlipColor = new Color(1f, 0.22f, 0.22f, 1f);
    [SerializeField] private Color playerBlipColor = new Color(0.2f, 0.95f, 0.35f, 1f);

    [Header("Blip Sizes")]
    [SerializeField] private float appleBlipSize = 10f;
    [SerializeField] private float playerBlipSize = 12f;

    private RectTransform mapContainer;
    private RectTransform appleContainer;
    private RectTransform playerBlipRect;
    private Image playerBlipImage;
    private readonly List<RectTransform> appleBlipPool = new List<RectTransform>();

    private AppleSpawner appleSpawner;
    private playerscript player;
    private Sprite circleSprite;
    private bool initialized;

    private void Start()
    {
        InitializeMinimap();
    }

    private void InitializeMinimap()
    {
        if (initialized) return;

        circleSprite = CreateCircleSprite(32);
        player = FindFirstObjectByType<playerscript>();
        appleSpawner = FindFirstObjectByType<AppleSpawner>();

        Canvas canvas = FindFirstObjectByType<Canvas>();
        if (canvas == null)
        {
            GameObject canvasObj = new GameObject("Canvas");
            canvas = canvasObj.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvasObj.AddComponent<CanvasScaler>();
            canvasObj.AddComponent<GraphicRaycaster>();
        }

        // 1. Root Container (Anchored at Bottom-Left)
        GameObject rootObj = new GameObject("MinimapPanel");
        mapContainer = rootObj.AddComponent<RectTransform>();
        mapContainer.SetParent(canvas.transform, false);
        mapContainer.anchorMin = new Vector2(0f, 0f);
        mapContainer.anchorMax = new Vector2(0f, 0f);
        mapContainer.pivot = new Vector2(0f, 0f);
        mapContainer.anchoredPosition = screenOffset;
        mapContainer.sizeDelta = mapSize;

        // Background Image
        Image bgImage = rootObj.AddComponent<Image>();
        bgImage.color = backgroundColor;

        // Border Outline
        Outline outline = rootObj.AddComponent<Outline>();
        outline.effectColor = borderColor;
        outline.effectDistance = new Vector2(2f, 2f);

        // Center Grid Crosshairs (subtle arena center indicator)
        CreateGridLines();

        // 2. Container for Apple Blips
        GameObject appleContObj = new GameObject("AppleBlips");
        appleContainer = appleContObj.AddComponent<RectTransform>();
        appleContainer.SetParent(mapContainer, false);
        appleContainer.anchorMin = new Vector2(0f, 0f);
        appleContainer.anchorMax = new Vector2(1f, 1f);
        appleContainer.offsetMin = Vector2.zero;
        appleContainer.offsetMax = Vector2.zero;

        // 3. Player Blip (Snake Head)
        GameObject playerObj = new GameObject("PlayerBlip");
        playerBlipRect = playerObj.AddComponent<RectTransform>();
        playerBlipRect.SetParent(mapContainer, false);
        playerBlipRect.sizeDelta = new Vector2(playerBlipSize, playerBlipSize);
        playerBlipImage = playerObj.AddComponent<Image>();
        playerBlipImage.sprite = circleSprite;
        playerBlipImage.color = playerBlipColor;

        // Header / Label
        CreateLabel();

        initialized = true;
    }

    private void CreateGridLines()
    {
        // Horizontal Center Line
        GameObject hLine = new GameObject("Grid_H");
        RectTransform hRect = hLine.AddComponent<RectTransform>();
        hRect.SetParent(mapContainer, false);
        hRect.anchorMin = new Vector2(0f, 0.5f);
        hRect.anchorMax = new Vector2(1f, 0.5f);
        hRect.sizeDelta = new Vector2(0f, 1f);
        Image hImg = hLine.AddComponent<Image>();
        hImg.color = gridColor;

        // Vertical Center Line
        GameObject vLine = new GameObject("Grid_V");
        RectTransform vRect = vLine.AddComponent<RectTransform>();
        vRect.SetParent(mapContainer, false);
        vRect.anchorMin = new Vector2(0.5f, 0f);
        vRect.anchorMax = new Vector2(0.5f, 1f);
        vRect.sizeDelta = new Vector2(1f, 0f);
        Image vImg = vLine.AddComponent<Image>();
        vImg.color = gridColor;
    }

    private void CreateLabel()
    {
        GameObject textObj = new GameObject("MapLabel");
        RectTransform textRect = textObj.AddComponent<RectTransform>();
        textRect.SetParent(mapContainer, false);
        textRect.anchorMin = new Vector2(0f, 1f);
        textRect.anchorMax = new Vector2(0f, 1f);
        textRect.pivot = new Vector2(0f, 1f);
        textRect.anchoredPosition = new Vector2(6f, -4f);
        textRect.sizeDelta = new Vector2(60f, 16f);

        Text text = textObj.AddComponent<Text>();
        text.text = "MAP";
        text.fontSize = 9;
        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (font == null)
        {
            font = Resources.GetBuiltinResource<Font>("Arial.ttf");
        }
        if (font != null)
        {
            text.font = font;
        }
        text.color = new Color(0.6f, 0.75f, 0.9f, 0.7f);
        text.raycastTarget = false;
    }

    private void LateUpdate()
    {
        if (!initialized) return;

        if (appleSpawner == null)
        {
            appleSpawner = AppleSpawner.Instance ?? FindFirstObjectByType<AppleSpawner>();
        }
        if (player == null)
        {
            player = FindFirstObjectByType<playerscript>();
        }

        Vector2 arenaHalf = appleSpawner != null ? appleSpawner.ArenaHalfSize : new Vector2(8.5f, 4f);

        // 1. Update Player Blip
        if (player != null && playerBlipRect != null)
        {
            playerBlipRect.gameObject.SetActive(true);
            playerBlipRect.anchoredPosition = WorldToMinimap(player.transform.position, arenaHalf);
            playerBlipRect.localRotation = Quaternion.Euler(0f, 0f, -player.transform.eulerAngles.y);
        }
        else if (playerBlipRect != null)
        {
            playerBlipRect.gameObject.SetActive(false);
        }

        // 2. Update Apple Blips
        IReadOnlyList<Apple> apples = appleSpawner != null ? appleSpawner.ActiveApples : null;
        int activeCount = apples != null ? apples.Count : 0;

        // Ensure we have enough blips in pool
        while (appleBlipPool.Count < activeCount)
        {
            appleBlipPool.Add(CreateAppleBlip());
        }

        float pulse = 1f + 0.18f * Mathf.Sin(Time.time * 6f);

        for (int i = 0; i < appleBlipPool.Count; i++)
        {
            RectTransform blip = appleBlipPool[i];
            if (i < activeCount && apples[i] != null)
            {
                blip.gameObject.SetActive(true);
                blip.anchoredPosition = WorldToMinimap(apples[i].WorldPosition, arenaHalf);
                blip.localScale = new Vector3(pulse, pulse, 1f);
            }
            else
            {
                blip.gameObject.SetActive(false);
            }
        }
    }

    private Vector2 WorldToMinimap(Vector3 worldPos, Vector2 arenaHalf)
    {
        float normX = Mathf.Clamp01((worldPos.x + arenaHalf.x) / (arenaHalf.x * 2f));
        float normY = Mathf.Clamp01((worldPos.z + arenaHalf.y) / (arenaHalf.y * 2f));

        float innerWidth = mapSize.x - padding * 2f;
        float innerHeight = mapSize.y - padding * 2f;

        float uiX = padding + normX * innerWidth;
        float uiY = padding + normY * innerHeight;

        return new Vector2(uiX, uiY);
    }

    private RectTransform CreateAppleBlip()
    {
        GameObject blipObj = new GameObject("AppleBlip");
        RectTransform rt = blipObj.AddComponent<RectTransform>();
        rt.SetParent(appleContainer, false);
        rt.sizeDelta = new Vector2(appleBlipSize, appleBlipSize);

        Image img = blipObj.AddComponent<Image>();
        img.sprite = circleSprite;
        img.color = appleBlipColor;
        img.raycastTarget = false;

        return rt;
    }

    private static Sprite CreateCircleSprite(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        Color transparent = new Color(0, 0, 0, 0);
        Color white = Color.white;
        float center = (size - 1) * 0.5f;
        float radius = center;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dist = Vector2.Distance(new Vector2(x, y), new Vector2(center, center));
                if (dist <= radius - 1.2f)
                {
                    tex.SetPixel(x, y, white);
                }
                else if (dist <= radius)
                {
                    float alpha = Mathf.Clamp01(1f - (dist - (radius - 1.2f)));
                    tex.SetPixel(x, y, new Color(1, 1, 1, alpha));
                }
                else
                {
                    tex.SetPixel(x, y, transparent);
                }
            }
        }
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
    }
}
