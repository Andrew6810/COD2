using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Herramientas > Abrir casas e iglesia
// Las casas eran bloques macizos. Este script cambia cada bloque por paredes, techo y puertas
// abiertas, les pone muebles y luz, y vuelve a hornear el NavMesh para que los enemigos tambien entren.
// Si ya estan abiertas, no hace nada.
public static partial class CreadorMonserrate
{
    const float Grueso = 0.25f;   // grosor de las paredes

    // Un hueco de puerta. "corrido" = metros desde el centro de la pared (en X o en Z del mundo)
    struct Hueco
    {
        public Vector3 lado; public float corrido, ancho, alto;
        public Hueco(Vector3 lado, float corrido, float ancho = 1.8f, float alto = 2.6f)
        { this.lado = lado; this.corrido = corrido; this.ancho = ancho; this.alto = alto; }
    }

    // Puertas de cada casa. PARA CAMBIARLAS: Vector3.back = sur, forward = norte, right = oriente, left = occidente
    static readonly Dictionary<string, Hueco[]> puertasCasas = new Dictionary<string, Hueco[]>
    {
        { "AlaIglesia",   new[] { new Hueco(Vector3.back, -1.1f) } },
        { "CasaCural",    new[] { new Hueco(Vector3.back, -1.1f) } },
        { "Tienda",       new[] { new Hueco(Vector3.back, 0f) } },
        { "Restaurante",  new[] { new Hueco(Vector3.back, 0f) } },
        // La estacion se conecta por dentro con el edificio gris
        { "Estacion",     new[] { new Hueco(Vector3.right, 0f, 2.2f), new Hueco(Vector3.back, -3f) } },
        { "Conector",     new[] { new Hueco(Vector3.forward, 0f), new Hueco(Vector3.back, 0f) } },
        { "EdificioGris", new[] { new Hueco(Vector3.forward, -1.5f), new Hueco(Vector3.right, 0f, 2.2f) } },
        { "AlaNorte",     new[] { new Hueco(Vector3.back, -1.5f), new Hueco(Vector3.right, 0f) } },
        { "AlaOriente",   new[] { new Hueco(Vector3.left, 0f), new Hueco(Vector3.forward, 0f) } },
        { "CasaPatio",    new[] { new Hueco(Vector3.back, 0f, 2.2f) } },
        { "CasaEsquina",  new[] { new Hueco(Vector3.left, 0f, 2.2f) } },
        { "Bodega",       new[] { new Hueco(Vector3.back, 0f) } },
        { "Cocina",       new[] { new Hueco(Vector3.right, 0f) } },
    };

    [MenuItem("Herramientas/Abrir casas e iglesia")]
    static void MenuAbrir()
    {
        GameObject mapa = GameObject.Find("MAPA_MONSERRATE");
        if (mapa == null || EditorApplication.isPlaying)
        {
            EditorUtility.DisplayDialog("Abrir casas", "Abran la escena Monserrate y quiten el Play.", "OK");
            return;
        }
        if (!EditorUtility.DisplayDialog("Abrir casas e iglesia",
            "Voy a hacer huecas las casas y la iglesia, con puertas abiertas, y a guardar la escena.", "Si, hacerlo", "Cancelar")) return;
        try
        {
            EditorUtility.DisplayProgressBar("Monserrate", "Abriendo casas...", 0.4f);
            CargarMaterialesExistentes();
            int n = AbrirEdificios(mapa.transform);
            if (n == 0)
            {
                EditorUtility.ClearProgressBar();
                EditorUtility.DisplayDialog("Abrir casas", "No encontre casas cerradas: ya estan abiertas.", "OK");
                return;
            }
            bool nav = HornearNavMesh();
            EditorSceneManager.MarkSceneDirty(mapa.scene);
            EditorSceneManager.SaveScene(mapa.scene);
            EditorUtility.ClearProgressBar();
            EditorUtility.DisplayDialog("Abrir casas", "¡Listo! Edificios abiertos: " + n +
                (nav ? "" : "\n\nOJO: no pude hornear el NavMesh. Seleccionen NavMeshSurface y denle Bake."), "¡Vamos!");
        }
        catch (System.Exception e)
        {
            EditorUtility.ClearProgressBar();
            Debug.LogException(e);
            EditorUtility.DisplayDialog("Abrir casas", "Algo fallo. NO guarden la escena y revisen la Console.\n\n" + e.Message, "OK");
        }
    }

