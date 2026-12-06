using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Makes the outdoor world look more cinematic at runtime:
// a physically-based sky, warm late-afternoon sun with soft shadows, soft sky/ground
// ambient light, matching haze, and film-style colour grading (ACES, bloom, vignette).
public class WorldVisuals : MonoBehaviour
{
    [Header("Sun")]
    [SerializeField] private Vector3 sunAngles = new Vector3(48f, -40f, 0f);
    [SerializeField] private Color sunColor = new Color(1f, 0.93f, 0.82f);
    [SerializeField] private float sunIntensity = 1.6f;

    [Header("Sky & Haze")]
    [SerializeField] private Color hazeColor = new Color(0.68f, 0.81f, 0.98f);
    [SerializeField] private Color ambientSky = new Color(0.60f, 0.70f, 0.88f);
    [SerializeField] private Color ambientEquator = new Color(0.50f, 0.54f, 0.52f);
    [SerializeField] private Color ambientGround = new Color(0.24f, 0.22f, 0.18f);

    [Header("Swamp Mist")]
    [SerializeField] private Color swampMistColor = new Color(0.52f, 0.58f, 0.48f);
    [SerializeField] private float swampMistStart = 6f;
    [SerializeField] private float swampMistEnd = 70f;

    [Header("Colour Grading")]
    [SerializeField] private float postExposure = 0.15f;
    [SerializeField] private float contrast = 14f;
    [SerializeField] private float saturation = 20f;
    [SerializeField] private float warmth = 4f;

    private float baseFogStart, baseFogEnd, swampBlend;
    private Transform player;

    private void Start()
    {
        baseFogStart = RenderSettings.fogStartDistance;
        baseFogEnd = RenderSettings.fogEndDistance;

        Light sun = SetupSun();
        SetupSky(sun);
        SetupAmbient();
        SetupPostProcessing();
        SetupCamera();
    }

    // Thicker, greener mist closes in while the snake is in a swamp
    private void Update()
    {
        if (!RenderSettings.fog) return;
        if (player == null)
        {
            playerscript p = FindAnyObjectByType<playerscript>();
            if (p == null) return;
            player = p.transform;
        }

        float target = Mathf.Clamp01(InfiniteWorld.SwampAt(player.position) * 1.4f);
        swampBlend = Mathf.Lerp(swampBlend, target, 1f - Mathf.Exp(-1.5f * Time.deltaTime));

        RenderSettings.fogColor = Color.Lerp(hazeColor, swampMistColor, swampBlend);
        RenderSettings.fogStartDistance = Mathf.Lerp(baseFogStart, swampMistStart, swampBlend);
        RenderSettings.fogEndDistance = Mathf.Lerp(baseFogEnd, swampMistEnd, swampBlend);
    }

    private Light SetupSun()
    {
        Light sun = null;
        foreach (Light light in FindObjectsByType<Light>())
        {
            if (light.type == LightType.Directional)
            {
                sun = light;
                break;
            }
        }
        if (sun == null)
        {
            sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
        }

        sun.transform.rotation = Quaternion.Euler(sunAngles);
        sun.color = sunColor;
        sun.intensity = sunIntensity;
        sun.shadows = LightShadows.Soft;
        sun.shadowStrength = 0.85f;
        RenderSettings.sun = sun;
        return sun;
    }

    private void SetupSky(Light sun)
    {
        Shader skyShader = Shader.Find("Skybox/Procedural");
        Camera cam = Camera.main;
        if (skyShader != null)
        {
            Material sky = new Material(skyShader) { name = "ProceduralSky" };
            sky.SetFloat("_SunDisk", 2f);
            sky.SetFloat("_SunSize", 0.035f);
            sky.SetFloat("_SunSizeConvergence", 6f);
            sky.SetFloat("_AtmosphereThickness", 0.9f);
            sky.SetColor("_SkyTint", new Color(0.38f, 0.56f, 0.95f));
            sky.SetColor("_GroundColor", new Color(0.42f, 0.46f, 0.48f));
            sky.SetFloat("_Exposure", 1.25f);
            RenderSettings.skybox = sky;
            if (cam != null) cam.clearFlags = CameraClearFlags.Skybox;
        }
        else if (cam != null)
        {
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = hazeColor;
        }

        // Haze colour matches the horizon so distant land melts into the sky
        RenderSettings.fogColor = hazeColor;
        if (cam != null && cam.clearFlags == CameraClearFlags.SolidColor) cam.backgroundColor = hazeColor;
    }

    private void SetupAmbient()
    {
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = ambientSky;
        RenderSettings.ambientEquatorColor = ambientEquator;
        RenderSettings.ambientGroundColor = ambientGround;
    }

    private void SetupPostProcessing()
    {
        VolumeProfile profile = ScriptableObject.CreateInstance<VolumeProfile>();
        profile.name = "CinematicLook";

        Tonemapping tonemapping = profile.Add<Tonemapping>(true);
        tonemapping.mode.Override(TonemappingMode.ACES);

        ColorAdjustments color = profile.Add<ColorAdjustments>(true);
        color.postExposure.Override(postExposure);
        color.contrast.Override(contrast);
        color.saturation.Override(saturation);

        WhiteBalance whiteBalance = profile.Add<WhiteBalance>(true);
        whiteBalance.temperature.Override(warmth);

        Bloom bloom = profile.Add<Bloom>(true);
        bloom.threshold.Override(0.95f);
        bloom.intensity.Override(0.5f);
        bloom.scatter.Override(0.7f);

        Vignette vignette = profile.Add<Vignette>(true);
        vignette.intensity.Override(0.22f);
        vignette.smoothness.Override(0.45f);

        GameObject volumeObject = new GameObject("CinematicVolume");
        Volume volume = volumeObject.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = 10f; // wins over the scene's default volume
        volume.sharedProfile = profile;
    }

    private void SetupCamera()
    {
        Camera cam = Camera.main;
        if (cam == null) return;

        UniversalAdditionalCameraData data = cam.GetUniversalAdditionalCameraData();
        if (data != null)
        {
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.antialiasingQuality = AntialiasingQuality.High;
            data.renderShadows = true;
        }
    }
}
