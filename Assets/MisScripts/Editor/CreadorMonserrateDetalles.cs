using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Herramientas > Detallar Monserrate
// Le agrega vida y color al Monserrate que ya existe (sin borrar nada):
//  - Letrero gigante de colores "MONSERRATE"
//  - Escalera pintada, mural en el piso de la plaza y murales en los muros
//  - Banderines de colores, carritos de comida con sombrillas, materas con flores
//  - Barrio de casitas de ladrillo y colores en la ladera, cables y antenas
// Despues vuelve a hornear el NavMesh y aplica el look soleado.
public static partial class CreadorMonserrate
{
    static readonly string[] Pinturas = { "PinturaAmarilla", "PinturaAzul", "PinturaRoja", "PinturaVerde", "PinturaNaranja", "PinturaRosada", "PinturaCeleste" };

    [MenuItem("Herramientas/Detallar Monserrate")]
    static void MenuDetallar()
    {
        GameObject mapa = GameObject.Find("MAPA_MONSERRATE");
        if (mapa == null)
        {
            EditorUtility.DisplayDialog("Detallar Monserrate", "Abran primero la escena Monserrate.", "OK");
            return;
        }
        try
        {
            EditorUtility.DisplayProgressBar("Detallar Monserrate", "Agregando detalles...", 0.2f);
            ConstruirDetalles(mapa.transform);
            EditorUtility.DisplayProgressBar("Detallar Monserrate", "Horneando el NavMesh...", 0.8f);
            bool nav = HornearNavMesh();
            EditorUtility.DisplayProgressBar("Detallar Monserrate", "Look soleado...", 0.95f);
            MejorarGraficos.AplicarEnEscena();
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
            EditorUtility.ClearProgressBar();
            EditorUtility.DisplayDialog("Detallar Monserrate",
                "¡Listo! Monserrate quedo con letrero, murales, banderines, carritos, flores, barrio y antenas." +
                (nav ? "" : "\n\nOJO: no pude hornear el NavMesh. Seleccionen NavMeshSurface y denle Bake."), "¡Vamos!");
        }
        catch (System.Exception e)
        {
            EditorUtility.ClearProgressBar();
            Debug.LogException(e);
            EditorUtility.DisplayDialog("Detallar Monserrate", "Algo fallo. Revisen la Console.\n\n" + e.Message, "OK");
        }
    }

    // Se puede llamar varias veces: borra los detalles viejos y los vuelve a poner
    static void ConstruirDetalles(Transform mapa)
    {
        CargarMaterialesExistentes();
        CrearMaterialesDetalle();

        Transform viejo = mapa.Find("DETALLES");
        if (viejo != null) Object.DestroyImmediate(viejo.gameObject);

        Transform anteriorRaiz = raiz;
        raiz = new GameObject("DETALLES").transform;
        raiz.SetParent(mapa, false);

        Letrero();
        // No salen en el Monserrate real. Para volver a ponerlos, quiten las barras:
        // EscaleraPintada();
        // Murales();
        // Banderines();
        Carritos();
        Materas();
        Barrio();
        Antenas();
        Cables();

        MarcarEstatico(raiz);
        raiz = anteriorRaiz ?? mapa;
    }

    // ---------------------------------------------------------------
    // Materiales
    // ---------------------------------------------------------------

