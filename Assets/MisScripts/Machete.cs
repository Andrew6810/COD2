using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Unity.FPS.Game;
using Unity.FPS.Gameplay;

// MACHETAZO con la V: un tajo rapido con machete.
//  - De frente hace mucho dano; por la ESPALDA mata de un solo golpe.
//  - Si hay un enemigo cerca al frente, se abalanza un poquito hacia el.
//  - Al jefe le hace dano pero no lo mata de un golpe.
// Lo agrega solo el GestorRondas al jugador.
[DefaultExecutionOrder(-50)]   // antes que los brazos, para que sigan a la camara inclinada
public class Machete : MonoBehaviour
{
    public float danoFrente = 110f;
    public float danoJefe = 60f;
    public float alcance = 2.1f;
    [Tooltip("Descanso despues de cada machetazo antes de poder dar otro")]
    public float espera = 0.35f;

    PlayerCharacterController pj;
    PlayerWeaponsManager armas;
    CharacterController cc;
    Camera cam;
    Transform machete;
    Health miVida;
    AudioSource fuente;
    AudioClip sTajo, sCarne;
    float proximo;
    bool atacando;

    void Start()
    {
        pj = GetComponent<PlayerCharacterController>();
        armas = GetComponent<PlayerWeaponsManager>();
        cc = GetComponent<CharacterController>();
        miVida = GetComponent<Health>();
        cam = pj != null ? pj.PlayerCamera : Camera.main;
        fuente = gameObject.AddComponent<AudioSource>();
        fuente.playOnAwake = false;
        fuente.spatialBlend = 0f;
        sTajo = Sonido("Tajo", 0.28f, t => (Random.value * 2f - 1f) * Mathf.Sin(Mathf.PI * t / 0.28f) * 0.5f, 0.35f);
        sCarne = Sonido("Carne", 0.18f, t => (Mathf.Sin(t * 2f * Mathf.PI * 95f) * 0.8f + (Random.value * 2f - 1f) * 0.4f) * Mathf.Exp(-t * 25f), 0.5f);
        CrearMachete();
    }

    void Update()
    {
        Reposo();
        if (pj == null || pj.IsDead || Keyboard.current == null || atacando) return;
        if (TiendaArmas.AlgunaAbierta || Time.timeScale < 0.01f) return;
        bool sinArmas = BrazosProcedurales.Instancia != null && BrazosProcedurales.Instancia.SinArmas;
        bool clic = sinArmas && UnityEngine.InputSystem.Mouse.current != null && UnityEngine.InputSystem.Mouse.current.leftButton.wasPressedThisFrame;
        if ((Keyboard.current.vKey.wasPressedThisFrame || clic) && Time.time >= proximo)
        {
            proximo = Time.time + espera;
            StartCoroutine(Tajo());
        }
    }

