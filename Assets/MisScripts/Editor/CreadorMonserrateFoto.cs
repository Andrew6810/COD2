using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Herramientas > Monserrate como la foto
// Rehace SOLO el escenario para que se parezca al Monserrate real:
//  - Iglesia: torre blanca escalonada, nave alta con naves laterales y portico de teja
//  - Paisaje: bosque, cerros orientales, Bogota densa y montanas azules al fondo
//  - Plaza sin murales ni banderines, y cielo nublado
// No toca el jugador, las armas ni las rondas.
public static partial class CreadorMonserrate
{
    [MenuItem("Herramientas/Monserrate como la foto")]
    static void MenuFoto()
    {
        GameObject mapa = GameObject.Find("MAPA_MONSERRATE");
        if (mapa == null)
        {
            EditorUtility.DisplayDialog("Monserrate", "Abran primero la escena Monserrate.", "OK");
            return;
        }
        if (!EditorUtility.DisplayDialog("Monserrate como la foto",
            "Voy a rehacer la iglesia, las casas, los muros, los senderos, la escalera, el paisaje y los detalles.\n\n" +
            "Lo que hayan cambiado a mano DENTRO de esos grupos se pierde. El jugador, las armas y las rondas no se tocan.",
            "Si, hacerlo", "Cancelar")) return;
        try
        {
            EditorUtility.DisplayProgressBar("Monserrate", "Armando el escenario...", 0.4f);
            bool nav = AplicarFoto(mapa.transform);
            EditorSceneManager.MarkSceneDirty(mapa.scene);
            EditorSceneManager.SaveScene(mapa.scene);
            EditorUtility.ClearProgressBar();
            EditorUtility.DisplayDialog("Monserrate", nav ? "¡Listo! Denle Play para probar."
                : "Quedo el escenario, pero no pude hornear el NavMesh. Seleccionen NavMeshSurface y denle Bake.", "¡Vamos!");
        }
        catch (System.Exception e)
        {
            EditorUtility.ClearProgressBar();
            Debug.LogException(e);
            EditorUtility.DisplayDialog("Monserrate", "Algo fallo. NO guarden la escena y revisen la Console.\n\n" + e.Message, "OK");
        }
    }

    public static bool AplicarFoto(Transform mapa)
    {
        raiz = mapa;
        CrearMateriales();
        foreach (string g in new[] { "Iglesia", "Casas", "Paisaje", "Muros", "Senderos", "Subida", "ConjuntoCasas" })
        {
            Transform viejo = mapa.Find(g);
            if (viejo != null) Object.DestroyImmediate(viejo.gameObject);
        }
        puntosAparicion.Clear();
        contadorLuces = 8; // no agregar mas luces: las de la plaza ya estan
        ConstruirMuros();
        ConstruirIglesia();
        ConstruirCasas();
        ConstruirSenderos();
        TerminarSenderos();
        ConstruirSubida();
        ConstruirConjunto();
        DespejarEntrada(mapa.Find("Plaza"));
        AsignarAparicion();
        ConstruirPaisaje();
        CambiarPinos(mapa.Find("Plaza"));
        CambiarPinos(mapa.Find("Senderos"), 0.65f); // mas pequenos: no atraviesan el muro ni tapan Bogota
        AbrirEdificios(mapa); // casas e iglesia huecas (CreadorMonserrateInteriores.cs)
        ConstruirDetalles(mapa);
        ArreglarDetalles(mapa); // CreadorMonserrateArreglos.cs
        PonerRampas(mapa); // CreadorMonserrateRampas.cs
        bool nav = HornearNavMesh();
        MarcarEstatico(mapa);
        MejorarGraficos.AplicarEnEscena();
        AssetDatabase.SaveAssets();
        return nav;
    }

    // ---------------------------------------------------------------
    // Materiales
    // ---------------------------------------------------------------

    static void CrearMaterialesFoto()
    {
        Mat("Teja", Color.white, 0.08f, TexturaGenerada("TejaBarro", 256, 256, PintarTeja, true));
        ConRelieveGenerado("Teja", "TejaBarro");
        Mat("PlantaGris", new Color(0.62f, 0.68f, 0.64f), 0.05f);
        Mat("FlorNaranja", new Color(0.8f, 0.42f, 0.12f), 0.05f);
        Mat("TechoGris", new Color(0.5f, 0.5f, 0.48f), 0.1f);
        Mat("MataVerde", new Color(0.24f, 0.4f, 0.14f), 0.05f);
        Mat("FranjaRoja", new Color(0.55f, 0.16f, 0.1f), 0.1f);
        Mat("Montana", Color.white, 0f, TexturaGenerada("Monte", 256, 256, PintarMonte, false));
        mats["Montana"].SetTextureScale("_BaseMap", Vector2.one);
        Mat("SueloCiudad", Color.white, 0f, TexturaGenerada("CiudadLejos", 1024, 1024, PintarCiudadLejos, false));
        mats["SueloCiudad"].SetTextureScale("_BaseMap", Vector2.one * (2f / 520f));
        Mat("Ciudad", Color.white, 0f, TexturaGenerada("CiudadFachadas", 1024, 512, PintarFachadas, false));
        Mat("CerrosAzules", new Color(0.16f, 0.27f, 0.42f), 0f);

        Texture2D hojas = TexturaHojas();
        Material f = Mat("Follaje", Color.white, 0f, hojas);
        f.SetFloat("_AlphaClip", 1f);
        f.SetFloat("_Cutoff", 0.4f);
        f.SetFloat("_Cull", 0f);
        f.EnableKeyword("_ALPHATEST_ON");
        f.renderQueue = (int)RenderQueue.AlphaTest;
        f.doubleSidedGI = true;
        EditorUtility.SetDirty(f);
    }

    static float Azar(int a, int b)
    {
        unchecked
        {
            uint h = (uint)(a * 374761393 + b * 668265263);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
        }
    }

