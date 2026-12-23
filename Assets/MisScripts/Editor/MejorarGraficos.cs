using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Herramientas > Mejorar graficos
// Sube la calidad del render (URP) y le pone "look" de pelicula a la escena abierta:
//  - Sombras mas lejanas y nitidas, antialiasing, oclusion ambiental (SSAO)
//  - Cielo con sol, luz ambiental de cielo nublado y reflejos
//  - Post-procesado: ACES, color, bloom suave, vineta, sin motion blur
//  - Relieve (normal maps) en las piedras de Monserrate y nubes alrededor
public static class MejorarGraficos
{
    const string CarpetaGraficos = "Assets/Graficos";

    [MenuItem("Herramientas/Mejorar graficos")]
    static void Menu()
    {
        AplicarProyecto();
        AplicarEnEscena();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorSceneManager.SaveOpenScenes();
        EditorUtility.DisplayDialog("Graficos",
            "¡Listo! Se mejoraron los graficos del proyecto y de la escena abierta.\n\n" +
            "Si quieren lo mismo en otra escena, abranla y vuelvan a darle a este boton.", "¡Vamos!");
    }

    // ---------------------------------------------------------------
    // Proyecto: calidad del URP
    // ---------------------------------------------------------------

    public static void AplicarProyecto()
    {
        if (!AssetDatabase.IsValidFolder(CarpetaGraficos)) AssetDatabase.CreateFolder("Assets", "Graficos");

        UniversalRenderPipelineAsset urp = GraphicsSettings.defaultRenderPipeline as UniversalRenderPipelineAsset;
        if (urp == null) urp = QualitySettings.renderPipeline as UniversalRenderPipelineAsset;
        if (urp == null) { Debug.LogWarning("Mejorar graficos: no encontre el URP Asset."); return; }

        SerializedObject so = new SerializedObject(urp);
        Poner(so, "m_ShadowDistance", 90f);
        Poner(so, "m_ShadowCascadeCount", 4);
        Poner(so, "m_MainLightShadowmapResolution", 2048);
        Poner(so, "m_SoftShadowsSupported", true);
        Poner(so, "m_SoftShadowQuality", 3);
        Poner(so, "m_MSAA", 4);
        Poner(so, "m_SupportsHDR", true);
        Poner(so, "m_ColorGradingMode", 1);
        Poner(so, "m_AdditionalLightsPerObjectLimit", 8);
        Poner(so, "m_RequireDepthTexture", true);
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(urp);

        // Oclusion ambiental (sombritas en las esquinas y uniones)
        SerializedObject soUrp = new SerializedObject(urp);
        SerializedProperty lista = soUrp.FindProperty("m_RendererDataList");
        if (lista != null)
        {
            for (int i = 0; i < lista.arraySize; i++)
            {
                ScriptableRendererData datos = lista.GetArrayElementAtIndex(i).objectReferenceValue as ScriptableRendererData;
                if (datos == null) continue;
                foreach (ScriptableRendererFeature f in datos.rendererFeatures)
                {
                    if (f == null || f.GetType().Name != "ScreenSpaceAmbientOcclusion") continue;
                    f.SetActive(true);
                    SerializedObject sf = new SerializedObject(f);
                    Poner(sf, "m_Settings.Intensity", 1.6f);
                    Poner(sf, "m_Settings.Radius", 0.45f);
                    Poner(sf, "m_Settings.DirectLightingStrength", 0.2f);
                    Poner(sf, "m_Settings.Falloff", 60f);
                    sf.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(f);
                }
                EditorUtility.SetDirty(datos);
            }
        }
        AssetDatabase.SaveAssets();
    }

    static void Poner(SerializedObject so, string nombre, object valor)
    {
        SerializedProperty p = so.FindProperty(nombre);
        if (p == null) return;
        switch (p.propertyType)
        {
            case SerializedPropertyType.Float: p.floatValue = System.Convert.ToSingle(valor); break;
            case SerializedPropertyType.Integer: p.intValue = System.Convert.ToInt32(valor); break;
            case SerializedPropertyType.Enum: p.intValue = System.Convert.ToInt32(valor); break;
            case SerializedPropertyType.Boolean: p.boolValue = System.Convert.ToBoolean(valor); break;
        }
    }