    public static int AbrirEdificios(Transform mapa)
    {
        int n = 0;
        foreach (string g in new[] { "Casas", "Subida", "ConjuntoCasas" })
        {
            Transform grupo = mapa.Find(g);
            if (grupo == null) continue;
            foreach (KeyValuePair<string, Hueco[]> casa in puertasCasas)
                if (AbrirCasa(grupo, casa.Key, casa.Value)) n++;
            MarcarEstatico(grupo);
        }
        Transform iglesia = mapa.Find("Iglesia");
        if (iglesia != null && AbrirIglesia(iglesia)) { n++; MarcarEstatico(iglesia); }
        return n;
    }

    // ---------------------------------------------------------------
    // Casas
    // ---------------------------------------------------------------

    static bool AbrirCasa(Transform grupo, string nombre, Hueco[] huecos)
    {
        Transform bloque = grupo.Find(nombre);
        BoxCollider caja = bloque != null ? bloque.GetComponent<BoxCollider>() : null;
        if (caja == null) return false;   // ya esta abierta
        grupoActual = grupo;
        Vector3 tam = caja.size, piso = bloque.position + Vector3.down * tam.y * 0.5f;

        // Quitar el bloque, el zocalo macizo, la puerta pintada y las ventanas que estorban a las puertas
        List<GameObject> quitar = new List<GameObject> { bloque.gameObject };
        List<Transform> ventanas = new List<Transform>();
        foreach (Transform h in grupo)
        {
            if (h.name == nombre + "_Zocalo" || h.name == nombre + "_Puerta") quitar.Add(h.gameObject);
            if (h.name != nombre + "_Ventana" && h.name != nombre + "_Marco") continue;
            bool estorba = false;
            foreach (Hueco o in huecos)
            {
                Vector3 p = CentroHueco(piso, tam, o), d = h.position - p;
                if (Mathf.Abs(Vector3.Dot(d, o.lado)) < 0.4f && d.y < o.alto + 0.6f &&
                    Mathf.Abs(Vector3.Dot(d, Eje(o.lado))) < o.ancho * 0.5f + 0.85f) estorba = true;
            }
            if (estorba) quitar.Add(h.gameObject); else ventanas.Add(h);
        }
        foreach (GameObject g in quitar) Object.DestroyImmediate(g);

        // La misma ventana, vista por dentro
        foreach (Transform v in ventanas)
        {
            Vector3 d = v.position - (piso + Vector3.up * (v.position.y - piso.y));
            Vector3 lado = Mathf.Abs(Mathf.Abs(d.x) - tam.x * 0.5f) < Mathf.Abs(Mathf.Abs(d.z) - tam.z * 0.5f)
                ? Vector3.right * Mathf.Sign(d.x) : Vector3.forward * Mathf.Sign(d.z);
            Object.Instantiate(v.gameObject, v.position - lado * (Grueso + 0.06f), v.rotation, grupo).name = nombre + "_VentanaAdentro";
        }

        Paredes(nombre, piso, tam, huecos, true);
        // Vigas que tapan el alero del vecino donde dos casas estan pegadas
        if (nombre == "AlaIglesia") Viga(piso, tam, Vector3.left, 4.9f, 0.8f);
        if (nombre == "CasaCural") Viga(piso, tam, Vector3.left, 5.5f, 0.55f);
        if (nombre == "Estacion") Viga(piso, tam, Vector3.back, 4.5f, 0.4f);
        if (nombre == "EdificioGris") Viga(piso, tam, Vector3.forward, 4.5f, 0.4f);
        Caja(nombre + "_Techo", piso + Vector3.up * (tam.y - 0.1f), new Vector3(tam.x - 0.02f, 0.2f, tam.z - 0.02f), "Blanco");
        Caja(nombre + "_PisoMadera", piso + Vector3.up * 0.015f, new Vector3(tam.x - 0.3f, 0.03f, tam.z - 0.3f), "Madera", false);
        LuzInterior(piso + Vector3.up * Mathf.Min(tam.y - 0.9f, 3.6f), Mathf.Max(tam.x, tam.z) * 0.9f);

        // Muebles (sirven de cobertura). El conector queda libre porque es un pasillo
        if (nombre != "Conector")
        {
            bool alargadaX = tam.x >= tam.z;
            float l = (alargadaX ? tam.x : tam.z) * 0.27f;
            for (int k = -1; k <= 1; k += 2)
            {
                Vector3 c = piso + (alargadaX ? Vector3.right : Vector3.forward) * l * k;
                if (Mathf.Max(tam.x, tam.z) < 9f)   // casa chiquita: una sola mesa, al fondo
                {
                    if (k > 0) break;
                    c = piso - huecos[0].lado * ((huecos[0].lado.x == 0f ? tam.z : tam.x) * 0.5f - 1.2f);
                }
                Caja("Mesa", c + Vector3.up * 0.82f, new Vector3(1.6f, 0.1f, 1f), "Puerta");
                foreach (float x in new[] { -0.65f, 0.65f })
                    Caja("PataMesa", c + new Vector3(x, 0.385f, 0f), new Vector3(0.1f, 0.77f, 0.8f), "Puerta");
            }
        }
        return true;
    }

