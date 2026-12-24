using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

// Herramientas > Arreglar detalles
// Corrige la escena que ya existe SIN rehacerla (lo que movieron a mano se conserva):
//  1. El monte ya no se mete en la plaza ni en las casas
//  2. Endereza y separa puestos, carritos y jardineras; despeja la puerta del restaurante
//  3. Quita ventanas amontonadas y achica los arboles que atravesaban casas
//  4. Amuebla las casas sin tapar las puertas
//  5. Los enemigos ya no se suben a mesas ni mostradores
// Se puede usar varias veces: lo que ya esta bien no se mueve.
public static partial class CreadorMonserrate
{
    [MenuItem("Herramientas/Arreglar detalles")]
    static void MenuArreglar()
    {
        GameObject mapa = GameObject.Find("MAPA_MONSERRATE");
        if (mapa == null || EditorApplication.isPlaying)
        {
            EditorUtility.DisplayDialog("Arreglar detalles", "Abran la escena Monserrate y quiten el Play.", "OK");
            return;
        }
        try
        {
            EditorUtility.DisplayProgressBar("Monserrate", "Arreglando detalles...", 0.4f);
            CargarMaterialesExistentes();
            ArreglarDetalles(mapa.transform);
            bool nav = HornearNavMesh();
            EditorSceneManager.MarkSceneDirty(mapa.scene);
            AssetDatabase.SaveAssets();
            EditorSceneManager.SaveScene(mapa.scene);
            EditorUtility.ClearProgressBar();
            EditorUtility.DisplayDialog("Arreglar detalles", nav ? "¡Listo! Denle Play para probar."
                : "Quedo arreglado, pero no pude hornear el NavMesh. Seleccionen NavMeshSurface y denle Bake.", "¡Vamos!");
        }
        catch (System.Exception e)
        {
            EditorUtility.ClearProgressBar();
            Debug.LogException(e);
            EditorUtility.DisplayDialog("Arreglar detalles", "Algo fallo. NO guarden la escena y revisen la Console.\n\n" + e.Message, "OK");
        }
    }

    public static void ArreglarDetalles(Transform mapa)
    {
        ArreglarMonte(mapa);
        ArreglarPlaza(mapa.Find("Plaza"));
        ArreglarCarritos(mapa.Find("DETALLES"));
        ArreglarCasas(mapa);
        NoSubirse(mapa);
        foreach (string g in new[] { "Plaza", "Casas", "Subida", "ConjuntoCasas" })
            if (mapa.Find(g) != null) MarcarEstatico(mapa.Find(g));
    }

    // ---------------------------------------------------------------
    // 1. Monte
    // ---------------------------------------------------------------

    // Vuelve a calcular la altura de cada punto de la malla con AlturaLadera (ver ConCaminos)
    static void ArreglarMonte(Transform mapa)
    {
        Transform monte = mapa.Find("Paisaje/Montana");
        if (monte == null) return;
        Mesh m = monte.GetComponent<MeshFilter>().sharedMesh;
        Vector3[] v = m.vertices, n = m.normals;
        for (int i = 0; i < v.Length; i++)
        {
            float x = v[i].x, z = v[i].z;
            v[i].y = AlturaLadera(x, z);
            n[i] = new Vector3(AlturaLadera(x - 3f, z) - AlturaLadera(x + 3f, z), 6f, AlturaLadera(x, z - 3f) - AlturaLadera(x, z + 3f)).normalized;
        }
        m.vertices = v;
        m.normals = n;
        m.RecalculateBounds();
        EditorUtility.SetDirty(m);
    }

    // ---------------------------------------------------------------
    // 2. Plaza
    // ---------------------------------------------------------------

    static bool Cerca(Transform t, float x, float z, float radio) =>
        new Vector2(t.position.x - x, t.position.z - z).magnitude < radio;

    static float Recto(float grados) => Mathf.Round(grados / 90f) * 90f;

