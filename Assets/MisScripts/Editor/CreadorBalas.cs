using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Unity.FPS.Game;
using Unity.FPS.Gameplay;

// Herramienta de editor: cambia las balas de energia de la plantilla por
// balas trazadoras, pone fogonazo en la boca del canon y asigna sonidos
// de disparo si existen en Assets/Sonidos.
// Se usa desde: Herramientas > Crear balas realistas
// IMPORTANTE: este archivo debe estar dentro de una carpeta llamada "Editor".
public static class CreadorBalas
{
    const string Carpeta = "Assets/Armas";
    const string CarpetaSonidos = "Assets/Sonidos";
    const string PrefabSoldado = "Assets/Soldado/Enemy_Soldado.prefab";

    [MenuItem("Herramientas/Crear balas realistas")]
    public static void Crear()
    {
        PlayerWeaponsManager armasJugador = Object.FindAnyObjectByType<PlayerWeaponsManager>();
        if (armasJugador == null)
        {
            Error("No encontré al jugador en la escena abierta.\nAbran la escena Rondas y vuelvan a intentar.");
            return;
        }

        var armas = armasJugador.StartingWeapons.Where(a => a != null).ToList();
        if (armas.Count == 0 || armas[0].ProjectilePrefab == null)
        {
            Error("Las armas del jugador no tienen bala para usar como base.\nPrimero usen 'Herramientas > Crear armas del jugador'.");
            return;
        }

        if (!AssetDatabase.IsValidFolder(Carpeta)) AssetDatabase.CreateFolder("Assets", "Armas");

        Material matTrazadora = CrearMaterialTrazadora();
        GameObject fogonazo = CrearFogonazo();

        // Bala del jugador
        ProjectileBase balaJugador = CrearBala(armas[0].ProjectilePrefab, "Bala_Jugador",
            new Color(1f, 0.85f, 0.4f), 25f, matTrazadora);

        int armasCambiadas = 0;
        foreach (WeaponController arma in armas)
        {
            string ruta = AssetDatabase.GetAssetPath(arma.gameObject);
            if (string.IsNullOrEmpty(ruta) || !ruta.StartsWith(Carpeta)) continue;

            string sonido = arma.WeaponName == "M1911" ? "Disparo_Pistola" : "Disparo_Rifle";
            ConfigurarArma(ruta, balaJugador, fogonazo, sonido, false);
            armasCambiadas++;
        }

        // Bala de los soldados
        bool soldadoCambiado = false;
        if (File.Exists(PrefabSoldado))
        {
            GameObject raiz = PrefabUtility.LoadPrefabContents(PrefabSoldado);
            ProjectileBase baseEnemigo = null;
            try
            {
                WeaponController armaSoldado = raiz.GetComponentInChildren<WeaponController>(true);
                if (armaSoldado != null) baseEnemigo = armaSoldado.ProjectilePrefab;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(raiz);
            }

            if (baseEnemigo != null)
            {
                ProjectileBase balaEnemigo = CrearBala(baseEnemigo, "Bala_Enemigo",
                    new Color(1f, 0.45f, 0.2f), -1f, matTrazadora);
                ConfigurarArma(PrefabSoldado, balaEnemigo, fogonazo, "Disparo_Enemigo", true);
                soldadoCambiado = true;
            }
        }

        AssetDatabase.SaveAssets();

        EditorUtility.DisplayDialog("¡Balas listas!",
            "Armas del jugador cambiadas: " + armasCambiadas + "\n" +
            "Soldados cambiados: " + (soldadoCambiado ? "sí" : "no") + "\n\n" +
            "Si ponen sonidos en la carpeta Assets/Sonidos con los nombres Disparo_Rifle, " +
            "Disparo_Pistola y Disparo_Enemigo, usen esta herramienta otra vez para ponerlos.", "Listo");
    }

    static ProjectileBase CrearBala(ProjectileBase baseBala, string nombre, Color color, float dano, Material mat)
    {
        string rutaBase = AssetDatabase.GetAssetPath(baseBala.gameObject);
        string ruta = Carpeta + "/" + nombre + ".prefab";

        // Si la base ya es nuestra bala (se uso la herramienta antes), la reconfiguramos
        if (rutaBase != ruta)
        {
            AssetDatabase.DeleteAsset(ruta);
            AssetDatabase.CopyAsset(rutaBase, ruta);
        }

        GameObject raiz = PrefabUtility.LoadPrefabContents(ruta);
        try
        {
            // Esconder la bolita de energia
            foreach (Renderer r in raiz.GetComponentsInChildren<Renderer>(true))
            {
                if (!(r is TrailRenderer)) r.enabled = false;
            }
            foreach (Light l in raiz.GetComponentsInChildren<Light>(true)) l.enabled = false;

            // Rayita trazadora
            TrailRenderer trazo = raiz.GetComponent<TrailRenderer>();
            if (trazo == null) trazo = raiz.AddComponent<TrailRenderer>();
            trazo.time = 0.04f;
            trazo.minVertexDistance = 0.1f;
            trazo.widthCurve = AnimationCurve.Linear(0f, 0.025f, 1f, 0f);
            trazo.sharedMaterial = mat;
            trazo.shadowCastingMode = ShadowCastingMode.Off;
            trazo.receiveShadows = false;
            trazo.emitting = true;

            Gradient degradado = new Gradient();
            degradado.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(color, 0.3f), new GradientColorKey(color, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.5f), new GradientAlphaKey(0f, 1f) });
            trazo.colorGradient = degradado;