    static void Viga(Vector3 piso, Vector3 tam, Vector3 lado, float y, float alto)
    {
        bool enX = lado.x == 0f;
        float prof = (enX ? tam.z : tam.x) * 0.5f, largo = (enX ? tam.x : tam.z) - Grueso * 2f;
        Caja("Viga", piso + lado * (prof - Grueso - 0.3f) + Vector3.up * y, enX ? new Vector3(largo, alto, 0.62f) : new Vector3(0.62f, alto, largo), "Madera", false);
    }

    static Vector3 Eje(Vector3 lado) => lado.x == 0f ? Vector3.right : Vector3.forward;

    static Vector3 CentroHueco(Vector3 piso, Vector3 tam, Hueco h) =>
        piso + h.lado * (h.lado.x == 0f ? tam.z : tam.x) * 0.5f + Eje(h.lado) * h.corrido;

    // Cuatro paredes con sus huecos de puerta
    static void Paredes(string nombre, Vector3 piso, Vector3 tam, Hueco[] huecos, bool zocalo)
    {
        foreach (Vector3 lado in cuatroLados)
        {
            bool enX = lado.x == 0f;
            float medio = (enX ? tam.x : tam.z) * 0.5f, orilla = enX ? medio : medio - Grueso;
            List<Hueco> hs = new List<Hueco>();
            foreach (Hueco h in huecos) if (h.lado == lado) hs.Add(h);
            hs.Sort((a, b) => a.corrido.CompareTo(b.corrido));

            float desde = -orilla;
            foreach (Hueco h in hs)
            {
                float izq = h.corrido - h.ancho * 0.5f, der = h.corrido + h.ancho * 0.5f;
                Pared(nombre, piso, tam, lado, desde, izq, 0f, tam.y, zocalo);
                Pared(nombre, piso, tam, lado, izq, der, h.alto, tam.y, false);   // encima de la puerta
                Marco(piso, tam, h);
                desde = der;
            }
            Pared(nombre, piso, tam, lado, desde, orilla, 0f, tam.y, zocalo);
        }
    }