    static Color PintarTeja(int x, int y, int w, int h)
    {
        int canal = x / 32, fila = y / 64;
        float u = (x % 32) / 31f, v = (y % 64) / 63f;
        float curva = 0.5f + 0.5f * Mathf.Sin(u * Mathf.PI);
        float luz = Mathf.Lerp(0.5f, 1.05f, curva) * (v < 0.1f ? 0.65f : 1f);
        float tono = 0.8f + Azar(canal, fila) * 0.35f;
        Color c = Color.Lerp(new Color(0.78f, 0.36f, 0.17f), new Color(0.66f, 0.27f, 0.14f), Azar(canal + 50, fila));
        c *= luz * tono;
        c.a = 1f;
        return c;
    }

    // Ruido que empata en los bordes (se mezcla con su copia corrida)
    static float RuidoCiclico(float u, float v, float f)
    {
        float s = Suave(0.7f, 1f, u), t = Suave(0.7f, 1f, v);
        float abajo = Mathf.Lerp(Mathf.PerlinNoise(u * f + 50f, v * f + 50f), Mathf.PerlinNoise((u - 1f) * f + 50f, v * f + 50f), s);
        float arriba = Mathf.Lerp(Mathf.PerlinNoise(u * f + 50f, (v - 1f) * f + 50f), Mathf.PerlinNoise((u - 1f) * f + 50f, (v - 1f) * f + 50f), s);
        return Mathf.Lerp(abajo, arriba, t);
    }

    static Color PintarMonte(int x, int y, int w, int h)
    {
        float n = RuidoCiclico(x / (float)w, y / (float)h, 9f) * 0.6f + RuidoCiclico(x / (float)w, y / (float)h, 31f) * 0.4f;
        Color c = Color.Lerp(new Color(0.07f, 0.12f, 0.04f), new Color(0.25f, 0.3f, 0.12f), n);
        c.a = 1f;
        return c;
    }

    static readonly Color[] coloresCiudad =
    {
        new Color(0.56f, 0.32f, 0.22f), new Color(0.64f, 0.4f, 0.28f), new Color(0.72f, 0.67f, 0.58f), new Color(0.58f, 0.58f, 0.57f),
        new Color(0.8f, 0.78f, 0.73f), new Color(0.48f, 0.27f, 0.19f), new Color(0.38f, 0.45f, 0.5f), new Color(0.75f, 0.42f, 0.22f)
    };

    // 8 columnas de colores: abajo techos, arriba fachadas con ventanas
    static Color PintarFachadas(int x, int y, int w, int h)
    {
        int col = x * 8 / w;
        float ruido = (Azar(x / 5, y / 5) - 0.5f) * 0.1f;
        Color c = coloresCiudad[col];
        if (y < h / 2) c = Color.Lerp(c, new Color(0.5f, 0.47f, 0.44f), 0.55f);
        else
        {
            int px = x % (w / 8), py = y - h / 2;
            bool ventana = px % 21 > 7 && px % 21 < 17 && py % 32 > 11 && py % 32 < 25;
            if (ventana) c = Color.Lerp(new Color(0.12f, 0.16f, 0.21f), new Color(0.4f, 0.47f, 0.55f), Azar(px / 21 + col * 9, py / 32) * 0.7f);
        }
        return new Color(c.r + ruido, c.g + ruido, c.b + ruido, 1f);
    }

    // Bogota vista de muy lejos: manzanas, calles y manchas verdes
    static Color PintarCiudadLejos(int x, int y, int w, int h)
    {
        float verde = RuidoCiclico(x / (float)w, y / (float)h, 7f);
        float ruido = Azar(x, y) * 0.08f;
        if (verde > 0.66f) return new Color(0.17f + ruido, 0.25f + ruido, 0.12f + ruido, 1f);
        if (x % 64 < 4 || y % 64 < 3) return new Color(0.36f, 0.36f, 0.36f, 1f);
        if (x % 16 < 1 || y % 32 < 1) return new Color(0.27f, 0.26f, 0.25f, 1f);
        Color c = coloresCiudad[(int)(Azar(x / 8 + 7, y / 8) * 7.99f)] * (0.6f + Azar(x / 8, y / 8 + 90) * 0.45f);
        return new Color(c.r + ruido, c.g + ruido, c.b + ruido, 1f);
    }

    // 4 ramilletes de hojas (2x2) con fondo transparente
    static Texture2D TexturaHojas()
    {
        const int tam = 512, celda = 256;
        Color[] bases =
        {
            new Color(0.09f, 0.17f, 0.06f), new Color(0.16f, 0.26f, 0.08f), new Color(0.24f, 0.29f, 0.1f), new Color(0.4f, 0.38f, 0.1f)
        };
        Color[] px = new Color[tam * tam];
        Random.State antes = Random.state;
        Random.InitState(4321);
        for (int k = 0; k < 4; k++)
        {
            int ox = (k % 2) * celda, oy = (k / 2) * celda;
            for (int y = 0; y < celda; y++)
                for (int x = 0; x < celda; x++) px[(oy + y) * tam + ox + x] = new Color(bases[k].r, bases[k].g, bases[k].b, 0f);
            for (int i = 0; i < 1700; i++)
            {
                Vector2 c = Random.insideUnitCircle * 108f + Vector2.one * 128f;
                float ang = Random.Range(0f, Mathf.PI), largo = Random.Range(4f, 7.5f), ancho = largo * 0.42f;
                Color col = bases[k] * Random.Range(0.5f, 1.9f);
                col.a = 1f;
                float cs = Mathf.Cos(ang), sn = Mathf.Sin(ang);
                for (int y = -8; y <= 8; y++)
                    for (int x = -8; x <= 8; x++)
                    {
                        float a = (x * cs + y * sn) / largo, b = (-x * sn + y * cs) / ancho;
                        if (a * a + b * b > 1f) continue;
                        int fx = (int)c.x + x, fy = (int)c.y + y;
                        if (fx < 2 || fy < 2 || fx > 253 || fy > 253) continue;
                        px[(oy + fy) * tam + ox + fx] = col;
                    }
            }
        }
        Random.state = antes;
        Texture2D t = TexturaGenerada("Hojas", tam, tam, (x, y, w, h) => px[y * w + x], false);
        TextureImporter imp = (TextureImporter)AssetImporter.GetAtPath(Carpeta + "/Texturas/Hojas.png");
        imp.mipMapsPreserveCoverage = true;   // para que el bosque no se deshaga de lejos
        imp.alphaTestReferenceValue = 0.4f;
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(Carpeta + "/Texturas/Hojas.png");
    }

