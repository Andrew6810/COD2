using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

// Herramientas > Hacer realista
// Usa las texturas y el cielo que bajaron de Poly Haven / ambientCG:
//   Assets/Realista/Piso, Muro, Pared, Teja, Madera, Camino, Pasto, Roca   (texturas PBR)
//   Assets/Realista/Cielo   (un archivo .hdr o .exr)
//   Assets/Realista/Arbol   (opcional: un modelo de arbol .fbx o prefab)
// 1. Arma materiales PBR (color, relieve, rugosidad, oclusion) y se los pone al mapa
// 2. Pone el cielo HDRI (ilumina y refleja toda la escena)
// 3. Cambia la montana de cono por un terreno de verdad con pasto, roca y arboles
public static class HacerRealista
{
    const string Raiz = "Assets/Realista";
    const string Generado = Raiz + "/_Generado";
    const string Mats = "Assets/Monserrate/Materiales/";

    [MenuItem("Herramientas/Hacer realista")]
    static void Menu()
    {
        if (!AssetDatabase.IsValidFolder(Raiz))
        {
            CrearCarpetas();
            EditorUtility.DisplayDialog("Hacer realista",
                "Les cree la carpeta Assets/Realista con sus subcarpetas.\n\n" +
                "Metan ahi las texturas y el cielo que bajaron y vuelvan a darle a este boton.", "OK");
            return;
        }
        if (GameObject.Find("MAPA_MONSERRATE") == null)
        {
            EditorUtility.DisplayDialog("Hacer realista", "Abran primero la escena Monserrate.", "OK");
            return;
        }
        if (!AssetDatabase.IsValidFolder(Generado)) AssetDatabase.CreateFolder(Raiz, "_Generado");

        List<string> hecho = new List<string>();
        List<string> falta = new List<string>();
        try
        {
            // ---- 1. Materiales ----
            string[,] tabla =
            {
                // carpeta   material del mapa   escala (m por repeticion)   tinte
                { "Piso",   "PiedraPiso",  "2.5", "1" },
                { "Muro",   "PiedraMuro",  "2.5", "1" },
                { "Pared",  "Blanco",      "3",   "1.08" },
                { "Teja",   "Teja",        "2",   "1" },
                { "Madera", "Madera",      "1.5", "1" },
                { "Madera", "Puerta",      "1.5", "0.6" },
                { "Camino", "Camino",      "3",   "1" },
            };
            for (int i = 0; i < tabla.GetLength(0); i++)
            {
                EditorUtility.DisplayProgressBar("Hacer realista", "Material " + tabla[i, 1] + "...", 0.05f + i * 0.07f);
                if (AplicarMaterial(tabla[i, 0], tabla[i, 1], float.Parse(tabla[i, 2], System.Globalization.CultureInfo.InvariantCulture),
                                    float.Parse(tabla[i, 3], System.Globalization.CultureInfo.InvariantCulture)))
                    hecho.Add(tabla[i, 1]);
                else if (!falta.Contains(tabla[i, 0])) falta.Add(tabla[i, 0]);
            }
            // Si no bajaron camino, usar el piso
            if (!hecho.Contains("Camino") && AplicarMaterial("Piso", "Camino", 3f, 0.8f))
            {
                hecho.Add("Camino (con la del piso)");
                falta.Remove("Camino");
            }

            // ---- 2. Cielo ----
            EditorUtility.DisplayProgressBar("Hacer realista", "Cielo HDRI...", 0.6f);
            if (PonerCielo()) hecho.Add("Cielo HDRI"); else falta.Add("Cielo");

            // ---- 3. Terreno ----
            EditorUtility.DisplayProgressBar("Hacer realista", "Terreno, pasto, roca y arboles...", 0.75f);
            if (CrearTerreno()) hecho.Add("Terreno con pasto y roca"); else { if (!falta.Contains("Pasto")) falta.Add("Pasto"); }

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
            AssetDatabase.SaveAssets();
        }
        catch (System.Exception e)
        {
            Debug.LogException(e);
            EditorUtility.ClearProgressBar();
            EditorUtility.DisplayDialog("Hacer realista", "Algo fallo. Revisen la Console.\n\n" + e.Message, "OK");
            return;
        }
        EditorUtility.ClearProgressBar();

        string msg = "Listo:\n- " + string.Join("\n- ", hecho);
        if (falta.Count > 0) msg += "\n\nNo encontre texturas en estas carpetas (se quedan como estaban):\n- " + string.Join("\n- ", falta);
        EditorUtility.DisplayDialog("Hacer realista", msg, "¡Vamos!");
    }

