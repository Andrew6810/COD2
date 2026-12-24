using System.Collections.Generic;
using UnityEngine;
using Unity.FPS.Game;
using Unity.FPS.Gameplay;

// Brazos en primera persona movidos por codigo (no necesitan animaciones).
// Usa el MISMO modelo de brazos de las armas (copia los brazos del arma que se
// tiene en la mano, esconde el arma y mueve los huesos). Si no encuentra ningun
// modelo, arma unos brazos sencillos con figuras.
// Cada brazo tiene un "objetivo" (ManoDerecha / ManoIzquierda): donde se ponga
// ese objetivo, el brazo se estira solo hasta ahi (IK de dos huesos), con el
// codo hacia afuera. Lo que se tenga en la mano se cuelga del objetivo.
//
// Lo usan el machete (V) y las granadas (G), y servira para las armas nuevas.
// Lo agrega solo el GestorRondas al jugador.
public class BrazosProcedurales : MonoBehaviour
{
    public static BrazosProcedurales Instancia { get; private set; }

    [Header("Medidas (en metros, respecto a la camara)")]
    public Vector3 hombroDerecho = new Vector3(0.2f, -0.3f, -0.08f);
    public float largoBrazo = 0.29f;
    public float largoAntebrazo = 0.29f;

    [Header("Colores")]
    public Color colorManga = new Color(0.13f, 0.19f, 0.36f);   // chaqueta azul cachaca
    public Color colorPuno = new Color(0.09f, 0.12f, 0.22f);
    public Color colorPiel = new Color(0.76f, 0.56f, 0.43f);

    // Donde va cada mano (hijos de la camara). Muevanlos y el brazo los sigue.
    public Transform ManoDerecha { get; private set; }
    public Transform ManoIzquierda { get; private set; }

    // Donde queda de verdad el centro del puno (lo que se agarra se cuelga de aqui)
    public Transform AgarreDerecho => modelo != null ? modelo.agarreDer : ManoDerecha;
    public Transform AgarreIzquierdo => modelo != null ? modelo.agarreIzq : ManoIzquierda;

    // true mientras el machete o una granada usan los brazos
    public bool Ocupado { get; private set; }

    class Brazo
    {
        public Transform objetivo;
        public Transform raiz;
        public Transform brazo, manga, puno, muneca, mano, pulgar;
        public bool derecho;
        public bool visible;
    }

    Brazo der, izq;

    // Copia del modelo de brazos de un arma
    class LadoModelo
    {
        public Transform hombro, codo, mano;
        public Quaternion locHombro, locCodo, locMano;
        public float largo1, largo2;
        public Vector3 agarrePos;      // centro del puno respecto a la mano (en metros)
        public Quaternion agarreRot;
        public Quaternion natural;     // giro del puno respecto a la camara en la pose del arma
        public bool derecho;
    }

    class ModeloBrazos
    {
        public Transform raiz, nodoCamara;
        public Vector3 posicion, rotacion;
        public float escala;
        public Vector3 escalaBase;
        public bool usarCamara;
        public LadoModelo der, izq;
        public Transform agarreDer, agarreIzq;
    }

    readonly Dictionary<BrazosAnimados, ModeloBrazos> copias = new Dictionary<BrazosAnimados, ModeloBrazos>();
    ModeloBrazos modelo;   // el que se esta usando ahora
    Transform camara;
    PlayerCharacterController pj;
    PlayerWeaponsManager armas;
    readonly List<Renderer> escondidos = new List<Renderer>();
    float tiempoBalanceo;

    void Awake()
    {
        Instancia = this;
    }

    void OnDestroy()
    {
        if (Instancia == this) Instancia = null;
    }

    void Start()
    {
        pj = GetComponent<PlayerCharacterController>();
        armas = GetComponent<PlayerWeaponsManager>();
        Camera cam = pj != null ? pj.PlayerCamera : Camera.main;
        camara = cam != null ? cam.transform : transform;

        Shader s = Shader.Find("Universal Render Pipeline/Lit");
        Material manga = new Material(s); manga.SetColor("_BaseColor", colorManga); manga.SetFloat("_Smoothness", 0.15f);
        Material puno = new Material(s); puno.SetColor("_BaseColor", colorPuno); puno.SetFloat("_Smoothness", 0.1f);
        Material piel = new Material(s); piel.SetColor("_BaseColor", colorPiel); piel.SetFloat("_Smoothness", 0.35f);

        der = CrearBrazo(true, manga, puno, piel);
        izq = CrearBrazo(false, manga, puno, piel);
        ManoDerecha = der.objetivo;
        ManoIzquierda = izq.objetivo;
        PonerCapa();
        MostrarBrazo(true, false);
        MostrarBrazo(false, false);
    }