    // ---------------------------------------------------------------
    // Piezas nuevas
    // ---------------------------------------------------------------

    // Techo a cuatro aguas
    static void TejadoCuatro(string nombre, Vector3 baseCentro, float ancho, float alto, float largo)
    {
        Malla mb = new Malla(1);
        float a = ancho * 0.5f, l = largo * 0.5f, m = Mathf.Min(a, l);
        Vector3 so = new Vector3(-a, 0, -l), se = new Vector3(a, 0, -l), ne = new Vector3(a, 0, l), no = new Vector3(-a, 0, l);
        Vector3 c0 = new Vector3(-(a - m), alto, -(l - m)), c1 = new Vector3(a - m, alto, l - m); // cumbrera
        bool enZ = l >= a;
        mb.Teja(so, se, enZ ? c0 : c1, c0, new Vector3(0, 1, -1));
        mb.Teja(ne, no, enZ ? c1 : c0, c1, new Vector3(0, 1, 1));
        mb.Teja(se, ne, c1, enZ ? c0 : c1, new Vector3(1, 1, 0));
        mb.Teja(no, so, c0, enZ ? c1 : c0, new Vector3(-1, 1, 0));
        mb.Cuad(so, no, ne, se, Vector3.down);
        Objeto(nombre, baseCentro, mb.Crear("TejadoCuatro"), new[] { mats["Teja"] });
    }

    // Techo de una sola agua: a-b alero, c-d arriba
    static void Faldon(string nombre, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        Malla mb = new Malla(2);
        Vector3 g = Vector3.down * 0.22f;
        mb.Teja(a, b, c, d, Vector3.up);
        mb.Cuad(a + g, b + g, c + g, d + g, Vector3.down, 1);
        Vector3 fuera = a + b - c - d;
        mb.Cuad(a, b, b + g, a + g, fuera, 1);
        mb.Cuad(a, d, d + g, a + g, a - b, 1);
        mb.Cuad(b, c, c + g, b + g, b - a, 1);
        Objeto(nombre, Vector3.zero, mb.Crear("Faldon"), new[] { mats["Teja"], mats["Blanco"] });
    }

    // Ventana o puerta con arco. "mira" es hacia donde da la pared
    static void Arco(string nombre, Vector3 baseCentro, float ancho, float alto, Vector3 mira, string mat)
    {
        Malla mb = new Malla(1);
        Vector3 lado = Vector3.Cross(Vector3.up, mira);
        float r = ancho * 0.5f, recto = alto - r;
        Vector3 o = mira * 0.04f;
        mb.Cuad(o - lado * r, o + lado * r, o + lado * r + Vector3.up * recto, o - lado * r + Vector3.up * recto, mira);
        for (int i = 0; i < 10; i++)
        {
            float a0 = i * Mathf.PI / 10f, a1 = (i + 1) * Mathf.PI / 10f;
            Vector3 c = o + Vector3.up * recto;
            mb.Tri(c, c + (lado * Mathf.Cos(a0) + Vector3.up * Mathf.Sin(a0)) * r, c + (lado * Mathf.Cos(a1) + Vector3.up * Mathf.Sin(a1)) * r, mira);
        }
        Objeto(nombre, baseCentro, mb.Crear("Arco"), new[] { mats[mat] });
    }

    static readonly Vector3[] cuatroLados = { Vector3.back, Vector3.right, Vector3.forward, Vector3.left };

    // ---------------------------------------------------------------
    // Iglesia
    // ---------------------------------------------------------------
    // Nave central x -6..4, naves laterales hasta x -10 y 8, z 22..44. Torre al occidente.