    // Ronda apagon: el machete queda en la mano todo el tiempo (clic o V para tajear)
    float tiempoReposo;
    void Reposo()
    {
        BrazosProcedurales b = BrazosProcedurales.Instancia;
        if (b == null || machete == null || atacando) return;
        if (!b.SinArmas || pj == null || pj.IsDead)
        {
            if (!atacando && machete.gameObject.activeSelf && (b == null || !b.Ocupado)) machete.gameObject.SetActive(false);
            return;
        }
        if (b.Ocupado)
        {
            // Esta lanzando una granada: esconder el machete
            if (machete.gameObject.activeSelf) machete.gameObject.SetActive(false);
            return;
        }
        if (machete.parent != b.AgarreDerecho)
        {
            machete.SetParent(b.AgarreDerecho, false);
            machete.localPosition = new Vector3(0f, 0f, -0.03f);
            machete.localRotation = Quaternion.identity;
            b.PonerCapa(machete);
        }
        if (!machete.gameObject.activeSelf) machete.gameObject.SetActive(true);
        HUDCriollo.ForzarArma("MACHETE", 0.3f);

        // Machete listo, con un vaiven al caminar
        float vel = 0f;
        if (pj != null) { Vector3 v = pj.CharacterVelocity; v.y = 0f; vel = v.magnitude; }
        tiempoReposo += Time.deltaTime * (2f + vel * 1.3f);
        float vaiven = Mathf.Clamp01(vel / 5f);
        Vector3 pos = new Vector3(0.27f + Mathf.Sin(tiempoReposo) * 0.012f * vaiven, -0.28f + Mathf.Abs(Mathf.Cos(tiempoReposo)) * 0.015f * vaiven + Mathf.Sin(Time.time * 1.5f) * 0.004f, 0.4f);
        b.ManoDerecha.localPosition = Vector3.Lerp(b.ManoDerecha.localPosition, pos, 1f - Mathf.Exp(-Time.deltaTime * 12f));
        Quaternion giro = Quaternion.LookRotation(new Vector3(-0.15f, 0.55f, 1f).normalized, new Vector3(0.3f, 0.2f, -0.5f));
        b.ManoDerecha.localRotation = Quaternion.Slerp(b.ManoDerecha.localRotation, giro, 1f - Mathf.Exp(-Time.deltaTime * 12f));
        b.ManoIzquierda.localPosition = new Vector3(-0.3f, -0.65f, 0.2f);
        b.ManoIzquierda.localRotation = b.GiroNatural(false);
    }

    // ---------------------------------------------------------------
    // Animacion: cuadros clave por donde pasa el puno (respecto a la camara:
    // x derecha, y arriba, z al frente) y hacia donde apunta la hoja.
    // El filo se orienta solo hacia donde va el movimiento, y entre cuadros
    // el puno sigue una curva suave (no lineas rectas).
    // ---------------------------------------------------------------

    struct Cuadro
    {
        public float t;
        public Vector3 pos;
        public Vector3 hoja;
        public Cuadro(float t, float x, float y, float z, float hx, float hy, float hz) { this.t = t; pos = new Vector3(x, y, z); hoja = new Vector3(hx, hy, hz).normalized; }
    }

    class Golpe
    {
        public Cuadro[] der, izq;
        public float momentoGolpe, inicioCorte, finCorte, finCombo;
        public float[] giroCamara;   // inclinacion de la camara por cuadro (grados) en los tiempos de "der"
        public bool estocada;
    }

    // Tajo: de arriba a la derecha hasta abajo a la izquierda
    static readonly Golpe tajo = new Golpe
    {
        der = new[]
        {
            new Cuadro(0.00f, 0.32f, -0.62f, 0.20f,   0f, 0.3f, 1f),
            new Cuadro(0.08f, 0.34f, -0.12f, 0.30f,   0.2f, 0.9f, 0.3f),
            new Cuadro(0.16f, 0.38f, 0.06f, 0.14f,    0.3f, 0.6f, -0.8f),   // cargado detras del hombro
            new Cuadro(0.20f, 0.37f, 0.05f, 0.15f,    0.35f, 0.5f, -0.8f),  // aguanta un instante
            new Cuadro(0.25f, 0.12f, -0.08f, 0.44f,   0.1f, 0.3f, 1f),      // pasa por el centro: aqui pega
            new Cuadro(0.30f, -0.12f, -0.30f, 0.38f,  -0.8f, -0.5f, 0.4f),
            new Cuadro(0.38f, -0.16f, -0.40f, 0.30f,  -0.6f, -0.7f, 0.1f),  // termina el recorrido
            new Cuadro(0.56f, 0.25f, -0.66f, 0.20f,   0f, 0.2f, 1f),
        },
        izq = new[]
        {
            new Cuadro(0.00f, -0.30f, -0.62f, 0.20f,  0f, 0.3f, 1f),
            new Cuadro(0.15f, -0.20f, -0.18f, 0.36f,  0.2f, 0.8f, 0.5f),    // se levanta para equilibrar
            new Cuadro(0.27f, -0.27f, -0.36f, 0.24f,  0f, 0.4f, 1f),        // se recoge mientras corta
            new Cuadro(0.42f, -0.30f, -0.64f, 0.20f,  0f, 0.3f, 1f),
            new Cuadro(0.56f, -0.30f, -0.64f, 0.20f,  0f, 0.3f, 1f),
        },
        giroCamara = new[] { 0f, 1.5f, 4f, 4.5f, -2f, -6f, -4f, 0f },
        momentoGolpe = 0.245f, inicioCorte = 0.19f, finCorte = 0.33f, finCombo = 0.36f,
    };