    // ---------------------------------------------------------------
    // Uso desde el machete y las granadas
    // ---------------------------------------------------------------

    // Empieza una accion: guarda el arma de la mano y bloquea el disparo
    // ---------------------------------------------------------------
    // Modo sin armas de fuego (ronda apagon): se guarda el arma y quedan los brazos
    // con el machete. El machete y las granadas siguen funcionando.
    // ---------------------------------------------------------------
    public bool SinArmas { get; private set; }
    readonly List<Renderer> escondidosModo = new List<Renderer>();

    public void ModoSinArmas(bool activar)
    {
        if (activar == SinArmas) return;
        if (activar)
        {
            if (Ocupado) return;   // se intenta otra vez al terminar la accion
            SinArmas = true;
            PonerCapa();
            WeaponController arma = armas != null ? armas.GetActiveWeapon() : null;
            escondidosModo.Clear();
            if (arma != null)
                foreach (Renderer r in arma.GetComponentsInChildren<Renderer>())
                    if (r.enabled) { r.enabled = false; escondidosModo.Add(r); }
            if (armas != null) armas.enabled = false;
            modelo = BuscarModelo(arma);
            if (modelo != null) { modelo.raiz.gameObject.SetActive(true); PonerCapa(modelo.raiz); }
            else { MostrarBrazo(true, true); MostrarBrazo(false, true); }
        }
        else
        {
            SinArmas = false;
            if (Ocupado)
            {
                // Termina la accion que este haciendo y ahi si se devuelve el arma
                escondidos.AddRange(escondidosModo);
                escondidosModo.Clear();
                return;
            }
            foreach (Renderer r in escondidosModo) if (r != null) r.enabled = true;
            escondidosModo.Clear();
            if (armas != null) armas.enabled = true;
            MostrarBrazo(true, false);
            MostrarBrazo(false, false);
            if (modelo != null) modelo.raiz.gameObject.SetActive(false);
            modelo = null;
        }
    }

    public bool Empezar(bool brazoDerecho, bool brazoIzquierdo)
    {
        if (Ocupado) return false;
        if (SinArmas)
        {
            // Ya estan los brazos afuera y el arma guardada
            Ocupado = true;
            return true;
        }
        Ocupado = true;
        PonerCapa();
        escondidos.Clear();
        WeaponController arma = armas != null ? armas.GetActiveWeapon() : null;
        if (arma != null)
            foreach (Renderer r in arma.GetComponentsInChildren<Renderer>())
                if (r.enabled) { r.enabled = false; escondidos.Add(r); }
        if (armas != null) armas.enabled = false;   // que no dispare ni cambie de arma

        // Usar el mismo modelo de brazos del arma que se tiene en la mano
        modelo = BuscarModelo(arma);
        if (modelo != null)
        {
            modelo.raiz.gameObject.SetActive(true);
            PonerCapa(modelo.raiz);
            MostrarBrazo(true, false);
            MostrarBrazo(false, false);
            // El brazo que no se usa se queda abajo, fuera de la vista
            if (!brazoDerecho) { ManoDerecha.localPosition = new Vector3(0.3f, -0.65f, 0.2f); ManoDerecha.localRotation = Quaternion.identity; }
            if (!brazoIzquierdo) { ManoIzquierda.localPosition = new Vector3(-0.3f, -0.65f, 0.2f); ManoIzquierda.localRotation = Quaternion.identity; }
        }
        else
        {
            MostrarBrazo(true, brazoDerecho);
            MostrarBrazo(false, brazoIzquierdo);
        }
        return true;
    }

    public void Terminar()
    {
        if (SinArmas) { Ocupado = false; return; }
        foreach (Renderer r in escondidos) if (r != null) r.enabled = true;
        escondidos.Clear();
        if (armas != null) armas.enabled = true;
        MostrarBrazo(true, false);
        MostrarBrazo(false, false);
        if (modelo != null) modelo.raiz.gameObject.SetActive(false);
        modelo = null;
        Ocupado = false;
    }

