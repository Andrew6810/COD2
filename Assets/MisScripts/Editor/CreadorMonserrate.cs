using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

// Herramientas > Crear mapa Monserrate
// Crea la escena Assets/Monserrate/Monserrate.unity copiando la escena de rondas
// (jugador, gestores, armeria) y construye encima el santuario de Monserrate:
// iglesia, terraza, escaleras, plaza con cobertura, senderos de entrada,
// montana con pinos, cerros, teleferico y Bogota abajo. Al final hornea el NavMesh.
public static partial class CreadorMonserrate
{
    const string Carpeta = "Assets/Monserrate";
    const string RutaEscena = Carpeta + "/Monserrate.unity";
    const string EscenaBase = "Assets/Rondas.unity";

    const float AltoTerraza = 3.1f;   // altura del piso de arriba (iglesia)

    static Dictionary<string, Material> mats;
    static Transform raiz;
    static Transform grupoActual;
    static readonly List<Transform> puntosAparicion = new List<Transform>();
    static int contadorLuces;

    [MenuItem("Herramientas/Crear mapa Monserrate")]
    static void Crear()
    {
        string origen = File.Exists(EscenaBase) ? EscenaBase : SceneManager.GetActiveScene().path;
        if (string.IsNullOrEmpty(origen) || origen == RutaEscena)
        {
            EditorUtility.DisplayDialog("Monserrate", "No encontre la escena de rondas (Assets/Rondas.unity).", "OK");
            return;
        }
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        if (!AssetDatabase.IsValidFolder(Carpeta)) AssetDatabase.CreateFolder("Assets", "Monserrate");
        if (File.Exists(RutaEscena))
        {
            if (!EditorUtility.DisplayDialog("Monserrate",
                "Ya existe la escena Monserrate. ¿La vuelvo a crear desde cero? (se pierde lo que le hayan cambiado a mano)",
                "Si, crearla de nuevo", "Cancelar")) return;
            AssetDatabase.DeleteAsset(RutaEscena);
        }
        AssetDatabase.CopyAsset(origen, RutaEscena);
        Scene escena = EditorSceneManager.OpenScene(RutaEscena, OpenSceneMode.Single);

        try
        {
            EditorUtility.DisplayProgressBar("Monserrate", "Quitando el nivel viejo...", 0.05f);
            ApagarNivelViejo(escena);

            EditorUtility.DisplayProgressBar("Monserrate", "Materiales y texturas...", 0.1f);
            CrearMateriales();

            puntosAparicion.Clear();
            contadorLuces = 0;
            raiz = new GameObject("MAPA_MONSERRATE").transform;

            EditorUtility.DisplayProgressBar("Monserrate", "Plaza y terraza...", 0.2f);
            ConstruirPisos();
            ConstruirEscaleras();
            ConstruirMuros();

            EditorUtility.DisplayProgressBar("Monserrate", "Iglesia...", 0.35f);
            ConstruirIglesia();
            ConstruirCasas();

            EditorUtility.DisplayProgressBar("Monserrate", "Plaza, toldos y faroles...", 0.5f);
            ConstruirPlaza();
            ConstruirSenderos();

            EditorUtility.DisplayProgressBar("Monserrate", "Montana, pinos y Bogota...", 0.65f);
            ConstruirPaisaje();

            EditorUtility.DisplayProgressBar("Monserrate", "Detalles: letrero, murales, barrio...", 0.72f);
            ConstruirDetalles(raiz);

            EditorUtility.DisplayProgressBar("Monserrate", "Jugador, enemigos y ambiente...", 0.8f);
            ConfigurarJuego();
            Ambiente();

            EditorUtility.DisplayProgressBar("Monserrate", "Horneando el piso azul (NavMesh)...", 0.9f);
            bool navOk = HornearNavMesh();

            MarcarEstatico(raiz);
            EditorUtility.DisplayProgressBar("Monserrate", "Mejorando graficos...", 0.95f);
            MejorarGraficos.AplicarProyecto();
            MejorarGraficos.AplicarEnEscena();
            EditorSceneManager.MarkSceneDirty(escena);
            EditorSceneManager.SaveScene(escena);
            AgregarABuild();

            EditorUtility.ClearProgressBar();
            EditorUtility.DisplayDialog("Monserrate",
                "¡Listo! Se creo la escena Monserrate (Assets/Monserrate).\n\n" +
                (navOk ? "El NavMesh quedo horneado." : "OJO: no pude hornear el NavMesh. Seleccionen NavMeshSurface y denle Bake.") +
                "\n\nDenle Play para probar.", "¡Vamos!");
        }
        catch (System.Exception e)
        {
            EditorUtility.ClearProgressBar();
            Debug.LogException(e);
            EditorUtility.DisplayDialog("Monserrate", "Algo fallo creando el mapa. Revisen la Console.\n\n" + e.Message, "OK");
        }
    }

    // ---------------------------------------------------------------
    // Escena
    // ---------------------------------------------------------------

    static void ApagarNivelViejo(Scene escena)
    {
        string[] prefijos = { "Level", "Patrol", "Floor_", "Room_", "Dun_", "Pit_", "HighStep", "Enemy_",
                              "Pickup_", "VFX_", "Sign_", "Aparicion" };
        foreach (GameObject go in escena.GetRootGameObjects())
        {
            foreach (string p in prefijos)
            {
                if (go.name.StartsWith(p)) { go.SetActive(false); break; }
            }
        }
    }

