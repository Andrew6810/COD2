using System.Collections.Generic;
using UnityEngine;

// Apariencia criolla de los enemigos:
//  1. Cambia el cuerpo del soldado por uno de los personajes de Mixamo de
//     Assets/Personajes (si hay), con las mismas animaciones.
//  2. Le pone accesorios hechos por codigo segun el tipo:
//       Soldado       -> costeno: sombrero vueltiao o gorra
//       Asaltante     -> campesino: ruana, sombrero de paja y carriel
//       Pesado        -> gorra (o nada)
//       Francotirador -> sombrero vueltiao
// El GestorRondas llama a AparienciaCriolla.Aplicar() con el enemigo todavia apagado.
public class AparienciaCriolla : MonoBehaviour
{
    public ClaseSoldado clase;

    // ---------------------------------------------------------------
    // Cambio de cuerpo (enemigo apagado, antes de que arranquen sus scripts)
    // ---------------------------------------------------------------
    public static void Aplicar(GameObject enemigo, ClaseSoldado clase, GameObject[] modelos)
    {
        AnimadorSoldado anim = enemigo.GetComponent<AnimadorSoldado>();
        if (anim != null && anim.animador != null && modelos != null && modelos.Length > 0)
        {
            GameObject modelo = modelos[Random.Range(0, modelos.Length)];
            Animator plantilla = modelo != null ? modelo.GetComponentInChildren<Animator>(true) : null;
            Avatar avatar = plantilla != null ? plantilla.avatar : null;
            if (avatar != null && avatar.isHuman && avatar.isValid)
            {
                Animator viejo = anim.animador;
                Transform padre = viejo.transform.parent;
                GameObject nuevo = Instantiate(modelo, padre);
                nuevo.name = "Modelo_" + modelo.name;
                nuevo.transform.localPosition = viejo.transform.localPosition;
                nuevo.transform.localRotation = viejo.transform.localRotation;
                nuevo.transform.localScale = viejo.transform.localScale;

                // Misma estatura que el soldado (el pesado un poquito mas grande ya viene de TipoSoldado)
                float hViejo = Altura(viejo.gameObject), hNuevo = Altura(nuevo);
                if (hViejo > 0.1f && hNuevo > 0.1f)
                    nuevo.transform.localScale = viejo.transform.localScale * (hViejo / hNuevo) * Random.Range(0.96f, 1.04f);

                Animator a = nuevo.GetComponent<Animator>();
                if (a == null) a = nuevo.AddComponent<Animator>();
                a.avatar = avatar;
                a.runtimeAnimatorController = viejo.runtimeAnimatorController;
                a.applyRootMotion = false;
                a.cullingMode = viejo.cullingMode;

                anim.animador = a;
                RifleEnMano rifle = enemigo.GetComponent<RifleEnMano>();
                if (rifle != null) rifle.animador = a;

                viejo.gameObject.SetActive(false);
                Destroy(viejo.gameObject);

                // El tinte de uniforme no aplica a ropa de civil
                TipoSoldado tipo = enemigo.GetComponent<TipoSoldado>();
                if (tipo != null) tipo.QuitarTinte();
            }
        }

        AparienciaCriolla ap = enemigo.GetComponent<AparienciaCriolla>();
        if (ap == null) ap = enemigo.AddComponent<AparienciaCriolla>();
        ap.clase = clase;
    }

    static float Altura(GameObject go)
    {
        float max = 0f;
        foreach (SkinnedMeshRenderer r in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (r.sharedMesh == null) continue;
            Vector3 s = r.sharedMesh.bounds.size;
            Vector3 escala = r.transform.lossyScale;
            // La malla de Mixamo puede venir acostada: tomar su lado mas largo
            float h = Mathf.Max(s.x * escala.x, Mathf.Max(s.y * escala.y, s.z * escala.z));
            if (h > max) max = h;
        }
        return max;
    }

    // ---------------------------------------------------------------
    // Accesorios (ya con el enemigo prendido, cuando los huesos existen)
    // ---------------------------------------------------------------

    static Dictionary<string, Material> materiales;

