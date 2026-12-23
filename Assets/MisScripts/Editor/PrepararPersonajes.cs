using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Herramientas > Preparar personajes criollos
// Revisa los .fbx de Mixamo que metan en Assets/Personajes y los deja listos:
//  - Humanoide (para que usen las mismas animaciones de los soldados)
//  - Saca las texturas y se las conecta a los materiales (URP)
// Despues el GestorRondas los usa solos para vestir a los enemigos.
public static class PrepararPersonajes
{
    public const string Carpeta = "Assets/Personajes";

    [MenuItem("Herramientas/Preparar personajes criollos")]
    static void Menu()
    {
        if (!AssetDatabase.IsValidFolder(Carpeta))
        {
            AssetDatabase.CreateFolder("Assets", "Personajes");
            EditorUtility.DisplayDialog("Personajes",
                "Les cree la carpeta Assets/Personajes.\n\nMetan ahi los .fbx que bajaron de Mixamo y vuelvan a darle a este boton.", "OK");
            return;
        }

        string[] fbx = Directory.GetFiles(Carpeta, "*.fbx", SearchOption.TopDirectoryOnly).Select(f => f.Replace('\\', '/')).ToArray();
        if (fbx.Length == 0)
        {
            EditorUtility.DisplayDialog("Personajes", "No hay ningun .fbx en Assets/Personajes.", "OK");
            return;
        }

        List<string> listos = new List<string>(), problemas = new List<string>();
        for (int i = 0; i < fbx.Length; i++)
        {
            EditorUtility.DisplayProgressBar("Personajes", Path.GetFileName(fbx[i]), (i + 0.5f) / fbx.Length);
            string error = Preparar(fbx[i]);
            if (error == null) listos.Add(Path.GetFileNameWithoutExtension(fbx[i]));
            else problemas.Add(Path.GetFileNameWithoutExtension(fbx[i]) + ": " + error);
        }
        EditorUtility.ClearProgressBar();

        // Pasarselos al GestorRondas de la escena abierta
        GestorRondas g = Object.FindAnyObjectByType<GestorRondas>();
        if (g != null)
        {
            g.modelosCriollos = Modelos();
            EditorUtility.SetDirty(g);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(g.gameObject.scene);
            UnityEditor.SceneManagement.EditorSceneManager.SaveOpenScenes();
        }

        string msg = listos.Count > 0 ? "Listos (" + listos.Count + "):\n- " + string.Join("\n- ", listos) : "Ninguno quedo listo.";
        if (problemas.Count > 0) msg += "\n\nCon problemas:\n- " + string.Join("\n- ", problemas);
        msg += "\n\nDenle Play: los enemigos saldran con estos cuerpos.";
        EditorUtility.DisplayDialog("Personajes", msg, "¡Vamos!");
    }

    // Todos los personajes humanoides validos de la carpeta
    public static GameObject[] Modelos()
    {
        List<GameObject> lista = new List<GameObject>();
        if (!AssetDatabase.IsValidFolder(Carpeta)) return lista.ToArray();
        foreach (string f in Directory.GetFiles(Carpeta, "*.fbx", SearchOption.TopDirectoryOnly))
        {
            string ruta = f.Replace('\\', '/');
            GameObject go = AssetDatabase.LoadAssetAtPath<GameObject>(ruta);
            Avatar av = AssetDatabase.LoadAllAssetsAtPath(ruta).OfType<Avatar>().FirstOrDefault();
            if (go != null && av != null && av.isHuman && av.isValid) lista.Add(go);
        }
        return lista.ToArray();
    }

