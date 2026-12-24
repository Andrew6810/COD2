using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// La subida a Monserrate y las casas de atras:
//  - Escalera de piedra desde la estacion hasta la plaza, con terrazas y jardines a un lado
//    y el camino de ladrillo al otro
//  - Estacion de teja y edificio de techo gris, abajo
//  - Conjunto de casas blancas con patio detras de la iglesia
//  - Porton y escalera de peregrinos al final de cada sendero (ya no quedan como puentes)
//  - Limites: muro con pared invisible en todo el borde
public static partial class CreadorMonserrate
{
    // Alturas de la subida (z baja hacia el sur)
    const float Y1 = -3.5f, Y2 = -7f, Y3 = -10.5f;
    const float XPorton = 10f, ZPorton = -104f;

    static float Tramo(float z, float zArriba, float yArriba) => yArriba - Mathf.Clamp(zArriba - z, 0f, 7f) * 0.5f;

    static float AlturaEscalera(float z)
    {
        if (z > -40f) return Tramo(z, -33f, 0f);
        if (z > -57f) return Tramo(z, -50f, Y1);
        return Tramo(z, -69f, Y2);
    }

    static float AlturaRampa(float z) => Mathf.Lerp(0f, Y3, Mathf.InverseLerp(-33f, -76f, z));
    static float AlturaJardin(float z) => z > -53.5f ? Y1 : z > -72.5f ? Y2 : Y3;

    // ---------------------------------------------------------------
    // Terreno: el monte sube hasta los caminos para que no floten
    // ---------------------------------------------------------------

    class Corredor
    {
        public Vector2 a, dir;
        public float ya, bajada, largo, extra, pendiente, mitad, mezcla;

        public float Distancia(Vector2 p, out float t)
        {
            t = Vector2.Dot(p - a, dir);
            return Vector2.Distance(p, a + dir * Mathf.Clamp(t, 0f, largo + extra));
        }

        public float Altura(float t)
        {
            t = Mathf.Clamp(t, 0f, largo + extra);
            return t <= largo ? ya - bajada * t / Mathf.Max(largo, 0.01f) : ya - bajada - (t - largo) * pendiente;
        }
    }

    static Corredor Camino(float x, float z, float dx, float y, float largo, float bajada) => new Corredor
    { a = new Vector2(x, z), dir = new Vector2(dx, 0f), ya = y, largo = largo, bajada = bajada, extra = 46f, pendiente = 0.82f, mitad = 4.2f, mezcla = 14f };

    static readonly Corredor[] corredores =
    {
        Camino(-30f, -23f, -1f, 0f, 22f, 2.5f), Camino(30f, -11f, 1f, 0f, 22f, 2.5f),
        Camino(-28f, 39f, -1f, AltoTerraza, 20f, 1.5f), Camino(28f, 21f, 1f, AltoTerraza, 20f, 1.5f),
        // Escalera de peregrinos: del porton de abajo hacia la ciudad
        new Corredor { a = new Vector2(XPorton, ZPorton), dir = Vector2.down, ya = Y3, largo = 0f, bajada = 0f, extra = 104f, pendiente = 0.78f, mitad = 5f, mezcla = 34f }
    };

    static readonly Rect zonaSubida = Rect.MinMaxRect(-30f, -104f, 14f, -26f);
    static readonly Rect zonaCasas = Rect.MinMaxRect(-6f, 48f, 44f, 84f);