    static void Pared(string nombre, Vector3 piso, Vector3 tam, Vector3 lado, float a, float b, float y0, float y1, bool zocalo)
    {
        if (b - a < 0.02f || y1 - y0 < 0.02f) return;
        bool enX = lado.x == 0f;
        float prof = (enX ? tam.z : tam.x) * 0.5f;
        Vector3 c = piso + Eje(lado) * (a + b) * 0.5f;
        Caja(nombre + "_Pared", c + lado * (prof - Grueso * 0.5f) + Vector3.up * (y0 + y1) * 0.5f,
            enX ? new Vector3(b - a, y1 - y0, Grueso) : new Vector3(Grueso, y1 - y0, b - a), "Blanco");
        if (zocalo)
            Caja(nombre + "_ZocaloPared", c + lado * (prof + 0.04f) + Vector3.up * 0.35f,
                enX ? new Vector3(b - a, 0.7f, 0.08f) : new Vector3(0.08f, 0.7f, b - a), "PiedraMuro", false);
    }

    // Marco de madera y hojas abiertas hacia adentro (solo para verse: no estorban)
    static void Marco(Vector3 piso, Vector3 tam, Hueco h)
    {
        Vector3 c = CentroHueco(piso, tam, h) - h.lado * Grueso * 0.5f, eje = Eje(h.lado);
        bool enX = h.lado.x == 0f;
        float g = Grueso + 0.14f;
        Caja("MarcoPuerta", c + Vector3.up * (h.alto - 0.05f), enX ? new Vector3(h.ancho + 0.24f, 0.14f, g) : new Vector3(g, 0.14f, h.ancho + 0.24f), "Madera", false);
        for (int k = -1; k <= 1; k += 2)
        {
            Caja("MarcoPuerta", c + eje * k * (h.ancho * 0.5f + 0.04f) + Vector3.up * h.alto * 0.5f,
                enX ? new Vector3(0.14f, h.alto, g) : new Vector3(g, h.alto, 0.14f), "Madera", false);
            float hoja = h.ancho * 0.46f;
            Caja("HojaPuerta", c - h.lado * (Grueso * 0.5f + hoja * 0.5f + 0.05f) + eje * k * (h.ancho * 0.5f + 0.02f) + Vector3.up * h.alto * 0.49f,
                enX ? new Vector3(0.07f, h.alto * 0.96f, hoja) : new Vector3(hoja, h.alto * 0.96f, 0.07f), "Puerta", false);
        }
    }

    static void LuzInterior(Vector3 p, float alcance)
    {
        GameObject go = new GameObject("LuzInterior");
        go.transform.SetParent(grupoActual, false);
        go.transform.position = p;
        Light l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.range = Mathf.Max(7f, alcance);
        l.intensity = 5f;
        l.color = new Color(1f, 0.86f, 0.66f);
        l.shadows = LightShadows.None;
    }

    // ---------------------------------------------------------------
    // Iglesia
    // ---------------------------------------------------------------