    static void CrearCarpetas()
    {
        AssetDatabase.CreateFolder("Assets", "Realista");
        foreach (string c in new[] { "Piso", "Muro", "Pared", "Teja", "Madera", "Camino", "Pasto", "Roca", "Cielo", "Arbol" })
            AssetDatabase.CreateFolder(Raiz, c);
    }

    // ---------------------------------------------------------------
    // Texturas PBR
    // ---------------------------------------------------------------

    class Juego
    {
        public Texture2D color, normal, metalSuave, oclusion;
    }

    static readonly Dictionary<string, Juego> cache = new Dictionary<string, Juego>();

    static string[] Imagenes(string carpeta)
    {
        string ruta = Raiz + "/" + carpeta;
        if (!AssetDatabase.IsValidFolder(ruta)) return new string[0];
        return Directory.GetFiles(ruta, "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".png", System.StringComparison.OrdinalIgnoreCase) ||
                        f.EndsWith(".jpg", System.StringComparison.OrdinalIgnoreCase) ||
                        f.EndsWith(".jpeg", System.StringComparison.OrdinalIgnoreCase) ||
                        f.EndsWith(".tga", System.StringComparison.OrdinalIgnoreCase))
            .Select(f => f.Replace('\\', '/'))
            .Where(f => !f.Contains("_Generado"))
            .ToArray();
    }

    static string Buscar(string[] archivos, string[] claves, string[] evitar = null)
    {
        foreach (string clave in claves)
        {
            foreach (string f in archivos)
            {
                string n = Path.GetFileNameWithoutExtension(f).ToLower();
                if (evitar != null && evitar.Any(e => n.Contains(e))) continue;
                if (n.Contains(clave)) return f;
            }
        }
        return null;
    }

    static Juego Cargar(string carpeta)
    {
        if (cache.TryGetValue(carpeta, out Juego j) && j != null && j.color != null) return j;
        string[] archivos = Imagenes(carpeta);
        if (archivos.Length == 0) return null;

        string fColor = Buscar(archivos, new[] { "diff", "albedo", "basecolor", "base_color", "color", "col" }, new[] { "nor", "rough", "ao", "disp", "arm", "metal" });
        if (fColor == null) return null;
        string fNormal = Buscar(archivos, new[] { "nor_gl", "normalgl", "normal_gl", "_gl", "nor", "normal" }, new[] { "dx" })
                      ?? Buscar(archivos, new[] { "nor", "normal" });
        string fRough = Buscar(archivos, new[] { "rough" });
        string fAO = Buscar(archivos, new[] { "_ao", "ambientocclusion", "occlusion", "ao" }, new[] { "arm" });
        string fARM = Buscar(archivos, new[] { "arm" });

        j = new Juego();
        j.color = Importar(fColor, false, true);
        if (fNormal != null) j.normal = Importar(fNormal, true, false);
        if (fAO != null) j.oclusion = Importar(fAO, false, false);

        // Rugosidad -> "suavidad" de Unity (va en el canal alfa del mapa metalico)
        string origenRugosidad = fRough ?? fARM;
        if (origenRugosidad != null)
            j.metalSuave = CrearMetalSuave(origenRugosidad, fRough == null, carpeta);

        cache[carpeta] = j;
        return j;
    }