    static void ArreglarPlaza(Transform plaza)
    {
        if (plaza == null) return;
        List<Transform> arboles = new List<Transform>(), copas = new List<Transform>();
        foreach (Transform t in plaza)
        {
            Vector3 p = t.position;
            bool puesto = t.name == "Mostrador" || t.name == "Poste" || t.name == "Toldo" || t.name == "Huacal";
            // El puesto azul tapaba la puerta del restaurante: pasa a un lado
            if (puesto && p.x > 17.5f && p.x < 22.5f && p.z > 3.5f && p.z < 9f && p.y < 3.5f) t.position = p += new Vector3(-7.5f, 0f, 3f);
            // Esta jardinera chocaba con el puesto amarillo
            if ((t.name == "Jardinera" || t.name == "Seto") && Cerca(t, -11f, -21f, 0.2f)) t.position = p += Vector3.forward * 2.5f;

            if (t.name == "Toldo") { t.rotation = Quaternion.Euler(0f, Recto(t.eulerAngles.y), 0f); t.position = new Vector3(p.x, 2.66f, p.z); }
            if (t.name == "Huacal" || t.name == "Jardinera" || t.name == "Seto") t.rotation = Quaternion.Euler(0f, Recto(t.eulerAngles.y), 0f);
            if (t.name == "Tronco") arboles.Add(t);
            if (t.name == "Copa") copas.Add(t);
        }

        // Arboles pegados a casas: copa mas pequena, sobre el mismo tronco
        grupoActual = plaza;
        for (int i = 0; i < arboles.Count; i++)
        {
            Vector3 p = arboles[i].position;
            if (!(Cerca(arboles[i], 13f, 46f, 0.5f) || Cerca(arboles[i], 25f, 46f, 0.5f) || Cerca(arboles[i], -25f, 46f, 0.5f))) continue;
            foreach (Transform c in copas)
            {
                if (c == null) continue;
                Vector3 b = c.GetComponent<Renderer>().bounds.center;
                if (new Vector2(b.x - p.x, b.z - p.z).magnitude < 1.5f) Object.DestroyImmediate(c.gameObject);
            }
            bool angosto = p.x < 0f;
            CopaSuelta(p + Vector3.up * 1.7f, angosto ? 0.34f : 0.5f, i + 1);
        }
    }

    static void ArreglarCarritos(Transform detalles)
    {
        Transform g = detalles != null ? detalles.Find("Carritos") : null;
        if (g == null) return;
        List<Transform> cuerpos = new List<Transform>();
        foreach (Transform t in g) if (t.name == "CarritoCuerpo") cuerpos.Add(t);
        foreach (Transform c in cuerpos)
        {
            Vector3 eje = c.position;
            Quaternion giro = Quaternion.Euler(0f, Recto(c.eulerAngles.y) - c.eulerAngles.y, 0f);
            // Este quedaba metido en un arbol
            Vector3 mover = Cerca(c, 23f, -24f, 0.3f) ? new Vector3(-2.5f, 0f, 0.5f) : Vector3.zero;
            foreach (Transform t in g)
            {
                bool pieza = t.name.StartsWith("Carrito") || t.name == "Rueda" || t.name == "PaloSombrilla" || t.name == "Sombrilla";
                if (!pieza || !Cerca(t, eje.x, eje.z, 1.3f)) continue;
                t.SetPositionAndRotation(eje + giro * (t.position - eje) + mover, giro * t.rotation);
            }
        }
    }

    // ---------------------------------------------------------------
    // 3 y 4. Casas: ventanas y muebles
    // ---------------------------------------------------------------