    static void ConstruirIglesia()
    {
        Grupo("Iglesia");
        float y = AltoTerraza;

        Caja("NavesLaterales", new Vector3(-1f, y + 2.5f, 33f), new Vector3(18f, 5f, 22f), "Blanco");
        Caja("Zocalo", new Vector3(-1f, y + 0.35f, 33f), new Vector3(18.16f, 0.7f, 22.16f), "PiedraMuro", false);
        Caja("NaveCentral", new Vector3(-1f, y + 5.5f, 33f), new Vector3(10f, 11f, 22f), "Blanco");
        Caja("FranjaNave", new Vector3(-1f, y + 10.75f, 33f), new Vector3(10.2f, 0.18f, 22.2f), "FranjaRoja", false);
        Tejado("TejadoNave", new Vector3(-1f, y + 11f, 33f), 11.4f, 3f, 23f, "Teja", "Blanco");
        Faldon("TejaOriente", new Vector3(8.7f, y + 4.8f, 21.6f), new Vector3(8.7f, y + 4.8f, 44.5f), new Vector3(4f, y + 7.2f, 44.5f), new Vector3(4f, y + 7.2f, 21.6f));
        Faldon("TejaOccidente", new Vector3(-10.7f, y + 4.8f, 44.5f), new Vector3(-10.7f, y + 4.8f, 21.6f), new Vector3(-6f, y + 7.2f, 21.6f), new Vector3(-6f, y + 7.2f, 44.5f));
        // Tapas blancas debajo de los faldones
        Malla tapas = new Malla(1);
        foreach (float z in new[] { 22f, 44f })
        {
            Vector3 fuera = z < 30f ? Vector3.back : Vector3.forward;
            tapas.Tri(new Vector3(8f, y + 5f, z), new Vector3(4f, y + 5f, z), new Vector3(4f, y + 7f, z), fuera);
            tapas.Tri(new Vector3(-10f, y + 5f, z), new Vector3(-6f, y + 5f, z), new Vector3(-6f, y + 7f, z), fuera);
        }
        Objeto("Tapas", Vector3.zero, tapas.Crear("Tapas"), new[] { mats["Blanco"] });

        // Ventanas de los lados: arriba y abajo
        for (int i = 0; i < 7; i++)
        {
            float z = 24f + i * 3f;
            Arco("VentanaAlta", new Vector3(4f, y + 8f, z), 0.9f, 1.8f, Vector3.right, "Vidrio");
            if (z > 30f) Arco("VentanaAlta", new Vector3(-6f, y + 8f, z), 0.9f, 1.8f, Vector3.left, "Vidrio");
            Arco("VentanaBaja", new Vector3(8f, y + 1.8f, z), 1f, 2f, Vector3.right, "Vidrio");
            if (z > 30f) Arco("VentanaBaja", new Vector3(-10f, y + 1.8f, z), 1f, 2f, Vector3.left, "Vidrio");
        }

        // Fachada: puertas bajo el portico, balcon de tres arcos y nicho
        Arco("PuertaPrincipal", new Vector3(-1f, y, 22f), 3.2f, 4.3f, Vector3.back, "Puerta");
        Arco("PuertaLado", new Vector3(-6.5f, y, 22f), 1.8f, 3.2f, Vector3.back, "Puerta");
        Arco("PuertaLado", new Vector3(4.5f, y, 22f), 1.8f, 3.2f, Vector3.back, "Puerta");
        for (int i = -1; i <= 1; i++) Arco("ArcoBalcon", new Vector3(-1f + i * 2f, y + 7.9f, 22f), 1.5f, 2.3f, Vector3.back, "Vidrio");
        Caja("PisoBalcon", new Vector3(-1f, y + 7.75f, 21.75f), new Vector3(6.4f, 0.16f, 0.6f), "Madera", false);
        Caja("BarandaBalcon", new Vector3(-1f, y + 8.55f, 21.5f), new Vector3(6.4f, 0.1f, 0.1f), "Madera", false);
        for (int i = 0; i <= 16; i++) Caja("Balaustre", new Vector3(-4.15f + i * 0.394f, y + 8.15f, 21.5f), new Vector3(0.07f, 0.75f, 0.07f), "Madera", false);
        Arco("Nicho", new Vector3(-1f, y + 11.5f, 21.5f), 0.8f, 1.3f, Vector3.back, "Vidrio");
        Cruz(new Vector3(-1f, y + 14f, 21.7f), 1.5f);

        // Portico de teja con columnas (cobertura)
        Faldon("TejaPortico", new Vector3(-10.7f, y + 4.8f, 17.4f), new Vector3(8.7f, y + 4.8f, 17.4f), new Vector3(8.7f, y + 7.2f, 22f), new Vector3(-10.7f, y + 7.2f, 22f));
        Malla lados = new Malla(1);
        foreach (float x in new[] { -10.3f, 8.3f })
            foreach (Vector3 fuera in new[] { Vector3.left, Vector3.right })
                lados.Tri(new Vector3(x, y + 4.7f, 17.6f), new Vector3(x, y + 4.7f, 22f), new Vector3(x, y + 7.05f, 22f), fuera);
        Objeto("LadosPortico", Vector3.zero, lados.Crear("LadosPortico"), new[] { mats["Blanco"] });
        Caja("VigaPortico", new Vector3(-1f, y + 4.6f, 18.4f), new Vector3(18.7f, 0.5f, 0.6f), "Blanco", false);
        for (int i = 0; i < 6; i++)
        {
            float x = -10f + i * 3.6f;
            Caja("Columna", new Vector3(x, y + 2.3f, 18.4f), new Vector3(0.7f, 4.6f, 0.7f), "Blanco");
            Caja("BaseColumna", new Vector3(x, y + 0.3f, 18.4f), new Vector3(0.9f, 0.6f, 0.9f), "PiedraMuro", false);
        }

        // Torre escalonada
        Vector3 t = new Vector3(-8.5f, y, 26.5f);
        Caja("Torre", t + Vector3.up * 8.5f, new Vector3(5f, 17f, 5f), "Blanco");
        Cornisa(t + Vector3.up * 12f, 5f, false);
        Cornisa(t + Vector3.up * 17f, 5f, true);
        Caja("TorreCuerpo2", t + Vector3.up * 19.2f, new Vector3(4f, 4f, 4f), "Blanco", false);
        Cornisa(t + Vector3.up * 21.2f, 4f, true);
        Caja("TorreCuerpo3", t + Vector3.up * 22.9f, new Vector3(3f, 3f, 3f), "Blanco", false);
        Cornisa(t + Vector3.up * 24.4f, 3f, true);
        Cono("TorreLinterna", t + Vector3.up * 24.6f, 1.05f, 1f, 1.9f, 8, "Blanco");
        Cono("TorreAlero", t + Vector3.up * 26.5f, 1.25f, 1.25f, 0.16f, 8, "FranjaRoja");
        Cono("TorrePunta", t + Vector3.up * 26.66f, 1.1f, 0.08f, 3.4f, 8, "Blanco");
        Cruz(t + Vector3.up * 30f, 1.7f);
        foreach (Vector3 d in cuatroLados)
        {
            Vector3 l = Vector3.Cross(Vector3.up, d);
            Arco("ArcoTorre", t + d * 2.5f + Vector3.up * 12.9f, 1.4f, 3.2f, d, "Vidrio");
            Arco("ArcoTorre2", t + d * 2f + l * 0.8f + Vector3.up * 17.9f, 0.9f, 2.3f, d, "Vidrio");
            Arco("ArcoTorre2", t + d * 2f - l * 0.8f + Vector3.up * 17.9f, 0.9f, 2.3f, d, "Vidrio");
            Arco("ArcoTorre3", t + d * 1.5f + Vector3.up * 22f, 0.9f, 1.8f, d, "Vidrio");
        }
    }

    static void Cornisa(Vector3 c, float lado, bool grande)
    {
        Caja("FranjaTorre", c, new Vector3(lado + 0.14f, 0.16f, lado + 0.14f), "FranjaRoja", false);
        if (grande) Caja("CornisaTorre", c + Vector3.up * 0.18f, new Vector3(lado + 0.5f, 0.22f, lado + 0.5f), "Blanco", false);
    }

    static void Cruz(Vector3 pie, float alto)
    {
        Caja("CruzV", pie + Vector3.up * alto * 0.5f, new Vector3(0.14f, alto, 0.14f), "MetalNegro", false);
        Caja("CruzH", pie + Vector3.up * alto * 0.7f, new Vector3(alto * 0.55f, 0.13f, 0.13f), "MetalNegro", false);
    }