    static Texture2D Importar(string ruta, bool esNormal, bool sRGB)
    {
        TextureImporter imp = AssetImporter.GetAtPath(ruta) as TextureImporter;
        if (imp != null)
        {
            bool cambio = false;
            if (esNormal && imp.textureType != TextureImporterType.NormalMap) { imp.textureType = TextureImporterType.NormalMap; cambio = true; }
            if (!esNormal && imp.sRGBTexture != sRGB) { imp.sRGBTexture = sRGB; cambio = true; }
            if (imp.maxTextureSize > 1024) { imp.maxTextureSize = 1024; cambio = true; }
            if (imp.wrapMode != TextureWrapMode.Repeat) { imp.wrapMode = TextureWrapMode.Repeat; cambio = true; }
            if (imp.anisoLevel < 4) { imp.anisoLevel = 4; cambio = true; }
            if (cambio) imp.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(ruta);
    }

    static Texture2D CrearMetalSuave(string rutaRugosidad, bool esARM, string carpeta)
    {
        string salida = Generado + "/" + carpeta + "_MetalSuavidad.png";
        Texture2D src = new Texture2D(2, 2);
        src.LoadImage(File.ReadAllBytes(rutaRugosidad));
        int w = src.width, h = src.height;
        // Reducir a maximo 1024 para no tardar tanto
        int paso = Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(w, h) / 1024f));
        int nw = w / paso, nh = h / paso;
        Color32[] px = src.GetPixels32();
        Color32[] o = new Color32[nw * nh];
        for (int y = 0; y < nh; y++)
            for (int x = 0; x < nw; x++)
            {
                Color32 c = px[(y * paso) * w + x * paso];
                byte rug = esARM ? c.g : c.r;
                o[y * nw + x] = new Color32(0, 0, 0, (byte)(255 - rug));
            }
        Object.DestroyImmediate(src);
        Texture2D t = new Texture2D(nw, nh, TextureFormat.RGBA32, false);
        t.SetPixels32(o);
        t.Apply();
        File.WriteAllBytes(salida, t.EncodeToPNG());
        Object.DestroyImmediate(t);
        AssetDatabase.ImportAsset(salida);
        TextureImporter imp = AssetImporter.GetAtPath(salida) as TextureImporter;
        if (imp != null)
        {
            imp.sRGBTexture = false;
            imp.alphaSource = TextureImporterAlphaSource.FromInput;
            imp.wrapMode = TextureWrapMode.Repeat;
            imp.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(salida);
    }

    static bool AplicarMaterial(string carpeta, string material, float metrosPorRepeticion, float tinte)
    {
        Juego j = Cargar(carpeta);
        Material m = AssetDatabase.LoadAssetAtPath<Material>(Mats + material + ".mat");
        if (j == null || m == null) return false;

        // Las mallas del mapa tienen 1 repeticion cada 2 m
        Vector2 escala = Vector2.one * (2f / metrosPorRepeticion);
        Color c = new Color(tinte, tinte, tinte, 1f);
        if (tinte > 1f) c = Color.white; // "Pared": blanquear un poquito con exposicion, no se puede pasar de 1

        m.SetColor("_BaseColor", c);
        m.color = c;
        m.SetTexture("_BaseMap", j.color);
        m.SetTextureScale("_BaseMap", escala);
        m.mainTextureScale = escala;

        if (j.normal != null)
        {
            m.SetTexture("_BumpMap", j.normal);
            m.SetFloat("_BumpScale", 1f);
            m.EnableKeyword("_NORMALMAP");
        }
        else m.DisableKeyword("_NORMALMAP");

        if (j.metalSuave != null)
        {
            m.SetTexture("_MetallicGlossMap", j.metalSuave);
            m.SetFloat("_Smoothness", 1f);
            m.SetFloat("_SmoothnessTextureChannel", 0f);
            m.SetFloat("_Metallic", 0f);
            m.EnableKeyword("_METALLICSPECGLOSSMAP");
        }
        else
        {
            m.SetTexture("_MetallicGlossMap", null);
            m.DisableKeyword("_METALLICSPECGLOSSMAP");
            m.SetFloat("_Smoothness", 0.15f);
        }

        if (j.oclusion != null)
        {
            m.SetTexture("_OcclusionMap", j.oclusion);
            m.SetFloat("_OcclusionStrength", 1f);
            m.EnableKeyword("_OCCLUSIONMAP");
        }
        EditorUtility.SetDirty(m);
        return true;
    }

    // ---------------------------------------------------------------
    // Cielo HDRI
    // ---------------------------------------------------------------