    static void CargarMaterialesExistentes()
    {
        if (mats == null) mats = new Dictionary<string, Material>();
        foreach (string g in AssetDatabase.FindAssets("t:Material", new[] { Carpeta + "/Materiales" }))
        {
            Material m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(g));
            if (m != null) mats[m.name] = m;
        }
    }

    static void CrearMaterialesDetalle()
    {
        if (!AssetDatabase.IsValidFolder(Carpeta + "/Texturas")) AssetDatabase.CreateFolder(Carpeta, "Texturas");
        if (!AssetDatabase.IsValidFolder(Carpeta + "/Materiales")) AssetDatabase.CreateFolder(Carpeta, "Materiales");

        Texture2D ladrillo = TexturaGenerada("LadrilloCasa", 256, 256, PintarLadrillo, true);
        Texture2D zinc = TexturaGenerada("Zinc", 256, 256, PintarZinc, true);
        Texture2D muralPiso = TexturaGenerada("MuralPiso", 512, 512, PintarMuralPiso, false);
        Texture2D mural1 = TexturaGenerada("Mural1", 512, 256, (x, y, w, h) => PintarGrafiti(x, y, w, h, 11), false);
        Texture2D mural2 = TexturaGenerada("Mural2", 512, 256, (x, y, w, h) => PintarGrafiti(x, y, w, h, 29), false);

        Mat("LadrilloCasa", Color.white, 0.05f, ladrillo);
        Mat("Zinc", new Color(0.85f, 0.86f, 0.88f), 0.45f, zinc);
        Mat("PinturaAmarilla", new Color(0.98f, 0.8f, 0.12f), 0.15f);
        Mat("PinturaAzul", new Color(0.12f, 0.35f, 0.85f), 0.15f);
        Mat("PinturaRoja", new Color(0.88f, 0.14f, 0.12f), 0.15f);
        Mat("PinturaVerde", new Color(0.18f, 0.7f, 0.35f), 0.15f);
        Mat("PinturaNaranja", new Color(1f, 0.5f, 0.1f), 0.15f);
        Mat("PinturaRosada", new Color(0.95f, 0.4f, 0.6f), 0.15f);
        Mat("PinturaCeleste", new Color(0.35f, 0.75f, 0.95f), 0.15f);
        Mat("Terracota", new Color(0.7f, 0.36f, 0.22f), 0.05f);
        Mat("Hojas", new Color(0.2f, 0.5f, 0.18f), 0.05f);
        Mat("AntenaRoja", new Color(0.85f, 0.12f, 0.1f), 0.3f);
        Mat("AntenaBlanca", new Color(0.95f, 0.95f, 0.95f), 0.3f);
        Mat("Tanque", new Color(0.1f, 0.1f, 0.1f), 0.3f);
        Mat("Mural1", Color.white, 0.1f, mural1);
        Mat("Mural2", Color.white, 0.1f, mural2);
        Material piso = Mat("MuralPiso", Color.white, 0.2f, muralPiso);
        // El mural del piso es redondo: lo transparente no se dibuja
        piso.SetFloat("_AlphaClip", 1f);
        piso.SetFloat("_Cutoff", 0.5f);
        piso.EnableKeyword("_ALPHATEST_ON");
        piso.SetTextureScale("_BaseMap", Vector2.one * 0.1428f); // la malla da 7 repeticiones en 14 m
        piso.SetTextureOffset("_BaseMap", Vector2.one * 0.5f);    // centrar el circulo
        EditorUtility.SetDirty(piso);
        foreach (string n in new[] { "Mural1", "Mural2" })
        {
            mats[n].SetTextureScale("_BaseMap", new Vector2(2f / 19f, 2f / 2.8f));
            EditorUtility.SetDirty(mats[n]);
        }
    }

    delegate Color Pintor(int x, int y, int w, int h);

    static Texture2D TexturaGenerada(string nombre, int w, int h, Pintor pintar, bool relieve)
    {
        string ruta = Carpeta + "/Texturas/" + nombre + ".png";
        Color[] px = new Color[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                px[y * w + x] = pintar(x, y, w, h);
        Texture2D t = new Texture2D(w, h, TextureFormat.RGBA32, true);
        t.SetPixels(px);
        t.Apply();
        File.WriteAllBytes(ruta, t.EncodeToPNG());
        Object.DestroyImmediate(t);
        AssetDatabase.ImportAsset(ruta);
        TextureImporter imp = AssetImporter.GetAtPath(ruta) as TextureImporter;
        if (imp != null)
        {
            imp.wrapMode = TextureWrapMode.Repeat;
            imp.alphaIsTransparency = true;
            imp.SaveAndReimport();
        }
        Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(ruta);
        if (relieve)
        {
            Texture2D normal = MejorarGraficos.NormalDesde(ruta, 3f);
            // Se conecta al material despues (en Mat no hay relieve)
            normalesPendientes[nombre] = normal;
        }
        return tex;
    }

    static readonly Dictionary<string, Texture2D> normalesPendientes = new Dictionary<string, Texture2D>();

    static Color PintarLadrillo(int x, int y, int w, int h)
    {
        const int altoFila = 16, largo = 42;
        int fila = y / altoFila;
        int desplazado = (x + (fila % 2) * (largo / 2)) % largo;
        int enFila = y % altoFila;
        bool junta = enFila < 3 || desplazado < 3;
        int idLadrillo = fila * 31 + (x + (fila % 2) * (largo / 2)) / largo;
        float tono = 0.82f + Mathf.PerlinNoise(idLadrillo * 0.37f, 3.1f) * 0.35f;
        float ruido = (Mathf.PerlinNoise(x * 0.2f, y * 0.2f) - 0.5f) * 0.12f;
        if (junta) return new Color(0.62f + ruido, 0.58f + ruido, 0.52f + ruido);
        return new Color(0.66f * tono + ruido, 0.33f * tono + ruido, 0.2f * tono + ruido);
    }

    static Color PintarZinc(int x, int y, int w, int h)
    {
        float onda = Mathf.Sin(x / (float)w * Mathf.PI * 2f * 10f) * 0.5f + 0.5f;
        float v = 0.55f + onda * 0.35f;
        float oxido = Mathf.Clamp01((Mathf.PerlinNoise(x * 0.03f, y * 0.03f) - 0.55f) * 3f);
        Color gris = new Color(v, v * 1.01f, v * 1.03f);
        return Color.Lerp(gris, new Color(0.55f, 0.3f, 0.15f), oxido * 0.7f);
    }

    static readonly Color[] paleta =
    {
        new Color(0.98f, 0.8f, 0.1f), new Color(0.1f, 0.35f, 0.85f), new Color(0.9f, 0.15f, 0.12f),
        new Color(0.15f, 0.7f, 0.35f), new Color(1f, 0.5f, 0.1f), new Color(0.95f, 0.4f, 0.65f), new Color(0.3f, 0.8f, 0.95f)
    };

    // Piso: circulo con anillos y rayos de colores
    static Color PintarMuralPiso(int x, int y, int w, int h)
    {
        float dx = (x + 0.5f) / w * 2f - 1f, dy = (y + 0.5f) / h * 2f - 1f;
        float r = Mathf.Sqrt(dx * dx + dy * dy);
        if (r > 1f) return new Color(0, 0, 0, 0);
        float ang = Mathf.Atan2(dy, dx) / (Mathf.PI * 2f) + 0.5f;
        Color c;
        if (r < 0.3f) c = paleta[0];
        else if (r < 0.36f) c = Color.white;
        else if (r < 0.75f) c = paleta[1 + (int)(ang * 12f) % 6];
        else if (r < 0.8f) c = Color.white;
        else c = paleta[(int)(ang * 24f + 3) % 7];
        float desgaste = (Mathf.PerlinNoise(x * 0.05f, y * 0.05f) - 0.5f) * 0.15f;
        return new Color(c.r + desgaste, c.g + desgaste, c.b + desgaste, 1f);
    }

    // Grafiti abstracto: fondo de color, burbujas con borde, rayas en zigzag y estrellas
    static Color PintarGrafiti(int x, int y, int w, int h, int semilla)
    {
        Random.State antes = Random.state;
        Random.InitState(semilla);
        Color fondo = paleta[Random.Range(0, paleta.Length)] * 0.75f;
        Color c = Color.Lerp(fondo, Color.white, (Mathf.PerlinNoise(x * 0.01f + semilla, y * 0.01f) - 0.3f) * 0.3f);

        // Burbujas grandes
        for (int i = 0; i < 9; i++)
        {
            Vector2 centro = new Vector2(Random.Range(0, w), Random.Range(h * 0.15f, h * 0.85f));
            float radio = Random.Range(h * 0.15f, h * 0.38f);
            Color col = paleta[Random.Range(0, paleta.Length)];
            float d = Vector2.Distance(new Vector2(x, y), centro);
            if (d < radio - 4f) c = col;
            else if (d < radio) c = Color.black;
        }
        // Zigzag
        Color zc = paleta[Random.Range(0, paleta.Length)];
        float zig = h * 0.2f + Mathf.Abs(((x / 18f) % 2f) - 1f) * h * 0.12f;
        if (Mathf.Abs(y - zig) < 4f) c = zc;
        // Estrellas
        for (int i = 0; i < 5; i++)
        {
            Vector2 centro = new Vector2(Random.Range(0, w), Random.Range(0, h));
            float tam = Random.Range(10f, 22f);
            Vector2 p = new Vector2(x, y) - centro;
            float a = Mathf.Atan2(p.y, p.x);
            float limite = tam * (0.55f + 0.45f * Mathf.Cos(a * 5f));
            if (p.magnitude < limite) c = Color.white;
        }
        Random.state = antes;
        // Chorreados de pintura
        if ((x * 7 + semilla) % 53 == 0 && y < h * 0.3f + (x % 17)) c = Color.Lerp(c, Color.black, 0.4f);
        c.a = 1f;
        return c;
    }

    static void ConRelieveGenerado(string material, string textura)
    {
        if (!normalesPendientes.TryGetValue(textura, out Texture2D n) || n == null || !mats.ContainsKey(material)) return;
        Material m = mats[material];
        m.SetTexture("_BumpMap", n);
        m.EnableKeyword("_NORMALMAP");
        EditorUtility.SetDirty(m);
    }

    // ---------------------------------------------------------------
    // Letrero "MONSERRATE"
    // ---------------------------------------------------------------

    static readonly Dictionary<char, string[]> letras = new Dictionary<char, string[]>
    {
        { 'M', new[] { "10001", "11011", "10101", "10101", "10001", "10001", "10001" } },
        { 'O', new[] { "01110", "10001", "10001", "10001", "10001", "10001", "01110" } },
        { 'N', new[] { "10001", "11001", "10101", "10011", "10001", "10001", "10001" } },
        { 'S', new[] { "01111", "10000", "10000", "01110", "00001", "00001", "11110" } },
        { 'E', new[] { "11111", "10000", "10000", "11110", "10000", "10000", "11111" } },
        { 'R', new[] { "11110", "10001", "10001", "11110", "10100", "10010", "10001" } },
        { 'A', new[] { "01110", "10001", "10001", "11111", "10001", "10001", "10001" } },
        { 'T', new[] { "11111", "00100", "00100", "00100", "00100", "00100", "00100" } },
    };

    static void Letrero()
    {
        Grupo("Letrero");
        const string texto = "MONSERRATE";
        const float px = 0.3f, fondo = 0.35f;
        // Contra el muro sur, leyendose desde la plaza (mirando al sur, la x crece a la izquierda)
        float x0 = -9.7f;
        for (int i = 0; i < texto.Length; i++)
        {
            string[] filas = letras[texto[i]];
            Malla mb = new Malla(1);
            for (int f = 0; f < 7; f++)
                for (int col = 0; col < 5; col++)
                {
                    if (filas[f][col] != '1') continue;
                    Vector3 centro = new Vector3(-col * px - px * 0.5f, (6 - f) * px + px * 0.5f, 0f);
                    CajaEnMalla(mb, centro, new Vector3(px, px, fondo));
                }
            GameObject l = Objeto("Letra_" + texto[i], new Vector3(x0 - i * (5 * px + 0.3f), 0f, -29.45f), mb.Crear("Letra"),
                new[] { mats[Pinturas[i % Pinturas.Length]] });
            BoxCollider bc = l.AddComponent<BoxCollider>();
            bc.center = new Vector3(-2.5f * px, 3.5f * px, 0f);
            bc.size = new Vector3(5 * px, 7 * px, fondo);
        }
    }

    static void CajaEnMalla(Malla mb, Vector3 c, Vector3 s)
    {
        Vector3 h = s * 0.5f;
        Vector3[] v =
        {
            c + new Vector3(-h.x, -h.y, -h.z), c + new Vector3(h.x, -h.y, -h.z), c + new Vector3(h.x, h.y, -h.z), c + new Vector3(-h.x, h.y, -h.z),
            c + new Vector3(-h.x, -h.y, h.z), c + new Vector3(h.x, -h.y, h.z), c + new Vector3(h.x, h.y, h.z), c + new Vector3(-h.x, h.y, h.z)
        };
        mb.Cuad(v[0], v[1], v[2], v[3], Vector3.back);
        mb.Cuad(v[5], v[4], v[7], v[6], Vector3.forward);
        mb.Cuad(v[4], v[0], v[3], v[7], Vector3.left);
        mb.Cuad(v[1], v[5], v[6], v[2], Vector3.right);
        mb.Cuad(v[3], v[2], v[6], v[7], Vector3.up);
        mb.Cuad(v[4], v[5], v[1], v[0], Vector3.down);
    }

    // ---------------------------------------------------------------
    // Escalera pintada, murales
    // ---------------------------------------------------------------

    static void EscaleraPintada()
    {
        Grupo("EscaleraPintada");
        float subida = AltoTerraza / 10f;
        for (int i = 0; i < 10; i++)
        {
            Caja("Contrahuella", new Vector3(0f, (i + 0.5f) * subida, 10f + i * 0.5f - 0.012f),
                new Vector3(13.8f, subida - 0.02f, 0.02f), Pinturas[i % Pinturas.Length], false);
        }
    }

    static void Murales()
    {
        Grupo("Murales");
        Caja("MuralPiso", new Vector3(0f, 0.012f, -8f), new Vector3(14f, 0.02f, 14f), "MuralPiso", false);
        // Muros de contencion de la terraza (cara sur)
        Caja("MuralOeste", new Vector3(-14.15f, 1.5f, 14.98f), new Vector3(12.5f, 2.8f, 0.02f), "Mural1", false);
        Caja("MuralEste", new Vector3(17.8f, 1.5f, 14.98f), new Vector3(19f, 2.8f, 0.02f), "Mural2", false);
    }

    // ---------------------------------------------------------------
    // Banderines, carritos, materas
    // ---------------------------------------------------------------

    static void Banderines()
    {
        Grupo("Banderines");
        float yA = AltoTerraza;
        Tira(new Vector3(-29f, 4.4f, -6f), new Vector3(29f, 4.4f, -2f), 1.6f);
        Tira(new Vector3(-29f, 4.4f, 13f), new Vector3(29f, 4.4f, 13f), 1.4f);
        Tira(new Vector3(-29f, 4.4f, -29f), new Vector3(-8f, 4.4f, -29f), 1.0f);
        Tira(new Vector3(8f, 4.4f, -29f), new Vector3(29f, 4.4f, -29f), 1.0f);
        Tira(new Vector3(-8f, 4.4f, -29f), new Vector3(-29f, 4.4f, -6f), 1.2f);
        Tira(new Vector3(-7.9f, yA + 4.4f, 16.2f), new Vector3(-27f, yA + 4.4f, 30f), 1.2f);
    }

    static Vector3 Catenaria(Vector3 a, Vector3 b, float caida, float t)
    {
        return Vector3.Lerp(a, b, t) + Vector3.down * (caida * 4f * t * (1f - t));
    }

    static void Tira(Vector3 a, Vector3 b, float caida)
    {
        float largo = Vector3.Distance(a, b);
        int n = Mathf.Max(2, Mathf.RoundToInt(largo / 0.6f));
        Malla mb = new Malla(3);
        Vector3 dirTira = (b - a).normalized;
        Vector3 normal = Vector3.Cross(dirTira, Vector3.up).normalized;
        List<Vector3> puntosCuerda = new List<Vector3>();
        for (int i = 0; i <= n; i++)
        {
            float t = i / (float)n;
            Vector3 p = Catenaria(a, b, caida, t);
            puntosCuerda.Add(p);
            if (i == n) continue;
            Vector3 p2 = Catenaria(a, b, caida, (i + 0.6f) / n);
            Vector3 punta = (p + p2) * 0.5f + Vector3.down * 0.45f;
            int color = i % 3;
            mb.Tri(p, p2, punta, normal, color);
            mb.Tri(p, p2, punta, -normal, color);
        }
        Objeto("Banderines", Vector3.zero, mb.Crear("Banderines"),
            new[] { mats["PinturaAmarilla"], mats["PinturaAzul"], mats["PinturaRoja"] });

        GameObject cuerda = new GameObject("Cuerda");
        cuerda.transform.SetParent(grupoActual, false);
        LineRenderer lr = cuerda.AddComponent<LineRenderer>();
        lr.positionCount = puntosCuerda.Count;
        lr.SetPositions(puntosCuerda.ToArray());
        lr.startWidth = lr.endWidth = 0.025f;
        lr.sharedMaterial = mats["MetalNegro"];
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    // Sombrilla de rayas de dos colores
    static void Sombrilla(Vector3 piso, float alto, float radio, string c1, string c2)
    {
        Cono("PaloSombrilla", piso, 0.04f, 0.04f, alto, 6, "MetalNegro");
        Malla mb = new Malla(2);
        int lados = 12;
        Vector3 cima = new Vector3(0f, 0.5f, 0f);
        for (int i = 0; i < lados; i++)
        {
            float a0 = i * Mathf.PI * 2f / lados, a1 = (i + 1) * Mathf.PI * 2f / lados;
            Vector3 b0 = new Vector3(Mathf.Cos(a0) * radio, 0f, Mathf.Sin(a0) * radio);
            Vector3 b1 = new Vector3(Mathf.Cos(a1) * radio, 0f, Mathf.Sin(a1) * radio);
            Vector3 fuera = new Vector3(Mathf.Cos((a0 + a1) / 2f), 1f, Mathf.Sin((a0 + a1) / 2f));
            mb.Tri(b0, b1, cima, fuera, i % 2);
            mb.Tri(b0, b1, cima, -fuera, i % 2);
        }
        Objeto("Sombrilla", piso + Vector3.up * alto, mb.Crear("Sombrilla"), new[] { mats[c1], mats[c2] });
    }

    static void Carrito(Vector3 piso, float rotY, string color, string color2)
    {
        Quaternion r = Quaternion.Euler(0f, rotY, 0f);
        Caja("CarritoCuerpo", piso + r * new Vector3(0f, 0.75f, 0f), new Vector3(1.8f, 0.8f, 0.9f), color, true, rotY);
        Caja("CarritoVitrina", piso + r * new Vector3(0f, 1.4f, 0f), new Vector3(1.6f, 0.5f, 0.75f), "Vidrio", false, rotY);
        Caja("CarritoTecho", piso + r * new Vector3(0f, 1.68f, 0f), new Vector3(1.8f, 0.06f, 0.9f), color2, false, rotY);
        foreach (float x in new[] { -0.6f, 0.6f })
        {
            GameObject rueda = Cono("Rueda", piso + r * new Vector3(x, 0.3f, 0.5f), 0.3f, 0.3f, 0.08f, 12, "MetalNegro");
            rueda.transform.rotation = r * Quaternion.Euler(90f, 0f, 0f);
        }
        Sombrilla(piso + r * new Vector3(0.5f, 0f, -0.3f), 2.4f, 1.3f, color2, "Plastico");
    }

    static void Carritos()
    {
        Grupo("Carritos");
        Carrito(new Vector3(9f, 0f, -14f), 30f, "PinturaAmarilla", "PinturaRoja");
        Carrito(new Vector3(-17f, 0f, -7.5f), -20f, "PinturaCeleste", "PinturaAmarilla");
        Carrito(new Vector3(-14f, AltoTerraza, 35f), 90f, "PinturaVerde", "PinturaRoja");
        Carrito(new Vector3(23f, 0f, -24f), -60f, "PinturaRosada", "PinturaAzul");
        // Sombrillas sobre las mesitas
        Sombrilla(new Vector3(-16f, 0f, 3.5f), 2.3f, 1.4f, "PinturaRoja", "Plastico");
        Sombrilla(new Vector3(16f, 0f, -20f), 2.3f, 1.4f, "PinturaAzul", "PinturaAmarilla");
        Sombrilla(new Vector3(24f, 0f, 1f), 2.3f, 1.4f, "PinturaVerde", "Plastico");
    }

    static void Matera(Vector3 piso, int semilla)
    {
        Cono("Matera", piso, 0.32f, 0.42f, 0.55f, 10, "Terracota").AddComponent<CapsuleCollider>().height = 0.6f;
        Cono("Mata", piso + Vector3.up * 0.5f, 0.5f, 0.1f, 0.6f, 8, "Hojas", 0.2f, semilla);
        Random.State antes = Random.state;
        Random.InitState(semilla);
        for (int i = 0; i < 6; i++)
        {
            GameObject flor = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.DestroyImmediate(flor.GetComponent<Collider>());
            flor.name = "Flor";
            flor.transform.SetParent(grupoActual, false);
            flor.transform.position = piso + new Vector3(Random.Range(-0.35f, 0.35f), Random.Range(0.75f, 1.05f), Random.Range(-0.35f, 0.35f));
            flor.transform.localScale = Vector3.one * Random.Range(0.1f, 0.16f);
            flor.GetComponent<MeshRenderer>().sharedMaterial = mats[new[] { "PinturaRoja", "PinturaAmarilla", "PinturaRosada", "PinturaNaranja" }[Random.Range(0, 4)]];
        }
        Random.state = antes;
    }

    static void Materas()
    {
        Grupo("Materas");
        Vector3[] puntos =
        {
            new Vector3(-8.2f, 0f, 9.3f), new Vector3(8.2f, 0f, 9.3f), new Vector3(-20f, 0f, 9.3f), new Vector3(-28f, 0f, 9.3f),
            new Vector3(-29f, 0f, -20.5f), new Vector3(-29f, 0f, -25.5f), new Vector3(29f, 0f, -7.5f), new Vector3(29f, 0f, -14.5f),
            new Vector3(-5.4f, 0f, -31f), new Vector3(12.6f, 0f, -31f), new Vector3(-6f, AltoTerraza, 17f), new Vector3(2f, AltoTerraza, 17f),
            new Vector3(-27f, AltoTerraza, 35.5f), new Vector3(-27f, AltoTerraza, 42.5f), new Vector3(27f, AltoTerraza, 17.5f), new Vector3(27f, AltoTerraza, 24.5f),
            new Vector3(12.5f, AltoTerraza, 28f), new Vector3(25.5f, AltoTerraza, 28f)
        };
        for (int i = 0; i < puntos.Length; i++) Matera(puntos[i], i * 5 + 3);
    }

    // ---------------------------------------------------------------
    // Barrio en la ladera, antenas y cables
    // ---------------------------------------------------------------

    static float AlturaSuelo(float x, float z)
    {
        Terrain t = Terrain.activeTerrain;
        if (t != null && t.gameObject.activeInHierarchy) return t.SampleHeight(new Vector3(x, 0f, z)) + t.transform.position.y;
        return AlturaLadera(x, z);
    }

    static readonly List<Vector3> techos = new List<Vector3>();
    static readonly Vector2[] finesSenderos =
    {
        new Vector2(0f, -52f), new Vector2(-52f, -23f), new Vector2(52f, -11f), new Vector2(-48f, 39f), new Vector2(48f, 21f)
    };

    static void Barrio()
    {
        Grupo("Barrio");
        techos.Clear();
        ConRelieveGenerado("LadrilloCasa", "LadrilloCasa");
        ConRelieveGenerado("Zinc", "Zinc");

        Random.State antes = Random.state;
        Random.InitState(1313);
        int puestas = 0;
        for (int intento = 0; intento < 600 && puestas < 85; intento++)
        {
            // Ladera sur y occidental (la que se ve desde la plaza)
            float ang = Random.Range(150f, 330f) * Mathf.Deg2Rad;
            float r = Random.Range(112f, 155f); // al pie del cerro: arriba es bosque
            float x = Mathf.Cos(ang) * r, z = 9f + Mathf.Sin(ang) * r;
            // No tapar la torre del teleferico ni el final de los senderos
            if (new Vector2(x + 44f, z + 40f).magnitude < 12f) continue;
            bool enSendero = false;
            foreach (Vector2 fin in finesSenderos) if (Vector2.Distance(fin, new Vector2(x, z)) < 11f) { enSendero = true; break; }
            if (enSendero || EnZona(x, z, 6f) || AlturaLadera(x, z) > -48f) continue; // solo en la parte baja
            // No ponerla encima de otra
            bool choca = false;
            foreach (Vector3 t in techos) if (new Vector2(t.x - x, t.z - z).magnitude < 7f) { choca = true; break; }
            if (choca) continue;

            float y = AlturaSuelo(x, z) - 1.2f;
            float rot = Mathf.Atan2(-x, 9f - z) * Mathf.Rad2Deg + Random.Range(-15f, 15f); // mirando hacia el santuario
            Casita(new Vector3(x, y, z), rot);
            puestas++;
        }
        Random.state = antes;
    }

    static void Casita(Vector3 piso, float rotY)
    {
        Quaternion r = Quaternion.Euler(0f, rotY, 0f);
        float ancho = Random.Range(4.5f, 7.5f), fondo = Random.Range(4.5f, 7f);
        int pisos = Random.value < 0.55f ? 2 : (Random.value < 0.5f ? 1 : 3);
        float altoPiso = 2.8f;
        float alto = pisos * altoPiso + 1.2f; // +1.2 que queda enterrado en la ladera
        bool ladrillo = Random.value < 0.55f;
        string mat = ladrillo ? "LadrilloCasa" : Pinturas[Random.Range(0, Pinturas.Length)];
        Caja("Casa", piso + Vector3.up * alto * 0.5f, new Vector3(ancho, alto, fondo), mat, false, rotY);
        // Cimiento para que no quede volando en la pendiente
        Caja("Cimiento", piso + Vector3.down * 3f, new Vector3(ancho - 0.1f, 6f, fondo - 0.1f), "Gris", false, rotY);

        // Ventanas y puerta en la cara que mira al santuario
        for (int p = 0; p < pisos; p++)
        {
            int ventanas = ancho > 6f ? 2 : 1;
            for (int v = 0; v < ventanas; v++)
            {
                float vx = ventanas == 1 ? 0.8f : (v == 0 ? -1.4f : 1.4f);
                Vector3 pos = piso + r * new Vector3(vx, 1.2f + p * altoPiso + 1.4f, fondo * 0.5f + 0.03f);
                Caja("Ventana", pos, new Vector3(1.1f, 1.1f, 0.06f), "Vidrio", false, rotY);
                if (!ladrillo) Caja("Marco", pos + r * Vector3.forward * 0.01f + Vector3.down * 0.62f, new Vector3(1.3f, 0.12f, 0.08f), "Blanco", false, rotY);
            }
            if (Random.value < 0.35f && p > 0)
                Caja("Balcon", piso + r * new Vector3(0f, 1.2f + p * altoPiso + 0.5f, fondo * 0.5f + 0.4f), new Vector3(ancho * 0.6f, 0.9f, 0.08f), "MetalNegro", false, rotY);
        }
        Caja("Puerta", piso + r * new Vector3(-ancho * 0.25f, 1.2f + 1.05f, fondo * 0.5f + 0.03f), new Vector3(0.95f, 2.1f, 0.06f), "Puerta", false, rotY);

        // Techo: zinc inclinado o placa con tanque
        Vector3 tope = piso + Vector3.up * alto;
        if (Random.value < 0.6f)
        {
            Caja("TechoZinc", tope + r * new Vector3(0f, 0.25f, 0f), new Vector3(ancho + 0.5f, 0.06f, fondo + 0.6f), "Zinc", false, rotY, Random.value < 0.5f ? 8f : -8f);
        }
        else
        {
            Caja("Placa", tope + Vector3.up * 0.1f, new Vector3(ancho + 0.2f, 0.2f, fondo + 0.2f), "Gris", false, rotY);
            if (Random.value < 0.7f)
                Cono("TanqueAgua", tope + Vector3.up * 0.2f + r * new Vector3(ancho * 0.25f, 0f, -fondo * 0.2f), 0.55f, 0.55f, 1.1f, 10, "Tanque");
            if (Random.value < 0.4f)
                Caja("CuartoArriba", tope + Vector3.up * 1.4f + r * new Vector3(-ancho * 0.2f, 0f, -fondo * 0.15f),
                    new Vector3(ancho * 0.45f, 2.6f, fondo * 0.5f), mat, false, rotY);
        }
        if (Random.value < 0.25f)
            Caja("Antenita", tope + Vector3.up * 1.2f + r * new Vector3(-ancho * 0.3f, 0f, 0f), new Vector3(0.05f, 2.4f, 0.05f), "MetalNegro", false, rotY);

        techos.Add(tope);
    }

    static void Antenas()
    {
        Grupo("Antenas");
        Antena(new Vector3(-42f, 0f, 92f), 38f);
        Antena(new Vector3(34f, 0f, 104f), 30f);
        Antena(new Vector3(70f, 0f, 70f), 26f);
    }

    static void Antena(Vector3 pos, float alto)
    {
        pos.y = AlturaSuelo(pos.x, pos.z) - 0.5f;
        int tramos = 8;
        float t = alto / tramos;
        for (int i = 0; i < tramos; i++)
        {
            float ancho = Mathf.Lerp(2.2f, 0.6f, i / (float)tramos);
            string mat = i % 2 == 0 ? "AntenaRoja" : "AntenaBlanca";
            float y = pos.y + i * t;
            foreach (float ex in new[] { -1f, 1f })
                foreach (float ez in new[] { -1f, 1f })
                    Caja("Pata", new Vector3(pos.x + ex * ancho * 0.5f, y + t * 0.5f, pos.z + ez * ancho * 0.5f), new Vector3(0.18f, t, 0.18f), mat, false);
            Caja("Aro", new Vector3(pos.x, y + t, pos.z), new Vector3(ancho + 0.2f, 0.15f, ancho + 0.2f), mat, false);
        }
        Caja("Punta", new Vector3(pos.x, pos.y + alto + 2f, pos.z), new Vector3(0.12f, 4f, 0.12f), "AntenaRoja", false);
        for (int i = 0; i < 3; i++)
            Cono("Platillo", new Vector3(pos.x + 0.6f, pos.y + alto * (0.6f + i * 0.12f), pos.z), 0.6f, 0.6f, 0.15f, 10, "AntenaBlanca")
                .transform.rotation = Quaternion.Euler(0f, 0f, 90f);
    }

    static void Cables()
    {
        Grupo("Cables");
        // Entre casas cercanas del barrio
        int puestos = 0;
        for (int i = 0; i < techos.Count && puestos < 40; i++)
        {
            for (int j = i + 1; j < techos.Count && puestos < 40; j++)
            {
                float d = Vector3.Distance(techos[i], techos[j]);
                if (d < 9f || d > 16f) continue;
                Cable(techos[i] + Vector3.up * 0.6f, techos[j] + Vector3.up * 0.6f, d * 0.06f);
                puestos++;
                break;
            }
        }
        // En la plaza: de los faroles al restaurante y la casa cural
        Cable(new Vector3(29f, 4.3f, 13f), new Vector3(21f, 4.8f, 8f), 0.4f);
        Cable(new Vector3(27f, AltoTerraza + 4.3f, 46.5f), new Vector3(19f, AltoTerraza + 6.5f, 41.5f), 0.4f);
        Cable(new Vector3(-29f, 4.3f, 13f), new Vector3(-29f, 4.3f, -6f), 0.6f);
    }

    static void Cable(Vector3 a, Vector3 b, float caida)
    {
        GameObject g = new GameObject("Cable");
        g.transform.SetParent(grupoActual, false);
        LineRenderer lr = g.AddComponent<LineRenderer>();
        const int n = 12;
        lr.positionCount = n + 1;
        for (int i = 0; i <= n; i++) lr.SetPosition(i, Catenaria(a, b, caida, i / (float)n));
        lr.startWidth = lr.endWidth = 0.03f;
        lr.sharedMaterial = mats["MetalNegro"];
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }
}