    void Start()
    {
        AnimadorSoldado anim = GetComponent<AnimadorSoldado>();
        Animator a = anim != null ? anim.animador : GetComponentInChildren<Animator>();
        if (a == null || !a.isHuman) return;

        Transform cabeza = a.GetBoneTransform(HumanBodyBones.Head);
        Transform pecho = a.GetBoneTransform(HumanBodyBones.UpperChest) ?? a.GetBoneTransform(HumanBodyBones.Chest);
        Transform cadera = a.GetBoneTransform(HumanBodyBones.Hips);
        if (cabeza == null) return;

        float r = Random.value;
        switch (clase)
        {
            case ClaseSoldado.Asaltante:
                SombreroPaja(a, cabeza);
                if (pecho != null) Ruana(a, pecho);
                if (cadera != null && Random.value < 0.7f) Carriel(a, cadera);
                break;
            case ClaseSoldado.Pesado:
                if (r < 0.7f) Gorra(a, cabeza);
                break;
            case ClaseSoldado.Francotirador:
                Vueltiao(a, cabeza);
                break;
            default:
                if (r < 0.6f) Vueltiao(a, cabeza);
                else if (r < 0.85f) Gorra(a, cabeza);
                break;
        }
    }

    // Punto mas alto de la cabeza (Mixamo trae el hueso "HeadTop_End")
    static Vector3 TopeCabeza(Transform cabeza, out float tamCabeza)
    {
        Transform tope = null;
        foreach (Transform t in cabeza.GetComponentsInChildren<Transform>())
            if (t.name.ToLower().Contains("headtop")) { tope = t; break; }
        if (tope != null)
        {
            tamCabeza = Vector3.Distance(cabeza.position, tope.position);
            return tope.position;
        }
        tamCabeza = 0.2f;
        return cabeza.position + cabeza.up * 0.2f;
    }

    GameObject Pegar(string nombre, Mesh malla, Material[] mats, Transform hueso, Vector3 posicion, Quaternion rotacion, float escala)
    {
        GameObject go = new GameObject(nombre);
        go.transform.SetPositionAndRotation(posicion, rotacion);
        go.transform.localScale = Vector3.one * escala;
        go.AddComponent<MeshFilter>().sharedMesh = malla;
        MeshRenderer mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterials = mats;
        go.transform.SetParent(hueso, true);
        return go;
    }

    Quaternion Orientacion(Animator a, Transform hueso)
    {
        Vector3 arriba = hueso.up;
        Vector3 frente = Vector3.ProjectOnPlane(a.transform.forward, arriba);
        if (frente.sqrMagnitude < 0.001f) frente = a.transform.forward;
        return Quaternion.LookRotation(frente, arriba);
    }

    void Vueltiao(Animator a, Transform cabeza)
    {
        Vector3 tope = TopeCabeza(cabeza, out float tam);
        float escala = tam / 0.2f;
        Quaternion rot = Orientacion(a, cabeza);
        Vector3 pos = tope - rot * Vector3.up * (0.09f * escala) + rot * Vector3.forward * (0.01f * escala);
        Pegar("SombreroVueltiao", MallaSombrero(0.105f, 0.09f, 0.12f, 0.29f, 0.03f), new[] { Mat("Vueltiao") }, cabeza, pos, rot, escala);
    }

    void SombreroPaja(Animator a, Transform cabeza)
    {
        Vector3 tope = TopeCabeza(cabeza, out float tam);
        float escala = tam / 0.2f;
        Quaternion rot = Orientacion(a, cabeza);
        Vector3 pos = tope - rot * Vector3.up * (0.08f * escala);
        Pegar("SombreroPaja", MallaSombrero(0.11f, 0.085f, 0.13f, 0.24f, 0.015f), new[] { Mat("Paja") }, cabeza, pos, rot, escala);
        Pegar("Cinta", MallaCilindro(0.106f, 0.102f, 0.025f, 18), new[] { Mat("CintaNegra") }, cabeza, pos + rot * Vector3.up * (0.012f * escala), rot, escala);
    }

    void Gorra(Animator a, Transform cabeza)
    {
        Vector3 tope = TopeCabeza(cabeza, out float tam);
        float escala = tam / 0.2f;
        Quaternion rot = Orientacion(a, cabeza);
        string color = new[] { "GorraRoja", "GorraAzul", "GorraAmarilla", "GorraNegra", "GorraBlanca" }[Random.Range(0, 5)];
        Vector3 pos = tope - rot * Vector3.up * (0.075f * escala);
        Pegar("Gorra", MallaCupula(0.1f, 0.085f, 14), new[] { Mat(color) }, cabeza, pos, rot, escala);
        Pegar("Visera", MallaCaja(new Vector3(0.17f, 0.012f, 0.1f)), new[] { Mat(color) }, cabeza,
              pos + rot * new Vector3(0f, 0.005f * escala, 0.13f * escala), rot * Quaternion.Euler(-8f, 0f, 0f), escala);
    }