    // Reves: de la izquierda hacia la derecha (sale cuando se encadena otra V)
    static readonly Golpe reves = new Golpe
    {
        der = new[]
        {
            new Cuadro(0.00f, 0.25f, -0.62f, 0.20f,   0f, 0.3f, 1f),
            new Cuadro(0.08f, 0.00f, -0.10f, 0.32f,   -0.4f, 0.7f, 0.4f),
            new Cuadro(0.16f, -0.12f, 0.00f, 0.22f,   -0.9f, 0.3f, -0.3f),  // cargado a la izquierda
            new Cuadro(0.19f, -0.13f, -0.01f, 0.23f,  -0.9f, 0.25f, -0.35f),
            new Cuadro(0.24f, 0.10f, -0.12f, 0.46f,   0f, 0.1f, 1f),
            new Cuadro(0.29f, 0.36f, -0.22f, 0.34f,   0.9f, -0.1f, 0.3f),
            new Cuadro(0.37f, 0.40f, -0.30f, 0.26f,   0.8f, -0.4f, 0f),
            new Cuadro(0.55f, 0.30f, -0.66f, 0.20f,   0f, 0.2f, 1f),
        },
        izq = new[]
        {
            new Cuadro(0.00f, -0.30f, -0.62f, 0.20f,  0f, 0.3f, 1f),
            new Cuadro(0.12f, -0.26f, -0.30f, 0.26f,  0f, 0.5f, 1f),
            new Cuadro(0.26f, -0.22f, -0.20f, 0.38f,  0.2f, 0.8f, 0.5f),
            new Cuadro(0.42f, -0.30f, -0.64f, 0.20f,  0f, 0.3f, 1f),
            new Cuadro(0.55f, -0.30f, -0.64f, 0.20f,  0f, 0.3f, 1f),
        },
        giroCamara = new[] { 0f, -1.5f, -4f, -4.5f, 2f, 6f, 4f, 0f },
        momentoGolpe = 0.235f, inicioCorte = 0.18f, finCorte = 0.32f, finCombo = 0.35f,
    };

    // Estocada por la espalda: echa el machete atras, lo clava, aguanta y lo saca
    static readonly Golpe estocada = new Golpe
    {
        der = new[]
        {
            new Cuadro(0.00f, 0.30f, -0.62f, 0.20f,   0f, 0.2f, 1f),
            new Cuadro(0.10f, 0.22f, -0.20f, 0.12f,   0f, 0.1f, 1f),
            new Cuadro(0.17f, 0.20f, -0.17f, 0.06f,   0f, 0.15f, 1f),       // atras, cargando
            new Cuadro(0.22f, 0.07f, -0.15f, 0.55f,   -0.05f, 0f, 1f),      // clavada
            new Cuadro(0.36f, 0.08f, -0.16f, 0.56f,   -0.05f, 0f, 1f),      // aguanta adentro
            new Cuadro(0.45f, 0.22f, -0.22f, 0.24f,   0f, 0.25f, 1f),       // lo saca
            new Cuadro(0.62f, 0.30f, -0.66f, 0.20f,   0f, 0.2f, 1f),
        },
        izq = new[]
        {
            new Cuadro(0.00f, -0.30f, -0.62f, 0.20f,  0f, 0.3f, 1f),
            new Cuadro(0.12f, -0.14f, -0.18f, 0.46f,  0f, 0.6f, 1f),        // agarra al enemigo
            new Cuadro(0.38f, -0.13f, -0.19f, 0.47f,  0f, 0.6f, 1f),
            new Cuadro(0.50f, -0.30f, -0.64f, 0.20f,  0f, 0.3f, 1f),
            new Cuadro(0.62f, -0.30f, -0.64f, 0.20f,  0f, 0.3f, 1f),
        },
        giroCamara = new[] { 0f, 1f, 2f, -1.5f, -1.5f, 0.5f, 0f },
        momentoGolpe = 0.215f, inicioCorte = 0.17f, finCorte = 0.24f, finCombo = 0.5f, estocada = true,
    };