    static bool PonerCielo()
    {
        string carpeta = Raiz + "/Cielo";
        if (!AssetDatabase.IsValidFolder(carpeta)) return false;
        string archivo = Directory.GetFiles(carpeta)
            .Select(f => f.Replace('\\', '/'))
            .FirstOrDefault(f => f.EndsWith(".hdr", System.StringComparison.OrdinalIgnoreCase) ||
                                 f.EndsWith(".exr", System.StringComparison.OrdinalIgnoreCase));
        if (archivo == null) return false;

        TextureImporter imp = AssetImporter.GetAtPath(archivo) as TextureImporter;
        if (imp != null && imp.textureShape != TextureImporterShape.TextureCube)
        {
            imp.textureShape = TextureImporterShape.TextureCube;
            imp.generateCubemap = TextureImporterGenerateCubemap.AutoCubemap;
            imp.maxTextureSize = 2048;
            imp.SaveAndReimport();
        }
        Cubemap cubo = AssetDatabase.LoadAssetAtPath<Cubemap>(archivo);
        if (cubo == null) return false;

        string rutaMat = Generado + "/CieloHDRI.mat";
        Material cielo = AssetDatabase.LoadAssetAtPath<Material>(rutaMat);
        if (cielo == null)
        {
            cielo = new Material(Shader.Find("Skybox/Cubemap"));
            AssetDatabase.CreateAsset(cielo, rutaMat);
        }
        cielo.SetTexture("_Tex", cubo);
        cielo.SetFloat("_Exposure", 1f);
        cielo.SetFloat("_Rotation", 0f);
        EditorUtility.SetDirty(cielo);

        RenderSettings.skybox = cielo;
        RenderSettings.ambientMode = AmbientMode.Skybox;
        RenderSettings.ambientIntensity = 1f;
        RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
        RenderSettings.reflectionIntensity = 1f;
        DynamicGI.UpdateEnvironment();

        // Las nubes de bolitas ya no hacen falta: el HDRI trae nubes de verdad
        GameObject nubes = GameObject.Find("Nubes");
        if (nubes != null) nubes.SetActive(false);
        return true;
    }

    // ---------------------------------------------------------------
    // Terreno
    // ---------------------------------------------------------------

    // Misma forma que la montana del mapa (para que todo siga en su sitio)
    static float AlturaMontana(float r) => -0.6f - Mathf.Max(0f, r - 52f) / 118f * 94.4f;