    void Ruana(Animator a, Transform pecho)
    {
        Transform cuello = a.GetBoneTransform(HumanBodyBones.Neck);
        Transform cadera = a.GetBoneTransform(HumanBodyBones.Hips);
        Transform hIzq = a.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        Transform hDer = a.GetBoneTransform(HumanBodyBones.RightUpperArm);
        if (cuello == null || cadera == null || hIzq == null || hDer == null) return;

        float hombros = Vector3.Distance(hIzq.position, hDer.position);
        float largo = Mathf.Max(0.3f, cuello.position.y - cadera.position.y) + 0.12f;
        Quaternion rot = Orientacion(a, a.transform);
        Vector3 pos = cuello.position - rot * Vector3.up * 0.02f;
        string lana = new[] { "RuanaGris", "RuanaCafe", "RuanaAzul", "RuanaVino" }[Random.Range(0, 4)];
        Pegar("Ruana", MallaRuana(hombros * 0.78f, largo, 0.11f), new[] { Mat(lana) }, pecho, pos, rot, 1f);
    }

    void Carriel(Animator a, Transform cadera)
    {
        Quaternion rot = Orientacion(a, a.transform);
        Vector3 pos = cadera.position + rot * new Vector3(0.2f, -0.05f, 0.02f);
        Pegar("Carriel", MallaCaja(new Vector3(0.06f, 0.2f, 0.22f)), new[] { Mat("Carriel") }, cadera, pos, rot, 1f);
    }

    // ---------------------------------------------------------------
    // Materiales (se crean una sola vez)
    // ---------------------------------------------------------------

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reiniciar() { materiales = null; }

    static Material Mat(string nombre)
    {
        if (materiales == null) materiales = new Dictionary<string, Material>();
        if (materiales.TryGetValue(nombre, out Material m) && m != null) return m;

        Shader s = Shader.Find("Universal Render Pipeline/Lit");
        m = new Material(s != null ? s : Shader.Find("Standard")) { name = nombre };
        Color c = Color.white;
        Texture2D tex = null;
        switch (nombre)
        {
            case "Vueltiao": tex = TexturaVueltiao(); break;
            case "Paja": tex = TexturaPaja(); break;
            case "CintaNegra": c = new Color(0.05f, 0.05f, 0.05f); break;
            case "GorraRoja": c = new Color(0.8f, 0.1f, 0.1f); break;
            case "GorraAzul": c = new Color(0.1f, 0.25f, 0.7f); break;
            case "GorraAmarilla": c = new Color(0.95f, 0.78f, 0.1f); break;
            case "GorraNegra": c = new Color(0.08f, 0.08f, 0.08f); break;
            case "GorraBlanca": c = new Color(0.92f, 0.92f, 0.9f); break;
            case "RuanaGris": tex = TexturaRuana(new Color(0.42f, 0.42f, 0.43f), new Color(0.15f, 0.15f, 0.16f)); break;
            case "RuanaCafe": tex = TexturaRuana(new Color(0.4f, 0.27f, 0.17f), new Color(0.85f, 0.78f, 0.62f)); break;
            case "RuanaAzul": tex = TexturaRuana(new Color(0.12f, 0.17f, 0.32f), new Color(0.75f, 0.2f, 0.15f)); break;
            case "RuanaVino": tex = TexturaRuana(new Color(0.4f, 0.08f, 0.12f), new Color(0.1f, 0.08f, 0.08f)); break;
            case "Carriel": c = new Color(0.35f, 0.2f, 0.1f); break;
        }
        m.SetColor("_BaseColor", c);
        m.color = c;
        if (tex != null) { m.SetTexture("_BaseMap", tex); m.mainTexture = tex; }
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", nombre.StartsWith("Gorra") ? 0.2f : 0.05f);
        materiales[nombre] = m;
        return m;
    }