    static void ConfigurarJuego()
    {
        // Jugador al sur de la plaza mirando a la iglesia
        Unity.FPS.Gameplay.PlayerCharacterController pj = Object.FindAnyObjectByType<Unity.FPS.Gameplay.PlayerCharacterController>();
        if (pj != null)
        {
            pj.transform.SetPositionAndRotation(new Vector3(0f, 0.15f, -20f), Quaternion.identity);
            foreach (Camera c in pj.GetComponentsInChildren<Camera>(true))
            {
                if (c.farClipPlane >= 100f && c.farClipPlane < 1500f) c.farClipPlane = 1500f;   // para ver Bogota abajo
            }
        }

        // Armeria contra el muro oeste de la plaza
        GameObject estacion = GameObject.Find("EstacionArmas");
        if (estacion != null)
            estacion.transform.SetPositionAndRotation(new Vector3(-26.5f, 0f, -4f), Quaternion.Euler(0f, 90f, 0f));

        // Puntos de aparicion: al final de los senderos
        GestorRondas gestor = Object.FindAnyObjectByType<GestorRondas>();
        if (gestor != null)
        {
            SerializedObject so = new SerializedObject(gestor);
            SerializedProperty lista = so.FindProperty("puntosAparicion");
            lista.arraySize = puntosAparicion.Count;
            for (int i = 0; i < puntosAparicion.Count; i++)
                lista.GetArrayElementAtIndex(i).objectReferenceValue = puntosAparicion[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }

    static void Ambiente()
    {
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = new Color(0.72f, 0.81f, 0.93f);
        RenderSettings.fogDensity = 0.0016f;

        foreach (Light l in Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude))
        {
            if (l.type != LightType.Directional) continue;
            l.transform.rotation = Quaternion.Euler(38f, -35f, 0f);
            l.color = new Color(1f, 0.96f, 0.9f);
            l.intensity = 1.25f;
            l.shadows = LightShadows.Soft;
            break;
        }
    }

    static bool HornearNavMesh()
    {
        NavMeshSurface surf = Object.FindAnyObjectByType<NavMeshSurface>();
        if (surf == null)
        {
            surf = new GameObject("NavMeshSurface").AddComponent<NavMeshSurface>();
        }
        surf.collectObjects = CollectObjects.All;
        surf.useGeometry = NavMeshCollectGeometry.PhysicsColliders; // el paisaje no tiene colisiones: no se camina
        surf.layerMask = ~0;

        surf.RemoveData();
        surf.navMeshData = null;
        surf.BuildNavMesh();
        if (surf.navMeshData == null) return false;

        string ruta = Carpeta + "/NavMesh_Monserrate.asset";
        if (File.Exists(ruta)) AssetDatabase.DeleteAsset(ruta);
        AssetDatabase.CreateAsset(surf.navMeshData, ruta);
        EditorUtility.SetDirty(surf);
        return true;
    }

    static void AgregarABuild()
    {
        List<EditorBuildSettingsScene> lista = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
        if (lista.Exists(s => s.path == RutaEscena)) return;
        lista.Add(new EditorBuildSettingsScene(RutaEscena, true));
        EditorBuildSettings.scenes = lista.ToArray();
    }

    static void MarcarEstatico(Transform t)
    {
        foreach (MeshRenderer r in t.GetComponentsInChildren<MeshRenderer>(true))
            GameObjectUtility.SetStaticEditorFlags(r.gameObject, StaticEditorFlags.BatchingStatic);
    }

    // ---------------------------------------------------------------
    // Materiales y texturas
    // ---------------------------------------------------------------

    static void CrearMateriales()
    {
        mats = new Dictionary<string, Material>();
        if (!AssetDatabase.IsValidFolder(Carpeta + "/Materiales")) AssetDatabase.CreateFolder(Carpeta, "Materiales");
        if (!AssetDatabase.IsValidFolder(Carpeta + "/Texturas")) AssetDatabase.CreateFolder(Carpeta, "Texturas");

        Texture2D adoquin = TexturaPiedra("Adoquin", 1234, 6, 0.62f, 0.6f, 0.57f, 0.32f);
        Texture2D muro = TexturaPiedra("MuroPiedra", 777, 4, 0.72f, 0.68f, 0.6f, 0.4f);

        Mat("Blanco", new Color(0.95f, 0.94f, 0.9f), 0.15f);
        Mat("Teja", new Color(0.72f, 0.28f, 0.17f), 0.1f);
        Mat("PiedraPiso", Color.white, 0.1f, adoquin);
        Mat("PiedraMuro", Color.white, 0.05f, muro);
        Mat("Camino", new Color(0.55f, 0.48f, 0.38f), 0.05f, adoquin);
        Mat("Cesped", new Color(0.32f, 0.46f, 0.22f), 0.05f);
        Mat("Seto", new Color(0.2f, 0.38f, 0.17f), 0.05f);
        Mat("Montana", new Color(0.26f, 0.38f, 0.22f), 0f);
        Mat("MontanaLejos", new Color(0.34f, 0.44f, 0.46f), 0f);
        Mat("Pino", new Color(0.11f, 0.27f, 0.15f), 0f);
        Mat("Tronco", new Color(0.33f, 0.22f, 0.14f), 0f);
        Mat("Madera", new Color(0.47f, 0.31f, 0.18f), 0.1f);
        Mat("Puerta", new Color(0.3f, 0.17f, 0.09f), 0.2f);
        Mat("Vidrio", new Color(0.14f, 0.17f, 0.22f), 0.7f);
        Mat("MetalNegro", new Color(0.07f, 0.07f, 0.08f), 0.4f);
        Mat("Plastico", new Color(0.96f, 0.96f, 0.95f), 0.35f);
        Mat("Bronce", new Color(0.45f, 0.35f, 0.2f), 0.5f);
        Mat("ToldoRojo", new Color(0.82f, 0.15f, 0.12f), 0.1f);
        Mat("ToldoAmarillo", new Color(0.96f, 0.78f, 0.1f), 0.1f);
        Mat("ToldoAzul", new Color(0.12f, 0.3f, 0.72f), 0.1f);
        Mat("ToldoVerde", new Color(0.1f, 0.52f, 0.25f), 0.1f);
        Mat("Ladrillo", new Color(0.62f, 0.33f, 0.22f), 0f);
        Mat("Ladrillo2", new Color(0.55f, 0.29f, 0.2f), 0f);
        Mat("Gris", new Color(0.62f, 0.62f, 0.62f), 0f);
        Mat("Crema", new Color(0.86f, 0.81f, 0.7f), 0f);
        Mat("SueloCiudad", new Color(0.4f, 0.44f, 0.37f), 0f);
        Material lampara = Mat("Lampara", new Color(1f, 0.88f, 0.6f), 0.2f);
        lampara.EnableKeyword("_EMISSION");
        lampara.SetColor("_EmissionColor", new Color(1f, 0.8f, 0.5f) * 2.5f);
        EditorUtility.SetDirty(lampara);
    }

    static Material Mat(string nombre, Color color, float brillo, Texture2D tex = null)
    {
        string ruta = Carpeta + "/Materiales/" + nombre + ".mat";
        Material m = AssetDatabase.LoadAssetAtPath<Material>(ruta);
        if (m == null)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Lit");
            m = new Material(s != null ? s : Shader.Find("Standard"));
            AssetDatabase.CreateAsset(m, ruta);
        }
        m.color = color;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", brillo);
        if (tex != null)
        {
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
            m.mainTexture = tex;
        }
        EditorUtility.SetDirty(m);
        mats[nombre] = m;
        return m;
    }