    static void ArreglarCasas(Transform mapa)
    {
        // Medidas de cada casa abierta, a partir de su techo
        Dictionary<string, Bounds> casas = new Dictionary<string, Bounds>();
        Dictionary<string, Transform> grupos = new Dictionary<string, Transform>();
        foreach (string gn in new[] { "Casas", "Subida", "ConjuntoCasas" })
        {
            Transform g = mapa.Find(gn);
            if (g == null) continue;
            foreach (string casa in puertasCasas.Keys)
            {
                Transform techo = g.Find(casa + "_Techo"), suelo = g.Find(casa + "_PisoMadera");
                if (techo == null || suelo == null) continue;
                Vector3 s = techo.GetComponent<BoxCollider>().size;
                float y0 = suelo.position.y - 0.015f, y1 = techo.position.y + 0.1f;
                casas[casa] = new Bounds(new Vector3(techo.position.x, (y0 + y1) * 0.5f, techo.position.z), new Vector3(s.x + 0.02f, y1 - y0, s.z + 0.02f));
                grupos[casa] = g;
            }
        }

        QuitarCables(mapa.Find("DETALLES/Cables"), casas);
        foreach (KeyValuePair<string, Bounds> casa in casas)
        {
            Transform g = grupos[casa.Key];
            Bounds b = casa.Value;
            QuitarVentanas(g, casa.Key, b, casas);

            // Muebles viejos de esta casa (los de la version anterior y los de esta)
            Bounds adentro = b;
            adentro.Expand(new Vector3(-0.3f, 0.2f, -0.3f));
            List<GameObject> viejos = new List<GameObject>();
            foreach (Transform t in g)
                if (adentro.Contains(t.position) && (t.name == "Mesa" || t.name == "PataMesa" || t.name.StartsWith("Mueble_"))) viejos.Add(t.gameObject);
            foreach (GameObject v in viejos) Object.DestroyImmediate(v);

            grupoActual = g;
            Amueblar(casa.Key, new Vector3(b.center.x, b.min.y, b.center.z), b.size, puertasCasas[casa.Key]);
        }
    }

    // Quita los cables que pasaban por dentro de una casa
    static void QuitarCables(Transform cables, Dictionary<string, Bounds> casas)
    {
        if (cables == null) return;
        foreach (LineRenderer lr in cables.GetComponentsInChildren<LineRenderer>())
        {
            bool adentro = false;
            for (int i = 0; i < lr.positionCount && !adentro; i++)
            {
                Vector3 p = lr.useWorldSpace ? lr.GetPosition(i) : lr.transform.TransformPoint(lr.GetPosition(i));
                foreach (Bounds b in casas.Values) adentro |= b.Contains(p);
            }
            if (adentro) Object.DestroyImmediate(lr.gameObject);
        }
    }

    // Quita las ventanas que dan contra otra casa y deja al menos 2 m entre una y otra
    static void QuitarVentanas(Transform g, string casa, Bounds b, Dictionary<string, Bounds> casas)
    {
        List<Transform> todas = new List<Transform>();
        foreach (Transform t in g)
            if (t.name == casa + "_Ventana" || t.name == casa + "_Marco" || t.name == casa + "_VentanaAdentro") todas.Add(t);

        HashSet<Transform> fuera = new HashSet<Transform>();
        foreach (Transform t in todas)
            foreach (KeyValuePair<string, Bounds> otra in casas)
            {
                if (otra.Key == casa) continue;
                Bounds o = otra.Value;
                o.Expand(new Vector3(0.9f, 0f, 0.9f));
                if (o.Contains(t.position)) fuera.Add(t);
            }

        // Por pared y por piso: contar posiciones distintas a lo largo
        foreach (Vector3 lado in cuatroLados)
        {
            bool enX = lado.x == 0f;
            float pared = Vector3.Dot(b.center, lado) + (enX ? b.extents.z : b.extents.x);
            List<Transform> aqui = todas.FindAll(t => !fuera.Contains(t) && Mathf.Abs(Vector3.Dot(t.position, lado) - pared) < 0.45f);
            List<float> puestos = new List<float>();
            foreach (Transform t in aqui)
            {
                float u = enX ? t.position.x : t.position.z;
                if (!puestos.Exists(p => Mathf.Abs(p - u) < 0.2f)) puestos.Add(u);
            }
            puestos.Sort();
            List<float> quedan = new List<float>();
            foreach (float p in puestos) if (quedan.Count == 0 || p - quedan[quedan.Count - 1] >= 2f) quedan.Add(p);
            // Centrar lo que queda en la pared si se quitaron ventanas y no hay puerta
            foreach (Transform t in aqui)
            {
                float u = enX ? t.position.x : t.position.z;
                if (!quedan.Exists(p => Mathf.Abs(p - u) < 0.2f)) fuera.Add(t);
            }
        }
        foreach (Transform t in fuera) Object.DestroyImmediate(t.gameObject);
    }