    float giroCamaraActual;
    TrailRenderer estela;

    IEnumerator Tajo()
    {
        BrazosProcedurales brazos = BrazosProcedurales.Instancia;
        if (brazos == null || !brazos.Empezar(true, true)) yield break;
        atacando = true;

        machete.SetParent(brazos.AgarreDerecho, false);
        machete.localPosition = new Vector3(0f, 0f, -0.03f);
        machete.localRotation = Quaternion.identity;
        brazos.PonerCapa(machete);
        machete.gameObject.SetActive(true);
        if (estela == null) CrearEstela();

        // Un golpe por cada V: se van intercalando tajo y reves
        Golpe golpe = ElegirGolpe();
        yield return StartCoroutine(Animar(brazos, golpe, false, r => { }));

        estela.emitting = false;
        estela.Clear();
        if (!brazos.SinArmas) machete.gameObject.SetActive(false);
        giroCamaraActual = 0f;
        brazos.Terminar();
        proximo = Time.time + espera;   // no se puede spamear
        atacando = false;
    }

    bool tocaReves;
    float ultimoGolpe = -10f;

    Golpe ElegirGolpe()
    {
        Health h = BuscarObjetivo(out _, alcance + 0.6f);
        if (h != null && h.GetComponent<JefeColoso>() == null && PorLaEspalda(h)) return estocada;
        if (Time.time - ultimoGolpe > 1.5f) tocaReves = false;   // tras un rato vuelve a empezar con el tajo
        ultimoGolpe = Time.time;
        Golpe g = tocaReves ? reves : tajo;
        tocaReves = !tocaReves;
        return g;
    }

    bool PorLaEspalda(Health h)
    {
        Vector3 desdeMi = h.transform.position - transform.position; desdeMi.y = 0f;
        return Vector3.Dot(h.transform.forward, desdeMi.normalized) > 0.4f;
    }