    // ---------------------------------------------------------------
    // Casas blancas de teja
    // ---------------------------------------------------------------

    static void CasaBlanca(string nombre, Vector3 piso, Vector3 tam, int ventanas, bool colision = true, bool plano = false)
    {
        Caja(nombre, piso + Vector3.up * tam.y * 0.5f, tam, "Blanco", colision);
        Caja(nombre + "_Zocalo", piso + Vector3.up * 0.35f, new Vector3(tam.x + 0.16f, 0.7f, tam.z + 0.16f), "PiedraMuro", false);
        if (plano) Caja(nombre + "_Placa", piso + Vector3.up * (tam.y + 0.1f), new Vector3(tam.x + 0.9f, 0.2f, tam.z + 0.9f), "TechoGris", false);
        else TejadoCuatro(nombre + "_Tejado", piso + Vector3.up * tam.y, tam.x + 1.3f, Mathf.Min(tam.x, tam.z) * 0.24f, tam.z + 1.3f);
        int pisos = tam.y > 5.8f ? 2 : 1;
        foreach (Vector3 d in cuatroLados)
        {
            Vector3 l = Vector3.Cross(Vector3.up, d);
            float largo = d.x == 0f ? tam.x : tam.z, prof = (d.x == 0f ? tam.z : tam.x) * 0.5f;
            int ventanasLado = Mathf.Clamp(Mathf.FloorToInt(largo / 2.2f), 1, ventanas); // que no queden amontonadas
            for (int p = 0; p < pisos; p++)
                for (int i = 0; i < ventanasLado; i++)
                {
                    if (p == 0 && d == Vector3.back && i == ventanasLado / 2)
                    {
                        Arco(nombre + "_Puerta", piso + d * prof + l * ((i + 0.5f) / ventanasLado - 0.5f) * largo, 1.4f, 2.5f, d, "Puerta");
                        continue;
                    }
                    Vector3 c = piso + d * (prof + 0.03f) + l * ((i + 0.5f) / ventanasLado - 0.5f) * largo + Vector3.up * (1.9f + p * 3f);
                    Vector3 s = d.x == 0f ? new Vector3(1.1f, 1.3f, 0.1f) : new Vector3(0.1f, 1.3f, 1.1f);
                    Caja(nombre + "_Marco", c, s + new Vector3(0.24f, 0.24f, 0.24f) - new Vector3(Mathf.Abs(d.x), 0f, Mathf.Abs(d.z)) * 0.26f, "Madera", false);
                    Caja(nombre + "_Ventana", c, s, "Vidrio", false);
                }
        }
    }

    static void ConstruirCasas()
    {
        Grupo("Casas");
        float y = AltoTerraza;
        CasaBlanca("AlaIglesia", new Vector3(12.5f, y, 37.5f), new Vector3(9f, 5.4f, 11f), 4);
        CasaBlanca("CasaCural", new Vector3(21.5f, y, 36f), new Vector3(9f, 6.8f, 12f), 4);
        CasaBlanca("Tienda", new Vector3(-18f, y, 42f), new Vector3(11f, 5f, 8f), 3);
        CasaBlanca("Restaurante", new Vector3(21f, 0f, 11f), new Vector3(11f, 5f, 6f), 3);
    }

    // ---------------------------------------------------------------
    // Paisaje
    // ---------------------------------------------------------------

    // Malla grande hecha a mano (una sola para miles de arboles o edificios)
    class MallaGrande
    {
        public readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
        public readonly List<Vector2> uv = new List<Vector2>();
        public readonly List<int> t = new List<int>();

        public void Cuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 fuera, Rect r)
        {
            int i = v.Count;
            v.Add(a); v.Add(b); v.Add(c); v.Add(d);
            for (int k = 0; k < 4; k++) n.Add(fuera);
            uv.Add(new Vector2(r.xMin, r.yMin)); uv.Add(new Vector2(r.xMax, r.yMin)); uv.Add(new Vector2(r.xMax, r.yMax)); uv.Add(new Vector2(r.xMin, r.yMax));
            bool bien = Vector3.Dot(Vector3.Cross(b - a, c - a), fuera) >= 0f;
            t.AddRange(bien ? new[] { i, i + 1, i + 2, i, i + 2, i + 3 } : new[] { i, i + 2, i + 1, i, i + 3, i + 2 });
        }