    // Giro "comodo" de un puno (respecto a la camara): el mismo que tiene cuando
    // agarra el arma. Sirve para manos que no sostienen nada y no se tuerzan.
    public Quaternion GiroNatural(bool derecho)
    {
        if (modelo != null) return derecho ? modelo.der.natural : modelo.izq.natural;
        return derecho ? Quaternion.Euler(-15f, 5f, -10f) : Quaternion.Euler(-15f, 15f, 5f);
    }

    public void MostrarBrazo(bool derecho, bool mostrar)
    {
        Brazo b = derecho ? der : izq;
        if (b == null) return;
        b.visible = mostrar;
        b.raiz.gameObject.SetActive(mostrar);
    }

    // Capa del arma, para que se dibuje igual que las armas (sin meterse en las paredes)
    public int CapaArma()
    {
        if (armas != null && armas.FpsWeaponLayer.value != 0)
            return Mathf.RoundToInt(Mathf.Log(armas.FpsWeaponLayer.value, 2));
        return camara != null ? camara.gameObject.layer : 0;
    }

    public void PonerCapa(Transform t)
    {
        int capa = CapaArma();
        foreach (Transform x in t.GetComponentsInChildren<Transform>(true)) x.gameObject.layer = capa;
    }

    void PonerCapa()
    {
        if (der != null) PonerCapa(der.raiz);
        if (izq != null) PonerCapa(izq.raiz);
        if (ManoDerecha != null) PonerCapa(ManoDerecha);
        if (ManoIzquierda != null) PonerCapa(ManoIzquierda);
    }

    // Una pose de mano: posicion y giro respecto a la camara
    public struct Pose
    {
        public Vector3 pos;
        public Vector3 giro;
        public Pose(float x, float y, float z, float gx, float gy, float gz) { pos = new Vector3(x, y, z); giro = new Vector3(gx, gy, gz); }
    }

    public static void Aplicar(Transform mano, Pose a, Pose b, float t)
    {
        mano.localPosition = Vector3.LerpUnclamped(a.pos, b.pos, t);
        mano.localRotation = Quaternion.SlerpUnclamped(Quaternion.Euler(a.giro), Quaternion.Euler(b.giro), t);
    }

    // Curvas para que los movimientos no se vean roboticos
    public static float Suave(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }
    public static float Rapido(float t) { t = Mathf.Clamp01(t); return 1f - (1f - t) * (1f - t) * (1f - t); }
    public static float Lento(float t) { t = Mathf.Clamp01(t); return t * t * t; }

    // ---------------------------------------------------------------

    void LateUpdate()
    {
        if (der == null) return;

        // Balanceo al caminar, igual para las dos manos
        float vel = 0f;
        if (pj != null) { Vector3 v = pj.CharacterVelocity; v.y = 0f; vel = pj.IsGrounded ? v.magnitude : 0f; }
        tiempoBalanceo += Time.deltaTime * (4f + vel * 1.1f);
        Vector3 balanceo = new Vector3(Mathf.Sin(tiempoBalanceo) * 0.006f, Mathf.Abs(Mathf.Cos(tiempoBalanceo)) * 0.008f, 0f) * Mathf.Clamp01(vel / 4f);

        if (modelo != null)
        {
            ResolverModelo(balanceo);
            return;
        }
        Resolver(der, balanceo);
        Resolver(izq, balanceo);
    }

    // ---------------------------------------------------------------
    // Modelo de brazos de las armas
    // ---------------------------------------------------------------

    ModeloBrazos BuscarModelo(WeaponController arma)
    {
        BrazosAnimados fuente = arma != null ? arma.GetComponent<BrazosAnimados>() : null;
        if (fuente == null || fuente.brazos == null)
        {
            fuente = null;
            foreach (BrazosAnimados b in GetComponentsInChildren<BrazosAnimados>(true))
                if (b.brazos != null) { fuente = b; break; }
        }
        if (fuente == null) return null;
        if (copias.TryGetValue(fuente, out ModeloBrazos ya)) return ya;

        ModeloBrazos m = null;
        try { m = CopiarModelo(fuente); }
        catch (System.Exception e) { Debug.LogWarning("[COD2] No se pudieron copiar los brazos del arma: " + e.Message); }
        copias[fuente] = m;   // si fallo queda null y se usan los brazos sencillos
        return m;
    }