    IEnumerator Animar(BrazosProcedurales brazos, Golpe g, bool encadenado, System.Action<bool> fin)
    {
        Transform mano = brazos.ManoDerecha;
        Transform izq = brazos.ManoIzquierda;
        Cuadro[] der = (Cuadro[])g.der.Clone();
        Cuadro[] iz = (Cuadro[])g.izq.Clone();
        float saltar = 0f;
        if (!encadenado && brazos.SinArmas)
        {
            // Arrancar desde donde esta el machete en la mano (no desde abajo)
            der[0] = new Cuadro(0f, mano.localPosition.x, mano.localPosition.y, mano.localPosition.z, 0f, 0f, 1f) { hoja = mano.localRotation * Vector3.forward };
        }
        if (encadenado)
        {
            // Empezar desde donde quedo el puno, saltandose el "sacar el machete"
            saltar = der[1].t;
            der[1] = new Cuadro(der[1].t, mano.localPosition.x, mano.localPosition.y, mano.localPosition.z, 0f, 0f, 1f) { hoja = mano.localRotation * Vector3.forward };
        }
        float duracion = der[der.Length - 1].t;

        Health objetivo = BuscarObjetivo(out Vector3 posObjetivo, 3.2f);
        bool pego = false, sono = false;
        Vector3 arribaAnterior = Vector3.up;
        float t = saltar;
        float t0 = Time.time - saltar;
        while (t < duracion)
        {
            t = Time.time - t0;

            // Mano derecha con el machete
            Muestra(der, t, out Vector3 pos, out Vector3 hoja, out Vector3 velocidad);
            mano.localPosition = pos;
            Vector3 arriba;
            if (g.estocada || velocidad.magnitude < 0.4f) arriba = arribaAnterior;
            else arriba = -velocidad.normalized;   // el lomo va atras: el filo adelante
            arriba = Vector3.ProjectOnPlane(arriba, hoja);
            if (arriba.sqrMagnitude < 0.0001f) arriba = arribaAnterior;
            arribaAnterior = Vector3.Slerp(arribaAnterior, arriba.normalized, 1f - Mathf.Exp(-Time.deltaTime * 30f));
            mano.localRotation = Quaternion.LookRotation(hoja, arribaAnterior);

            // Mano izquierda
            Muestra(iz, t, out Vector3 posI, out Vector3 dirI, out _);
            izq.localPosition = posI;
            izq.localRotation = brazos.GiroNatural(false);   // giro comodo: la muneca no se tuerce

            // Camara: se inclina con el cuerpo
            giroCamaraActual = GiroEn(g, der, t);

            // Estela de la hoja solo mientras corta
            estela.emitting = t >= g.inicioCorte && t <= g.finCorte;

            if (!sono && t >= g.inicioCorte - 0.02f) { sono = true; fuente.pitch = Random.Range(0.92f, 1.1f); fuente.PlayOneShot(sTajo, 0.85f); }

            // Abalanzarse hacia el enemigo mas cercano al frente
            if (objetivo != null && t < g.momentoGolpe && cc != null)
            {
                Vector3 hacia = posObjetivo - transform.position; hacia.y = 0f;
                if (hacia.magnitude > 1.3f) cc.Move(hacia.normalized * 7f * Time.deltaTime);
            }
            if (!pego && t >= g.momentoGolpe)
            {
                pego = true;
                if (Golpear(g.estocada)) yield return StartCoroutine(Congelar(g.estocada ? 0.09f : 0.055f));
            }
            yield return null;
        }
        fuente.pitch = 1f;
        fin(false);
    }

    // Un instante casi congelado al pegar: hace que el golpe se sienta pesado
    IEnumerator Congelar(float segundos)
    {
        if (Time.timeScale < 0.99f) yield break;
        Time.timeScale = 0.04f;
        float fin = Time.unscaledTime + segundos;
        while (Time.unscaledTime < fin && Time.timeScale > 0.01f) yield return null;
        if (Time.timeScale > 0.01f) Time.timeScale = 1f;
    }

    // Curva suave (Catmull-Rom) que pasa por todos los cuadros
    static void Muestra(Cuadro[] c, float t, out Vector3 pos, out Vector3 hoja, out Vector3 velocidad)
    {
        int i = 0;
        while (i < c.Length - 2 && t > c[i + 1].t) i++;
        Cuadro a = c[Mathf.Max(0, i - 1)], b = c[i], d = c[Mathf.Min(c.Length - 1, i + 1)], e = c[Mathf.Min(c.Length - 1, i + 2)];
        float largo = Mathf.Max(0.0001f, d.t - b.t);
        float u = Mathf.Clamp01((t - b.t) / largo);
        pos = CatmullRom(a.pos, b.pos, d.pos, e.pos, u);
        Vector3 sig = CatmullRom(a.pos, b.pos, d.pos, e.pos, Mathf.Min(1f, u + 0.02f));
        Vector3 ant = CatmullRom(a.pos, b.pos, d.pos, e.pos, Mathf.Max(0f, u - 0.02f));
        velocidad = (sig - ant) / (largo * Mathf.Max(0.001f, Mathf.Min(1f, u + 0.02f) - Mathf.Max(0f, u - 0.02f)));
        float k = u * u * (3f - 2f * u);
        hoja = Vector3.Slerp(b.hoja, d.hoja, k).normalized;
        if (hoja.sqrMagnitude < 0.001f) hoja = Vector3.forward;
    }