    static bool CrearTerreno()
    {
        Juego pasto = Cargar("Pasto");
        if (pasto == null) return false;
        Juego roca = Cargar("Roca") ?? pasto;

        GameObject viejo = GameObject.Find("TerrenoMonserrate");
        if (viejo != null) Object.DestroyImmediate(viejo);

        const float tam = 760f;       // metros
        const float baseY = -100f;
        const float altoMax = 100f;
        const int res = 513;
        Vector3 centro = new Vector3(0f, 0f, 9f);
        Vector3 origen = new Vector3(centro.x - tam / 2f, baseY, centro.z - tam / 2f);

        TerrainData datos = new TerrainData();
        datos.heightmapResolution = res;
        datos.size = new Vector3(tam, altoMax, tam);

        float[,] alturas = new float[res, res];
        for (int iz = 0; iz < res; iz++)
        {
            for (int ix = 0; ix < res; ix++)
            {
                float x = origen.x + ix / (float)(res - 1) * tam;
                float z = origen.z + iz / (float)(res - 1) * tam;
                float r = new Vector2(x - centro.x, z - centro.z).magnitude;
                float y = AlturaMontana(r);
                // Lomas y canadas en la ladera (nada debajo del santuario ni sobre Bogota)
                float ladera = Mathf.Clamp01((r - 56f) / 40f) * Mathf.Clamp01((175f - r) / 25f);
                float grande = (Mathf.PerlinNoise(x * 0.012f + 31f, z * 0.012f + 7f) - 0.5f) * 14f;
                float fino = (Mathf.PerlinNoise(x * 0.06f, z * 0.06f) - 0.5f) * 3f;
                y += (grande + fino) * ladera;
                if (r > 175f) y = -95f + (Mathf.PerlinNoise(x * 0.02f, z * 0.02f) - 0.5f) * 1.5f;
                alturas[iz, ix] = Mathf.Clamp01((y - baseY) / altoMax);
            }
        }
        datos.SetHeights(0, 0, alturas);

        // Capas: pasto y roca
        TerrainLayer capaPasto = Capa("Pasto", pasto, 4f);
        TerrainLayer capaRoca = Capa("Roca", roca, 6f);
        datos.terrainLayers = new[] { capaPasto, capaRoca };
        datos.alphamapResolution = 256;
        int ar = datos.alphamapResolution;
        float[,,] mapa = new float[ar, ar, 2];
        for (int y = 0; y < ar; y++)
        {
            for (int x = 0; x < ar; x++)
            {
                float empinado = datos.GetSteepness(x / (float)(ar - 1), y / (float)(ar - 1));
                float r = Mathf.Clamp01((empinado - 28f) / 14f);
                r = Mathf.Clamp01(r + (Mathf.PerlinNoise(x * 0.15f, y * 0.15f) - 0.5f) * 0.4f);
                mapa[y, x, 0] = 1f - r;
                mapa[y, x, 1] = r;
            }
        }
        datos.SetAlphamaps(0, 0, mapa);

        // Arboles
        GameObject arbol = BuscarArbol();
        if (arbol != null)
        {
            datos.treePrototypes = new[] { new TreePrototype { prefab = arbol } };
            List<TreeInstance> arboles = new List<TreeInstance>();
            Random.State antes = Random.state;
            Random.InitState(77);
            for (int i = 0; i < 3000 && arboles.Count < 900; i++)
            {
                float ang = Random.Range(0f, Mathf.PI * 2f);
                float rr = Random.Range(58f, 200f);
                float wx = centro.x + Mathf.Cos(ang) * rr, wz = centro.z + Mathf.Sin(ang) * rr;
                if (wx < -160f && Mathf.Abs(wz) < 300f && rr > 150f) continue; // dejar ver Bogota
                float nx = (wx - origen.x) / tam, nz = (wz - origen.z) / tam;
                if (datos.GetSteepness(nx, nz) > 38f) continue;
                float esc = Random.Range(0.8f, 1.5f);
                arboles.Add(new TreeInstance
                {
                    position = new Vector3(nx, datos.GetInterpolatedHeight(nx, nz) / altoMax, nz),
                    widthScale = esc,
                    heightScale = esc * Random.Range(0.9f, 1.15f),
                    rotation = Random.Range(0f, Mathf.PI * 2f),
                    color = Color.Lerp(Color.white, new Color(0.85f, 0.9f, 0.8f), Random.value),
                    lightmapColor = Color.white,
                    prototypeIndex = 0
                });
            }
            Random.state = antes;
            datos.SetTreeInstances(arboles.ToArray(), true);
        }

        string rutaDatos = Generado + "/TerrenoMonserrate.asset";
        if (File.Exists(rutaDatos)) AssetDatabase.DeleteAsset(rutaDatos);
        AssetDatabase.CreateAsset(datos, rutaDatos);

        GameObject go = Terrain.CreateTerrainGameObject(datos);
        go.name = "TerrenoMonserrate";
        go.transform.position = origen;
        Terrain t = go.GetComponent<Terrain>();
        t.treeDistance = 900f;
        t.treeBillboardDistance = 180f;
        t.basemapDistance = 400f;
        t.heightmapPixelError = 3f;
        Shader sTerreno = Shader.Find("Universal Render Pipeline/Terrain/Lit");
        if (sTerreno != null)
        {
            string rutaMat = Generado + "/TerrenoMat.mat";
            Material mt = AssetDatabase.LoadAssetAtPath<Material>(rutaMat);
            if (mt == null) { mt = new Material(sTerreno); AssetDatabase.CreateAsset(mt, rutaMat); }
            t.materialTemplate = mt;
        }
        // El terreno es solo paisaje: que no lo usen para caminar (el NavMesh no cambia)
        Object.DestroyImmediate(go.GetComponent<TerrainCollider>());

        // Apagar la montana de cono y los pinos de bloque de la ladera
        Transform paisaje = GameObject.Find("MAPA_MONSERRATE")?.transform.Find("Paisaje");
        if (paisaje != null)
        {
            foreach (Transform h in paisaje)
            {
                if (h.name == "Montana" || h.name == "SueloBogota") h.gameObject.SetActive(false);
                if (arbol != null && (h.name == "Tronco" || h.name == "Copa")) h.gameObject.SetActive(false);
            }
        }
        return true;
    }

    static TerrainLayer Capa(string nombre, Juego j, float metros)
    {
        string ruta = Generado + "/Capa_" + nombre + ".terrainlayer";
        TerrainLayer capa = AssetDatabase.LoadAssetAtPath<TerrainLayer>(ruta);
        if (capa == null)
        {
            capa = new TerrainLayer();
            AssetDatabase.CreateAsset(capa, ruta);
        }
        capa.diffuseTexture = j.color;
        capa.normalMapTexture = j.normal;
        capa.tileSize = new Vector2(metros, metros);
        capa.smoothness = 0.05f;
        capa.metallic = 0f;
        EditorUtility.SetDirty(capa);
        return capa;
    }

    static GameObject BuscarArbol()
    {
        string carpeta = Raiz + "/Arbol";
        if (AssetDatabase.IsValidFolder(carpeta))
        {
            string[] guids = AssetDatabase.FindAssets("t:GameObject", new[] { carpeta });
            foreach (string g in guids)
            {
                GameObject a = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(g));
                if (a != null && a.GetComponentInChildren<Renderer>() != null) return a;
            }
        }
        return null;
    }
}