    // Acomoda muebles solo donde caben: nunca frente a una puerta ni uno encima de otro
    class Cuarto
    {
        public Vector3 piso; public float ax, az;
        public readonly List<Rect> ocupado = new List<Rect>();

        public bool Apartar(float x, float z, float ancho, float fondo)
        {
            if (Mathf.Abs(x) + ancho * 0.5f > ax + 0.01f || Mathf.Abs(z) + fondo * 0.5f > az + 0.01f) return false;
            Rect r = new Rect(x - ancho * 0.5f, z - fondo * 0.5f, ancho, fondo);
            foreach (Rect o in ocupado) if (o.Overlaps(r)) return false;
            ocupado.Add(r);
            return true;
        }
    }

    static void Mueble(string n, Vector3 c, Vector3 t, string mat, bool colision = true) => Caja("Mueble_" + n, c, t, mat, colision);

    static void Amueblar(string casa, Vector3 piso, Vector3 tam, Hueco[] huecos)
    {
        Cuarto q = new Cuarto { piso = piso, ax = tam.x * 0.5f - Grueso, az = tam.z * 0.5f - Grueso };
        // Espacio libre delante de cada puerta
        foreach (Hueco h in huecos)
        {
            Vector3 c = CentroHueco(Vector3.zero, tam, h) - h.lado * 1.2f;
            Vector2 s = h.lado.x == 0f ? new Vector2(h.ancho + 0.8f, 2.4f) : new Vector2(2.4f, h.ancho + 0.8f);
            q.ocupado.Add(new Rect(c.x - s.x * 0.5f, c.z - s.y * 0.5f, s.x, s.y));
        }
        // Lampara colgante
        float yl = Mathf.Min(tam.y - 0.9f, 3.6f);
        Mueble("CableLampara", piso + Vector3.up * (yl + tam.y - 0.2f) * 0.5f, new Vector3(0.03f, tam.y - 0.2f - yl, 0.03f), "MetalNegro", false);
        Mueble("Lampara", piso + Vector3.up * yl, new Vector3(0.5f, 0.14f, 0.5f), "Lampara", false);
        if (casa == "Conector") return;   // es un pasillo

        // Mostrador al fondo en los sitios de atencion
        Vector3 fondo = -huecos[0].lado;
        if (casa == "Restaurante" || casa == "Tienda" || casa == "Estacion") Mostrador(q, fondo);

        // Muebles bajos contra las paredes (quedan debajo de las ventanas)
        foreach (Vector3 lado in cuatroLados)
        {
            bool enX = lado.x == 0f;
            float largo = enX ? q.ax : q.az;
            for (int k = -1; k <= 1; k += 2)
            {
                float u = k * (largo - 1.05f);
                Vector3 c = lado * ((enX ? q.az : q.ax) - 0.24f) + Eje(lado) * u;
                bool alto = k > 0 && lado == fondo;
                if (!q.Apartar(c.x, c.z, enX ? 1.8f : 0.48f, enX ? 0.48f : 1.8f)) continue;
                float h = alto ? 1.15f : 0.85f;
                Vector3 t = enX ? new Vector3(1.8f, h, 0.46f) : new Vector3(0.46f, h, 1.8f);
                Mueble("Aparador", piso + c + Vector3.up * h * 0.5f, t, "Puerta");
                Mueble("Tapa", piso + c + Vector3.up * (h + 0.03f), new Vector3(t.x + 0.08f, 0.06f, t.z + 0.08f), "Madera", false);
                Mueble("Vasija", piso + c + Vector3.up * (h + 0.2f), new Vector3(0.22f, 0.28f, 0.22f), "Terracota", false);
            }
        }

        // Mesas con bancos, en cuadricula
        int nx = Mathf.Max(1, Mathf.FloorToInt((q.ax * 2f - 1.2f) / 4f)), nz = Mathf.Max(1, Mathf.FloorToInt((q.az * 2f - 1.2f) / 3.6f));
        bool hayMesa = false;
        for (int i = 0; i < nx; i++)
            for (int j = 0; j < nz; j++)
            {
                float x = (i - (nx - 1) * 0.5f) * 4f, z = (j - (nz - 1) * 0.5f) * 3.6f;
                hayMesa |= Mesa(q, x, z);
            }
        if (hayMesa) return;
        // No cupo ninguna (el mostrador ocupa el centro): una a cada lado de la puerta
        Vector3 eje = Eje(huecos[0].lado);
        for (int k = -1; k <= 1; k += 2)
        {
            Vector3 c = huecos[0].lado * 0.9f + eje * k * ((eje.x != 0f ? q.ax : q.az) - 1.9f);
            Mesa(q, c.x, c.z);
        }
    }