    static bool AbrirIglesia(Transform grupo)
    {
        Transform bajo = grupo.Find("NavesLaterales"), alto = grupo.Find("NaveCentral");
        if (bajo == null || alto == null) return false;
        grupoActual = grupo;
        float y = AltoTerraza;
        List<GameObject> quitar = new List<GameObject> { bajo.gameObject, alto.gameObject };
        List<Transform> ventanas = new List<Transform>();
        foreach (Transform h in grupo)
        {
            if (h.name == "Zocalo" || h.name == "PuertaPrincipal" || h.name == "PuertaLado") quitar.Add(h.gameObject);
            if (h.name == "VentanaAlta" || h.name == "VentanaBaja" || h.name == "ArcoBalcon") ventanas.Add(h);
        }
        foreach (GameObject g in quitar) Object.DestroyImmediate(g);
        foreach (Transform v in ventanas)
        {
            Vector3 lado = v.name == "ArcoBalcon" ? Vector3.back : v.position.x > -1f ? Vector3.right : Vector3.left;
            Object.Instantiate(v.gameObject, v.position - lado * Grueso, Quaternion.Euler(0f, 180f, 0f), grupo).name = "VentanaAdentro";
        }

        // Abajo: 18 x 22 m con las tres puertas del portico
        Vector3 piso = new Vector3(-1f, y, 33f);
        Paredes("Iglesia", piso, new Vector3(18f, 5f, 22f), new[]
        {
            new Hueco(Vector3.back, 0f, 3.2f, 4f), new Hueco(Vector3.back, -5.5f, 1.8f, 3f), new Hueco(Vector3.back, 5.5f, 1.8f, 3f)
        }, true);
        // Arriba: la nave central, abierta hasta el techo
        Paredes("NaveAlta", piso + Vector3.up * 5f, new Vector3(10f, 6f, 22f), new Hueco[0], false);
        Caja("TechoNave", new Vector3(-1f, y + 10.5f, 33f), new Vector3(9.6f, 0.2f, 21.6f), "Madera");
        for (int i = 0; i < 6; i++)
            Caja("VigaTecho", new Vector3(-1f, y + 10.25f, 24f + i * 3.6f), new Vector3(9.5f, 0.3f, 0.3f), "Puerta", false);
        foreach (float x in new[] { -8f, 6f })
            Caja("TechoLateral", new Vector3(x, y + 4.9f, 33f), new Vector3(3.98f, 0.2f, 21.9f), "Blanco");

        // Columnas entre la nave central y las laterales
        for (int i = 0; i < 4; i++)
        {
            float z = 26f + i * 4.6f;
            foreach (float x in new[] { -5.75f, 3.75f })
            {
                if (x < 0f && z < 30f) continue;   // ahi esta la torre
                Caja("ColumnaNave", new Vector3(x, y + 2.5f, z), new Vector3(0.55f, 5f, 0.55f), "Blanco");
                Caja("BaseColumnaNave", new Vector3(x, y + 0.25f, z), new Vector3(0.75f, 0.5f, 0.75f), "PiedraMuro", false);
            }
        }

        // Bancas a los dos lados del pasillo
        for (int i = 0; i < 6; i++)
            foreach (float x in new[] { -3.45f, 1.45f })
            {
                float z = 26.5f + i * 1.9f;
                Caja("BancaIglesia", new Vector3(x, y + 0.24f, z), new Vector3(2.7f, 0.48f, 0.5f), "Madera");
                Caja("EspaldarBanca", new Vector3(x, y + 0.7f, z - 0.24f), new Vector3(2.7f, 0.5f, 0.08f), "Madera");
            }

        // Altar
        Caja("Tarima", new Vector3(-1f, y + 0.12f, 41.5f), new Vector3(9f, 0.24f, 4.4f), "PiedraPiso");
        Caja("Altar", new Vector3(-1f, y + 0.74f, 41f), new Vector3(2.6f, 1f, 0.9f), "Blanco");
        Caja("AlfombraRoja", new Vector3(-1f, y + 0.012f, 30.8f), new Vector3(1.5f, 0.02f, 17f), "FranjaRoja", false);
        Caja("Retablo", new Vector3(-1f, y + 3.2f, 43.6f), new Vector3(5f, 6.2f, 0.2f), "Bronce", false);
        Arco("RetabloNicho", new Vector3(-1f, y + 1.6f, 43.5f), 2.6f, 4.2f, Vector3.back, "FranjaRoja");
        Caja("CruzAltarV", new Vector3(-1f, y + 3.6f, 43.35f), new Vector3(0.2f, 2.8f, 0.14f), "Madera", false);
        Caja("CruzAltarH", new Vector3(-1f, y + 4.2f, 43.35f), new Vector3(1.5f, 0.2f, 0.14f), "Madera", false);

        LuzInterior(new Vector3(-1f, y + 6f, 27f), 15f);
        LuzInterior(new Vector3(-1f, y + 6f, 38f), 15f);
        return true;
    }
}