    static float DistanciaRect(Rect r, float x, float z)
    {
        float dx = Mathf.Max(r.xMin - x, 0f, x - r.xMax), dz = Mathf.Max(r.yMin - z, 0f, z - r.yMax);
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    static float PisoSubida(float z) => Mathf.Min(AlturaJardin(z), z > -33f ? -1f : AlturaRampa(z));

    static float ConCaminos(float x, float z, float y)
    {
        float d = DistanciaRect(zonaSubida, x, z);
        if (d < 42f)
        {
            float zz = Mathf.Clamp(z, -104f, -33f);
            // El minimo de los alrededores: el monte nunca asoma por encima del piso
            float h = Mathf.Min(PisoSubida(zz), PisoSubida(Mathf.Max(zz - 6f, -104f))) - 0.9f;
            y = Mathf.Lerp(y, h, 1f - Suave(2f, 42f, d));
        }
        d = DistanciaRect(zonaCasas, x, z);
        if (d < 32f) y = Mathf.Lerp(y, AltoTerraza - 0.9f, 1f - Suave(2f, 32f, d));
        foreach (Corredor c in corredores)
        {
            d = c.Distancia(new Vector2(x, z), out float t);
            if (d < c.mezcla) y = Mathf.Lerp(y, c.Altura(t) - 0.7f, 1f - Suave(c.mitad, c.mezcla, d));
        }
        // El monte nunca puede pasar por encima de la plaza, la terraza de la iglesia ni el jardin
        y = Mathf.Min(y, TopeMonte(zonaPlaza, 0f, x, z));
        y = Mathf.Min(y, TopeMonte(zonaTerraza, AltoTerraza, x, z));
        y = Mathf.Min(y, TopeMonte(zonaJardin, Y1, x, z));
        return y;
    }

    static readonly Rect zonaPlaza = Rect.MinMaxRect(-30f, -30f, 30f, 15f);
    static readonly Rect zonaTerraza = Rect.MinMaxRect(-28f, 15f, 28f, 48f);
    static readonly Rect zonaJardin = Rect.MinMaxRect(-24f, -53.5f, -6f, -30f);

    // Altura maxima del monte cerca de un piso: 1 m por debajo, y va subiendo al alejarse
    static float TopeMonte(Rect r, float piso, float x, float z) => piso - 1f + Mathf.Max(0f, DistanciaRect(r, x, z) - 7.5f) * 0.8f;

    // ¿Aqui hay camino o edificio? (para no sembrar arboles ni casas encima)
    static bool EnZona(float x, float z, float margen)
    {
        if (DistanciaRect(zonaSubida, x, z) < margen || DistanciaRect(zonaCasas, x, z) < margen) return true;
        foreach (Corredor c in corredores) if (c.Distancia(new Vector2(x, z), out _) < c.mitad + margen) return true;
        return false;
    }

    // ---------------------------------------------------------------
    // Piezas
    // ---------------------------------------------------------------

    // Piso con su muro de contencion debajo
    static void Terraza(string nombre, float x0, float x1, float z0, float z1, float y, string mat, float hondo = 6f)
    {
        Vector3 c = new Vector3((x0 + x1) * 0.5f, y, (z0 + z1) * 0.5f);
        float a = x1 - x0, l = Mathf.Abs(z1 - z0);
        Caja(nombre + "_Base", c + Vector3.down * (hondo * 0.5f + 0.1f), new Vector3(a, hondo, l), "PiedraMuro");
        Caja(nombre, c + Vector3.down * 0.05f, new Vector3(a, 0.1f, l), mat);
    }

    delegate float Altura(float z);

    // Muro que baja por escalones siguiendo el piso
    static void MuroEscalonado(string nombre, float x, float z0, float z1, Altura tope, float hondo)
    {
        int n = Mathf.Max(1, Mathf.RoundToInt(Mathf.Abs(z1 - z0)));
        float paso = (z1 - z0) / n;
        for (int i = 0; i < n; i++)
        {
            float z = z0 + (i + 0.5f) * paso, y = Mathf.Max(tope(z0 + i * paso), tope(z0 + (i + 1) * paso)) + 0.95f;
            Caja(nombre, new Vector3(x, y - hondo * 0.5f, z), new Vector3(0.6f, hondo, Mathf.Abs(paso)), "PiedraMuro");
            Caja(nombre + "_Remate", new Vector3(x, y + 0.05f, z), new Vector3(0.74f, 0.1f, Mathf.Abs(paso)), "PiedraPiso", false);
        }
    }

    static void TramoEscalera(float zArriba, float yArriba)
    {
        for (int i = 0; i < 14; i++)
        {
            float y = yArriba - (i + 1) * 0.25f;
            if (i == 13) y -= 0.002f;
            Caja("Escalon", new Vector3(0f, y - 2.5f, zArriba - 0.25f - i * 0.5f), new Vector3(12f, 5f, 0.5f), "PiedraPiso");
        }
    }

    // Escalera larga que baja por el monte (solo para verse: esta detras de un porton)
    static void EscaleraMonte(string nombre, Corredor c, float ancho)
    {
        Malla mb = new Malla(1);
        Vector3 d = new Vector3(c.dir.x, 0f, c.dir.y), l = Vector3.Cross(Vector3.up, d) * ancho * 0.5f;
        const float huella = 0.6f;
        int n = Mathf.FloorToInt((c.extra - 1.2f) / huella);
        for (int i = 0; i < n; i++)
        {
            float t = c.largo + 1.2f + i * huella;
            Vector3 o = new Vector3(c.a.x, 0f, c.a.y) + d * t;
            Vector3 y = Vector3.up * c.Altura(t), s = Vector3.up * c.pendiente * huella;
            Vector3 f = d * huella, hondo = Vector3.down * 3f;
            mb.Cuad(o + y - l, o + y + l, o + y + f + l, o + y + f - l, Vector3.up);
            mb.Cuad(o + y + f - l, o + y + f + l, o + y + f + l - s, o + y + f - l - s, d);
            mb.Cuad(o + y + l, o + y + f + l, o + y + f + l + hondo, o + y + l + hondo, l);
            mb.Cuad(o + y - l, o + y + f - l, o + y + f - l + hondo, o + y - l + hondo, -l);
        }
        Objeto(nombre, Vector3.zero, mb.Crear(nombre), new[] { mats["PiedraPiso"] });
        // Barandas de piedra a los lados
        float rotY = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, ang = Mathf.Atan(c.pendiente) * Mathf.Rad2Deg, largo = n * huella;
        Vector3 medio = new Vector3(c.a.x, c.Altura(c.largo + 1.2f + largo * 0.5f), c.a.y) + d * (c.largo + 1.2f + largo * 0.5f);
        for (int k = -1; k <= 1; k += 2)
            Caja(nombre + "_Baranda", medio + l * k * 1.06f + Vector3.up * 0.1f, new Vector3(0.45f, 1.4f, largo / Mathf.Cos(ang * Mathf.Deg2Rad)), "PiedraMuro", false, rotY, ang);
    }

    // Porton blanco con techito de teja: marca el final del camino
    static void Porton(Vector3 piso, Vector3 dir, float ancho)
    {
        float rotY = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
        Vector3 l = Vector3.Cross(Vector3.up, dir);
        for (int k = -1; k <= 1; k += 2)
        {
            Caja("PortonPilar", piso + l * k * (ancho * 0.5f + 0.1f) + Vector3.up * 1.2f, new Vector3(0.9f, 5.4f, 0.9f), "Blanco", true, rotY);
            Caja("PortonHoja", piso + l * k * ancho * 0.24f + Vector3.up * 1.6f, new Vector3(ancho * 0.46f, 3.2f, 0.18f), "Puerta", true, rotY);
        }
        Caja("PortonViga", piso + Vector3.up * 3.7f, new Vector3(ancho + 1.1f, 0.9f, 0.8f), "Blanco", true, rotY);
        Tejado("PortonTeja", piso + Vector3.up * 4.15f, 2f, 0.7f, ancho + 1.8f, "Teja", "Blanco", rotY + 90f);
        Cruz(piso + Vector3.up * 4.8f, 1.1f);
        Invisible(piso + Vector3.up * 5f, new Vector3(ancho + 2f, 12f, 0.5f), rotY);
    }

    static void PuntoAparicion(string nombre, Vector3 p, Vector3 mira)
    {
        Transform t = new GameObject(nombre).transform;
        t.SetParent(grupoActual, false);
        t.SetPositionAndRotation(p, Quaternion.LookRotation(mira));
        puntosAparicion.Add(t);
    }

    static void Arbusto(Vector3 p, string mat, float r, int semilla) =>
        Cono("Arbusto", p, r, r * 0.35f, r * 1.3f, 8, mat, 0.2f, semilla);

    // Cama de jardin: muro bajo, matas de colores y pinitos recortados (sirve de cobertura)
    static void CamaJardin(Vector3 p, float ancho, float largo, int semilla)
    {
        Jardinera(p, new Vector3(ancho, 0.7f, largo), 0f);
        string[] m = { "PlantaGris", "Seto", "FlorNaranja", "PlantaGris", "MataVerde" };
        int n = Mathf.RoundToInt(largo / 1.3f);
        for (int i = 0; i < n; i++)
            Arbusto(p + new Vector3((i % 2 - 0.5f) * ancho * 0.35f, 1f, (i + 0.5f - n * 0.5f) * 1.25f), m[(i + semilla) % m.Length], 0.42f, semilla + i);
        Cono("Cipres", p + new Vector3(0f, 0.9f, largo * 0.5f - 0.6f), 0.5f, 0.03f, 2.3f, 9, "Seto");
    }

    // ---------------------------------------------------------------
    // La subida
    // ---------------------------------------------------------------

    static void ConstruirSubida()
    {
        Grupo("Subida");
        // Muro de contencion alrededor de la plaza (tapa el hueco que quedaba debajo)
        Caja("ContencionSur", new Vector3(0f, -4.55f, -29.8f), new Vector3(60f, 9f, 0.6f), "PiedraMuro");
        Caja("ContencionOeste", new Vector3(-29.8f, -4.55f, -7.5f), new Vector3(0.6f, 9f, 45f), "PiedraMuro");
        Caja("ContencionEste", new Vector3(29.8f, -4.55f, -7.5f), new Vector3(0.6f, 9f, 45f), "PiedraMuro");

        // Escalera central de tres tramos
        Terraza("Descanso", -6.6f, 13.6f, -30f, -33f, 0f, "PiedraPiso", 9f);
        TramoEscalera(-33f, 0f);
        Terraza("Terraza1", -6f, 6.2f, -40f, -50f, Y1, "PiedraPiso");
        TramoEscalera(-50f, Y1);
        Terraza("Terraza2", -6f, 6.2f, -57f, -69f, Y2, "PiedraPiso");
        TramoEscalera(-69f, Y2);

        // Jardines al occidente y explanada de la estacion
        Terraza("Jardin1", -24f, -6f, -30f, -53.5f, Y1, "Camino");
        Terraza("Jardin2", -24f, -6f, -53.5f, -72.5f, Y2, "Camino");
        Terraza("Explanada", -30f, 13.6f, -76f, -104f, Y3, "PiedraPiso");
        Terraza("ExplanadaNorte", -30f, -6f, -72.5f, -76f, Y3, "PiedraPiso");

        // Camino de ladrillo al oriente
        float ang = Mathf.Atan2(-Y3, 43f) * Mathf.Rad2Deg;
        Quaternion q = Quaternion.Euler(ang, 180f, 0f);
        Caja("CaminoLadrillo", new Vector3(10f, Y3 * 0.5f, -54.5f) - q * Vector3.up * 2.5f,
            new Vector3(7f, 5f, Mathf.Sqrt(43f * 43f + Y3 * Y3) + 0.1f), "Camino", true, 180f, ang);

        // Muros que separan escalera, jardines y camino
        MuroEscalonado("MuroCamino", 6.5f, -33f, -76f, z => Mathf.Max(AlturaEscalera(z), AlturaRampa(z)), 6f);
        MuroEscalonado("MuroEscalera", -6.3f, -30f, -40f, AlturaEscalera, 6f);
        MuroEscalonado("MuroEscalera", -6.3f, -50f, -57f, AlturaEscalera, 6f);
        MuroEscalonado("MuroEscalera", -6.3f, -69f, -76f, AlturaEscalera, 6f);

        // Bordes: hasta aqui llega el jugador
        MuroEscalonado("BordeCamino", 13.6f, -30f, -76f, AlturaRampa, 7f);
        Invisible(new Vector3(13.6f, -1f, -53f), new Vector3(0.6f, 24f, 47f));
        Muro("BordeJardin1", new Vector3(-24f, 0, -30f), new Vector3(-24f, 0, -53.5f), 1.1f, Y1);
        Muro("BordeJardin2", new Vector3(-24f, 0, -53.5f), new Vector3(-24f, 0, -72.5f), 1.1f, Y2);
        Muro("FrenteJardin1", new Vector3(-24f, 0, -53.2f), new Vector3(-6f, 0, -53.2f), 1f, Y1);
        Muro("FrenteJardin2", new Vector3(-24f, 0, -72.2f), new Vector3(-6f, 0, -72.2f), 1f, Y2);
        Muro("BordeExplanadaN", new Vector3(-30f, 0, -72.5f), new Vector3(-24f, 0, -72.5f), 1.1f, Y3);
        Muro("BordeExplanadaO", new Vector3(-30f, 0, -72.5f), new Vector3(-30f, 0, -104f), 1.1f, Y3);
        Muro("BordeExplanadaS", new Vector3(-30f, 0, ZPorton), new Vector3(6.6f, 0, ZPorton), 1.1f, Y3);
        Muro("BordeExplanadaE", new Vector3(13.6f, 0, -76f), new Vector3(13.6f, 0, ZPorton), 1.1f, Y3);

        // Jardines
        for (int i = 0; i < 3; i++)
        {
            CamaJardin(new Vector3(-20.5f + i * 5f, Y1, -39f), 1.8f, 7f, i * 3);
            CamaJardin(new Vector3(-20.5f + i * 5f, Y2, -65f), 1.8f, 7f, i * 3 + 1);
        }
        CamaJardin(new Vector3(-3.6f, Y1, -45f), 1.4f, 4f, 2);
        CamaJardin(new Vector3(3.8f, Y2, -63f), 1.4f, 5f, 4);
        MesaConSillas(new Vector3(-14f, Y1, -47.5f), 20f);
        MesaConSillas(new Vector3(-20f, Y1, -48.5f), 60f);
        MesaConSillas(new Vector3(-15f, Y2, -57.5f), 80f);
        foreach (Vector3 f in new[] { new Vector3(-5.2f, Y1, -41f), new Vector3(5.2f, Y1, -49f), new Vector3(-5.2f, Y2, -58f), new Vector3(5.2f, Y2, -68f),
                                      new Vector3(-23f, Y1, -31f), new Vector3(-23f, Y2, -71f), new Vector3(5f, Y3, -78f), new Vector3(12.6f, Y3, -90f) }) Farol(f, false);

        // Estacion de teja, conector y edificio de techo gris
        CasaBlanca("Estacion", new Vector3(-19f, Y3, -82.5f), new Vector3(17f, 5.2f, 9f), 5);
        CasaBlanca("Conector", new Vector3(-22f, Y3, -89.5f), new Vector3(7f, 4.4f, 5f), 2, true, true);
        CasaBlanca("EdificioGris", new Vector3(-20.5f, Y3, -97f), new Vector3(14f, 6.8f, 10f), 4, true, true);
        Caja("EdificioGris_Alto", new Vector3(-23.5f, Y3 + 7.6f, -97f), new Vector3(6.5f, 1.4f, 9f), "Blanco", false);
        Caja("EdificioGris_Placa", new Vector3(-23.5f, Y3 + 8.35f, -97f), new Vector3(7.3f, 0.16f, 9.8f), "TechoGris", false);

        // Jardin delante de la estacion
        CamaJardin(new Vector3(-7f, Y3, -86f), 2f, 9f, 1);
        CamaJardin(new Vector3(-2f, Y3, -90f), 2f, 9f, 2);
        CamaJardin(new Vector3(3f, Y3, -94f), 2f, 9f, 3);
        Jardinera(new Vector3(-6f, Y3, -98.5f), new Vector3(7f, 0.8f, 2f), 0f);
        Pino(new Vector3(-10.5f, Y3, -101f), 1f, true, 41);
        Pino(new Vector3(1f, Y3, -101.5f), 1.1f, true, 42);

        Porton(new Vector3(XPorton, Y3, ZPorton), Vector3.back, 6f);
        EscaleraMonte("EscaleraPeregrinos", corredores[4], 6f);

        PuntoAparicion("Aparicion_Porton", new Vector3(XPorton, Y3 + 0.3f, -101f), Vector3.forward);
        PuntoAparicion("Aparicion_Jardin", new Vector3(-21f, Y2 + 0.3f, -58f), Vector3.forward);
    }

    // Los cuatro senderos de los lados: porton al final y escalera monte abajo
    static void TerminarSenderos()
    {
        for (int i = 0; i < 4; i++)
        {
            Corredor c = corredores[i];
            Vector3 d = new Vector3(c.dir.x, 0f, c.dir.y);
            Porton(new Vector3(c.a.x, c.ya - c.bajada, c.a.y) + d * (c.largo + 0.5f), d, 6f);
            EscaleraMonte("EscaleraSendero" + i, c, 5f);
        }
    }

    // ---------------------------------------------------------------
    // Casas blancas de atras, con patio
    // ---------------------------------------------------------------

    static void ConstruirConjunto()
    {
        Grupo("ConjuntoCasas");
        float y = AltoTerraza;
        Terraza("Patio", -6f, 44f, 48f, 84f, y, "PiedraPiso", 12f);
        CasaBlanca("AlaNorte", new Vector3(4f, y, 55.5f), new Vector3(18f, 6.2f, 8f), 6);
        CasaBlanca("AlaOriente", new Vector3(31f, y, 55.5f), new Vector3(21f, 6.8f, 9f), 7);
        CasaBlanca("CasaPatio", new Vector3(8f, y, 77f), new Vector3(22f, 5.4f, 9f), 7);
        CasaBlanca("CasaEsquina", new Vector3(36.5f, y, 73.5f), new Vector3(11f, 6.2f, 15f), 5);
        CasaBlanca("Bodega", new Vector3(24.5f, y, 79.5f), new Vector3(8f, 3.8f, 6f), 2, true, true);
        CasaBlanca("Cocina", new Vector3(-1f, y, 65.5f), new Vector3(7f, 3.8f, 6f), 2, true, true);

        // Fuente y jardineras del patio (cobertura)
        Cono("Fuente", new Vector3(17f, y, 66f), 2f, 2f, 0.8f, 16, "PiedraMuro").AddComponent<MeshCollider>();
        Cono("FuenteAgua", new Vector3(17f, y + 0.8f, 66f), 1.7f, 1.7f, 0.04f, 16, "Vidrio");
        Cono("FuentePilar", new Vector3(17f, y + 0.8f, 66f), 0.3f, 0.2f, 1.4f, 10, "PiedraMuro");
        CamaJardin(new Vector3(9f, y, 66f), 1.8f, 6f, 5);
        CamaJardin(new Vector3(25f, y, 67f), 1.8f, 6f, 6);
        Farol(new Vector3(14.2f, y, 61.5f), false);
        Farol(new Vector3(20f, y, 71f), false);

        Muro("BordePatioO", new Vector3(-6f, 0, 48f), new Vector3(-6f, 0, 84f), 1.1f, y);
        Muro("BordePatioN", new Vector3(-6f, 0, 84f), new Vector3(44f, 0, 84f), 1.1f, y);
        Muro("BordePatioE", new Vector3(44f, 0, 84f), new Vector3(44f, 0, 48f), 1.1f, y);
        Muro("BordePatioS", new Vector3(28f, 0, 48f), new Vector3(44f, 0, 48f), 1.1f, y);
    }

    // La banca y las patas que quedaban en la nueva entrada de la escalera
    static void DespejarEntrada(Transform plaza)
    {
        if (plaza == null) return;
        List<GameObject> quitar = new List<GameObject>();
        foreach (Transform h in plaza)
            if ((h.name == "Banca" || h.name == "PataBanca") && Mathf.Abs(h.position.x) < 7.5f && h.position.x > 0f && h.position.z < -27f) quitar.Add(h.gameObject);
        foreach (GameObject g in quitar) Object.DestroyImmediate(g);
    }
}