    // ---------------------------------------------------------------
    // Escena abierta
    // ---------------------------------------------------------------

    public static void AplicarEnEscena()
    {
        if (!AssetDatabase.IsValidFolder(CarpetaGraficos)) AssetDatabase.CreateFolder("Assets", "Graficos");
        bool esMonserrate = GameObject.Find("MAPA_MONSERRATE") != null;
        QuitarEtiquetasTutorial();

        Cielo();
        Sol();
        Camara();
        PostProcesado();
        if (esMonserrate)
        {
            RelieveEnPiedras();
            Nubes();
            CreadorMonserrate.AmbienteFoto(); // cielo nublado y colores de la foto real
        }
    }

    // Los objetos de la plantilla traen etiquetas del sistema de tutoriales de Unity.
    // Al copiar la escena quedan repetidas y salen errores al darle Play. No se necesitan.
    public static void QuitarEtiquetasTutorial()
    {
        int quitadas = 0;
        foreach (MonoBehaviour mb in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include))
        {
            if (mb == null || mb.GetType().Name != "SceneObjectGuid") continue;
            try
            {
                // Si viene de un prefab, queda quitada solo en esta escena
                Undo.DestroyObjectImmediate(mb);
                quitadas++;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("No pude quitar una etiqueta del tutorial: " + e.Message);
            }
        }
        if (quitadas > 0) Debug.Log("Mejorar graficos: quite " + quitadas + " etiquetas del tutorial de la plantilla.");
    }

    static void Cielo()
    {
        string ruta = CarpetaGraficos + "/CieloAndino.mat";
        Material cielo = AssetDatabase.LoadAssetAtPath<Material>(ruta);
        if (cielo == null)
        {
            cielo = new Material(Shader.Find("Skybox/Procedural"));
            AssetDatabase.CreateAsset(cielo, ruta);
        }
        cielo.SetFloat("_SunDisk", 2f);               // sol de alta calidad
        cielo.SetFloat("_SunSize", 0.035f);
        cielo.SetFloat("_SunSizeConvergence", 6f);
        cielo.SetFloat("_AtmosphereThickness", 0.85f);
        cielo.SetColor("_SkyTint", new Color(0.42f, 0.6f, 0.95f));
        cielo.SetColor("_GroundColor", new Color(0.45f, 0.47f, 0.44f));
        cielo.SetFloat("_Exposure", 1.3f);
        EditorUtility.SetDirty(cielo);
        RenderSettings.skybox = cielo;

        // Luz ambiental de dia soleado (cielo azul, suelo calido)
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.55f, 0.68f, 0.92f);
        RenderSettings.ambientEquatorColor = new Color(0.64f, 0.63f, 0.58f);
        RenderSettings.ambientGroundColor = new Color(0.38f, 0.33f, 0.26f);
        RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
        RenderSettings.reflectionIntensity = 0.6f;

        if (!RenderSettings.fog)
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.004f;
        }
        RenderSettings.fogColor = new Color(0.72f, 0.81f, 0.93f);
        RenderSettings.fogDensity = 0.0016f;
        DynamicGI.UpdateEnvironment();
    }

    static void Sol()
    {
        foreach (Light l in Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude))
        {
            if (l.type != LightType.Directional) continue;
            l.color = new Color(1f, 0.94f, 0.82f);
            l.intensity = 2.1f;
            l.transform.rotation = Quaternion.Euler(48f, -38f, 0f);
            l.shadows = LightShadows.Soft;
            l.shadowStrength = 0.85f;
            l.shadowBias = 0.05f;
            l.shadowNormalBias = 0.4f;
            RenderSettings.sun = l;
            EditorUtility.SetDirty(l);
            break;
        }
    }

    static void Camara()
    {
        Unity.FPS.Gameplay.PlayerCharacterController pj = Object.FindAnyObjectByType<Unity.FPS.Gameplay.PlayerCharacterController>();
        Camera[] camaras = pj != null ? pj.GetComponentsInChildren<Camera>(true) : new[] { Camera.main };
        foreach (Camera c in camaras)
        {
            if (c == null) continue;
            UniversalAdditionalCameraData d = c.GetUniversalAdditionalCameraData();
            if (d == null || d.renderType != CameraRenderType.Base) continue;
            d.renderPostProcessing = true;
            d.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            d.antialiasingQuality = AntialiasingQuality.High;
            d.renderShadows = true;
            c.allowHDR = true;
            c.allowMSAA = true;
            EditorUtility.SetDirty(d);
            EditorUtility.SetDirty(c);
            PrefabUtility.RecordPrefabInstancePropertyModifications(d);
            PrefabUtility.RecordPrefabInstancePropertyModifications(c);
        }
    }

    static void PostProcesado()
    {
        string ruta = CarpetaGraficos + "/PostProcesadoCriollo.asset";
        VolumeProfile perfil = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ruta);
        if (perfil == null)
        {
            perfil = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(perfil, ruta);
        }

        Tonemapping tono = Obtener<Tonemapping>(perfil);
        tono.mode.Override(TonemappingMode.ACES);

        ColorAdjustments color = Obtener<ColorAdjustments>(perfil);
        color.postExposure.Override(0.3f);
        color.contrast.Override(18f);
        color.saturation.Override(28f);

        WhiteBalance balance = Obtener<WhiteBalance>(perfil);
        balance.temperature.Override(8f);
        balance.tint.Override(2f);

        Bloom bloom = Obtener<Bloom>(perfil);
        bloom.threshold.Override(1f);
        bloom.intensity.Override(0.45f);
        bloom.scatter.Override(0.6f);

        Vignette vineta = Obtener<Vignette>(perfil);
        vineta.intensity.Override(0.22f);
        vineta.smoothness.Override(0.45f);

        ShadowsMidtonesHighlights smh = Obtener<ShadowsMidtonesHighlights>(perfil);
        smh.shadows.Override(new Vector4(0.97f, 0.99f, 1.06f, 0f));     // sombras un toque frias
        smh.highlights.Override(new Vector4(1.04f, 1.01f, 0.96f, 0f));  // luces un toque calidas

        FilmGrain grano = Obtener<FilmGrain>(perfil);
        grano.intensity.Override(0.12f);

        MotionBlur blur = Obtener<MotionBlur>(perfil);   // apagado: marea en primera persona
        blur.intensity.Override(0f);

        EditorUtility.SetDirty(perfil);
        AssetDatabase.SaveAssets();

        GameObject go = GameObject.Find("Graficos_PostProcesado");
        if (go == null) go = new GameObject("Graficos_PostProcesado");
        Volume v = go.GetComponent<Volume>();
        if (v == null) v = go.AddComponent<Volume>();
        v.isGlobal = true;
        v.priority = 10f;
        v.weight = 1f;
        v.sharedProfile = perfil;
        EditorUtility.SetDirty(v);
    }

    static T Obtener<T>(VolumeProfile perfil) where T : VolumeComponent
    {
        if (!perfil.TryGet(out T c))
        {
            c = perfil.Add<T>(true);
            c.name = typeof(T).Name;
            AssetDatabase.AddObjectToAsset(c, perfil);
        }
        c.active = true;
        EditorUtility.SetDirty(c);
        return c;
    }

    // ---------------------------------------------------------------
    // Monserrate: relieve en las piedras y nubes
    // ---------------------------------------------------------------

    static void RelieveEnPiedras()
    {
        Texture2D adoquin = NormalDesde("Assets/Monserrate/Texturas/Adoquin.png", 4f);
        Texture2D muro = NormalDesde("Assets/Monserrate/Texturas/MuroPiedra.png", 5f);
        ConRelieve("Assets/Monserrate/Materiales/PiedraPiso.mat", adoquin, 1f, 0.12f);
        ConRelieve("Assets/Monserrate/Materiales/Camino.mat", adoquin, 0.8f, 0.05f);
        ConRelieve("Assets/Monserrate/Materiales/PiedraMuro.mat", muro, 1.2f, 0.06f);
    }

    static void ConRelieve(string rutaMat, Texture2D normal, float fuerza, float brillo)
    {
        Material m = AssetDatabase.LoadAssetAtPath<Material>(rutaMat);
        if (m == null || normal == null) return;
        m.SetTexture("_BumpMap", normal);
        m.SetFloat("_BumpScale", fuerza);
        m.EnableKeyword("_NORMALMAP");
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", brillo);
        EditorUtility.SetDirty(m);
    }

    // Saca un mapa de relieve de la textura de color (lo oscuro = hundido)
    public static Texture2D NormalDesde(string rutaColor, float fuerza)
    {
        if (!File.Exists(rutaColor)) return null;
        string rutaNormal = rutaColor.Replace(".png", "_Normal.png");

        Texture2D color = new Texture2D(2, 2);
        color.LoadImage(File.ReadAllBytes(rutaColor));
        int w = color.width, h = color.height;
        Color[] px = color.GetPixels();
        float[] alto = new float[w * h];
        for (int i = 0; i < px.Length; i++) alto[i] = px[i].grayscale;

        Color[] salida = new Color[w * h];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float l = alto[y * w + (x - 1 + w) % w];
                float r = alto[y * w + (x + 1) % w];
                float d = alto[((y - 1 + h) % h) * w + x];
                float u = alto[((y + 1) % h) * w + x];
                Vector3 n = new Vector3((l - r) * fuerza, (d - u) * fuerza, 1f).normalized;
                salida[y * w + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
            }
        }
        Object.DestroyImmediate(color);

        Texture2D t = new Texture2D(w, h, TextureFormat.RGBA32, false);
        t.SetPixels(salida);
        t.Apply();
        File.WriteAllBytes(rutaNormal, t.EncodeToPNG());
        Object.DestroyImmediate(t);

        AssetDatabase.ImportAsset(rutaNormal);
        TextureImporter imp = AssetImporter.GetAtPath(rutaNormal) as TextureImporter;
        if (imp != null)
        {
            imp.textureType = TextureImporterType.NormalMap;
            imp.wrapMode = TextureWrapMode.Repeat;
            imp.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(rutaNormal);
    }

    static void Nubes()
    {
        GameObject viejas = GameObject.Find("Nubes");
        if (viejas != null) Object.DestroyImmediate(viejas);
        Transform raiz = new GameObject("Nubes").transform;

        string ruta = CarpetaGraficos + "/Nube.mat";
        Material nube = AssetDatabase.LoadAssetAtPath<Material>(ruta);
        if (nube == null)
        {
            nube = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(nube, ruta);
        }
        Color blanco = new Color(0.97f, 0.97f, 0.98f);
        nube.SetColor("_BaseColor", blanco);
        nube.SetFloat("_Smoothness", 0f);
        nube.EnableKeyword("_EMISSION");
        nube.SetColor("_EmissionColor", new Color(0.5f, 0.52f, 0.55f));
        EditorUtility.SetDirty(nube);

        Random.State antes = Random.state;
        Random.InitState(99);
        for (int i = 0; i < 36; i++)
        {
            float ang = Random.Range(0f, Mathf.PI * 2f);
            float r = Random.Range(140f, 480f);
            Vector3 centro = new Vector3(Mathf.Cos(ang) * r, Random.Range(45f, 130f), Mathf.Sin(ang) * r);
            Transform grupo = new GameObject("Nube").transform;
            grupo.SetParent(raiz, false);
            grupo.position = centro;
            int bolas = Random.Range(4, 8);
            for (int b = 0; b < bolas; b++)
            {
                GameObject s = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Object.DestroyImmediate(s.GetComponent<Collider>());
                s.name = "Bola";
                s.transform.SetParent(grupo, false);
                s.transform.localPosition = new Vector3(Random.Range(-30f, 30f), Random.Range(-3f, 6f), Random.Range(-15f, 15f));
                s.transform.localScale = new Vector3(Random.Range(22f, 48f), Random.Range(9f, 16f), Random.Range(16f, 32f));
                MeshRenderer mr = s.GetComponent<MeshRenderer>();
                mr.sharedMaterial = nube;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
        }
        Random.state = antes;
    }
}