    static bool Mesa(Cuarto q, float x, float z)
    {
        if (!q.Apartar(x, z, 2.4f, 2.2f)) return false;
        Vector3 c = q.piso + new Vector3(x, 0f, z);
        Mueble("Tapete", c + Vector3.up * 0.04f, new Vector3(2.4f, 0.02f, 2.2f), "FranjaRoja", false);
        Mueble("Mesa", c + Vector3.up * 0.76f, new Vector3(1.7f, 0.08f, 0.9f), "Madera");
        Mueble("PieMesa", c + Vector3.up * 0.36f, new Vector3(1.2f, 0.72f, 0.12f), "Puerta");
        for (int k = -1; k <= 1; k += 2)
            Mueble("Banco", c + new Vector3(0f, 0.23f, k * 0.8f), new Vector3(1.5f, 0.46f, 0.32f), "Puerta");
        return true;
    }

    static void Mostrador(Cuarto q, Vector3 fondo)
    {
        bool enX = fondo.x == 0f;
        float prof = enX ? q.az : q.ax, largo = Mathf.Min((enX ? q.ax : q.az) * 1.1f, 5f);
        // Aparta tambien el espacio de quien atiende
        Vector3 zona = fondo * (prof - 0.95f);
        if (!q.Apartar(zona.x, zona.z, enX ? largo : 1.9f, enX ? 1.9f : largo)) return;
        Vector3 c = q.piso + fondo * (prof - 1.6f);
        Mueble("Mostrador", c + Vector3.up * 0.5f, enX ? new Vector3(largo, 1f, 0.55f) : new Vector3(0.55f, 1f, largo), "Puerta");
        Mueble("Tapa", c + Vector3.up * 1.03f, enX ? new Vector3(largo + 0.1f, 0.06f, 0.65f) : new Vector3(0.65f, 0.06f, largo + 0.1f), "Madera", false);
    }

    // ---------------------------------------------------------------
    // 5. NavMesh: por encima de los muebles no se camina
    // ---------------------------------------------------------------

    static readonly HashSet<string> noCaminar = new HashSet<string>
    {
        "Mostrador", "Huacal", "Huacales", "Jardinera", "Seto", "Banca", "CarritoCuerpo", "BancaIglesia", "EspaldarBanca", "Altar", "Pedestal", "Fuente"
    };

    static void NoSubirse(Transform mapa)
    {
        foreach (Collider c in mapa.GetComponentsInChildren<Collider>(true))
        {
            if (!noCaminar.Contains(c.name) && !c.name.StartsWith("Mueble_")) continue;
            NavMeshModifier m = c.GetComponent<NavMeshModifier>();
            if (m == null) m = c.gameObject.AddComponent<NavMeshModifier>();
            m.overrideArea = true;
            m.area = 1;   // 1 = Not Walkable
        }
    }
}