        public Mesh Crear(string nombre)
        {
            Mesh m = new Mesh { name = nombre };
            if (v.Count > 65000) m.indexFormat = IndexFormat.UInt32;
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            m.RecalculateBounds();
            return m;
        }
    }

    static bool primeraMalla;

    // Las mallas grandes van en su propio archivo para no engordar la escena
    static void ObjetoGrande(string nombre, Mesh m, string mat, bool sombra)
    {
        const string ruta = Carpeta + "/Mallas_Paisaje.asset";
        if (primeraMalla) { AssetDatabase.DeleteAsset(ruta); AssetDatabase.CreateAsset(m, ruta); primeraMalla = false; }
        else AssetDatabase.AddObjectToAsset(m, ruta);
        MeshRenderer r = Objeto(nombre, Vector3.zero, m, new[] { mats[mat] }).GetComponent<MeshRenderer>();
        r.shadowCastingMode = sombra ? ShadowCastingMode.On : ShadowCastingMode.Off;
    }

    static float Suave(float a, float b, float x) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, x));

    // Altura del monte en cualquier punto: el cerro del santuario mas los cerros orientales
    static float AlturaLadera(float x, float z)
    {
        float r = new Vector2(x, z - 9f).magnitude;
        float y = AlturaMontana(r);
        if (r < 60f) return ConCaminos(x, z, y);
        float ruido = Mathf.PerlinNoise(x * 0.014f + 31f, z * 0.014f + 47f) - 0.5f;
        float fino = Mathf.PerlinNoise(x * 0.06f + 90f, z * 0.06f + 90f) - 0.5f;
        y += (ruido * 16f + fino * 4f) * Suave(62f, 95f, r) * (1f - Suave(150f, 175f, r));
        // Cuchilla que sigue hacia el nororiente y cerros orientales
        Vector2 p = new Vector2(x, z), a = new Vector2(55f, 95f), b = new Vector2(270f, 210f);
        float k = Mathf.Clamp01(Vector2.Dot(p - a, b - a) / (b - a).sqrMagnitude);
        float d = Vector2.Distance(p, Vector2.Lerp(a, b, k)) / 75f;
        float brazo = -96f + (Mathf.Lerp(90f, 150f, k) + ruido * 26f + fino * 5f) * Mathf.Exp(-d * d);
        float dx = (x - 290f) / 120f;
        float cerro = -96f + (150f + ruido * 90f + fino * 6f) * Mathf.Exp(-dx * dx) * (1f - Suave(330f, 440f, Mathf.Abs(z - 100f) * 0.85f));
        float otros = Mathf.Lerp(y, Mathf.Max(y, Mathf.Max(brazo, cerro)), Suave(60f, 88f, r));
        return ConCaminos(x, z, otros);
    }

    static void ArbolEnMalla(MallaGrande hojas, MallaGrande troncos, Vector3 pie, float e, int planos, bool alto)
    {
        float tronco = (alto ? 7f : 2.2f) * e, rx = (alto ? 1.9f : 2.5f) * e, ry = (alto ? 2.6f : 2.3f) * e;
        Vector3 centro = pie + Vector3.up * (tronco + ry * 0.6f);
        if (troncos != null)
        {
            float g = 0.16f * e;
            for (int i = 0; i < 4; i++)
            {
                Vector3 d = cuatroLados[i], l = Vector3.Cross(Vector3.up, d) * g;
                Vector3 s = Vector3.up * (tronco + ry * 0.5f);
                troncos.Cuad(pie + d * g - l, pie + d * g + l, pie + s + (d * g + l) * 0.5f, pie + s + (d * g - l) * 0.5f, d, new Rect(0, 0, 1, 1));
            }
        }
        float especie = Random.value;
        int k = especie < 0.45f ? 0 : especie < 0.78f ? 1 : especie < 0.95f ? 2 : 3;
        Rect celda = new Rect((k % 2) * 0.5f + 0.01f, (k / 2) * 0.5f + 0.01f, 0.48f, 0.48f);
        for (int i = 0; i < planos; i++)
        {
            Vector3 dir = Random.onUnitSphere;
            Vector3 c = centro + Vector3.Scale(dir, new Vector3(rx, ry, rx)) * Random.Range(0.45f, 0.8f);
            Quaternion q = Quaternion.LookRotation(dir + Random.insideUnitSphere * 0.7f, Random.onUnitSphere);
            float s = rx * Random.Range(0.75f, 1.05f) * (planos < 12 ? 1.3f : 1f);
            Vector3 u = q * Vector3.right * s, w = q * Vector3.up * s;
            int desde = hojas.v.Count;
            hojas.Cuad(c - u - w, c + u - w, c + u + w, c - u + w, dir, celda);
            // Normales redondas: la copa recibe la luz como una bola
            for (int j = desde; j < hojas.v.Count; j++) hojas.n[j] = (hojas.v[j] - centro + Vector3.up * ry * 0.5f).normalized;
        }
    }

    // Copa de un arbol suelto (plaza y senderos)
    static void CopaSuelta(Vector3 piso, float escala, int semilla)
    {
        Random.State antes = Random.state;
        Random.InitState(semilla * 17 + 5);
        MallaGrande m = new MallaGrande();
        ArbolEnMalla(m, null, piso, escala, 26, false);
        Random.state = antes;
        Objeto("Copa", Vector3.zero, m.Crear("Copa"), new[] { mats["Follaje"] });
    }

    // Cambia las copas de cono por copas de hojas; deja el tronco (y su colision) donde estaba
    static void CambiarPinos(Transform grupo, float tamano = 1f)
    {
        if (grupo == null) return;
        grupoActual = grupo;
        List<Transform> troncos = new List<Transform>(), copas = new List<Transform>();
        foreach (Transform h in grupo)
        {
            if (h.name == "Tronco") troncos.Add(h);
            else if (h.name == "Copa") copas.Add(h);
        }
        foreach (Transform c in copas) Object.DestroyImmediate(c.gameObject);
        for (int i = 0; i < troncos.Count; i++)
            CopaSuelta(troncos[i].position, troncos[i].GetComponent<MeshFilter>().sharedMesh.bounds.size.y / 2.2f * tamano, i + 1);
    }

    static void ConstruirPaisaje()
    {
        Grupo("Paisaje");
        primeraMalla = true;
        Random.State antes = Random.state;
        Random.InitState(2024);
        ConstruirMonte();
        ConstruirBosque();
        ConstruirBogota();
        ConstruirCordillera();
        Random.state = antes;
        ConstruirTeleferico();
    }

    static void ConstruirMonte()
    {
        const float paso = 5f, x0 = -200f, z0 = -420f;
        const int nx = 168, nz = 216;
        MallaGrande m = new MallaGrande();
        for (int j = 0; j < nz; j++)
            for (int i = 0; i < nx; i++)
            {
                float x = x0 + i * paso, z = z0 + j * paso;
                m.v.Add(new Vector3(x, AlturaLadera(x, z), z));
                m.n.Add(new Vector3(AlturaLadera(x - 3f, z) - AlturaLadera(x + 3f, z), 6f, AlturaLadera(x, z - 3f) - AlturaLadera(x, z + 3f)).normalized);
                m.uv.Add(new Vector2(x, z) / 24f);
                if (i == nx - 1 || j == nz - 1) continue;
                int k = j * nx + i;
                m.t.AddRange(new[] { k, k + nx, k + 1, k + 1, k + nx, k + nx + 1 });
            }
        ObjetoGrande("Montana", m.Crear("Montana"), "Montana", true);
    }

    static void ConstruirBosque()
    {
        const int sectores = 8;
        MallaGrande[] hojas = new MallaGrande[sectores];
        MallaGrande troncos = new MallaGrande(), lejos = new MallaGrande();
        for (int i = 0; i < sectores; i++) hojas[i] = new MallaGrande();
        int puestos = 0;
        for (int i = 0; i < 9000 && puestos < 1900; i++)
        {
            float ang = Random.Range(0f, Mathf.PI * 2f), r = Mathf.Sqrt(Random.Range(63f * 63f, 165f * 165f));
            bool borde = i % 3 == 0;                       // franja tupida pegada a la plaza
            if (borde) r = Random.Range(Mathf.Cos(ang) < 0.2f ? 66f : 59f, 90f); // al occidente mas abajo, para ver Bogota
            float x = Mathf.Cos(ang) * r, z = 9f + Mathf.Sin(ang) * r;
            if (r > 112f && x < 0f && Random.value < 0.6f) continue;                       // ahi va el barrio
            if (new Vector2(x + 44f, z + 40f).magnitude < 7f) continue;                    // teleferico
            if (EnZona(x, z, 3.5f)) continue;
            bool camino = false;
            foreach (Vector2 fin in finesSenderos) if (Vector2.Distance(fin, new Vector2(x, z)) < 8f) camino = true;
            if (camino) continue;
            int s = Mathf.Min(sectores - 1, (int)(ang / (Mathf.PI * 2f) * sectores));
            bool alto = x > 0f && Random.value < 0.14f;   // eucaliptos al oriente, donde no tapan la ciudad
            ArbolEnMalla(hojas[s], troncos, new Vector3(x, AlturaLadera(x, z) - 0.4f, z), borde && x < 0f ? Random.Range(0.7f, 1.1f) : Random.Range(0.9f, 1.7f), 16, alto && !borde);
            puestos++;
        }
        for (int i = 0; i < 6000; i++)
        {
            float x = Random.Range(20f, 480f), z = Random.Range(-300f, 500f), y = AlturaLadera(x, z);
            if (new Vector2(x, z - 9f).magnitude < 160f || y < -70f) continue;
            ArbolEnMalla(lejos, null, new Vector3(x, y - 0.8f, z), Random.Range(1.8f, 3f), 7, false);
        }
        for (int i = 0; i < sectores; i++) ObjetoGrande("Bosque" + i, hojas[i].Crear("Bosque" + i), "Follaje", true);
        ObjetoGrande("Troncos", troncos.Crear("Troncos"), "Tronco", false);
        ObjetoGrande("BosqueLejos", lejos.Crear("BosqueLejos"), "Follaje", false);
    }

    static void ConstruirBogota()
    {
        Caja("SueloBogota", new Vector3(0f, -95f, 0f), new Vector3(7000f, 1f, 7000f), "SueloCiudad", false);
        MallaGrande m = new MallaGrande();
        Quaternion giro = Quaternion.Euler(0f, 14f, 0f);
        Vector2 centro = new Vector2(-560f, 130f);   // rascacielos del centro
        for (int i = -56; i <= 56; i++)
            for (int j = -56; j <= 56; j++)
            {
                if (i % 5 == 0 || j % 7 == 0) continue; // avenidas
                Vector3 p = giro * new Vector3(i * 23f + Random.Range(-3f, 3f), 0f, j * 23f + Random.Range(-3f, 3f));
                float r = new Vector2(p.x, p.z - 9f).magnitude;
                if (p.x > -20f || r > 1250f || r < 178f || AlturaLadera(p.x, p.z) > -94f) continue;
                if (Mathf.PerlinNoise(p.x * 0.006f + 50f, p.z * 0.006f + 50f) > 0.7f) continue; // parques
                float dc = Vector2.Distance(centro, new Vector2(p.x, p.z));
                float ancho = Random.Range(11f, 20f), fondo = Random.Range(11f, 20f), alto = Random.Range(5f, 15f);
                if (dc < 190f && Random.value < 0.22f * (1.2f - dc / 190f)) { alto = Random.Range(32f, 95f); ancho = fondo = Random.Range(12f, 18f); }
                else if (Random.value < 0.06f) alto = Random.Range(22f, 48f);
                Edificio(m, p + Vector3.up * -94.6f, new Vector3(ancho, alto, fondo) * 0.5f, giro);
            }
        ObjetoGrande("Bogota", m.Crear("Bogota"), "Ciudad", false);
    }

    static void Edificio(MallaGrande m, Vector3 pie, Vector3 h, Quaternion q)
    {
        int col = Random.Range(0, 8);
        float u = col / 8f + 0.004f, nv = Mathf.Clamp(h.y * 2f / 26f, 0.25f, 1f) * 0.49f;
        Rect pared = new Rect(u, 0.505f, 0.117f, nv), techo = new Rect(u, 0.01f, 0.117f, 0.48f);
        Vector3 arriba = Vector3.up * h.y * 2f;
        foreach (Vector3 d in cuatroLados)
        {
            Vector3 l = Vector3.Cross(Vector3.up, d);
            Vector3 c = Vector3.Scale(d, h), s = Vector3.Scale(l, h);
            m.Cuad(pie + q * (c - s), pie + q * (c + s), pie + q * (c + s) + arriba, pie + q * (c - s) + arriba, q * d, pared);
        }
        m.Cuad(pie + arriba + q * new Vector3(-h.x, 0, -h.z), pie + arriba + q * new Vector3(h.x, 0, -h.z),
               pie + arriba + q * new Vector3(h.x, 0, h.z), pie + arriba + q * new Vector3(-h.x, 0, h.z), Vector3.up, techo);
    }

    // Montanas bajas y azules que cierran la sabana
    static void ConstruirCordillera()
    {
        MallaGrande m = new MallaGrande();
        const int n = 220;
        for (int capa = 0; capa < 2; capa++)
        {
            float radio = 2500f + capa * 500f;
            int desde = m.v.Count;
            for (int i = 0; i <= n; i++)
            {
                float a = i * Mathf.PI * 2f / n;
                Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                float f = Mathf.PerlinNoise(d.x * 5f + 40f + capa * 9f, d.z * 5f + 40f) * 0.7f + Mathf.PerlinNoise(d.x * 17f + 70f, d.z * 17f + 70f + capa * 5f) * 0.3f;
                float alto = 100f + f * (110f + capa * 90f);
                m.v.Add(d * radio + Vector3.up * -96f);
                m.v.Add(d * (radio + 250f) + Vector3.up * (-96f + alto));
                m.n.Add((Vector3.up - d * 0.5f).normalized); m.n.Add((Vector3.up - d * 0.5f).normalized);
                m.uv.Add(Vector2.zero); m.uv.Add(Vector2.up);
                if (i == n) continue;
                int k = desde + i * 2;
                m.t.AddRange(new[] { k, k + 1, k + 2, k + 2, k + 1, k + 3 });
                m.t.AddRange(new[] { k, k + 2, k + 1, k + 2, k + 3, k + 1 });
            }
        }
        ObjetoGrande("Cordillera", m.Crear("Cordillera"), "CerrosAzules", false);
    }

    // ---------------------------------------------------------------
    // Cielo nublado, neblina y color (solo para esta escena)
    // ---------------------------------------------------------------

    public static void AmbienteFoto()
    {
        const string g = "Assets/Graficos";
        string rutaCielo = g + "/CieloNublado.mat";
        Material cielo = AssetDatabase.LoadAssetAtPath<Material>(rutaCielo);
        if (cielo == null)
        {
            cielo = new Material(Shader.Find("Skybox/Panoramic"));
            AssetDatabase.CreateAsset(cielo, rutaCielo);
        }
        cielo.SetTexture("_MainTex", TexturaCielo(g + "/CieloNublado.png"));
        cielo.SetFloat("_Exposure", 1f);
        EditorUtility.SetDirty(cielo);
        RenderSettings.skybox = cielo;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = new Color(0.6f, 0.71f, 0.84f);
        RenderSettings.fogDensity = 0.00042f;
        RenderSettings.ambientSkyColor = new Color(0.62f, 0.68f, 0.78f);
        RenderSettings.ambientEquatorColor = new Color(0.55f, 0.55f, 0.53f);
        RenderSettings.ambientGroundColor = new Color(0.3f, 0.28f, 0.24f);
        if (RenderSettings.sun != null)
        {
            RenderSettings.sun.color = new Color(1f, 0.95f, 0.87f);
            RenderSettings.sun.intensity = 1.7f;
        }
        // Las nubes de bolitas sobran: el cielo ya trae nubes
        GameObject nubes = GameObject.Find("Nubes");
        if (nubes != null) nubes.SetActive(false);

        // Copia del post-procesado, para no cambiarle los colores a la escena Rondas
        string rutaPost = g + "/PostProcesadoMonserrate.asset";
        VolumeProfile perfil = AssetDatabase.LoadAssetAtPath<VolumeProfile>(rutaPost);
        if (perfil == null)
        {
            AssetDatabase.CopyAsset(g + "/PostProcesadoCriollo.asset", rutaPost);
            perfil = AssetDatabase.LoadAssetAtPath<VolumeProfile>(rutaPost);
        }
        if (perfil != null && perfil.TryGet(out ColorAdjustments color))
        {
            color.postExposure.Override(0.25f);
            color.contrast.Override(10f);
            color.saturation.Override(12f);
            EditorUtility.SetDirty(color);
        }
        GameObject go = GameObject.Find("Graficos_PostProcesado");
        if (go != null && perfil != null) go.GetComponent<Volume>().sharedProfile = perfil;

        // Que el jugador alcance a ver hasta las montanas del fondo
        var pj = Object.FindAnyObjectByType<Unity.FPS.Gameplay.PlayerCharacterController>();
        if (pj == null) return;
        foreach (Camera c in pj.GetComponentsInChildren<Camera>(true))
        {
            if (c.farClipPlane < 100f) continue;
            c.farClipPlane = 4000f;
            PrefabUtility.RecordPrefabInstancePropertyModifications(c);
        }
    }

    static float Nube(float x, float y)
    {
        float s = 0f, a = 0.5f;
        for (int i = 0; i < 6; i++)
        {
            s += Mathf.PerlinNoise(x + 100f + i * 13f, y + 100f + i * 7f) * a;
            x *= 2.03f; y *= 2.03f; a *= 0.5f;
        }
        return s;
    }

    static Texture2D TexturaCielo(string ruta)
    {
        if (!File.Exists(ruta))
        {
            const int w = 2048, h = 1024;
            Color[] px = new Color[w * h];
            for (int y = 0; y < h; y++)
            {
                float lat = ((y + 0.5f) / h - 0.5f) * Mathf.PI, dy = Mathf.Sin(lat), cl = Mathf.Cos(lat);
                float t = Mathf.Clamp01(dy);
                Color azul = Color.Lerp(new Color(0.62f, 0.76f, 0.9f), new Color(0.2f, 0.42f, 0.75f), Mathf.Pow(t, 0.5f));
                for (int x = 0; x < w; x++)
                {
                    Color c = new Color(0.66f, 0.76f, 0.87f);
                    if (dy > 0f)
                    {
                        float lon = (x + 0.5f) / w * Mathf.PI * 2f, k = 1.5f / (dy + 0.16f);
                        float nx = Mathf.Cos(lon) * cl * k, nz = Mathf.Sin(lon) * cl * k;
                        float d = Nube(nx, nz), sombra = Nube(nx + 0.12f, nz + 0.12f);
                        float tapa = Suave(0.35f, 0.49f, d);
                        float luz = Mathf.Clamp01(0.62f + (sombra - d) * 3f - (d - 0.5f) * 1.1f + 0.15f);
                        Color nube = Color.Lerp(new Color(0.5f, 0.55f, 0.62f), new Color(0.97f, 0.97f, 0.97f), luz);
                        c = Color.Lerp(azul, nube, tapa);
                        c = Color.Lerp(new Color(0.72f, 0.81f, 0.9f), c, Suave(0f, 0.12f, dy));
                    }
                    c.a = 1f;
                    px[y * w + x] = c;
                }
            }
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.SetPixels(px);
            tex.Apply();
            File.WriteAllBytes(ruta, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(ruta);
            TextureImporter imp = (TextureImporter)AssetImporter.GetAtPath(ruta);
            imp.mipmapEnabled = false;
            imp.wrapMode = TextureWrapMode.Repeat;
            imp.maxTextureSize = 2048;
            imp.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(ruta);
    }
}