    static string Preparar(string ruta)
    {
        ModelImporter mi = AssetImporter.GetAtPath(ruta) as ModelImporter;
        if (mi == null) return "no es un modelo";

        mi.animationType = ModelImporterAnimationType.Human;
        mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
        mi.importAnimation = false;
        mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        mi.SaveAndReimport();

        // Texturas: sacarlas de adentro del .fbx a una carpeta
        string nombre = Path.GetFileNameWithoutExtension(ruta);
        string carpetaTex = Carpeta + "/" + nombre + "_Texturas";
        if (!AssetDatabase.IsValidFolder(carpetaTex))
        {
            AssetDatabase.CreateFolder(Carpeta, nombre + "_Texturas");
            mi.ExtractTextures(carpetaTex);
            AssetDatabase.Refresh();
            mi.SaveAndReimport();
        }

        // Conectar texturas a materiales que hayan quedado sin color
        ConectarTexturas(ruta, carpetaTex);

        Avatar av = AssetDatabase.LoadAllAssetsAtPath(ruta).OfType<Avatar>().FirstOrDefault();
        if (av == null || !av.isValid || !av.isHuman) return "Unity no lo reconocio como humano (¿lo bajaron en T-pose y con esqueleto?)";
        return null;
    }

    public static void ConectarTexturas(string rutaModelo, string carpetaTex)
    {
        ModelImporter mi = AssetImporter.GetAtPath(rutaModelo) as ModelImporter;
        GameObject modelo = AssetDatabase.LoadAssetAtPath<GameObject>(rutaModelo);
        if (mi == null || modelo == null) return;

        // Texturas sacadas del .fbx + las que vengan sueltas al lado (asi las entrega Meshy)
        string nombreModelo = Path.GetFileNameWithoutExtension(rutaModelo).ToLower();
        List<string> lista = new List<string>();
        if (AssetDatabase.IsValidFolder(carpetaTex))
            lista.AddRange(AssetDatabase.FindAssets("t:Texture2D", new[] { carpetaTex }).Select(AssetDatabase.GUIDToAssetPath));
        foreach (string f in Directory.GetFiles(Path.GetDirectoryName(rutaModelo), "*.*", SearchOption.TopDirectoryOnly))
        {
            string r = f.Replace('\\', '/');
            string ext = Path.GetExtension(r).ToLower();
            if (ext != ".png" && ext != ".jpg" && ext != ".jpeg" && ext != ".tga") continue;
            if (!Path.GetFileNameWithoutExtension(r).ToLower().StartsWith(nombreModelo)) continue;
            lista.Add(r);
        }
        string[] texturas = lista.Distinct().ToArray();
        if (texturas.Length == 0) return;

        string carpetaModelo = Path.GetDirectoryName(rutaModelo).Replace('\\', '/');
        string carpetaMat = carpetaModelo + "/" + Path.GetFileNameWithoutExtension(rutaModelo) + "_Materiales";
        bool cambio = false;
        HashSet<string> hechos = new HashSet<string>();

        foreach (Renderer rend in modelo.GetComponentsInChildren<Renderer>(true))
        {
            foreach (Material m in rend.sharedMaterials)
            {
                if (m == null || !hechos.Add(m.name)) continue;

                string color = Elegir(texturas, m.name, new[] { "diffuse", "albedo", "basecolor", "base_color", "color", "_d" })
                            ?? ColorSinSufijo(texturas);
                if (color == null) continue;
                string normal = Elegir(texturas, m.name, new[] { "normal", "_n" });
                string rugosidad = Elegir(texturas, m.name, new[] { "roughness", "rough" });
                string metal = Elegir(texturas, m.name, new[] { "metallic", "metal" });

                if (!AssetDatabase.IsValidFolder(carpetaMat))
                    AssetDatabase.CreateFolder(carpetaModelo, Path.GetFileNameWithoutExtension(rutaModelo) + "_Materiales");
                string rutaMat = carpetaMat + "/" + m.name + ".mat";
                Material nuevo = AssetDatabase.LoadAssetAtPath<Material>(rutaMat);
                if (nuevo == null)
                {
                    nuevo = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                    AssetDatabase.CreateAsset(nuevo, rutaMat);
                }
                Texture2D tc = AssetDatabase.LoadAssetAtPath<Texture2D>(color);
                nuevo.SetTexture("_BaseMap", tc);
                nuevo.mainTexture = tc;
                nuevo.SetColor("_BaseColor", Color.white);
                nuevo.SetFloat("_Smoothness", 0.25f);

                if (normal != null)
                {
                    TextureImporter ti = AssetImporter.GetAtPath(normal) as TextureImporter;
                    if (ti != null && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; ti.SaveAndReimport(); }
                    nuevo.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(normal));
                    nuevo.SetFloat("_BumpScale", 1f);
                    nuevo.EnableKeyword("_NORMALMAP");
                }

                // Rugosidad + metal -> el mapa que usa Unity (metal en rojo, suavidad en alfa)
                if (rugosidad != null || metal != null)
                {
                    Texture2D ms = MetalSuavidad(rugosidad, metal, carpetaMat + "/" + m.name + "_MetalSuavidad.png");
                    if (ms != null)
                    {
                        nuevo.SetTexture("_MetallicGlossMap", ms);
                        nuevo.SetFloat("_Smoothness", 1f);
                        nuevo.SetFloat("_Metallic", 1f);
                        nuevo.SetFloat("_SmoothnessTextureChannel", 0f);
                        nuevo.EnableKeyword("_METALLICSPECGLOSSMAP");
                    }
                }
                EditorUtility.SetDirty(nuevo);
                mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), m.name), nuevo);
                cambio = true;
            }
        }
        if (cambio) mi.SaveAndReimport();
    }

    // Meshy llama a la de color solo "...-texture.png": la que no dice normal, rugosidad ni metal
    static string ColorSinSufijo(string[] texturas)
    {
        string[] otras = { "normal", "rough", "metal", "_ao", "occlusion", "emission", "height", "disp" };
        foreach (string t in texturas)
        {
            string n = Path.GetFileNameWithoutExtension(t).ToLower();
            if (!otras.Any(o => n.Contains(o))) return t;
        }
        return null;
    }

    static Texture2D MetalSuavidad(string rutaRugosidad, string rutaMetal, string salida)
    {
        Texture2D rug = Leer(rutaRugosidad), met = Leer(rutaMetal);
        Texture2D refTex = rug ?? met;
        if (refTex == null) return null;
        int w = Mathf.Min(refTex.width, 2048), h = Mathf.Min(refTex.height, 2048);
        Color32[] o = new Color32[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float u = (x + 0.5f) / w, v = (y + 0.5f) / h;
                float r = rug != null ? rug.GetPixelBilinear(u, v).r : 0.7f;
                float mt = met != null ? met.GetPixelBilinear(u, v).r : 0f;
                o[y * w + x] = new Color32((byte)(mt * 255), 0, 0, (byte)((1f - r) * 255));
            }
        if (rug != null) Object.DestroyImmediate(rug);
        if (met != null) Object.DestroyImmediate(met);
        Texture2D t = new Texture2D(w, h, TextureFormat.RGBA32, false);
        t.SetPixels32(o);
        t.Apply();
        File.WriteAllBytes(salida, t.EncodeToPNG());
        Object.DestroyImmediate(t);
        AssetDatabase.ImportAsset(salida);
        TextureImporter ti = AssetImporter.GetAtPath(salida) as TextureImporter;
        if (ti != null)
        {
            ti.sRGBTexture = false;
            ti.alphaSource = TextureImporterAlphaSource.FromInput;
            ti.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(salida);
    }

    static Texture2D Leer(string ruta)
    {
        if (string.IsNullOrEmpty(ruta) || !File.Exists(ruta)) return null;
        Texture2D t = new Texture2D(2, 2);
        t.LoadImage(File.ReadAllBytes(ruta));
        return t;
    }

    // La textura que mas se parece al nombre del material y que tenga la palabra clave
    static string Elegir(string[] texturas, string material, string[] claves)
    {
        string mat = material.ToLower();
        string mejor = null;
        int mejorPuntaje = -1;
        foreach (string t in texturas)
        {
            string n = Path.GetFileNameWithoutExtension(t).ToLower();
            if (!claves.Any(k => n.Contains(k))) continue;
            int comun = 0;
            while (comun < n.Length && comun < mat.Length && n[comun] == mat[comun]) comun++;
            int puntaje = comun + (n.Contains(mat) ? 20 : 0);
            // Los numeros de Mixamo (1001, 1002...) ayudan a emparejar
            foreach (string num in new[] { "1001", "1002", "1003", "1004" })
                if (n.Contains(num) && mat.Contains(num)) puntaje += 10;
            if (puntaje > mejorPuntaje) { mejorPuntaje = puntaje; mejor = t; }
        }
        return mejor;
    }
}