    // Franjas negras y crema en circulos, con el zigzag tipico (v = distancia al centro)
    static Texture2D TexturaVueltiao()
    {
        const int w = 64, h = 256;
        Texture2D t = new Texture2D(w, h, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat };
        Color crema = new Color(0.9f, 0.83f, 0.66f), negro = new Color(0.07f, 0.06f, 0.05f);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float zig = Mathf.Abs(((x / 8f) % 2f) - 1f) * 6f;
                int banda = (int)((y + zig) / 11f);
                Color c = banda % 3 == 2 ? negro : crema;
                float fibra = (Mathf.PerlinNoise(x * 0.5f, y * 0.12f) - 0.5f) * 0.12f;
                t.SetPixel(x, y, new Color(c.r + fibra, c.g + fibra, c.b + fibra));
            }
        t.Apply();
        return t;
    }

    static Texture2D TexturaPaja()
    {
        const int n = 128;
        Texture2D t = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat };
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float tejido = ((x / 4 + y / 4) % 2 == 0 ? 0.06f : -0.04f) + (Mathf.PerlinNoise(x * 0.3f, y * 0.3f) - 0.5f) * 0.1f;
                t.SetPixel(x, y, new Color(0.86f + tejido, 0.74f + tejido, 0.47f + tejido));
            }
        t.Apply();
        return t;
    }

    // Lana con franjas cerca del borde de abajo (v = 0 abajo)
    static Texture2D TexturaRuana(Color fondo, Color franja)
    {
        const int w = 64, h = 128;
        Texture2D t = new Texture2D(w, h, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat };
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                bool esFranja = (y > 8 && y < 14) || (y > 18 && y < 21) || (y > 100 && y < 104);
                Color c = esFranja ? franja : fondo;
                float lana = (Mathf.PerlinNoise(x * 0.7f, y * 0.7f) - 0.5f) * 0.1f + ((x + y) % 2 == 0 ? 0.02f : -0.02f);
                t.SetPixel(x, y, new Color(c.r + lana, c.g + lana, c.b + lana));
            }
        t.Apply();
        return t;
    }

    // ---------------------------------------------------------------
    // Mallas
    // ---------------------------------------------------------------

    class Constructor
    {
        public readonly List<Vector3> v = new List<Vector3>();
        public readonly List<Vector2> uv = new List<Vector2>();
        public readonly List<int> t = new List<int>();

        public void Tri(Vector3 a, Vector3 b, Vector3 c, Vector2 ua, Vector2 ub, Vector2 uc, Vector3 fuera, bool doble = false)
        {
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), fuera) < 0f) { (b, c) = (c, b); (ub, uc) = (uc, ub); }
            int i = v.Count;
            v.Add(a); v.Add(b); v.Add(c);
            uv.Add(ua); uv.Add(ub); uv.Add(uc);
            t.Add(i); t.Add(i + 1); t.Add(i + 2);
            if (doble)
            {
                int j = v.Count;
                v.Add(a); v.Add(c); v.Add(b);
                uv.Add(ua); uv.Add(uc); uv.Add(ub);
                t.Add(j); t.Add(j + 1); t.Add(j + 2);
            }
        }

        public Mesh Crear(string nombre)
        {
            Mesh m = new Mesh { name = nombre };
            m.SetVertices(v);
            m.SetUVs(0, uv);
            m.SetTriangles(t, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }
    }

    static readonly Dictionary<string, Mesh> cacheMallas = new Dictionary<string, Mesh>();

    // Copa (cono truncado con tapa) + ala ancha un poquito caida
    static Mesh MallaSombrero(float rCopaAbajo, float rCopaArriba, float altoCopa, float rAla, float caidaAla)
    {
        string k = "S" + rCopaAbajo + rCopaArriba + altoCopa + rAla + caidaAla;
        if (cacheMallas.TryGetValue(k, out Mesh m) && m != null) return m;
        Constructor c = new Constructor();
        const int lados = 20;
        for (int i = 0; i < lados; i++)
        {
            float a0 = i * Mathf.PI * 2f / lados, a1 = (i + 1) * Mathf.PI * 2f / lados;
            Vector3 d0 = new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)), d1 = new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1));
            float u0 = i / (float)lados, u1 = (i + 1) / (float)lados;
            // Copa
            Vector3 b0 = d0 * rCopaAbajo, b1 = d1 * rCopaAbajo;
            Vector3 s0 = d0 * rCopaArriba + Vector3.up * altoCopa, s1 = d1 * rCopaArriba + Vector3.up * altoCopa;
            Vector3 fuera = (d0 + d1).normalized;
            c.Tri(b0, b1, s1, new Vector2(u0, 0.3f), new Vector2(u1, 0.3f), new Vector2(u1, 0.08f), fuera);
            c.Tri(b0, s1, s0, new Vector2(u0, 0.3f), new Vector2(u1, 0.08f), new Vector2(u0, 0.08f), fuera);
            Vector3 cima = Vector3.up * altoCopa;
            c.Tri(s0, s1, cima, new Vector2(u0, 0.08f), new Vector2(u1, 0.08f), new Vector2((u0 + u1) / 2, 0f), Vector3.up);
            // Ala (por las dos caras)
            Vector3 e0 = d0 * rAla + Vector3.down * caidaAla, e1 = d1 * rAla + Vector3.down * caidaAla;
            c.Tri(b0, e0, e1, new Vector2(u0, 0.3f), new Vector2(u0, 1f), new Vector2(u1, 1f), Vector3.up, true);
            c.Tri(b0, e1, b1, new Vector2(u0, 0.3f), new Vector2(u1, 1f), new Vector2(u1, 0.3f), Vector3.up, true);
        }
        m = c.Crear("Sombrero");
        cacheMallas[k] = m;
        return m;
    }

    static Mesh MallaCilindro(float rAbajo, float rArriba, float alto, int lados)
    {
        string k = "C" + rAbajo + rArriba + alto + lados;
        if (cacheMallas.TryGetValue(k, out Mesh m) && m != null) return m;
        Constructor c = new Constructor();
        for (int i = 0; i < lados; i++)
        {
            float a0 = i * Mathf.PI * 2f / lados, a1 = (i + 1) * Mathf.PI * 2f / lados;
            Vector3 d0 = new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)), d1 = new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1));
            Vector3 b0 = d0 * rAbajo, b1 = d1 * rAbajo, s0 = d0 * rArriba + Vector3.up * alto, s1 = d1 * rArriba + Vector3.up * alto;
            Vector3 f = (d0 + d1).normalized;
            c.Tri(b0, b1, s1, Vector2.zero, Vector2.right, Vector2.one, f);
            c.Tri(b0, s1, s0, Vector2.zero, Vector2.one, Vector2.up, f);
        }
        m = c.Crear("Cilindro");
        cacheMallas[k] = m;
        return m;
    }

    // Media esfera aplastada para la gorra
    static Mesh MallaCupula(float radio, float alto, int lados)
    {
        string k = "D" + radio + alto + lados;
        if (cacheMallas.TryGetValue(k, out Mesh m) && m != null) return m;
        Constructor c = new Constructor();
        const int anillos = 5;
        for (int j = 0; j < anillos; j++)
        {
            float p0 = j / (float)anillos * Mathf.PI / 2f, p1 = (j + 1) / (float)anillos * Mathf.PI / 2f;
            for (int i = 0; i < lados; i++)
            {
                float a0 = i * Mathf.PI * 2f / lados, a1 = (i + 1) * Mathf.PI * 2f / lados;
                Vector3 P(float a, float p) => new Vector3(Mathf.Cos(a) * Mathf.Cos(p) * radio, Mathf.Sin(p) * alto, Mathf.Sin(a) * Mathf.Cos(p) * radio);
                Vector3 q00 = P(a0, p0), q10 = P(a1, p0), q01 = P(a0, p1), q11 = P(a1, p1);
                Vector3 f = (q00 + q11) * 0.5f;
                c.Tri(q00, q10, q11, Vector2.zero, Vector2.right, Vector2.one, f);
                c.Tri(q00, q11, q01, Vector2.zero, Vector2.one, Vector2.up, f);
            }
        }
        m = c.Crear("Cupula");
        cacheMallas[k] = m;
        return m;
    }

    static Mesh MallaCaja(Vector3 s)
    {
        string k = "B" + s;
        if (cacheMallas.TryGetValue(k, out Mesh m) && m != null) return m;
        Constructor c = new Constructor();
        Vector3 h = s * 0.5f;
        Vector3[] p =
        {
            new Vector3(-h.x, -h.y, -h.z), new Vector3(h.x, -h.y, -h.z), new Vector3(h.x, h.y, -h.z), new Vector3(-h.x, h.y, -h.z),
            new Vector3(-h.x, -h.y, h.z), new Vector3(h.x, -h.y, h.z), new Vector3(h.x, h.y, h.z), new Vector3(-h.x, h.y, h.z)
        };
        int[,] caras = { { 0, 1, 2, 3 }, { 5, 4, 7, 6 }, { 4, 0, 3, 7 }, { 1, 5, 6, 2 }, { 3, 2, 6, 7 }, { 4, 5, 1, 0 } };
        Vector3[] normales = { Vector3.back, Vector3.forward, Vector3.left, Vector3.right, Vector3.up, Vector3.down };
        for (int f = 0; f < 6; f++)
        {
            Vector3 a = p[caras[f, 0]], b = p[caras[f, 1]], cc = p[caras[f, 2]], d = p[caras[f, 3]];
            c.Tri(a, b, cc, Vector2.zero, Vector2.right, Vector2.one, normales[f]);
            c.Tri(a, cc, d, Vector2.zero, Vector2.one, Vector2.up, normales[f]);
        }
        m = c.Crear("Caja");
        cacheMallas[k] = m;
        return m;
    }

    // Ruana: tela que cae desde el cuello, con forma de piramide trunca y bordes ondulados
    static Mesh MallaRuana(float mitadAncho, float largo, float radioCuello)
    {
        string k = "R" + Mathf.Round(mitadAncho * 100) + Mathf.Round(largo * 100);
        if (cacheMallas.TryGetValue(k, out Mesh m) && m != null) return m;
        Constructor c = new Constructor();
        const int lados = 24;
        float fondo = mitadAncho * 0.62f;   // menos profunda que ancha (va sobre el pecho y la espalda)
        for (int i = 0; i < lados; i++)
        {
            float a0 = i * Mathf.PI * 2f / lados, a1 = (i + 1) * Mathf.PI * 2f / lados;
            Vector3 n0 = new Vector3(Mathf.Sin(a0) * radioCuello, 0f, Mathf.Cos(a0) * radioCuello * 0.85f);
            Vector3 n1 = new Vector3(Mathf.Sin(a1) * radioCuello, 0f, Mathf.Cos(a1) * radioCuello * 0.85f);
            // Borde de abajo: rectangulo redondeado, con pliegues
            Vector3 B(float a)
            {
                float x = Mathf.Sin(a), z = Mathf.Cos(a);
                float cuadrado = 1f / Mathf.Max(Mathf.Abs(x), Mathf.Abs(z) * 0.9f);
                float pliegue = 1f + Mathf.Sin(a * 9f) * 0.03f;
                float hombro = Mathf.Abs(x) > 0.7f ? 0.12f : 0f; // a los lados cae menos (los brazos)
                return new Vector3(x * cuadrado * mitadAncho * 0.72f * pliegue, -largo * (1f - hombro), z * cuadrado * fondo * pliegue);
            }
            Vector3 b0 = B(a0), b1 = B(a1);
            // Un punto intermedio para que caiga desde los hombros y no en linea recta
            Vector3 m0 = Vector3.Lerp(n0, b0, 0.25f) + new Vector3(n0.x, 0, n0.z).normalized * mitadAncho * 0.25f + Vector3.up * 0.02f;
            Vector3 m1 = Vector3.Lerp(n1, b1, 0.25f) + new Vector3(n1.x, 0, n1.z).normalized * mitadAncho * 0.25f + Vector3.up * 0.02f;
            float u0 = i / (float)lados * 2f, u1 = (i + 1) / (float)lados * 2f;
            Vector3 fuera = new Vector3(Mathf.Sin((a0 + a1) / 2), 0.4f, Mathf.Cos((a0 + a1) / 2));
            c.Tri(n0, n1, m1, new Vector2(u0, 1f), new Vector2(u1, 1f), new Vector2(u1, 0.75f), fuera, true);
            c.Tri(n0, m1, m0, new Vector2(u0, 1f), new Vector2(u1, 0.75f), new Vector2(u0, 0.75f), fuera, true);
            c.Tri(m0, m1, b1, new Vector2(u0, 0.75f), new Vector2(u1, 0.75f), new Vector2(u1, 0f), fuera, true);
            c.Tri(m0, b1, b0, new Vector2(u0, 0.75f), new Vector2(u1, 0f), new Vector2(u0, 0f), fuera, true);
        }
        m = c.Crear("Ruana");
        cacheMallas[k] = m;
        return m;
    }
}
