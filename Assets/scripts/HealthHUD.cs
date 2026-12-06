using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Minecraft-style health bar in the top-left corner: a row of 10 pixel-art hearts
// (each heart = 2 health, so half hearts show odd values). Hearts shake when health is low
// and flash when you get hurt. Also shows a red screen flash on damage and a
// "You Died!" screen with your score; press R (or click Respawn) to play again.
public class HealthHUD : MonoBehaviour
{
    public static HealthHUD Instance { get; private set; }

    [SerializeField] private Vector2 screenOffset = new Vector2(28f, -26f);
    [SerializeField] private float heartSize = 40f;
    [SerializeField] private float heartSpacing = 4f;

    private const int HeartCount = playerscript.MaxHealth / 2;

    private playerscript player;
    private readonly List<Image> hearts = new List<Image>();
    private readonly List<RectTransform> heartRects = new List<RectTransform>();
    private Sprite fullHeart, halfHeart, emptyHeart, flashHeart;
    private Image damageFlash;
    private GameObject gameOverPanel;
    private TMP_Text gameOverStats;
    private float lastDamageTime = -100f;
    private int shownHealth = -1;

    private void Awake()
    {
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Start()
    {
        player = FindFirstObjectByType<playerscript>();
        Canvas canvas = FindFirstObjectByType<Canvas>();
        if (canvas == null)
        {
            GameObject canvasObject = new GameObject("Canvas");
            canvas = canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            CanvasScaler scaler = canvasObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasObject.AddComponent<GraphicRaycaster>();
        }

        fullHeart = MakeHeartSprite(HeartFill.Full, false);
        halfHeart = MakeHeartSprite(HeartFill.Half, false);
        emptyHeart = MakeHeartSprite(HeartFill.Empty, false);
        flashHeart = MakeHeartSprite(HeartFill.Full, true);

        BuildDamageFlash(canvas.transform); // behind everything else
        BuildHeartBar(canvas.transform);
        BuildGameOver(canvas.transform);
    }

    // ---------------------------------------------------------------- Building the UI

    private void BuildHeartBar(Transform canvas)
    {
        RectTransform panel = NewRect("HealthBar", canvas);
        panel.anchorMin = panel.anchorMax = new Vector2(0f, 1f);
        panel.pivot = new Vector2(0f, 1f);
        panel.anchoredPosition = screenOffset;
        float width = HeartCount * heartSize + (HeartCount - 1) * heartSpacing + 24f;
        panel.sizeDelta = new Vector2(width, heartSize + 52f);
        Image background = panel.gameObject.AddComponent<Image>();
        background.color = new Color(0f, 0f, 0f, 0.35f);
        background.raycastTarget = false;

        TMP_Text label = NewText("Label", panel, "HEALTH", 22f, TextAlignmentOptions.TopLeft);
        RectTransform labelRect = label.rectTransform;
        labelRect.anchorMin = labelRect.anchorMax = new Vector2(0f, 1f);
        labelRect.pivot = new Vector2(0f, 1f);
        labelRect.anchoredPosition = new Vector2(12f, -6f);
        labelRect.sizeDelta = new Vector2(300f, 30f);
        label.color = new Color(1f, 0.85f, 0.85f);

        for (int i = 0; i < HeartCount; i++)
        {
            RectTransform rect = NewRect($"Heart{i + 1}", panel);
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.sizeDelta = new Vector2(heartSize, heartSize);
            rect.anchoredPosition = HeartPosition(i);
            Image image = rect.gameObject.AddComponent<Image>();
            image.sprite = fullHeart;
            image.raycastTarget = false;
            hearts.Add(image);
            heartRects.Add(rect);
        }
    }

    private Vector2 HeartPosition(int index) => new Vector2(12f + index * (heartSize + heartSpacing), -38f);

    private void BuildDamageFlash(Transform canvas)
    {
        RectTransform rect = NewRect("DamageFlash", canvas);
        Stretch(rect);
        rect.SetAsFirstSibling();
        damageFlash = rect.gameObject.AddComponent<Image>();
        damageFlash.color = new Color(0.9f, 0f, 0f, 0f);
        damageFlash.raycastTarget = false;
    }

    private void BuildGameOver(Transform canvas)
    {
        RectTransform panel = NewRect("GameOver", canvas);
        Stretch(panel);
        Image dim = panel.gameObject.AddComponent<Image>();
        dim.color = new Color(0.45f, 0f, 0f, 0.6f);
        gameOverPanel = panel.gameObject;

        TMP_Text title = NewText("Title", panel, "You Died!", 120f, TextAlignmentOptions.Center);
        title.rectTransform.anchoredPosition = new Vector2(0f, 150f);
        title.rectTransform.sizeDelta = new Vector2(1400f, 160f);

        gameOverStats = NewText("Stats", panel, "", 46f, TextAlignmentOptions.Center);
        gameOverStats.rectTransform.anchoredPosition = new Vector2(0f, 10f);
        gameOverStats.rectTransform.sizeDelta = new Vector2(1400f, 120f);
        gameOverStats.color = new Color(1f, 0.95f, 0.6f);

        // Respawn button, Minecraft-menu style grey box
        RectTransform buttonRect = NewRect("RespawnButton", panel);
        buttonRect.sizeDelta = new Vector2(520f, 80f);
        buttonRect.anchoredPosition = new Vector2(0f, -130f);
        Image buttonImage = buttonRect.gameObject.AddComponent<Image>();
        buttonImage.color = new Color(0.42f, 0.42f, 0.42f, 1f);
        Outline outline = buttonRect.gameObject.AddComponent<Outline>();
        outline.effectColor = Color.black;
        outline.effectDistance = new Vector2(3f, 3f);
        Button button = buttonRect.gameObject.AddComponent<Button>();
        ColorBlock colors = button.colors;
        colors.highlightedColor = new Color(0.55f, 0.6f, 0.85f);
        button.colors = colors;
        button.onClick.AddListener(Respawn);
        TMP_Text buttonText = NewText("Text", buttonRect, "Respawn  (R)", 40f, TextAlignmentOptions.Center);
        Stretch(buttonText.rectTransform);

        gameOverPanel.SetActive(false);
    }

    // ---------------------------------------------------------------- Runtime

    private void Update()
    {
        if (player == null)
        {
            player = FindFirstObjectByType<playerscript>();
            if (player == null) return;
        }

        int health = player.Health;
        float sinceDamage = Time.unscaledTime - lastDamageTime;
        bool flashing = sinceDamage < 0.5f && Mathf.Repeat(sinceDamage * 8f, 1f) < 0.5f;
        bool lowHealth = health <= 4 && !player.IsDead;

        for (int i = 0; i < hearts.Count; i++)
        {
            int heartHealth = health - i * 2; // health left for this heart
            Sprite sprite = heartHealth >= 2 ? fullHeart : heartHealth == 1 ? halfHeart : emptyHeart;
            if (flashing && heartHealth >= 1) sprite = flashHeart;
            hearts[i].sprite = sprite;

            // Hearts jiggle when health is low
            Vector2 position = HeartPosition(i);
            if (lowHealth)
            {
                position.y += Mathf.Round(Mathf.PerlinNoise(Time.unscaledTime * 12f, i * 3.7f) * 2f - 1f) * 4f;
            }
            heartRects[i].anchoredPosition = position;
        }

        // A heart pops a little when you heal
        if (shownHealth >= 0 && health > shownHealth)
        {
            int index = Mathf.Clamp((health - 1) / 2, 0, heartRects.Count - 1);
            heartRects[index].localScale = Vector3.one * 1.3f;
        }
        shownHealth = health;
        foreach (RectTransform rect in heartRects)
        {
            rect.localScale = Vector3.Lerp(rect.localScale, Vector3.one, 1f - Mathf.Exp(-10f * Time.unscaledDeltaTime));
        }

        if (damageFlash != null)
        {
            float alpha = Mathf.Clamp01(0.4f * (1f - sinceDamage / 0.6f));
            damageFlash.color = new Color(0.9f, 0f, 0f, alpha);
        }

        if (player.IsDead && Input.GetKeyDown(KeyCode.R))
        {
            Respawn();
        }
    }

    public void OnDamaged()
    {
        lastDamageTime = Time.unscaledTime;
    }

    public void ShowGameOver(int apples, int snakesDefeated, int length)
    {
        if (gameOverPanel == null) return;
        gameOverStats.text = $"Apples eaten: {apples}    Snakes defeated: {snakesDefeated}\nLength: {length}";
        gameOverPanel.SetActive(true);
        gameOverPanel.transform.SetAsLastSibling();
        Time.timeScale = 0f;
    }

    private void Respawn()
    {
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    // ---------------------------------------------------------------- Helpers

    private static RectTransform NewRect(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        return rect;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    private static TMP_Text NewText(string name, Transform parent, string text, float size, TextAlignmentOptions alignment)
    {
        RectTransform rect = NewRect(name, parent);
        TextMeshProUGUI tmp = rect.gameObject.AddComponent<TextMeshProUGUI>();
        tmp.text = text;
        tmp.fontSize = size;
        tmp.fontStyle = FontStyles.Bold;
        tmp.alignment = alignment;
        tmp.color = Color.white;
        tmp.outlineWidth = 0.2f;
        tmp.outlineColor = new Color32(0, 0, 0, 220);
        tmp.raycastTarget = false;
        return tmp;
    }

    private enum HeartFill { Full, Half, Empty }

    // 9x9 pixel-art heart. O = outline, R = red, H = shine
    private static readonly string[] HeartPixels =
    {
        ".OO...OO.",
        "ORRO.ORRO",
        "ORHRORRRO",
        "ORHRRRRRO",
        "ORRRRRRRO",
        ".ORRRRRO.",
        "..ORRRO..",
        "...ORO...",
        "....O....",
    };

    private static Sprite MakeHeartSprite(HeartFill fill, bool white)
    {
        const int size = 9;
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp
        };

        Color outline = new Color(0.1f, 0.02f, 0.02f, 1f);
        Color red = white ? Color.white : new Color(0.86f, 0.08f, 0.1f, 1f);
        Color shine = white ? Color.white : new Color(1f, 0.65f, 0.65f, 1f);
        Color empty = new Color(0.22f, 0.12f, 0.12f, 0.9f);

        for (int row = 0; row < size; row++)
        {
            for (int x = 0; x < size; x++)
            {
                char c = HeartPixels[row][x];
                bool filled = fill == HeartFill.Full || (fill == HeartFill.Half && x <= 4);
                Color color = c switch
                {
                    'O' => outline,
                    'R' => filled ? red : empty,
                    'H' => filled ? shine : empty,
                    _ => Color.clear,
                };
                texture.SetPixel(x, size - 1 - row, color); // row 0 is the top
            }
        }
        texture.Apply();
        return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
    }
}
