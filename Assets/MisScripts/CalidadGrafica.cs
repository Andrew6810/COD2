using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Calidad grafica BAJA / MEDIA / ALTA para que el juego corra en PCs sencillos.
//  - La primera vez la escoge sola segun la tarjeta de video del PC.
//  - F10 cambia de calidad en cualquier momento (se guarda para la proxima vez).
//  - Trabaja sobre una COPIA de la configuracion de URP, asi no se dana el proyecto.
// Lo agrega solo el HUDCriollo.
public class CalidadGrafica : MonoBehaviour
{
    public static CalidadGrafica Instancia { get; private set; }
    public static int Nivel { get; private set; } = -1;
    public static readonly string[] Nombres = { "BAJA", "MEDIA", "ALTA" };

    UniversalRenderPipelineAsset copia;
    RenderPipelineAsset calidadOriginal;
    ScriptableRendererFeature ssao;
    bool ssaoOriginal;
    float finAviso;

    void Awake()
    {
        Instancia = this;
    }

    void Start()
    {
        calidadOriginal = QualitySettings.renderPipeline;
        UniversalRenderPipelineAsset original =
            (QualitySettings.renderPipeline ?? GraphicsSettings.defaultRenderPipeline) as UniversalRenderPipelineAsset;

        if (original != null)
        {
            copia = Instantiate(original);
            copia.name = original.name + "_Juego";
            QualitySettings.renderPipeline = copia;

            // La oclusion ambiental (SSAO) vive en el "renderer": la prendemos o apagamos
            FieldInfo f = typeof(UniversalRenderPipelineAsset).GetField("m_RendererDataList", BindingFlags.NonPublic | BindingFlags.Instance);
            if (f != null && f.GetValue(original) is ScriptableRendererData[] lista)
            {
                foreach (ScriptableRendererData d in lista)
                {
                    if (d == null) continue;
                    foreach (ScriptableRendererFeature rf in d.rendererFeatures)
                    {
                        if (rf != null && rf.GetType().Name == "ScreenSpaceAmbientOcclusion")
                        {
                            ssao = rf;
                            ssaoOriginal = rf.isActive;
                        }
                    }
                }
            }
        }

        int n = PlayerPrefs.GetInt("CalidadGrafica", -1);
        if (n < 0 || n > 2) n = Detectar();
        Poner(n, false);
    }

    void OnDestroy()
    {
        // Dejar el proyecto como estaba (importante en el editor)
        QualitySettings.renderPipeline = calidadOriginal;
        if (ssao != null) ssao.SetActive(ssaoOriginal);
        if (copia != null) Destroy(copia);
        if (Instancia == this) Instancia = null;
    }

    void Update()
    {
        if (Keyboard.current != null && Keyboard.current.f10Key.wasPressedThisFrame)
            Poner((Nivel + 1) % 3, true);
    }

    // Escoger la calidad segun el PC
    public static int Detectar()
    {
        int vram = SystemInfo.graphicsMemorySize;
        string gpu = SystemInfo.graphicsDeviceName.ToLower();
        bool integrada = gpu.Contains("intel") || gpu.Contains("uhd") || gpu.Contains("iris") ||
                         (gpu.Contains("radeon") && gpu.Contains("graphics") && !gpu.Contains("rx"));
        if (integrada || vram < 2500 || SystemInfo.processorCount <= 2) return 0;
        if (vram < 6000) return 1;
        return 2;
    }

    public void Poner(int n, bool avisar)
    {
        Nivel = Mathf.Clamp(n, 0, 2);
        PlayerPrefs.SetInt("CalidadGrafica", Nivel);
        PlayerPrefs.Save();

        if (copia != null)
        {
            copia.renderScale = new[] { 0.8f, 0.9f, 1f }[Nivel];
            copia.msaaSampleCount = new[] { 1, 2, 4 }[Nivel];
            copia.shadowDistance = new[] { 35f, 60f, 90f }[Nivel];
            copia.shadowCascadeCount = new[] { 1, 2, 4 }[Nivel];
            copia.supportsHDR = Nivel > 0;
            Campo("m_MainLightShadowmapResolution", new[] { 1024, 2048, 2048 }[Nivel]);
            Campo("m_SoftShadowsSupported", Nivel > 0);
            Campo("m_SoftShadowQuality", new[] { 1, 1, 3 }[Nivel]);
            Campo("m_AdditionalLightsPerObjectLimit", new[] { 2, 4, 8 }[Nivel]);
            Campo("m_AdditionalLightShadowsSupported", Nivel == 2);
        }
        if (ssao != null) ssao.SetActive(Nivel > 0 && ssaoOriginal);

        QualitySettings.globalTextureMipmapLimit = Nivel == 0 ? 1 : 0;   // en BAJA texturas a la mitad
        QualitySettings.anisotropicFiltering = Nivel == 0 ? AnisotropicFiltering.Disable : AnisotropicFiltering.Enable;
        QualitySettings.lodBias = new[] { 0.7f, 1f, 1.5f }[Nivel];

        // Camara: que tan lejos se dibuja y el suavizado de bordes
        Camera cam = Camera.main;
        if (cam != null)
        {
            cam.farClipPlane = new[] { 600f, 1000f, 1500f }[Nivel];
            UniversalAdditionalCameraData d = cam.GetUniversalAdditionalCameraData();
            if (d != null)
            {
                d.antialiasing = Nivel == 0 ? AntialiasingMode.FastApproximateAntialiasing : AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                d.antialiasingQuality = Nivel == 2 ? AntialiasingQuality.High : AntialiasingQuality.Medium;
            }
        }

        // Terreno: arboles y detalle segun la calidad
        foreach (Terrain t in Terrain.activeTerrains)
        {
            t.treeDistance = new[] { 350f, 600f, 900f }[Nivel];
            t.treeBillboardDistance = new[] { 60f, 120f, 180f }[Nivel];
            t.heightmapPixelError = new[] { 8f, 5f, 3f }[Nivel];
            t.basemapDistance = new[] { 150f, 300f, 400f }[Nivel];
            t.drawInstanced = true;
        }

        if (avisar) finAviso = Time.unscaledTime + 2.5f;
    }

    void Campo(string nombre, object valor)
    {
        FieldInfo f = typeof(UniversalRenderPipelineAsset).GetField(nombre, BindingFlags.NonPublic | BindingFlags.Instance);
        if (f == null) return;
        if (f.FieldType.IsEnum) f.SetValue(copia, System.Enum.ToObject(f.FieldType, valor));
        else f.SetValue(copia, System.Convert.ChangeType(valor, f.FieldType));
    }

    void OnGUI()
    {
        if (Time.unscaledTime > finAviso) return;
        GUIStyle s = new GUIStyle(GUI.skin.label)
        {
            fontSize = Mathf.RoundToInt(Screen.height * 0.028f),
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter
        };
        s.normal.textColor = Color.white;
        Rect r = new Rect(0, Screen.height * 0.14f, Screen.width, Screen.height * 0.05f);
        GUI.color = new Color(0, 0, 0, 0.6f);
        GUI.Label(new Rect(r.x + 2, r.y + 2, r.width, r.height), "GRÁFICOS: " + Nombres[Nivel] + "   (F10 para cambiar)", s);
        GUI.color = Color.white;
        GUI.Label(r, "GRÁFICOS: " + Nombres[Nivel] + "   (F10 para cambiar)", s);
    }
}