    static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
    {
        float t2 = t * t, t3 = t2 * t;
        return 0.5f * (2f * p1 + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
    }

    static float GiroEn(Golpe g, Cuadro[] c, float t)
    {
        int i = 0;
        while (i < c.Length - 2 && t > c[i + 1].t) i++;
        float u = Mathf.Clamp01((t - c[i].t) / Mathf.Max(0.0001f, c[i + 1].t - c[i].t));
        u = u * u * (3f - 2f * u);
        return Mathf.Lerp(g.giroCamara[i], g.giroCamara[Mathf.Min(g.giroCamara.Length - 1, i + 1)], u);
    }

    void LateUpdate()
    {
        // Inclinar la camara un poquito con el golpe (la plantilla la endereza cada cuadro)
        if (cam != null && Mathf.Abs(giroCamaraActual) > 0.01f)
            cam.transform.localRotation *= Quaternion.Euler(0f, 0f, giroCamaraActual);
    }

    void CrearEstela()
    {
        GameObject punta = new GameObject("PuntaMachete");
        punta.transform.SetParent(machete, false);
        punta.transform.localPosition = new Vector3(0f, 0.005f, 0.58f);
        punta.layer = machete.gameObject.layer;
        estela = punta.AddComponent<TrailRenderer>();
        estela.time = 0.09f;
        estela.minVertexDistance = 0.01f;
        estela.widthCurve = new AnimationCurve(new Keyframe(0f, 0.09f), new Keyframe(1f, 0f));
        estela.material = new Material(Shader.Find("Sprites/Default"));
        Gradient gr = new Gradient();
        gr.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.8f, 0.85f, 0.9f), 1f) },
                   new[] { new GradientAlphaKey(0.45f, 0f), new GradientAlphaKey(0f, 1f) });
        estela.colorGradient = gr;
        estela.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        estela.receiveShadows = false;
        estela.emitting = false;
    }

    bool Golpear(bool esEstocada)
    {
        Health h = BuscarObjetivo(out Vector3 pos, alcance);
        if (h == null) return false;

        Damageable d = null;
        foreach (Damageable x in h.GetComponentsInChildren<Damageable>()) { if (!ZonasDano.EsCabeza(x.GetComponent<Collider>())) { d = x; break; } }
        if (d == null) d = h.GetComponentInChildren<Damageable>();
        if (d == null) return false;

        bool esJefe = h.GetComponent<JefeColoso>() != null;
        bool porLaEspalda = PorLaEspalda(h);

        float dano = esJefe ? danoJefe : (porLaEspalda || esEstocada ? h.CurrentHealth + 50f : danoFrente);
        HUDCriollo.ForzarArma("MACHETE", 0.3f);
        d.InflictDamage(dano, false, gameObject);

        fuente.PlayOneShot(sCarne, 1f);
        Sensaciones.Sacudir(porLaEspalda || esEstocada ? 0.8f : 0.5f);
        if (h.CurrentHealth <= 0f) Estadisticas.Machetazos++;
        return true;
    }

    // El enemigo vivo mas cercano que este al frente
    Health BuscarObjetivo(out Vector3 posicion, float distancia)
    {
        posicion = Vector3.zero;
        if (cam == null) return null;
        Vector3 frente = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;
        Health mejor = null;
        float mejorPuntaje = float.MaxValue;
        HashSet<Health> vistos = new HashSet<Health>();
        foreach (Collider c in Physics.OverlapSphere(transform.position + Vector3.up * 1f + frente * distancia * 0.5f, distancia * 0.75f, ~0, QueryTriggerInteraction.Collide))
        {
            Damageable d = c.GetComponent<Damageable>();
            if (d == null || d.Health == null || d.Health == miVida || d.Health.CurrentHealth <= 0f) continue;
            if (!vistos.Add(d.Health)) continue;
            Vector3 hacia = d.Health.transform.position - transform.position; hacia.y = 0f;
            float dist = hacia.magnitude;
            if (dist > distancia + 0.4f) continue;
            float frontal = Vector3.Dot(frente, hacia.normalized);
            if (frontal < 0.45f) continue;
            float puntaje = dist - frontal * 1.5f;
            if (puntaje < mejorPuntaje) { mejorPuntaje = puntaje; mejor = d.Health; posicion = d.Health.transform.position; }
        }
        return mejor;
    }

    // Machete hecho por codigo: hoja curva de metal y cacha negra
    void CrearMachete()
    {
        GameObject raiz = new GameObject("MacheteJugador");
        raiz.transform.SetParent(cam != null ? cam.transform : transform, false);
        machete = raiz.transform;

        Shader s = Shader.Find("Universal Render Pipeline/Lit");
        Material metal = new Material(s);
        metal.SetColor("_BaseColor", new Color(0.72f, 0.74f, 0.76f));
        metal.SetFloat("_Metallic", 0.9f);
        metal.SetFloat("_Smoothness", 0.65f);
        Material cacha = new Material(s);
        cacha.SetColor("_BaseColor", new Color(0.08f, 0.06f, 0.05f));
        cacha.SetFloat("_Smoothness", 0.3f);

        // Hoja: se ensancha hacia la punta (como un machete de verdad)
        Mesh hoja = new Mesh { name = "Hoja" };
        Vector3[] v =
        {
            new Vector3(0, -0.012f, 0), new Vector3(0, 0.022f, 0),
            new Vector3(0, -0.02f, 0.35f), new Vector3(0, 0.03f, 0.35f),
            new Vector3(0, -0.025f, 0.5f), new Vector3(0, 0.02f, 0.53f)
        };
        Vector3[] v2 = new Vector3[12];
        for (int i = 0; i < 6; i++) { v2[i] = v[i] + Vector3.right * 0.002f; v2[i + 6] = v[i] - Vector3.right * 0.002f; }
        hoja.vertices = v2;
        int[] caras = { 0, 1, 3, 0, 3, 2, 2, 3, 5, 2, 5, 4, 6, 9, 7, 6, 8, 9, 8, 11, 9, 8, 10, 11, 1, 7, 9, 1, 9, 3, 3, 9, 11, 3, 11, 5 };
        // Por las dos caras, para que se vea desde cualquier angulo
        int[] dobles = new int[caras.Length * 2];
        for (int i = 0; i < caras.Length; i += 3)
        {
            dobles[i] = caras[i]; dobles[i + 1] = caras[i + 1]; dobles[i + 2] = caras[i + 2];
            dobles[caras.Length + i] = caras[i]; dobles[caras.Length + i + 1] = caras[i + 2]; dobles[caras.Length + i + 2] = caras[i + 1];
        }
        hoja.triangles = dobles;
        hoja.RecalculateNormals();
        hoja.RecalculateBounds();
        GameObject h = new GameObject("Hoja");
        h.transform.SetParent(machete, false);
        h.transform.localPosition = new Vector3(0f, 0f, 0.09f);
        h.AddComponent<MeshFilter>().sharedMesh = hoja;
        h.AddComponent<MeshRenderer>().sharedMaterial = metal;

        GameObject m = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Destroy(m.GetComponent<Collider>());
        m.name = "Cacha";
        m.transform.SetParent(machete, false);
        m.transform.localScale = new Vector3(0.025f, 0.035f, 0.12f);
        m.transform.localPosition = new Vector3(0f, 0.004f, 0.03f);
        m.GetComponent<MeshRenderer>().sharedMaterial = cacha;

        foreach (Renderer r in machete.GetComponentsInChildren<Renderer>())
        {
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }
        raiz.SetActive(false);
    }

    delegate float Onda(float t);

    static AudioClip Sonido(string nombre, float duracion, Onda onda, float suavizado)
    {
        const int hz = 44100;
        int n = Mathf.CeilToInt(duracion * hz);
        float[] d = new float[n];
        float f = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)hz;
            f = Mathf.Lerp(f, onda(t), suavizado);
            d[i] = f * Mathf.Clamp01((duracion - t) / 0.01f);
        }
        AudioClip c = AudioClip.Create(nombre, n, 1, hz, false);
        c.SetData(d, 0);
        return c;
    }
}