    ModeloBrazos CopiarModelo(BrazosAnimados fuente)
    {
        Transform original = fuente.brazos;
        Transform copia = Instantiate(original.gameObject).transform;
        copia.name = "BrazosCopia_" + original.name;
        copia.SetParent(null, false);
        copia.localScale = original.lossyScale;

        // La pose de base: el primer cuadro de la animacion "idle" del arma
        Animator anim = copia.GetComponentInChildren<Animator>(true);
        AnimationClip idle = null;
        if (fuente.animador != null && fuente.animador.runtimeAnimatorController != null)
            foreach (AnimationClip c in fuente.animador.runtimeAnimatorController.animationClips)
            {
                string n = c.name.ToLower();
                if (n.Contains("idle") && !n.Contains("aim") && !n.Contains("empty")) { idle = c; break; }
            }
        if (anim != null)
        {
            if (idle != null) idle.SampleAnimation(anim.gameObject, 0f);
            Destroy(anim);
        }
        foreach (MonoBehaviour mb in copia.GetComponentsInChildren<MonoBehaviour>(true)) mb.enabled = false;
        foreach (Camera c in copia.GetComponentsInChildren<Camera>(true)) c.enabled = false;
        foreach (AudioListener a in copia.GetComponentsInChildren<AudioListener>(true)) a.enabled = false;
        foreach (Light l in copia.GetComponentsInChildren<Light>(true)) l.enabled = false;
        foreach (ParticleSystem ps in copia.GetComponentsInChildren<ParticleSystem>(true)) ps.gameObject.SetActive(false);

        // Dejar visibles solo los brazos (esconder el arma)
        SkinnedMeshRenderer brazosMalla = null;
        foreach (SkinnedMeshRenderer smr in copia.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            if (smr.name.ToLower().Contains("arm") && TieneHueso(smr, "r_upperarm")) { brazosMalla = smr; break; }
        if (brazosMalla == null)
            foreach (SkinnedMeshRenderer smr in copia.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (smr.name.ToLower().Contains("arm")) { brazosMalla = smr; break; }
        if (brazosMalla == null) { Destroy(copia.gameObject); return null; }
        foreach (Renderer r in copia.GetComponentsInChildren<Renderer>(true))
        {
            r.enabled = r == brazosMalla;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        brazosMalla.updateWhenOffscreen = true;

        // Si el arma usa los brazos del protagonista, la copia tambien
        BrazosProtagonista bp = copia.GetComponentInChildren<BrazosProtagonista>(true);
        if (bp != null) bp.Reactivar();

        ModeloBrazos m = new ModeloBrazos
        {
            raiz = copia,
            posicion = fuente.posicion,
            rotacion = fuente.rotacion,
            escala = fuente.escala,
            escalaBase = copia.localScale,
            usarCamara = fuente.usarCamaraDelModelo,
        };
        foreach (Camera c in copia.GetComponentsInChildren<Camera>(true)) { m.nodoCamara = c.transform; break; }
        if (m.nodoCamara == null)
            foreach (Transform t in copia.GetComponentsInChildren<Transform>(true))
            {
                string n = t.name.ToLower();
                if (n == "camera" || n.Contains("камера")) { m.nodoCamara = t; break; }
            }

        m.der = PrepararLado(copia, brazosMalla, "r", true);
        m.izq = PrepararLado(copia, brazosMalla, "l", false);
        if (m.der != null && m.izq != null)
        {
            // Como queda girado cada puno respecto a la camara cuando sostiene el arma:
            // usar ese giro evita que la muneca se tuerza
            Quaternion extra = Quaternion.Euler(m.rotacion);
            Quaternion refCam = m.usarCamara && m.nodoCamara != null ? m.nodoCamara.rotation : copia.rotation;
            m.der.natural = extra * Quaternion.Inverse(refCam) * (m.der.mano.rotation * m.der.agarreRot);
            m.izq.natural = extra * Quaternion.Inverse(refCam) * (m.izq.mano.rotation * m.izq.agarreRot);
        }
        if (m.der == null || m.izq == null) { Destroy(copia.gameObject); return null; }

        m.agarreDer = new GameObject("AgarreDerecho").transform;
        m.agarreDer.SetParent(copia, false);
        m.agarreIzq = new GameObject("AgarreIzquierdo").transform;
        m.agarreIzq.SetParent(copia, false);
        copia.gameObject.SetActive(false);
        return m;
    }

    static bool TieneHueso(SkinnedMeshRenderer smr, string nombre)
    {
        foreach (Transform b in smr.bones) if (b != null && b.name == nombre) return true;
        return false;
    }

    static Transform Hueso(Transform raiz, SkinnedMeshRenderer smr, string nombre)
    {
        foreach (Transform b in smr.bones) if (b != null && b.name == nombre) return b;
        foreach (Transform t in raiz.GetComponentsInChildren<Transform>(true)) if (t.name == nombre) return t;
        return null;
    }

    LadoModelo PrepararLado(Transform raiz, SkinnedMeshRenderer smr, string l, bool derecho)
    {
        LadoModelo lado = new LadoModelo
        {
            derecho = derecho,
            hombro = Hueso(raiz, smr, l + "_upperarm"),
            codo = Hueso(raiz, smr, l + "_forearm"),
            mano = Hueso(raiz, smr, l + "_hand"),
        };
        if (lado.hombro == null || lado.codo == null || lado.mano == null) return null;
        lado.locHombro = lado.hombro.localRotation;
        lado.locCodo = lado.codo.localRotation;
        lado.locMano = lado.mano.localRotation;
        lado.largo1 = Vector3.Distance(lado.hombro.position, lado.codo.position);
        lado.largo2 = Vector3.Distance(lado.codo.position, lado.mano.position);

        // Centro del puno y hacia donde va el mango, sacados de los dedos:
        // el mango pasa por dentro de los dedos, del menique hacia el indice
        Vector3 suma = Vector3.zero, bases = Vector3.zero;
        int n = 0, nb = 0;
        Transform indice = null, menique = null;
        for (int d = 1; d <= 4; d++)
        {
            Transform b0 = Hueso(raiz, smr, "bip01_" + l + "_finger" + d);
            Transform b1 = Hueso(raiz, smr, "bip01_" + l + "_finger" + d + "1");
            Transform b2 = Hueso(raiz, smr, "bip01_" + l + "_finger" + d + "2");
            if (b0 != null) { bases += b0.position; nb++; suma += b0.position; n++; }
            if (b1 != null) { suma += b1.position; n++; }
            if (b2 != null) { suma += b2.position; n++; }
            if (d == 1) indice = b0;
            if (d == 4) menique = b0;
        }
        Vector3 centro, eje, nudillos;
        if (n >= 4 && indice != null && menique != null)
        {
            centro = suma / n;
            eje = (indice.position - menique.position).normalized;
            nudillos = Vector3.ProjectOnPlane(bases / nb - centro, eje).normalized;
        }
        else
        {
            // Sin dedos: suponer el puno un poco delante de la muneca
            centro = lado.mano.position + lado.mano.forward * 0.07f;
            eje = lado.mano.up;
            nudillos = lado.mano.right;
        }
        if (nudillos.sqrMagnitude < 0.001f) nudillos = Vector3.Cross(eje, Vector3.up).normalized;
        Vector3 x = derecho ? nudillos : -nudillos;   // nudillos hacia afuera
        Vector3 y = Vector3.Cross(eje, x);
        Quaternion agarre = Quaternion.LookRotation(eje, y);
        Quaternion inv = Quaternion.Inverse(lado.mano.rotation);
        lado.agarrePos = inv * (centro - lado.mano.position);
        lado.agarreRot = inv * agarre;
        return lado;
    }

    void ResolverModelo(Vector3 balanceo)
    {
        ModeloBrazos m = modelo;
        // Poner la copia donde estarian los brazos del arma (igual que BrazosAnimados)
        // La copia ya quedo con la escala que tenian los brazos del arma
        m.raiz.localScale = m.escalaBase;
        Quaternion extra = Quaternion.Euler(m.rotacion);
        if (m.usarCamara && m.nodoCamara != null)
        {
            Quaternion relativa = Quaternion.Inverse(m.raiz.rotation) * m.nodoCamara.rotation;
            m.raiz.rotation = camara.rotation * extra * Quaternion.Inverse(relativa);
            m.raiz.position += camara.TransformPoint(m.posicion) - m.nodoCamara.position;
        }
        else m.raiz.SetPositionAndRotation(camara.TransformPoint(m.posicion), camara.rotation * extra);

        const float escalaMundo = 1f;   // las medidas se tomaron ya a esta escala
        IKModelo(m.der, der.objetivo, balanceo, escalaMundo);
        IKModelo(m.izq, izq.objetivo, balanceo, escalaMundo);

        m.agarreDer.SetPositionAndRotation(m.der.mano.position + m.der.mano.rotation * (m.der.agarrePos * escalaMundo), m.der.mano.rotation * m.der.agarreRot);
        m.agarreIzq.SetPositionAndRotation(m.izq.mano.position + m.izq.mano.rotation * (m.izq.agarrePos * escalaMundo), m.izq.mano.rotation * m.izq.agarreRot);
        m.agarreDer.localScale = m.agarreIzq.localScale = new Vector3(1f / Mathf.Max(0.0001f, m.raiz.lossyScale.x), 1f / Mathf.Max(0.0001f, m.raiz.lossyScale.y), 1f / Mathf.Max(0.0001f, m.raiz.lossyScale.z));
    }

    void IKModelo(LadoModelo l, Transform objetivo, Vector3 balanceo, float esc)
    {
        // Volver a la pose de base antes de calcular (asi no se acumulan giros)
        l.hombro.localRotation = l.locHombro;
        l.codo.localRotation = l.locCodo;
        l.mano.localRotation = l.locMano;

        // Donde tiene que quedar el hueso de la mano para que el puno quede en el objetivo
        Quaternion rotMano = objetivo.rotation * Quaternion.Inverse(l.agarreRot);
        Vector3 posMano = objetivo.position + camara.TransformVector(balanceo) - rotMano * (l.agarrePos * esc);

        float a = l.largo1 * esc, b = l.largo2 * esc;
        Vector3 s = l.hombro.position;
        Vector3 hacia = posMano - s;
        float d = Mathf.Clamp(hacia.magnitude, 0.01f, a + b - 0.0005f);
        Vector3 dir = hacia.normalized;
        float cosA = Mathf.Clamp((a * a + d * d - b * b) / (2f * a * d), -1f, 1f);
        float sinA = Mathf.Sqrt(1f - cosA * cosA);
        Vector3 pista = camara.TransformDirection(new Vector3(l.derecho ? 1f : -1f, -1.2f, -0.3f));
        Vector3 perp = Vector3.ProjectOnPlane(pista, dir).normalized;
        if (perp.sqrMagnitude < 0.001f) perp = -camara.up;
        Vector3 codo = s + dir * (a * cosA) + perp * (a * sinA);

        l.hombro.rotation = Quaternion.FromToRotation(l.codo.position - s, codo - s) * l.hombro.rotation;
        Vector3 c = l.codo.position;
        l.codo.rotation = Quaternion.FromToRotation(l.mano.position - c, posMano - c) * l.codo.rotation;
        l.mano.rotation = rotMano;
    }

    void Resolver(Brazo b, Vector3 balanceo)
    {
        if (!b.visible) return;

        Vector3 hombroLocal = b.derecho ? hombroDerecho : new Vector3(-hombroDerecho.x, hombroDerecho.y, hombroDerecho.z);
        Vector3 hombro = camara.TransformPoint(hombroLocal);
        Vector3 mano = b.objetivo.position + camara.TransformVector(balanceo);
        Quaternion giroMano = b.objetivo.rotation;

        // La muneca queda un poco detras y debajo del centro del puno
        Vector3 muneca = mano + giroMano * new Vector3(0f, -0.025f, -0.065f);

        Vector3 hacia = muneca - hombro;
        float d = Mathf.Clamp(hacia.magnitude, 0.05f, largoBrazo + largoAntebrazo - 0.001f);
        Vector3 dir = hacia.normalized;
        float cosA = Mathf.Clamp((largoBrazo * largoBrazo + d * d - largoAntebrazo * largoAntebrazo) / (2f * largoBrazo * d), -1f, 1f);
        float sinA = Mathf.Sqrt(1f - cosA * cosA);

        // El codo apunta hacia afuera y hacia abajo
        Vector3 pista = camara.TransformDirection(new Vector3(b.derecho ? 1f : -1f, -1.2f, -0.3f));
        Vector3 perp = Vector3.ProjectOnPlane(pista, dir).normalized;
        if (perp.sqrMagnitude < 0.001f) perp = -camara.up;
        Vector3 codo = hombro + dir * (largoBrazo * cosA) + perp * (largoBrazo * sinA);

        // Si la mano esta muy lejos, el antebrazo llega hasta donde alcanza
        Vector3 finAntebrazo = codo + (muneca - codo).normalized * largoAntebrazo;
        if ((muneca - codo).magnitude < largoAntebrazo) finAntebrazo = muneca;

        Segmento(b.brazo, hombro, codo, 0.05f);
        Vector3 corte = Vector3.Lerp(codo, finAntebrazo, 0.8f);
        Segmento(b.manga, codo, corte, 0.043f);
        Segmento(b.puno, Vector3.Lerp(codo, finAntebrazo, 0.74f), Vector3.Lerp(codo, finAntebrazo, 0.83f), 0.047f);
        Segmento(b.muneca, corte, finAntebrazo, 0.028f);

        b.mano.SetPositionAndRotation(mano, giroMano);
        b.pulgar.SetPositionAndRotation(mano + giroMano * new Vector3(b.derecho ? -0.03f : 0.03f, 0.03f, 0.015f), giroMano * Quaternion.Euler(0f, b.derecho ? -25f : 25f, 0f));
    }

    static void Segmento(Transform t, Vector3 a, Vector3 b, float radio)
    {
        Vector3 v = b - a;
        float largo = Mathf.Max(0.001f, v.magnitude);
        t.position = (a + b) * 0.5f;
        t.rotation = Quaternion.FromToRotation(Vector3.up, v / largo);
        t.localScale = new Vector3(radio * 2f, largo * 0.5f, radio * 2f);
    }

    Brazo CrearBrazo(bool derecho, Material manga, Material puno, Material piel)
    {
        Brazo b = new Brazo { derecho = derecho };
        string lado = derecho ? "Der" : "Izq";

        b.objetivo = new GameObject("ManoObjetivo_" + lado).transform;
        b.objetivo.SetParent(camara, false);
        b.objetivo.localPosition = derecho ? new Vector3(0.28f, -0.25f, 0.4f) : new Vector3(-0.28f, -0.25f, 0.4f);

        // Las piezas van sueltas (no hijas de la camara) porque las mueve el codigo cada frame
        b.raiz = new GameObject("BrazoProcedural_" + lado).transform;
        b.raiz.SetParent(transform, false);

        b.brazo = Pieza(PrimitiveType.Capsule, b.raiz, manga, "Brazo");
        b.manga = Pieza(PrimitiveType.Capsule, b.raiz, manga, "Antebrazo");
        b.puno = Pieza(PrimitiveType.Cylinder, b.raiz, puno, "Puno");
        b.muneca = Pieza(PrimitiveType.Capsule, b.raiz, piel, "Muneca");

        // Mano empunada: un bloque redondeado con los nudillos y el pulgar
        b.mano = new GameObject("Mano").transform;
        b.mano.SetParent(b.raiz, false);
        Transform palma = Pieza(PrimitiveType.Cube, b.mano, piel, "Palma");
        palma.localScale = new Vector3(0.068f, 0.082f, 0.085f);
        palma.localPosition = new Vector3(0f, -0.004f, -0.005f);
        Transform nudillos = Pieza(PrimitiveType.Capsule, b.mano, piel, "Nudillos");
        nudillos.localScale = new Vector3(0.03f, 0.04f, 0.03f);
        nudillos.localRotation = Quaternion.Euler(90f, 0f, 0f);
        nudillos.localPosition = new Vector3(derecho ? 0.03f : -0.03f, 0f, 0f);
        b.pulgar = Pieza(PrimitiveType.Capsule, b.raiz, piel, "Pulgar");
        b.pulgar.localScale = new Vector3(0.024f, 0.028f, 0.024f);
        return b;
    }

    static Transform Pieza(PrimitiveType forma, Transform padre, Material m, string nombre)
    {
        GameObject g = GameObject.CreatePrimitive(forma);
        g.name = nombre;
        Object.Destroy(g.GetComponent<Collider>());
        g.transform.SetParent(padre, false);
        MeshRenderer r = g.GetComponent<MeshRenderer>();
        r.sharedMaterial = m;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        return g.transform;
    }
}