    // Textura de piedras irregulares hecha por codigo
    static Texture2D TexturaPiedra(string nombre, int semilla, int filas, float r, float g, float b, float juntura)
    {
        string ruta = Carpeta + "/Texturas/" + nombre + ".png";
        const int tam = 256;
        Random.State antes = Random.state;
        Random.InitState(semilla);

        Color[] px = new Color[tam * tam];
        float altoFila = tam / (float)filas;
        // Por cada fila, cortes de piedra a distintas distancias
        List<float>[] cortes = new List<float>[filas];
        List<float>[] tonos = new List<float>[filas];
        for (int f = 0; f < filas; f++)
        {
            cortes[f] = new List<float>();
            tonos[f] = new List<float>();
            float x = Random.Range(0f, 30f);
            while (x < tam + 60f)
            {
                cortes[f].Add(x);
                tonos[f].Add(Random.Range(0.78f, 1.12f));
                x += Random.Range(altoFila * 0.8f, altoFila * 1.8f);
            }
        }

        for (int y = 0; y < tam; y++)
        {
            int f = Mathf.Min(filas - 1, (int)(y / altoFila));
            float enFila = y - f * altoFila;
            for (int x = 0; x < tam; x++)
            {
                // Buscar la piedra (los cortes se repiten para que la textura empate)
                int k = 0;
                float xx = x;
                while (k + 1 < cortes[f].Count && cortes[f][k + 1] <= xx) k++;
                float izq = cortes[f][k];
                float der = k + 1 < cortes[f].Count ? cortes[f][k + 1] : izq + altoFila;
                float bordeX = Mathf.Min(xx - izq, der - xx);
                float bordeY = Mathf.Min(enFila, altoFila - enFila);
                float borde = Mathf.Min(bordeX, bordeY);

                float tono = tonos[f][k];
                float ruido = Mathf.PerlinNoise(x * 0.08f + semilla, y * 0.08f) * 0.18f - 0.09f;
                Color c = new Color(r * tono + ruido, g * tono + ruido, b * tono + ruido, 1f);
                if (borde < 2.2f) c = Color.Lerp(new Color(r * juntura, g * juntura, b * juntura, 1f), c, borde / 2.2f);
                px[y * tam + x] = c;
            }
        }
        Random.state = antes;

        Texture2D t = new Texture2D(tam, tam, TextureFormat.RGBA32, true);
        t.SetPixels(px);
        t.Apply();
        File.WriteAllBytes(ruta, t.EncodeToPNG());
        Object.DestroyImmediate(t);
        AssetDatabase.ImportAsset(ruta);
        TextureImporter imp = AssetImporter.GetAtPath(ruta) as TextureImporter;
        if (imp != null)
        {
            imp.wrapMode = TextureWrapMode.Repeat;
            imp.filterMode = FilterMode.Bilinear;
            imp.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(ruta);
    }

    // ---------------------------------------------------------------
    // Piezas basicas
    // ---------------------------------------------------------------

    static Transform Grupo(string nombre)
    {
        Transform g = new GameObject(nombre).transform;
        g.SetParent(raiz, false);
        grupoActual = g;
        return g;
    }

    // Caja con la textura a escala real (no se estira)
    static GameObject Caja(string nombre, Vector3 centro, Vector3 tam, string mat, bool colision = true, float rotY = 0f, float rotX = 0f)
    {
        GameObject go = new GameObject(nombre);
        go.transform.SetParent(grupoActual, false);
        go.transform.position = centro;
        go.transform.rotation = Quaternion.Euler(rotX, rotY, 0f);
        go.AddComponent<MeshFilter>().sharedMesh = MallaCaja(tam);
        go.AddComponent<MeshRenderer>().sharedMaterial = mats[mat];
        if (colision) go.AddComponent<BoxCollider>().size = tam;
        return go;
    }

    // Pared invisible para no caerse del mapa
    static void Invisible(Vector3 centro, Vector3 tam, float rotY = 0f)
    {
        GameObject go = new GameObject("ParedInvisible");
        go.transform.SetParent(grupoActual, false);
        go.transform.position = centro;
        go.transform.rotation = Quaternion.Euler(0f, rotY, 0f);
        go.AddComponent<BoxCollider>().size = tam;
    }

    static readonly Dictionary<Vector3, Mesh> cacheCajas = new Dictionary<Vector3, Mesh>();

    static Mesh MallaCaja(Vector3 s)
    {
        if (cacheCajas.TryGetValue(s, out Mesh m) && m != null) return m;
        Malla mb = new Malla(1);
        Vector3 h = s * 0.5f;
        Vector3[] c =
        {
            new Vector3(-h.x, -h.y, -h.z), new Vector3(h.x, -h.y, -h.z), new Vector3(h.x, h.y, -h.z), new Vector3(-h.x, h.y, -h.z),
            new Vector3(-h.x, -h.y, h.z), new Vector3(h.x, -h.y, h.z), new Vector3(h.x, h.y, h.z), new Vector3(-h.x, h.y, h.z)
        };
        mb.Cuad(c[0], c[1], c[2], c[3], Vector3.back);
        mb.Cuad(c[5], c[4], c[7], c[6], Vector3.forward);
        mb.Cuad(c[4], c[0], c[3], c[7], Vector3.left);
        mb.Cuad(c[1], c[5], c[6], c[2], Vector3.right);
        mb.Cuad(c[3], c[2], c[6], c[7], Vector3.up);
        mb.Cuad(c[4], c[5], c[1], c[0], Vector3.down);
        m = mb.Crear("Caja");
        cacheCajas[s] = m;
        return m;
    }

    // Techo a dos aguas: ancho en X, cumbrera a lo largo de Z
    static GameObject Tejado(string nombre, Vector3 baseCentro, float ancho, float alto, float largo, string matTecho, string matFrente, float rotY = 0f)
    {
        Malla mb = new Malla(2);
        float a = ancho * 0.5f, l = largo * 0.5f;
        Vector3 i0 = new Vector3(-a, 0, -l), d0 = new Vector3(a, 0, -l), t0 = new Vector3(0, alto, -l);
        Vector3 i1 = new Vector3(-a, 0, l), d1 = new Vector3(a, 0, l), t1 = new Vector3(0, alto, l);
        mb.Cuad(i0, t0, t1, i1, new Vector3(-alto, a, 0));
        mb.Cuad(d0, d1, t1, t0, new Vector3(alto, a, 0));
        mb.Cuad(i0, i1, d1, d0, Vector3.down);
        mb.Tri(i0, d0, t0, Vector3.back, 1);
        mb.Tri(i1, t1, d1, Vector3.forward, 1);
        return Objeto(nombre, baseCentro, mb.Crear("Tejado"), new[] { mats[matTecho], mats[matFrente] }, rotY);
    }

    static GameObject Piramide(string nombre, Vector3 baseCentro, float lado, float alto, string mat)
    {
        Malla mb = new Malla(1);
        float h = lado * 0.5f;
        Vector3 a = new Vector3(-h, 0, -h), b = new Vector3(h, 0, -h), c = new Vector3(h, 0, h), d = new Vector3(-h, 0, h), p = new Vector3(0, alto, 0);
        mb.Tri(a, b, p, Vector3.back);
        mb.Tri(b, c, p, Vector3.right);
        mb.Tri(c, d, p, Vector3.forward);
        mb.Tri(d, a, p, Vector3.left);
        mb.Cuad(a, d, c, b, Vector3.down);
        return Objeto(nombre, baseCentro, mb.Crear("Piramide"), new[] { mats[mat] });
    }

    // Cono truncado (montanas, pinos, troncos, postes)
    static GameObject Cono(string nombre, Vector3 baseCentro, float radioAbajo, float radioArriba, float alto, int lados, string mat, float irregular = 0f, int semilla = 0)
    {
        Malla mb = new Malla(1);
        Random.State antes = Random.state;
        Random.InitState(semilla);
        float[] var = new float[lados];
        for (int i = 0; i < lados; i++) var[i] = 1f + Random.Range(-irregular, irregular);
        Random.state = antes;

        for (int i = 0; i < lados; i++)
        {
            float a0 = i * Mathf.PI * 2f / lados, a1 = (i + 1) * Mathf.PI * 2f / lados;
            float v0 = var[i], v1 = var[(i + 1) % lados];
            Vector3 b0 = new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)) * radioAbajo * v0;
            Vector3 b1 = new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1)) * radioAbajo * v1;
            Vector3 s0 = new Vector3(Mathf.Cos(a0) * radioArriba * v0, alto, Mathf.Sin(a0) * radioArriba * v0);
            Vector3 s1 = new Vector3(Mathf.Cos(a1) * radioArriba * v1, alto, Mathf.Sin(a1) * radioArriba * v1);
            Vector3 fuera = new Vector3(Mathf.Cos((a0 + a1) * 0.5f), 0.3f, Mathf.Sin((a0 + a1) * 0.5f));
            if (radioArriba > 0.001f)
            {
                mb.Cuad(b0, b1, s1, s0, fuera);
                mb.Tri(s0, s1, new Vector3(0, alto, 0), Vector3.up);
            }
            else mb.Tri(b0, b1, new Vector3(0, alto, 0), fuera);
            mb.Tri(b1, b0, Vector3.zero, Vector3.down);
        }
        return Objeto(nombre, baseCentro, mb.Crear("Cono"), new[] { mats[mat] });
    }

    static GameObject Objeto(string nombre, Vector3 pos, Mesh malla, Material[] materiales, float rotY = 0f)
    {
        GameObject go = new GameObject(nombre);
        go.transform.SetParent(grupoActual, false);
        go.transform.position = pos;
        go.transform.rotation = Quaternion.Euler(0f, rotY, 0f);
        go.AddComponent<MeshFilter>().sharedMesh = malla;
        go.AddComponent<MeshRenderer>().sharedMaterials = materiales;
        return go;
    }

    // Constructor de mallas con caras planas y UV a escala de metros
    class Malla
    {
        readonly List<Vector3> v = new List<Vector3>();
        readonly List<Vector2> uv = new List<Vector2>();
        readonly List<int>[] tris;
        const float Escala = 2f; // la textura se repite cada 2 m

        public Malla(int submallas)
        {
            tris = new List<int>[submallas];
            for (int i = 0; i < submallas; i++) tris[i] = new List<int>();
        }

        Vector2 UV(Vector3 p, Vector3 n)
        {
            Vector3 a = new Vector3(Mathf.Abs(n.x), Mathf.Abs(n.y), Mathf.Abs(n.z));
            if (a.y >= a.x && a.y >= a.z) return new Vector2(p.x, p.z) / Escala;
            if (a.x >= a.z) return new Vector2(p.z, p.y) / Escala;
            return new Vector2(p.x, p.y) / Escala;
        }

        public void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 fuera, int sub = 0)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (Vector3.Dot(n, fuera) < 0f) { Vector3 t = b; b = c; c = t; n = -n; }
            int i = v.Count;
            v.Add(a); v.Add(b); v.Add(c);
            uv.Add(UV(a, n)); uv.Add(UV(b, n)); uv.Add(UV(c, n));
            tris[sub].Add(i); tris[sub].Add(i + 1); tris[sub].Add(i + 2);
        }

        public void Cuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 fuera, int sub = 0)
        {
            Tri(a, b, c, fuera, sub);
            Tri(a, c, d, fuera, sub);
        }

        public Mesh Crear(string nombre)
        {
            Mesh m = new Mesh { name = nombre };
            if (v.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.SetVertices(v);
            m.SetUVs(0, uv);
            m.subMeshCount = tris.Length;
            for (int i = 0; i < tris.Length; i++) m.SetTriangles(tris[i], i);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }
    }

    // ---------------------------------------------------------------
    // Plaza, terraza y escaleras
    // ---------------------------------------------------------------
    // Plaza baja: x -30..30, z -30..15, y = 0
    // Terraza (iglesia): x -28..28, z 15..48, y = 3.1

    static void ConstruirPisos()
    {
        Grupo("Pisos");
        Caja("PlazaBaja", new Vector3(0f, -0.25f, -7.5f), new Vector3(60f, 0.5f, 45f), "PiedraPiso");
        Caja("BloqueTerraza", new Vector3(0f, 1.5f, 31.5f), new Vector3(56f, 3f, 33f), "PiedraMuro");
        Caja("PisoTerraza", new Vector3(0f, 3.05f, 31.5f), new Vector3(56f, 0.1f, 33f), "PiedraPiso");
        // Grama en los bordes de la terraza de atras
        Caja("GramaAtras", new Vector3(0f, AltoTerraza + 0.02f, 46.5f), new Vector3(54f, 0.05f, 2.6f), "Cesped", false);
    }

    static void Escalera(string nombre, float xCentro, float ancho)
    {
        const int pasos = 10;
        float subida = AltoTerraza / pasos;
        for (int i = 0; i < pasos; i++)
        {
            float alto = subida * (i + 1);
            Caja(nombre + "_Escalon" + i, new Vector3(xCentro, alto * 0.5f, 10.25f + i * 0.5f), new Vector3(ancho, alto, 0.5f), "PiedraPiso");
        }
        // Muritos a los lados
        float mx = ancho * 0.5f + 0.3f;
        Caja(nombre + "_LadoIzq", new Vector3(xCentro - mx, (AltoTerraza + 1f) * 0.5f, 12.5f), new Vector3(0.6f, AltoTerraza + 1f, 5f), "PiedraMuro");
        Caja(nombre + "_LadoDer", new Vector3(xCentro + mx, (AltoTerraza + 1f) * 0.5f, 12.5f), new Vector3(0.6f, AltoTerraza + 1f, 5f), "PiedraMuro");
    }

    static void ConstruirEscaleras()
    {
        Grupo("Escaleras");
        Escalera("EscaleraCentral", 0f, 14f);
        Escalera("EscaleraOeste", -24f, 6f);
    }

    static void Muro(string nombre, Vector3 desde, Vector3 hasta, float alto, float y)
    {
        Vector3 d = hasta - desde;
        float largo = d.magnitude;
        if (largo < 0.1f) return;
        float rot = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
        Vector3 c = (desde + hasta) * 0.5f;
        Caja(nombre, new Vector3(c.x, y + alto * 0.5f, c.z), new Vector3(0.6f, alto, largo), "PiedraMuro", true, rot);
        Caja(nombre + "_Remate", new Vector3(c.x, y + alto + 0.06f, c.z), new Vector3(0.75f, 0.12f, largo + 0.1f), "PiedraPiso", false, rot);
        // Pared invisible encima para no saltarse el muro
        Invisible(new Vector3(c.x, y + alto + 3f, c.z), new Vector3(0.6f, 6f, largo), rot);
    }

    static void ConstruirMuros()
    {
        Grupo("Muros");
        float yB = 0f, yA = AltoTerraza;
        // Plaza baja: sur (abertura central para el sendero sur)
        Muro("MuroSurOeste", new Vector3(-30f, 0, -30f), new Vector3(-3f, 0, -30f), 1.1f, yB);
        Muro("MuroSurEste", new Vector3(3f, 0, -30f), new Vector3(30f, 0, -30f), 1.1f, yB);
        // Oeste (abertura z -26..-20)
        Muro("MuroOesteSur", new Vector3(-30f, 0, -30f), new Vector3(-30f, 0, -26f), 1.1f, yB);
        Muro("MuroOesteNorte", new Vector3(-30f, 0, -20f), new Vector3(-30f, 0, 15f), 1.1f, yB);
        // Este (abertura z -14..-8)
        Muro("MuroEsteSur", new Vector3(30f, 0, -30f), new Vector3(30f, 0, -14f), 1.1f, yB);
        Muro("MuroEsteNorte", new Vector3(30f, 0, -8f), new Vector3(30f, 0, 15f), 1.1f, yB);
        // Esquinas de la plaza baja junto a la terraza
        Muro("MuroEsquinaO", new Vector3(-30f, 0, 15f), new Vector3(-28f, 0, 15f), 1.1f, yB);
        Muro("MuroEsquinaE", new Vector3(28f, 0, 15f), new Vector3(30f, 0, 15f), 1.1f, yB);

        // Baranda al borde de la terraza (cobertura para los de arriba)
        Muro("BarandaTerrazaO", new Vector3(-20.7f, 0, 15.3f), new Vector3(-7.6f, 0, 15.3f), 1f, yA);
        Muro("BarandaTerrazaE", new Vector3(7.6f, 0, 15.3f), new Vector3(28f, 0, 15.3f), 1f, yA);
        Muro("BarandaTerrazaEsq", new Vector3(-28f, 0, 15.3f), new Vector3(-27.3f, 0, 15.3f), 1f, yA);
        // Bordes de la terraza: oeste (abertura z 36..42), este (abertura z 18..24), norte
        Muro("TerrazaOesteSur", new Vector3(-28f, 0, 15.3f), new Vector3(-28f, 0, 36f), 1.1f, yA);
        Muro("TerrazaOesteNorte", new Vector3(-28f, 0, 42f), new Vector3(-28f, 0, 48f), 1.1f, yA);
        Muro("TerrazaEsteSur", new Vector3(28f, 0, 15.3f), new Vector3(28f, 0, 18f), 1.1f, yA);
        Muro("TerrazaEsteNorte", new Vector3(28f, 0, 24f), new Vector3(28f, 0, 48f), 1.1f, yA);
        Muro("TerrazaNorte", new Vector3(-28f, 0, 48f), new Vector3(28f, 0, 48f), 1.1f, yA);
    }

    // ---------------------------------------------------------------
    // Iglesia y casas
    // ---------------------------------------------------------------

    static void ConstruirIglesia()
    {
        Grupo("Iglesia");
        float y = AltoTerraza;
        // Nave principal: x -10..6, z 22..44
        Caja("Nave", new Vector3(-2f, y + 5f, 33f), new Vector3(16f, 10f, 22f), "Blanco");
        Caja("Zocalo", new Vector3(-2f, y + 0.4f, 33f), new Vector3(16.3f, 0.8f, 22.3f), "PiedraMuro", false);
        Caja("Cornisa", new Vector3(-2f, y + 10.1f, 33f), new Vector3(16.6f, 0.3f, 22.6f), "Blanco", false);
        Tejado("TejadoNave", new Vector3(-2f, y + 10.25f, 33f), 17.4f, 4.6f, 23.2f, "Teja", "Blanco");

        // Fachada
        Caja("Puerta", new Vector3(-2f, y + 2.6f, 21.85f), new Vector3(3.2f, 5.2f, 0.4f), "Puerta", false);
        Caja("MarcoPuerta", new Vector3(-2f, y + 5.45f, 21.9f), new Vector3(4f, 0.5f, 0.3f), "PiedraMuro", false);
        Cono("Roseton", new Vector3(-2f, y + 11.6f, 21.9f), 1.2f, 1.2f, 0.3f, 16, "Vidrio").transform.rotation = Quaternion.Euler(-90f, 0f, 0f);
        Caja("VentanaO", new Vector3(-7f, y + 6.5f, 21.9f), new Vector3(1.4f, 2.6f, 0.3f), "Vidrio", false);
        Caja("VentanaE", new Vector3(3f, y + 6.5f, 21.9f), new Vector3(1.4f, 2.6f, 0.3f), "Vidrio", false);
        for (int i = 0; i < 4; i++)
        {
            float zv = 26f + i * 5f;
            Caja("VentanaLadoO" + i, new Vector3(-10.05f, y + 6.5f, zv), new Vector3(0.3f, 2.8f, 1.3f), "Vidrio", false);
        }
        // Cruz del frente
        Caja("CruzFrenteV", new Vector3(-2f, y + 15.9f, 22.2f), new Vector3(0.25f, 1.8f, 0.25f), "MetalNegro", false);
        Caja("CruzFrenteH", new Vector3(-2f, y + 16.3f, 22.2f), new Vector3(1f, 0.22f, 0.22f), "MetalNegro", false);

        // Portico con columnas (sirve de cobertura)
        float[] xs = { -9f, -5f, 1f, 5f };
        foreach (float x in xs)
        {
            Caja("Columna", new Vector3(x, y + 2.75f, 18.6f), new Vector3(0.9f, 5.5f, 0.9f), "Blanco");
            Caja("BaseColumna", new Vector3(x, y + 0.25f, 18.6f), new Vector3(1.2f, 0.5f, 1.2f), "PiedraMuro", false);
        }
        Caja("TechoPortico", new Vector3(-2f, y + 5.8f, 20.2f), new Vector3(15.5f, 0.6f, 4.2f), "Blanco", false);
        Caja("TejaPortico", new Vector3(-2f, y + 6.25f, 20.1f), new Vector3(16.2f, 0.3f, 4.8f), "Teja", false, 0f, -8f);

        // Torre del campanario: x 6..11, z 22..27
        Caja("Torre", new Vector3(8.5f, y + 9f, 24.5f), new Vector3(5f, 18f, 5f), "Blanco");
        Caja("CornisaTorre", new Vector3(8.5f, y + 18.2f, 24.5f), new Vector3(5.5f, 0.4f, 5.5f), "Blanco", false);
        for (int i = 0; i < 3; i++)
            Caja("VentanaTorre" + i, new Vector3(8.5f, y + 6f + i * 4f, 21.95f), new Vector3(0.9f, 1.8f, 0.2f), "Vidrio", false);
        float[] esquinas = { -1.9f, 1.9f };
        foreach (float ex in esquinas)
            foreach (float ez in esquinas)
                Caja("PilarCampana", new Vector3(8.5f + ex, y + 20.4f, 24.5f + ez), new Vector3(0.8f, 4f, 0.8f), "Blanco", false);
        Cono("Campana", new Vector3(8.5f, y + 19.6f, 24.5f), 0.9f, 0.45f, 1.4f, 12, "Bronce");
        Caja("LosaCampanario", new Vector3(8.5f, y + 22.65f, 24.5f), new Vector3(5.2f, 0.5f, 5.2f), "Blanco", false);
        Caja("RemateTorre", new Vector3(8.5f, y + 24.15f, 24.5f), new Vector3(3.6f, 2.5f, 3.6f), "Blanco", false);
        Piramide("TechoTorre", new Vector3(8.5f, y + 25.4f, 24.5f), 4.2f, 3.6f, "Teja");
        Caja("CruzTorreV", new Vector3(8.5f, y + 30f, 24.5f), new Vector3(0.25f, 2.2f, 0.25f), "MetalNegro", false);
        Caja("CruzTorreH", new Vector3(8.5f, y + 30.5f, 24.5f), new Vector3(1.2f, 0.22f, 0.22f), "MetalNegro", false);
    }

    static void Casa(string nombre, Vector3 centroPiso, Vector3 tam, float rotY, int ventanas)
    {
        Caja(nombre, centroPiso + Vector3.up * tam.y * 0.5f, tam, "Blanco", true, rotY);
        Caja(nombre + "_Zocalo", centroPiso + Vector3.up * 0.4f, new Vector3(tam.x + 0.2f, 0.8f, tam.z + 0.2f), "PiedraMuro", false, rotY);
        Tejado(nombre + "_Tejado", centroPiso + Vector3.up * tam.y, tam.x + 1.2f, 2.8f, tam.z + 1f, "Teja", "Blanco", rotY);
        Quaternion r = Quaternion.Euler(0f, rotY, 0f);
        for (int i = 0; i < ventanas; i++)
        {
            float x = -tam.x * 0.5f + tam.x * (i + 1f) / (ventanas + 1f);
            Vector3 p = centroPiso + r * new Vector3(x, tam.y * 0.55f, -tam.z * 0.5f - 0.08f);
            Caja(nombre + "_Ventana" + i, p, new Vector3(1.3f, 1.8f, 0.2f), "Vidrio", false, rotY);
            Caja(nombre + "_Balcon" + i, p + r * new Vector3(0, -1.05f, -0.15f), new Vector3(1.7f, 0.15f, 0.5f), "Madera", false, rotY);
        }
        Vector3 pp = centroPiso + r * new Vector3(0f, 1.25f, -tam.z * 0.5f - 0.08f);
        if (ventanas % 2 == 0) Caja(nombre + "_Puerta", pp, new Vector3(1.6f, 2.5f, 0.2f), "Puerta", false, rotY);
    }

    static void ConstruirCasas()
    {
        Grupo("Casas");
        float y = AltoTerraza;
        Casa("CasaCural", new Vector3(19f, y, 35f), new Vector3(14f, 7f, 13f), 0f, 4);
        Casa("Tienda", new Vector3(-18f, y, 42f), new Vector3(11f, 5f, 8f), 0f, 2);
        Casa("Restaurante", new Vector3(21f, 0f, 11f), new Vector3(11f, 5f, 6f), 0f, 2);
    }

    // ---------------------------------------------------------------
    // Plaza: cobertura y decoracion
    // ---------------------------------------------------------------

    static void Jardinera(Vector3 centroPiso, Vector3 tam, float rotY)
    {
        Caja("Jardinera", centroPiso + Vector3.up * tam.y * 0.5f, tam, "PiedraMuro", true, rotY);
        Caja("Seto", centroPiso + Vector3.up * (tam.y + 0.25f), new Vector3(tam.x - 0.4f, 0.5f, tam.z - 0.4f), "Seto", true, rotY);
    }

    static void Toldo(Vector3 piso, float rotY, string color)
    {
        Quaternion r = Quaternion.Euler(0f, rotY, 0f);
        Caja("Mostrador", piso + r * new Vector3(0, 0.5f, 0.5f), new Vector3(3.2f, 1f, 1.1f), "Madera", true, rotY);
        float[] px = { -1.6f, 1.6f };
        float[] pz = { -0.9f, 1.1f };
        foreach (float x in px)
            foreach (float z in pz)
                Caja("Poste", piso + r * new Vector3(x, 1.3f, z), new Vector3(0.12f, 2.6f, 0.12f), "Madera", false, rotY);
        Caja("Toldo", piso + r * new Vector3(0, 2.75f, 0.1f), new Vector3(3.8f, 0.12f, 2.8f), color, false, rotY, -9f);
        // Huacales al lado
        Caja("Huacal", piso + r * new Vector3(2.3f, 0.35f, 0.6f), new Vector3(0.7f, 0.7f, 0.7f), "Madera", true, rotY + 12f);
        Caja("Huacal", piso + r * new Vector3(2.35f, 1.0f, 0.55f), new Vector3(0.6f, 0.6f, 0.6f), "Madera", true, rotY - 7f);
    }

    static void SillaRimax(Vector3 piso, float rotY)
    {
        Quaternion r = Quaternion.Euler(0f, rotY, 0f);
        Caja("Asiento", piso + r * new Vector3(0, 0.45f, 0), new Vector3(0.48f, 0.06f, 0.46f), "Plastico", false, rotY);
        Caja("Espaldar", piso + r * new Vector3(0, 0.78f, 0.22f), new Vector3(0.48f, 0.6f, 0.05f), "Plastico", false, rotY, -10f);
        float[] p = { -0.2f, 0.2f };
        foreach (float x in p)
            foreach (float z in p)
                Caja("Pata", piso + r * new Vector3(x, 0.22f, z), new Vector3(0.05f, 0.45f, 0.05f), "Plastico", false, rotY);
        Caja("ColisionSilla", piso + r * new Vector3(0, 0.45f, 0), new Vector3(0.5f, 0.9f, 0.5f), "Plastico", true, rotY).GetComponent<MeshRenderer>().enabled = false;
    }

    static void MesaConSillas(Vector3 piso, float rotY)
    {
        Cono("PataMesa", piso, 0.06f, 0.06f, 0.72f, 8, "Plastico");
        Cono("Mesa", piso + Vector3.up * 0.72f, 0.45f, 0.45f, 0.05f, 16, "Plastico");
        for (int i = 0; i < 3; i++)
        {
            float a = rotY + i * 120f;
            Vector3 d = Quaternion.Euler(0f, a, 0f) * Vector3.forward * 0.8f;
            SillaRimax(piso + d, a);
        }
    }

    static void Farol(Vector3 piso, bool conLuz)
    {
        Cono("Poste", piso, 0.12f, 0.08f, 4f, 8, "MetalNegro").AddComponent<CapsuleCollider>().height = 4f;
        Caja("Lampara", piso + Vector3.up * 4.25f, new Vector3(0.45f, 0.55f, 0.45f), "Lampara", false);
        Piramide("TapaFarol", piso + Vector3.up * 4.5f, 0.65f, 0.35f, "MetalNegro");
        if (conLuz && contadorLuces < 8)
        {
            contadorLuces++;
            GameObject l = new GameObject("Luz");
            l.transform.SetParent(grupoActual, false);
            l.transform.position = piso + Vector3.up * 4f;
            Light luz = l.AddComponent<Light>();
            luz.type = LightType.Point;
            luz.range = 9f;
            luz.intensity = 1.4f;
            luz.color = new Color(1f, 0.82f, 0.55f);
            luz.shadows = LightShadows.None;
        }
    }

    static void Pino(Vector3 piso, float escala, bool colision, int semilla)
    {
        GameObject t = Cono("Tronco", piso, 0.25f * escala, 0.15f * escala, 2.2f * escala, 6, "Tronco");
        if (colision)
        {
            CapsuleCollider c = t.AddComponent<CapsuleCollider>();
            c.radius = 0.35f * escala;
            c.height = 3f * escala;
            c.center = new Vector3(0, 1.5f * escala, 0);
        }
        for (int i = 0; i < 3; i++)
        {
            float r = (2.1f - i * 0.5f) * escala;
            Cono("Copa", piso + Vector3.up * (1.6f + i * 1.5f) * escala, r, 0f, 2.6f * escala, 7, "Pino", 0.12f, semilla + i);
        }
    }

    static void ConstruirPlaza()
    {
        Grupo("Plaza");
        // Cruz en el centro sobre pedestal (buena cobertura)
        Caja("Pedestal", new Vector3(0f, 0.6f, -8f), new Vector3(3f, 1.2f, 3f), "PiedraMuro");
        Caja("Columna", new Vector3(0f, 2.7f, -8f), new Vector3(0.8f, 3f, 0.8f), "PiedraMuro");
        Caja("CruzV", new Vector3(0f, 5.2f, -8f), new Vector3(0.3f, 2.2f, 0.3f), "Bronce", false);
        Caja("CruzH", new Vector3(0f, 5.6f, -8f), new Vector3(1.3f, 0.3f, 0.3f), "Bronce", false);

        // Jardineras (cobertura baja)
        Jardinera(new Vector3(-14f, 0f, -2f), new Vector3(6f, 0.8f, 2f), 0f);
        Jardinera(new Vector3(14f, 0f, -2f), new Vector3(6f, 0.8f, 2f), 0f);
        Jardinera(new Vector3(-11f, 0f, -21f), new Vector3(2f, 0.8f, 7f), 0f);
        Jardinera(new Vector3(12f, 0f, -22f), new Vector3(7f, 0.8f, 2f), 20f);
        Jardinera(new Vector3(-6f, 0f, 5f), new Vector3(4f, 0.8f, 2f), 0f);
        Jardinera(new Vector3(6f, 0f, 5f), new Vector3(4f, 0.8f, 2f), 0f);

        // Murito suelto (cobertura alta)
        Caja("MuroSuelto", new Vector3(22f, 0.75f, -2f), new Vector3(0.7f, 1.5f, 6f), "PiedraMuro");
        Caja("MuroSuelto", new Vector3(-21f, 0.75f, -12f), new Vector3(5f, 1.5f, 0.7f), "PiedraMuro");

        // Toldos del mercado
        Toldo(new Vector3(-19f, 0f, -24f), 0f, "ToldoRojo");
        Toldo(new Vector3(20f, 0f, -14f), -90f, "ToldoAmarillo");
        Toldo(new Vector3(20f, 0f, 6f), -90f, "ToldoAzul");
        Toldo(new Vector3(-25f, 0f, -16f), 90f, "ToldoVerde");
        Toldo(new Vector3(-9f, 0f, -25f), 0f, "ToldoAmarillo");

        // Mesitas con sillas Rimax
        MesaConSillas(new Vector3(-16f, 0f, 3.5f), 15f);
        MesaConSillas(new Vector3(-24f, 0f, 3f), 70f);
        MesaConSillas(new Vector3(16f, 0f, -20f), 40f);
        MesaConSillas(new Vector3(24f, 0f, 1f), 0f);
        MesaConSillas(new Vector3(-12f, AltoTerraza, 30f), 30f);

        // Bancas frente al mirador
        for (int i = 0; i < 4; i++)
        {
            float x = -22f + i * 14f;
            if (Mathf.Abs(x) < 4f) continue;
            Caja("Banca", new Vector3(x, 0.45f, -28.6f), new Vector3(3f, 0.12f, 0.6f), "Madera");
            Caja("PataBanca", new Vector3(x - 1.2f, 0.2f, -28.6f), new Vector3(0.12f, 0.4f, 0.5f), "MetalNegro", false);
            Caja("PataBanca", new Vector3(x + 1.2f, 0.2f, -28.6f), new Vector3(0.12f, 0.4f, 0.5f), "MetalNegro", false);
        }

        // Faroles
        Vector3[] faroles =
        {
            new Vector3(-29f, 0, -29f), new Vector3(-29f, 0, -6f), new Vector3(-29f, 0, 13f), new Vector3(29f, 0, -29f),
            new Vector3(29f, 0, -2f), new Vector3(29f, 0, 13f), new Vector3(-8f, 0, -29f), new Vector3(8f, 0, -29f),
            new Vector3(-7.9f, AltoTerraza, 16.2f), new Vector3(7.9f, AltoTerraza, 16.2f), new Vector3(-27f, AltoTerraza, 30f), new Vector3(27f, AltoTerraza, 46.5f)
        };
        for (int i = 0; i < faroles.Length; i++) Farol(faroles[i], i % 2 == 0);

        // Pinos dentro del santuario
        Pino(new Vector3(-26f, 0f, -26f), 1.3f, true, 11);
        Pino(new Vector3(26f, 0f, -25f), 1.2f, true, 12);
        Pino(new Vector3(-25f, AltoTerraza, 46f), 1.5f, true, 13);
        Pino(new Vector3(25f, AltoTerraza, 46f), 1.4f, true, 14);
        Pino(new Vector3(-26f, AltoTerraza, 18f), 1.1f, true, 15);
        Pino(new Vector3(13f, AltoTerraza, 46f), 1.2f, true, 16);

        // Algo de cobertura arriba
        Jardinera(new Vector3(-18f, AltoTerraza, 24f), new Vector3(5f, 0.8f, 2f), 0f);
        Jardinera(new Vector3(18f, AltoTerraza, 21f), new Vector3(2f, 0.8f, 4f), 0f);
        Caja("Huacales", new Vector3(13.5f, AltoTerraza + 0.5f, 26f), new Vector3(1.6f, 1f, 1.2f), "Madera");
    }

    // ---------------------------------------------------------------
    // Senderos por donde llegan los enemigos
    // ---------------------------------------------------------------

    static void Sendero(string nombre, Vector3 inicio, Vector3 dir, float largo, float bajada, float ancho)
    {
        dir.y = 0f;
        dir.Normalize();
        float pendiente = Mathf.Atan2(bajada, largo) * Mathf.Rad2Deg;
        float rotY = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
        float largoReal = Mathf.Sqrt(largo * largo + bajada * bajada);
        Vector3 centro = inicio + dir * (largo * 0.5f) + Vector3.down * (bajada * 0.5f + 0.25f);
        Caja(nombre, centro, new Vector3(ancho, 0.5f, largoReal + 0.4f), "Camino", true, rotY, pendiente);
        // Tierra debajo del sendero (para que no quede flotando)
        Quaternion rs = Quaternion.Euler(pendiente, rotY, 0f);
        Caja(nombre + "_Base", centro + rs * Vector3.down * 4.25f, new Vector3(ancho + 3f, 8f, largoReal + 0.4f), "Montana", false, rotY, pendiente);

        Vector3 lado = Vector3.Cross(Vector3.up, dir);
        for (int s = -1; s <= 1; s += 2)
        {
            Vector3 c = inicio + dir * (largo * 0.5f) + lado * s * (ancho * 0.5f + 0.25f) + Vector3.down * (bajada * 0.5f);
            Caja(nombre + "_Borde", c + Vector3.up * 0.2f, new Vector3(0.5f, 0.5f, largoReal), "PiedraMuro", true, rotY, pendiente);
            Invisible(c + Vector3.up * 3f, new Vector3(0.5f, 6f, largoReal + 1f), rotY);
        }
        Vector3 fin = inicio + dir * largo + Vector3.down * bajada;
        Invisible(fin + dir * 1.2f + Vector3.up * 3f, new Vector3(ancho + 2f, 6f, 0.5f), rotY);

        // Pinos a los lados (solo para verse)
        for (int i = 0; i < 4; i++)
        {
            float t = (i + 0.5f) / 4f;
            Vector3 p = inicio + dir * (largo * t);
            Vector3 p1 = p + lado * (ancho * 0.5f + 2.2f + (i % 2));
            Vector3 p2 = p - lado * (ancho * 0.5f + 2.6f + ((i + 1) % 2));
            p1.y = Mathf.Min(AlturaMontana(new Vector2(p1.x, p1.z - 9f).magnitude), inicio.y - bajada * t) - 0.3f;
            p2.y = Mathf.Min(AlturaMontana(new Vector2(p2.x, p2.z - 9f).magnitude), inicio.y - bajada * t) - 0.3f;
            Pino(p1, 1f + (i % 3) * 0.2f, false, i * 7 + nombre.Length);
            Pino(p2, 1.1f, false, i * 13 + nombre.Length);
        }

        // Dos puntos de aparicion al final
        for (int k = -1; k <= 1; k += 2)
        {
            Transform punto = new GameObject("Aparicion_" + nombre + (k < 0 ? "A" : "B")).transform;
            punto.SetParent(grupoActual, false);
            punto.position = fin - dir * 1.5f + lado * k * (ancho * 0.25f) + Vector3.up * 0.3f;
            punto.rotation = Quaternion.LookRotation(-dir);
            puntosAparicion.Add(punto);
        }
    }

    static void ConstruirSenderos()
    {
        Grupo("Senderos");
        Sendero("SenderoSur", new Vector3(0f, 0f, -30f), Vector3.back, 22f, 2.5f, 6f);
        Sendero("SenderoSurOeste", new Vector3(-30f, 0f, -23f), Vector3.left, 22f, 2.5f, 6f);
        Sendero("SenderoSurEste", new Vector3(30f, 0f, -11f), Vector3.right, 22f, 2.5f, 6f);
        Sendero("SenderoOesteAlto", new Vector3(-28f, AltoTerraza, 39f), Vector3.left, 20f, 1.5f, 6f);
        Sendero("SenderoEsteAlto", new Vector3(28f, AltoTerraza, 21f), Vector3.right, 20f, 1.5f, 6f);
    }

    // ---------------------------------------------------------------
    // Paisaje: montana, pinos, cerros, teleferico y Bogota
    // ---------------------------------------------------------------

    static float AlturaMontana(float r)
    {
        // Cono bajo el santuario: arriba radio 52 a y -0.6, abajo radio 170 a y -95
        return -0.6f - Mathf.Max(0f, r - 52f) / 118f * 94.4f;
    }

    static void ConstruirPaisaje()
    {
        Grupo("Paisaje");
        Cono("Montana", new Vector3(0f, -95f, 9f), 170f, 52f, 94.4f, 30, "Montana", 0.06f, 3);

        // Pinos en la ladera
        Random.State antes = Random.state;
        Random.InitState(2024);
        for (int i = 0; i < 160; i++)
        {
            float ang = Random.Range(0f, Mathf.PI * 2f);
            float r = Random.Range(58f, 150f);
            Vector3 p = new Vector3(Mathf.Cos(ang) * r, 0f, 9f + Mathf.Sin(ang) * r);
            p.y = AlturaMontana(r) - 0.3f;
            Pino(p, Random.Range(1.2f, 2.4f), false, i);
        }

        // Cerros a lo lejos (los orientales detras del santuario)
        for (int i = 0; i < 16; i++)
        {
            float ang = Mathf.Lerp(-60f, 200f, i / 15f) * Mathf.Deg2Rad;  // no tapar el occidente (Bogota)
            float r = Random.Range(330f, 520f);
            Vector3 p = new Vector3(Mathf.Cos(ang) * r, -95f, Mathf.Sin(ang) * r);
            float alto = Random.Range(90f, 190f);
            Cono("Cerro", p, Random.Range(120f, 200f), Random.Range(5f, 25f), alto, 12, "MontanaLejos", 0.15f, i);
        }

        // Bogota: piso y edificios de ladrillo hacia el occidente
        Caja("SueloBogota", new Vector3(-520f, -95f, -60f), new Vector3(900f, 1f, 1100f), "SueloCiudad", false);
        string[] colores = { "Ladrillo", "Ladrillo", "Ladrillo2", "Gris", "Crema" };
        for (int i = 0; i < 420; i++)
        {
            float x = Random.Range(-900f, -230f);
            float z = Random.Range(-560f, 480f);
            bool centro = new Vector2(x + 450f, z + 80f).magnitude < 140f;  // edificios altos en el centro
            float ancho = Random.Range(10f, 26f);
            float alto = centro ? Random.Range(30f, 110f) : Random.Range(8f, 35f);
            Caja("Edificio", new Vector3(x, -94.5f + alto * 0.5f, z), new Vector3(ancho, alto, Random.Range(10f, 26f)),
                colores[Random.Range(0, colores.Length)], false, Random.Range(-20f, 20f));
        }
        Random.state = antes;

        // Torre del teleferico con sus cables bajando a la ciudad
        Vector3 baseTorre = new Vector3(-44f, AlturaMontana(Mathf.Sqrt(44f * 44f + 49f * 49f)) - 0.5f, -40f);
        float altoTorre = 18f;
        float[] e = { -1.2f, 1.2f };
        foreach (float ex in e)
            foreach (float ez in e)
                Caja("PataTeleferico", baseTorre + new Vector3(ex, altoTorre * 0.5f, ez), new Vector3(0.3f, altoTorre, 0.3f), "MetalNegro", false);
        for (int i = 1; i < 6; i++)
        {
            float yy = i * altoTorre / 6f;
            Caja("TravesanoA", baseTorre + new Vector3(0, yy, -1.2f), new Vector3(2.6f, 0.18f, 0.18f), "MetalNegro", false);
            Caja("TravesanoB", baseTorre + new Vector3(0, yy, 1.2f), new Vector3(2.6f, 0.18f, 0.18f), "MetalNegro", false);
            Caja("TravesanoC", baseTorre + new Vector3(-1.2f, yy, 0), new Vector3(0.18f, 0.18f, 2.6f), "MetalNegro", false);
            Caja("TravesanoD", baseTorre + new Vector3(1.2f, yy, 0), new Vector3(0.18f, 0.18f, 2.6f), "MetalNegro", false);
        }
        Caja("BrazoTeleferico", baseTorre + new Vector3(0, altoTorre + 0.3f, 0), new Vector3(7f, 0.5f, 1f), "MetalNegro", false, 40f);
        for (int s = -1; s <= 1; s += 2)
        {
            GameObject cable = new GameObject("Cable");
            cable.transform.SetParent(grupoActual, false);
            LineRenderer lr = cable.AddComponent<LineRenderer>();
            Vector3 a = baseTorre + Vector3.up * (altoTorre + 0.3f) + Quaternion.Euler(0, 40f, 0) * Vector3.right * 3f * s;
            Vector3 b = new Vector3(-420f, -88f, -330f) + Vector3.right * 6f * s;
            lr.positionCount = 2;
            lr.SetPosition(0, a);
            lr.SetPosition(1, b);
            lr.startWidth = lr.endWidth = 0.08f;
            lr.sharedMaterial = mats["MetalNegro"];
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        // Cabina subiendo
        Caja("Cabina", Vector3.Lerp(baseTorre + Vector3.up * altoTorre, new Vector3(-420f, -88f, -330f), 0.12f) + Vector3.down * 2f,
            new Vector3(2.4f, 2f, 2.4f), "ToldoRojo", false, 40f);
    }
}
