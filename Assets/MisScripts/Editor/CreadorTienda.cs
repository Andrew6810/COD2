using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using TMPro;

// Herramientas de editor para la armeria:
//  - Herramientas > Preparar accesorios en las armas
//  - Herramientas > Crear estacion de armas
// IMPORTANTE: este archivo debe estar dentro de una carpeta llamada "Editor".
public static class CreadorTienda
{
    const string CarpetaArmas = "Assets/Armas";
    const string CarpetaTienda = "Assets/Tienda";

    // ---------------------------------------------------------------
    // 1. Accesorios en las armas
    // ---------------------------------------------------------------

    [MenuItem("Herramientas/Preparar accesorios en las armas")]
    public static void PrepararAccesorios()
    {
        string informe = "";
        informe += Preparar("Arma_M4", false) + "\n";
        informe += Preparar("Arma_M1911", true) + "\n";
        AssetDatabase.SaveAssets();

        EditorUtility.DisplayDialog("Accesorios", informe +
            "\nAbran cada arma (doble clic en Assets/Armas) y acomoden los objetos " +
            "Punto_Mira, Punto_Laser y Punto_Linterna sobre el arma con W y E.", "Listo");
    }

    static string Preparar(string nombreArma, bool esPistola)
    {
        string ruta = CarpetaArmas + "/" + nombreArma + ".prefab";
        if (!File.Exists(ruta)) return "✗ " + nombreArma + ": no encontré " + ruta;

        GameObject raiz = PrefabUtility.LoadPrefabContents(ruta);
        try
        {
            Transform brazos = raiz.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Brazos");
            if (brazos == null) return "✗ " + nombreArma + ": no tiene brazos (usen primero 'Poner brazos en las armas')";

            Transform hueso = brazos.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "wpn_body");
            if (hueso == null) hueso = brazos;

            ArmaAccesorios acc = raiz.GetComponent<ArmaAccesorios>();
            if (acc == null) acc = raiz.AddComponent<ArmaAccesorios>();

            if (esPistola)
            {
                acc.dispersionCadera = 1.5f;
                acc.dispersionApuntando = 0.15f;
            }

            float escala = esPistola ? 0.6f : 1f;
            acc.puntoMira = CrearPunto(hueso, brazos, "Punto_Mira", "ELCAN", 0.18f * escala,
                brazos.up * 0.06f * escala + brazos.forward * 0.05f);
            acc.puntoLaser = CrearPunto(hueso, brazos, "Punto_Laser", "ANPEQ15", 0.09f * escala,
                brazos.right * 0.035f * escala + brazos.forward * 0.15f * escala);
            acc.puntoLinterna = CrearPunto(hueso, brazos, "Punto_Linterna", "Flash", 0.11f * escala,
                -brazos.right * 0.035f * escala + brazos.forward * 0.15f * escala);

            PrefabUtility.SaveAsPrefabAsset(raiz, ruta);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(raiz);
        }
        return "✓ " + nombreArma + ": mira, láser y linterna listos para acomodar";
    }

    static Transform CrearPunto(Transform hueso, Transform brazos, string nombre, string modelo, float largo, Vector3 desplazamiento)
    {
        // Si ya existe (porque lo acomodaron a mano), no lo tocamos
        Transform existente = hueso.Find(nombre);
        if (existente != null) return existente;

        GameObject punto = new GameObject(nombre);
        punto.transform.SetParent(hueso, false);
        punto.transform.position = hueso.position + desplazamiento;
        punto.transform.rotation = brazos.rotation;
        punto.layer = hueso.gameObject.layer;

        string rutaModelo = BuscarPrefab(modelo);
        if (rutaModelo == null)
        {
            Debug.LogWarning("Accesorios: no encontré el modelo " + modelo + "; el punto queda vacío.");
            return punto.transform;
        }

        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(rutaModelo);
        GameObject m = (GameObject)Object.Instantiate(asset);
        m.name = "Modelo_" + modelo;
        foreach (Collider c in m.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
        foreach (Rigidbody rb in m.GetComponentsInChildren<Rigidbody>(true)) Object.DestroyImmediate(rb);
        foreach (Animator an in m.GetComponentsInChildren<Animator>(true)) Object.DestroyImmediate(an);
        foreach (Renderer r in m.GetComponentsInChildren<Renderer>(true))
        {
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        m.transform.SetParent(punto.transform, false);
        m.transform.localPosition = Vector3.zero;
        m.transform.localRotation = Quaternion.identity;

        // Acostar el modelo para que su lado mas largo apunte hacia adelante
        Bounds b = Medir(m);
        Vector3 tam = punto.transform.InverseTransformVector(b.size);
        tam = new Vector3(Mathf.Abs(tam.x), Mathf.Abs(tam.y), Mathf.Abs(tam.z));
        if (tam.x >= tam.y && tam.x >= tam.z) m.transform.localRotation = Quaternion.Euler(0f, -90f, 0f);
        else if (tam.y >= tam.z) m.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

        // Escalar al largo deseado
        b = Medir(m);
        float actual = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
        if (actual > 0.0001f) m.transform.localScale *= largo / actual;

        // Centrar el modelo en el punto
        b = Medir(m);
        m.transform.position += punto.transform.position - b.center;

        foreach (Transform t in m.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = hueso.gameObject.layer;
        return punto.transform;
    }

    // ---------------------------------------------------------------
    // 2. Estacion de armas en la escena
    // ---------------------------------------------------------------

    [MenuItem("Herramientas/Crear estacion de armas")]
    public static void CrearEstacion()
    {
        if (!AssetDatabase.IsValidFolder(CarpetaTienda)) AssetDatabase.CreateFolder("Assets", "Tienda");

        Material madera = CrearMaterial(CarpetaTienda + "/Madera.mat", new Color(0.33f, 0.22f, 0.13f));
        Material metal = CrearMaterial(CarpetaTienda + "/Metal.mat", new Color(0.18f, 0.19f, 0.2f));

        // Donde ponerla: en el centro de la vista Scene, sobre el piso
        Vector3 pos = Vector3.zero;
        if (SceneView.lastActiveSceneView != null) pos = SceneView.lastActiveSceneView.pivot;
        if (Physics.Raycast(pos + Vector3.up * 20f, Vector3.down, out RaycastHit hit, 100f, ~0, QueryTriggerInteraction.Ignore))
        {
            pos = hit.point;
        }

        GameObject raiz = new GameObject("EstacionArmas");
        raiz.transform.position = pos;

        // Mesa
        Cubo(raiz.transform, "Tablero", new Vector3(0f, 0.9f, 0f), new Vector3(1.6f, 0.08f, 0.8f), madera);
        float px = 0.72f, pz = 0.32f;
        Cubo(raiz.transform, "Pata1", new Vector3(px, 0.43f, pz), new Vector3(0.08f, 0.86f, 0.08f), metal);
        Cubo(raiz.transform, "Pata2", new Vector3(-px, 0.43f, pz), new Vector3(0.08f, 0.86f, 0.08f), metal);
        Cubo(raiz.transform, "Pata3", new Vector3(px, 0.43f, -pz), new Vector3(0.08f, 0.86f, 0.08f), metal);
        Cubo(raiz.transform, "Pata4", new Vector3(-px, 0.43f, -pz), new Vector3(0.08f, 0.86f, 0.08f), metal);

        BoxCollider col = raiz.AddComponent<BoxCollider>();
        col.center = new Vector3(0f, 0.47f, 0f);
        col.size = new Vector3(1.6f, 0.94f, 0.8f);

        NavMeshObstacle obstaculo = raiz.AddComponent<NavMeshObstacle>();
        obstaculo.shape = NavMeshObstacleShape.Box;
        obstaculo.center = col.center;
        obstaculo.size = col.size;
        obstaculo.carving = true;

        // Un rifle de adorno sobre la mesa
        string rutaRifle = BuscarPrefab("AK74");
        if (rutaRifle != null)
        {
            GameObject rifle = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(rutaRifle));
            rifle.name = "RifleAdorno";
            rifle.transform.SetParent(raiz.transform, false);
            foreach (Collider c in rifle.GetComponentsInChildren<Collider>(true)) c.enabled = false;
            Bounds b = Medir(rifle);
            float actual = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
            if (actual > 0.0001f) rifle.transform.localScale *= 0.9f / actual;
            b = Medir(rifle);
            rifle.transform.position += new Vector3(pos.x - b.center.x, pos.y + 0.94f - b.min.y, pos.z - b.center.z);
        }

        // Luz calida
        GameObject luzObj = new GameObject("Luz");
        luzObj.transform.SetParent(raiz.transform, false);
        luzObj.transform.localPosition = new Vector3(0f, 2.3f, 0f);
        Light luz = luzObj.AddComponent<Light>();
        luz.type = LightType.Point;
        luz.range = 5f;
        luz.intensity = 2.5f;
        luz.color = new Color(1f, 0.82f, 0.55f);

        // Letrero
        GameObject letrero = new GameObject("Letrero");
        letrero.transform.SetParent(raiz.transform, false);
        letrero.transform.localPosition = new Vector3(0f, 1.9f, 0f);
        TextMeshPro tmp = letrero.AddComponent<TextMeshPro>();
        tmp.text = "ARMERÍA\n<size=50%>[E] ACCESORIOS</size>";
        tmp.fontSize = 3f;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = new Color(0.80f, 0.70f, 0.45f);
        tmp.fontStyle = FontStyles.Bold;
        tmp.rectTransform.sizeDelta = new Vector2(4f, 1.2f);

        TiendaArmas tienda = raiz.AddComponent<TiendaArmas>();
        tienda.letrero = letrero.transform;

        Undo.RegisterCreatedObjectUndo(raiz, "Crear estacion de armas");
        Selection.activeGameObject = raiz;
        EditorSceneManager.MarkSceneDirty(raiz.scene);

        EditorUtility.DisplayDialog("Estación de armas",
            "Se creó 'EstacionArmas' en el centro de la vista Scene.\n\n" +
            "Muévanla con W a donde la quieran (sobre el piso azul) y guarden con Ctrl + S.", "Listo");
    }

    // ---------------------------------------------------------------
    // Utilidades
    // ---------------------------------------------------------------

    static GameObject Cubo(Transform padre, string nombre, Vector3 posLocal, Vector3 tam, Material mat)
    {
        GameObject c = GameObject.CreatePrimitive(PrimitiveType.Cube);
        c.name = nombre;
        Object.DestroyImmediate(c.GetComponent<Collider>());
        c.transform.SetParent(padre, false);
        c.transform.localPosition = posLocal;
        c.transform.localScale = tam;
        c.GetComponent<Renderer>().sharedMaterial = mat;
        return c;
    }

    static Material CrearMaterial(string ruta, Color color)
    {
        Material m = AssetDatabase.LoadAssetAtPath<Material>(ruta);
        if (m == null)
        {
            m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Smoothness", 0.15f);
            AssetDatabase.CreateAsset(m, ruta);
        }
        return m;
    }

    static Bounds Medir(GameObject obj)
    {
        Renderer[] partes = obj.GetComponentsInChildren<Renderer>(true);
        if (partes.Length == 0) return new Bounds(obj.transform.position, Vector3.zero);
        Bounds b = partes[0].bounds;
        foreach (Renderer r in partes) b.Encapsulate(r.bounds);
        return b;
    }

    static string BuscarPrefab(string nombre)
    {
        return AssetDatabase.FindAssets(nombre + " t:Prefab")
            .Select(AssetDatabase.GUIDToAssetPath)
            .FirstOrDefault(r => Path.GetFileNameWithoutExtension(r) == nombre);
    }
}