            // Mas rapida, como una bala real
            ProjectileStandard proyectil = raiz.GetComponent<ProjectileStandard>();
            if (proyectil != null)
            {
                proyectil.Speed = 250f;
                proyectil.GravityDownAcceleration = 0f;
                if (dano > 0f) proyectil.Damage = dano;
            }

            PrefabUtility.SaveAsPrefabAsset(raiz, ruta);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(raiz);
        }

        return AssetDatabase.LoadAssetAtPath<GameObject>(ruta).GetComponent<ProjectileBase>();
    }

    static void ConfigurarArma(string rutaPrefab, ProjectileBase bala, GameObject fogonazo, string nombreSonido, bool buscarEnHijos)
    {
        GameObject raiz = PrefabUtility.LoadPrefabContents(rutaPrefab);
        try
        {
            WeaponController arma = buscarEnHijos
                ? raiz.GetComponentInChildren<WeaponController>(true)
                : raiz.GetComponent<WeaponController>();
            if (arma == null) return;

            arma.ProjectilePrefab = bala;
            arma.MuzzleFlashPrefab = fogonazo;

            AudioClip sonido = BuscarSonido(nombreSonido);
            if (sonido != null) arma.ShootSfx = sonido;

            PrefabUtility.SaveAsPrefabAsset(raiz, rutaPrefab);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(raiz);
        }
    }

    static AudioClip BuscarSonido(string nombre)
    {
        if (!AssetDatabase.IsValidFolder(CarpetaSonidos)) return null;
        return AssetDatabase.FindAssets("t:AudioClip", new[] { CarpetaSonidos })
            .Select(AssetDatabase.GUIDToAssetPath)
            .Where(r => Path.GetFileNameWithoutExtension(r) == nombre)
            .Select(r => AssetDatabase.LoadAssetAtPath<AudioClip>(r))
            .FirstOrDefault();
    }

    static Material CrearMaterialTrazadora()
    {
        string ruta = Carpeta + "/Trazadora.mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(ruta);
        if (mat == null)
        {
            mat = new Material(Shader.Find("Sprites/Default"));
            AssetDatabase.CreateAsset(mat, ruta);
        }
        return mat;
    }

    static GameObject CrearFogonazo()
    {
        string ruta = Carpeta + "/Fogonazo.prefab";

        // Textura del destello (una estrella brillante), generada por codigo
        string rutaTextura = Carpeta + "/Fogonazo.png";
        if (!File.Exists(rutaTextura))
        {
            const int tam = 128;
            Texture2D tex = new Texture2D(tam, tam, TextureFormat.RGBA32, false);
            for (int y = 0; y < tam; y++)
            {
                for (int x = 0; x < tam; x++)
                {
                    float dx = (x - tam / 2f) / (tam / 2f);
                    float dy = (y - tam / 2f) / (tam / 2f);
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float angulo = Mathf.Atan2(dy, dx);
                    float puntas = 0.55f + 0.45f * Mathf.Pow(Mathf.Abs(Mathf.Cos(angulo * 3f)), 6f);
                    float a = Mathf.Clamp01(1f - r / puntas);
                    a = a * a;
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            File.WriteAllBytes(rutaTextura, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(rutaTextura);

            TextureImporter ti = (TextureImporter)AssetImporter.GetAtPath(rutaTextura);
            ti.alphaIsTransparency = true;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.mipmapEnabled = false;
            ti.SaveAndReimport();
        }
        Texture2D textura = AssetDatabase.LoadAssetAtPath<Texture2D>(rutaTextura);

        string rutaMat = Carpeta + "/Fogonazo.mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(rutaMat);
        if (mat == null)
        {
            mat = new Material(Shader.Find("Sprites/Default"));
            AssetDatabase.CreateAsset(mat, rutaMat);
        }
        mat.mainTexture = textura;
        mat.color = new Color(1f, 0.8f, 0.45f, 1f);
        EditorUtility.SetDirty(mat);

        GameObject raiz = new GameObject("Fogonazo");

        // Dos planos cruzados para que se vea de frente y de lado
        for (int i = 0; i < 2; i++)
        {
            GameObject plano = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Object.DestroyImmediate(plano.GetComponent<Collider>());
            plano.name = "Destello" + (i + 1);
            plano.transform.SetParent(raiz.transform, false);
            plano.transform.localPosition = new Vector3(0f, 0f, 0.05f);
            plano.transform.localRotation = i == 0 ? Quaternion.identity : Quaternion.Euler(0f, 90f, 0f);
            plano.transform.localScale = i == 0 ? Vector3.one * 0.25f : new Vector3(0.35f, 0.15f, 1f);
            MeshRenderer mr = plano.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        Light luz = raiz.AddComponent<Light>();
        luz.type = LightType.Point;
        luz.color = new Color(1f, 0.75f, 0.4f);
        luz.range = 5f;
        luz.intensity = 4f;
        luz.shadows = LightShadows.None;

        raiz.AddComponent<FogonazoCorto>();

        GameObject guardado = PrefabUtility.SaveAsPrefabAsset(raiz, ruta);
        Object.DestroyImmediate(raiz);
        return guardado;
    }

    static void Error(string mensaje)
    {
        Debug.LogError("Crear balas: " + mensaje.Replace("\n", " "));
        EditorUtility.DisplayDialog("No se pudieron crear las balas", mensaje, "OK");
    }
}
