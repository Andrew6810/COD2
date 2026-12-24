using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using TMPro;
using Unity.FPS.Gameplay;

// CINEMATICA INICIAL en primera persona: el protagonista va subiendo el cerro
// de Monserrate a pie (por los senderos y escaleras) hasta llegar a la plaza.
// En el camino mira la ciudad, la iglesia y la plaza; se oyen los pasos, la
// respiracion, el viento y las campanas. Al llegar, la camara queda justo en
// los ojos del jugador y arranca la ronda 1.
// Se salta con ESPACIO, ENTER, ESC o clic. Sale una sola vez por partida.
// La agrega el GestorRondas (casilla "Cinematica Inicial").
public class CinematicaInicial : MonoBehaviour
{
    public static bool Corriendo { get; private set; }
    static bool yaSeVio;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reiniciar() { Corriendo = false; yaSeVio = false; CuerpoProtagonista.Cinematico = false; CuerpoProtagonista.ArmaDescanso = 0f; }

    [Header("Caminata")]
    public float velocidad = 1.55f;        // metros por segundo (caminata firme, imponente)
    public float largoMaximo = 55f;         // metros de camino que se ven (unos 26 segundos)
    public float largoMinimo = 22f;
    public float alturaOjos = 1.62f;

    Camera cam, camJugador;
    PlayerCharacterController pj;
    readonly List<Behaviour> apagados = new List<Behaviour>();
    readonly List<Canvas> canvasEscondidos = new List<Canvas>();
    Canvas miCanvas;
    RectTransform franjaArriba, franjaAbajo;
    Image negro;
    TextMeshProUGUI titulo, subtitulo, saltar;
    AudioSource viento, efectos, pasos;
    bool saltando;

    // Camino (puntos cada 25 cm, ya suavizados, a la altura de los ojos)
    readonly List<Vector3> camino = new List<Vector3>();
    readonly List<float> distancias = new List<float>();
    float largo;

    // Miradas en el camino
    struct Mirada { public float desde, hasta; public Vector3 punto; public bool usarDireccion; public Vector3 direccion; }
    readonly List<Mirada> miradas = new List<Mirada>();

    void Awake()
    {
        if (yaSeVio) { enabled = false; return; }
        Corriendo = true;   // en Awake, para que el GestorRondas espere desde el primer cuadro
    }

    void OnDestroy()
    {
        if (Corriendo) Terminar();
    }

    [Header("Final: tirar el seguro y apuntar")]
    [Tooltip("Animacion del arma para cargarla (tirar del cerrojo). Ej: draw, reloadFull")]
    public string animacionCerrojo = "draw";
    [Tooltip("Desde que parte de esa animacion arranca (0 = inicio, 0.6 = desde el 60%)")]
    [Range(0f, 0.95f)] public float inicioCerrojo = 0f;
    [Tooltip("Momentos (0 a 1 de la animacion) en que suenan los clics del cerrojo")]
    public float clicJalar = 0.45f, clicSoltar = 0.62f;

    // Estado del jugador para devolverlo al terminar
    Vector3 posInicio;
    Quaternion rotInicio, camLocalInicio;
    CharacterController cc;
    bool ccEstaba, jugadorMovido;
    BrazosAnimados brazos;
    float pitchCam;
    float pisoSuave; bool pisoListo;

    IEnumerator Start()
    {
        if (yaSeVio) yield break;
        yaSeVio = true;
        yield return null;   // que el jugador y el HUD terminen de arrancar
        yield return null;

        pj = FindAnyObjectByType<PlayerCharacterController>();
        if (pj == null || pj.PlayerCamera == null) { Terminar(); yield break; }
        camJugador = pj.PlayerCamera;
        posInicio = pj.transform.position;
        rotInicio = pj.transform.rotation;
        camLocalInicio = camJugador.transform.localRotation;

        if (!ArmarCamino()) { Debug.LogWarning("[COD2] Cinematica: no encontre camino para subir. Se salta."); Terminar(); yield break; }
        Preparar();
        ArmarMiradas();
        CuerpoProtagonista.Cinematico = true;
        CuerpoProtagonista.ArmaDescanso = 1f;   // sube con el fusil en descanso

        // Esperar a que el arma este en la mano (para que el protagonista la cargue)
        float espera = 0f;
        while (BrazosAnimados.Activo == null && espera < 1.5f) { espera += Time.deltaTime; yield return null; }
        brazos = BrazosAnimados.Activo;

        // Con la pantalla en negro: que termine de sacar el arma y el fusil quede en descanso en sus manos
        // (si no, los primeros segundos el fusil se veia flotando mientras se acomodaba)
        CuerpoProtagonista.AcomodarHasta = Time.time + 1.2f;
        if (brazos != null) { brazos.ReproducirAccion("idle"); brazos.SostenerAccion(1.2f); }
        float quieto = 0f;
        while (quieto < 1.2f && !saltando)
        {
            quieto += Time.deltaTime;
            MoverJugador(Muestra(0f) - Vector3.up * alturaOjos, Tangente(0f), 0f, Vector3.zero);
            cam.transform.SetPositionAndRotation(Muestra(0f) + Tangente(0f) * 4f + Vector3.up * 0.2f, Quaternion.LookRotation(-Tangente(0f)));
            negro.color = Color.black;
            yield return null;
        }

        negro.color = Color.black;
        float duracion = largo / velocidad;
        float t = 0f;
        float fase = 0f, faseAnterior = 0f;
        bool tituloPuesto = false, campanas = false, enPrimera = false;
        Quaternion rotMirada = Quaternion.LookRotation(Tangente(0f), Vector3.up);
        Vector3 camPosSuave = Vector3.zero; Quaternion camRotSuave = Quaternion.identity; bool camLista = false;
        Vector3 posAnterior = Muestra(0f) - Vector3.up * alturaOjos;
        MoverJugador(posAnterior, Tangente(0f), 0f, Vector3.zero);

        // 1) Subiendo: primero se ve al protagonista desde afuera (de frente y luego por la espalda),
        //    despues la camara entra a sus ojos y se ven sus manos con el arma.
        while (t < duracion && !saltando)
        {
            t += Time.deltaTime;
            float acel = Mathf.Clamp01(t / 1.5f) * Mathf.Clamp01((duracion - t) / 1.2f + 0.35f);
            float s = Mathf.Min(largo, DistanciaEn(t, duracion));
            float k = s / largo;

            Vector3 ojos = Muestra(s);
            Vector3 piso = ojos - Vector3.up * alturaOjos;
            Vector3 frente = Tangente(s);
            Vector3 lado = Vector3.Cross(Vector3.up, frente).normalized;
            Vector3 vel = Time.deltaTime > 0f ? (piso - posAnterior) / Time.deltaTime : Vector3.zero;
            posAnterior = piso;

            // Hacia donde mira el protagonista (adelante, un poco al piso en las escaleras, y las miradas)
            Vector3 adelante = Muestra(Mathf.Min(largo, s + 2.5f)) - ojos;
            float pendiente = Mathf.Clamp(Mathf.Atan2(adelante.y, new Vector2(adelante.x, adelante.z).magnitude) * Mathf.Rad2Deg, -20f, 25f);
            Quaternion objetivo = Quaternion.LookRotation(frente, Vector3.up) * Quaternion.Euler(-pendiente * 0.55f + 8f, 0f, 0f);
            if (k > 0.66f)
                foreach (Mirada m in miradas)
                {
                    float w = Peso(k, m.desde, m.hasta);
                    if (w <= 0f) continue;
                    Vector3 dir = m.usarDireccion ? m.direccion : (m.punto - ojos);
                    if (dir.sqrMagnitude < 0.01f) continue;
                    objetivo = Quaternion.Slerp(objetivo, Quaternion.LookRotation(dir.normalized, Vector3.up), w * 0.8f);
                }
            rotMirada = Quaternion.Slerp(rotMirada, objetivo, 1f - Mathf.Exp(-Time.deltaTime * 3.5f));
            MoverJugador(piso, rotMirada * Vector3.forward, 0f, vel);

            // Pasos
            fase += Time.deltaTime * velocidad * 2.3f * acel;
            if (Mathf.Floor(fase / Mathf.PI) != Mathf.Floor(faseAnterior / Mathf.PI) && acel > 0.3f)
                pasos.PlayOneShot(Paso(), Random.Range(0.45f, 0.7f));
            faseAnterior = fase;

            // --- Camara ---
            Vector3 pecho = piso + Vector3.up * 1.3f;
            // Toma A: de frente, unos metros adelante en el camino, mirandolo venir
            Vector3 adelanteCam = Muestra(Mathf.Min(largo, s + 4.2f)) - Vector3.up * alturaOjos;
            Vector3 posA = adelanteCam + lado * 1.6f + Vector3.up * 1.35f;
            Quaternion rotA = Quaternion.LookRotation(pecho + Vector3.up * 0.15f - posA, Vector3.up);
            // Toma B: por encima del hombro derecho, siguiendolo
            Vector3 posB = piso - frente * 2.4f + lado * 0.75f + Vector3.up * 1.85f;
            Vector3 miraB = piso + frente * 7f + Vector3.up * 1.2f;
            Quaternion rotB = Quaternion.LookRotation(miraB - posB, Vector3.up);
            // Toma C: entrar a los ojos
            Vector3 posC = camJugador.transform.position;
            Quaternion rotC = camJugador.transform.rotation;

            Vector3 pos; Quaternion rot;
            float ab = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.30f, 0.40f, k));
            pos = Vector3.Lerp(posA, posB, ab);
            rot = Quaternion.Slerp(rotA, rotB, ab);
            float bc = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.58f, 0.66f, k));
            pos = Vector3.Lerp(pos, posC, bc);
            rot = Quaternion.Slerp(rot, rotC, bc);
            if (!camLista) { camPosSuave = pos; camRotSuave = rot; camLista = true; }
            float suave = bc > 0.9f ? 1f : 1f - Mathf.Exp(-Time.deltaTime * 6f);
            camPosSuave = Vector3.Lerp(camPosSuave, pos, suave);
            camRotSuave = Quaternion.Slerp(camRotSuave, rot, suave);
            cam.transform.SetPositionAndRotation(camPosSuave, camRotSuave);

            // Ya en los ojos: pasar a la camara de verdad (con los brazos y el arma de primera persona)
            if (!enPrimera && k >= 0.66f) { enPrimera = true; UsarCamaraJugador(true); }

            if (Random.value < Time.deltaTime * 0.35f) efectos.PlayOneShot(Respiro(), 0.35f);
            if (!tituloPuesto && k > 0.06f)
            {
                tituloPuesto = true;
                StartCoroutine(Titulo("CERRO DE MONSERRATE", "Bogota  -  3.152 metros sobre el nivel del mar", false, 5.5f));
            }
            if (!campanas && k > 0.42f) { campanas = true; efectos.PlayOneShot(Campanas(), 0.75f); }

            negro.color = new Color(0f, 0f, 0f, Mathf.Clamp01(1f - t / 2f));
            Franjas(Mathf.Clamp01(t / 1.5f));
            yield return null;
        }
        if (!enPrimera && !saltando) { enPrimera = true; UsarCamaraJugador(true); }

        // 2) Llegando: se para, voltea hacia la plaza, carga el arma y se pone a apuntar
        if (!saltando)
        {
            StartCoroutine(Titulo("CACHACOS vs COSTEÑOS", "Defiende el cerro. Ya vienen por la plaza.", true, 4.2f));
            Quaternion r0 = Quaternion.LookRotation(pj.transform.forward, Vector3.up);
            float p0 = pitchCam;
            float pitchFin = camLocalInicio.eulerAngles.x; if (pitchFin > 180f) pitchFin -= 360f;
            float u = 0f;
            while (u < 1f && !saltando)
            {
                u += Time.deltaTime / 1.1f;
                float m = Mathf.SmoothStep(0f, 1f, u);
                Quaternion r = Quaternion.Slerp(r0, rotInicio, m);
                MoverJugador(posInicio, r * Vector3.forward, Mathf.Lerp(p0, pitchFin + 4f, m), Vector3.zero);
                Franjas(1f - m * 0.5f);
                yield return null;
            }

            // Tirar del cerrojo (el fusil sube de la posicion de descanso)
            CuerpoProtagonista.ArmaDescanso = 0f;
            if (brazos != null && !saltando)
            {
                float dur = brazos.ReproducirAccion(animacionCerrojo, inicioCerrojo);
                if (dur > 0f)
                {
                    float total = dur;
                    bool c1 = false, c2 = false;
                    float e = 0f;
                    while (e < total && !saltando)
                    {
                        e += Time.deltaTime;
                        float n01 = inicioCerrojo + (1f - inicioCerrojo) * (e / total);
                        if (!c1 && n01 >= clicJalar) { c1 = true; efectos.PlayOneShot(Clic(true), 0.9f); }
                        if (!c2 && n01 >= clicSoltar) { c2 = true; efectos.PlayOneShot(Clic(false), 1f); }
                        MoverJugador(posInicio, rotInicio * Vector3.forward, Mathf.Lerp(pitchFin + 4f, pitchFin, e / total), Vector3.zero);
                        yield return null;
                    }
                }
            }

            // A posicion de disparo: subir el arma a la mira y acercar un poco la vista
            if (brazos != null && !saltando)
            {
                float dAim = brazos.ReproducirAccion("aimStart");
                float fov0 = camJugador.fieldOfView;
                float e = 0f, totalAim = Mathf.Max(0.35f, dAim) + 0.9f;
                bool sostener = false;
                while (e < totalAim && !saltando)
                {
                    e += Time.deltaTime;
                    if (!sostener && e >= dAim) { sostener = true; brazos.ReproducirAccion("aimIdle"); brazos.SostenerAccion(5f); }
                    camJugador.fieldOfView = Mathf.Lerp(fov0, fov0 * 0.82f, Mathf.SmoothStep(0f, 1f, e / Mathf.Max(0.3f, dAim)));
                    Franjas(0.5f - 0.5f * Mathf.Clamp01(e / totalAim));
                    MoverJugador(posInicio, rotInicio * Vector3.forward, pitchFin, Vector3.zero);
                    yield return null;
                }
                // Bajar de la mira y arrancar
                float dEnd = brazos.ReproducirAccion("aimEnd");
                e = 0f;
                while (e < Mathf.Max(0.25f, dEnd) && !saltando)
                {
                    e += Time.deltaTime;
                    camJugador.fieldOfView = Mathf.Lerp(fov0 * 0.82f, fov0, e / Mathf.Max(0.25f, dEnd));
                    yield return null;
                }
                camJugador.fieldOfView = fov0;
            }
        }

        if (saltando)
        {
            float a = negro.color.a;
            while (a < 1f) { a += Time.unscaledDeltaTime / 0.25f; negro.color = new Color(0f, 0f, 0f, a); yield return null; }
            Terminar();
            while (a > 0f) { a -= Time.unscaledDeltaTime / 0.4f; negro.color = new Color(0f, 0f, 0f, a); yield return null; }
        }
        else Terminar();

        float v = viento != null ? viento.volume : 0f;
        while (v > 0f && viento != null) { v -= Time.deltaTime * 0.3f; viento.volume = v; yield return null; }
        if (miCanvas != null) Destroy(miCanvas.gameObject);
        if (cam != null) Destroy(cam.gameObject);
        Destroy(this);
    }

    // Pone al jugador (y su cuerpo) en el camino: posicion en el piso, mirando hacia 'dir'
    void MoverJugador(Vector3 piso, Vector3 dir, float pitchExtra, Vector3 vel)
    {
        if (pj == null) return;
        jugadorMovido = true;
        Vector3 plano = new Vector3(dir.x, 0f, dir.z);
        if (plano.sqrMagnitude < 1e-6f) plano = pj.transform.forward;
        // Pararlo sobre el piso de verdad (el camino viene suavizado y en las escaleras quedaba por
        // debajo del suelo: las piernas se doblaban como si fuera agachado)
        float yPiso = piso.y;
        RaycastHit[] hs = Physics.RaycastAll(piso + Vector3.up * 1.2f, Vector3.down, 2.6f, ~0, QueryTriggerInteraction.Ignore);
        float mejor = float.MaxValue;
        foreach (RaycastHit h in hs)
        {
            if (h.collider == null || h.collider.transform.IsChildOf(pj.transform)) continue;
            if (h.distance < mejor) { mejor = h.distance; yPiso = h.point.y; }
        }
        if (!pisoListo) { pisoSuave = yPiso; pisoListo = true; }
        // Sube rapido (escalones) y baja un poquito mas suave
        pisoSuave = yPiso > pisoSuave ? Mathf.Lerp(pisoSuave, yPiso, 1f - Mathf.Exp(-Time.deltaTime * 18f)) : Mathf.Lerp(pisoSuave, yPiso, 1f - Mathf.Exp(-Time.deltaTime * 10f));
        piso.y = pisoSuave;
        pj.transform.SetPositionAndRotation(piso, Quaternion.LookRotation(plano.normalized, Vector3.up));
        // Arriba/abajo va en la camara (como lo hace el juego)
        float pitch = -Mathf.Asin(Mathf.Clamp(dir.normalized.y, -1f, 1f)) * Mathf.Rad2Deg + pitchExtra;
        pitchCam = pitch;
        camJugador.transform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        Vector3 v = vel; v.y = 0f;
        pj.CharacterVelocity = v;
    }

    void UsarCamaraJugador(bool si)
    {
        PlayerWeaponsManager armas = pj != null ? pj.GetComponent<PlayerWeaponsManager>() : null;
        if (si)
        {
            if (cam != null) cam.enabled = false;
            if (camJugador != null) { camJugador.enabled = true; apagados.Remove(camJugador); }
            if (armas != null && armas.WeaponCamera != null) { armas.WeaponCamera.enabled = true; apagados.Remove(armas.WeaponCamera); }
        }
    }

    static AudioClip sClicJalar, sClicSoltar;
    static AudioClip Clic(bool jalar)
    {
        if (jalar && sClicJalar != null) return sClicJalar;
        if (!jalar && sClicSoltar != null) return sClicSoltar;
        const int hz = 44100;
        int n = (int)(hz * (jalar ? 0.22f : 0.18f));
        float[] d = new float[n];
        System.Random r = new System.Random(jalar ? 11 : 23);
        // Clic metalico + deslizamiento
        for (int i = 0; i < n; i++)
        {
            float tt = i / (float)hz;
            float ruido = (float)(r.NextDouble() * 2.0 - 1.0);
            float golpe = Mathf.Exp(-tt * 70f) * (Mathf.Sin(tt * 2f * Mathf.PI * (jalar ? 2300f : 3100f)) * 0.7f + ruido * 0.5f);
            float roce = jalar ? Mathf.Exp(-Mathf.Abs(tt - 0.08f) * 40f) * ruido * 0.25f : 0f;
            float golpe2 = !jalar && tt > 0.05f ? Mathf.Exp(-(tt - 0.05f) * 60f) * (Mathf.Sin(tt * 2f * Mathf.PI * 1700f) * 0.6f + ruido * 0.4f) : 0f;
            d[i] = Mathf.Clamp(golpe + roce + golpe2, -1f, 1f) * 0.8f;
        }
        AudioClip c = AudioClip.Create(jalar ? "CerrojoJalar" : "CerrojoSoltar", n, 1, hz, false);
        c.SetData(d, 0);
        if (jalar) sClicJalar = c; else sClicSoltar = c;
        return c;
    }

    void Update()
    {
        if (!Corriendo || saltando) return;
        bool tecla = Keyboard.current != null && (Keyboard.current.spaceKey.wasPressedThisFrame || Keyboard.current.enterKey.wasPressedThisFrame || Keyboard.current.escapeKey.wasPressedThisFrame);
        bool clic = Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
        if (tecla || clic) saltando = true;

        // El HUD se crea en sus Start: esconderlo mientras dure
        foreach (Canvas c in FindObjectsByType<Canvas>())
            if (c != miCanvas && c.enabled && c.renderMode == RenderMode.ScreenSpaceOverlay && c.isRootCanvas) { c.enabled = false; canvasEscondidos.Add(c); }
    }

    static float Peso(float k, float desde, float hasta)
    {
        if (k <= desde || k >= hasta) return 0f;
        float medio = (hasta - desde);
        float entrada = Mathf.Clamp01((k - desde) / (medio * 0.3f));
        float salida = Mathf.Clamp01((hasta - k) / (medio * 0.3f));
        float w = Mathf.Min(entrada, salida);
        return w * w * (3f - 2f * w);
    }

    float DistanciaEn(float t, float duracion)
    {
        // Avanza a velocidad constante, con arranque y frenada suaves
        float arranque = 1.5f, frenada = 1.2f;
        float vmax = largo / Mathf.Max(0.1f, duracion - arranque * 0.5f - frenada * 0.5f);
        if (t < arranque) return 0.5f * vmax * t * t / arranque;
        float d1 = 0.5f * vmax * arranque;
        float tFren = duracion - frenada;
        if (t < tFren) return d1 + vmax * (t - arranque);
        float d2 = d1 + vmax * (tFren - arranque);
        float u = Mathf.Min(t - tFren, frenada);
        return d2 + vmax * u - 0.5f * vmax * u * u / frenada;
    }

    // ---------------------------------------------------------------
    // El camino de subida
    // ---------------------------------------------------------------

    bool ArmarCamino()
    {
        Vector3 fin = pj.transform.position;
        if (!NavMesh.SamplePosition(fin, out NavMeshHit hf, 3f, NavMesh.AllAreas)) return false;
        fin = hf.position;

        // Candidatos de inicio: los puntos donde salen los costenos y puntos al azar del mapa
        List<Vector3> candidatos = new List<Vector3>();
        GestorRondas g = GetComponent<GestorRondas>();
        if (g != null && g.puntosAparicion != null)
            foreach (Transform p in g.puntosAparicion) if (p != null) candidatos.Add(p.position);
        for (int i = 0; i < 40; i++)
        {
            Vector2 r = Random.insideUnitCircle * 90f;
            candidatos.Add(fin + new Vector3(r.x, 0f, r.y));
        }

        NavMeshPath ruta = new NavMeshPath();
        Vector3[] mejor = null;
        float mejorPuntaje = float.MinValue;
        foreach (Vector3 c in candidatos)
        {
            if (!NavMesh.SamplePosition(c, out NavMeshHit hc, 6f, NavMesh.AllAreas)) continue;
            if (!NavMesh.CalculatePath(hc.position, fin, NavMesh.AllAreas, ruta) || ruta.status != NavMeshPathStatus.PathComplete) continue;
            float l = 0f;
            for (int i = 1; i < ruta.corners.Length; i++) l += Vector3.Distance(ruta.corners[i - 1], ruta.corners[i]);
            if (l < largoMinimo) continue;
            // Lo que importa: que sea de subida (empezar mas abajo) y de buen largo
            float subida = fin.y - hc.position.y;
            float puntaje = subida * 3f + Mathf.Min(l, largoMaximo) - Mathf.Max(0f, l - largoMaximo * 2.5f) * 0.3f;
            if (puntaje > mejorPuntaje) { mejorPuntaje = puntaje; mejor = (Vector3[])ruta.corners.Clone(); }
        }
        if (mejor == null || mejor.Length < 2) return false;

        // Poner un punto cada 25 cm
        List<Vector3> denso = new List<Vector3>();
        for (int i = 1; i < mejor.Length; i++)
        {
            float tramo = Vector3.Distance(mejor[i - 1], mejor[i]);
            int n = Mathf.Max(1, Mathf.CeilToInt(tramo / 0.25f));
            for (int j = 0; j < n; j++) denso.Add(Vector3.Lerp(mejor[i - 1], mejor[i], j / (float)n));
        }
        denso.Add(mejor[mejor.Length - 1]);

        // Quedarse con los ultimos metros (llegando a la plaza)
        float acumulado = 0f;
        int inicio = 0;
        for (int i = denso.Count - 1; i > 0; i--)
        {
            acumulado += Vector3.Distance(denso[i], denso[i - 1]);
            if (acumulado >= largoMaximo) { inicio = i - 1; break; }
        }
        denso.RemoveRange(0, inicio);

        // Suavizar las esquinas (promedio movil) y poner la altura de los ojos sobre el piso de verdad
        List<Vector3> suave = new List<Vector3>();
        const int ventana = 8;
        for (int i = 0; i < denso.Count; i++)
        {
            Vector3 suma = Vector3.zero;
            int c = 0;
            for (int j = -ventana; j <= ventana; j++)
            {
                int idx = Mathf.Clamp(i + j, 0, denso.Count - 1);
                suma += denso[idx];
                c++;
            }
            Vector3 p = suma / c;
            float piso = p.y;
            if (Physics.Raycast(p + Vector3.up * 2f, Vector3.down, out RaycastHit h, 5f, ~0, QueryTriggerInteraction.Ignore)
                && h.collider.GetComponentInParent<PlayerCharacterController>() == null)
                piso = h.point.y;
            suave.Add(new Vector3(p.x, piso + alturaOjos, p.z));
        }
        // Suavizar tambien la altura (para que las escaleras no se sientan a saltos)
        camino.Clear();
        for (int i = 0; i < suave.Count; i++)
        {
            float y = 0f; int c = 0;
            for (int j = -6; j <= 6; j++) { y += suave[Mathf.Clamp(i + j, 0, suave.Count - 1)].y; c++; }
            camino.Add(new Vector3(suave[i].x, y / c, suave[i].z));
        }
        // Que termine exacto donde esta la camara del jugador
        camino[camino.Count - 1] = camJugador.transform.position;

        distancias.Clear();
        largo = 0f;
        distancias.Add(0f);
        for (int i = 1; i < camino.Count; i++)
        {
            largo += Vector3.Distance(new Vector3(camino[i].x, 0f, camino[i].z), new Vector3(camino[i - 1].x, 0f, camino[i - 1].z));
            distancias.Add(largo);
        }
        return largo >= largoMinimo * 0.6f;
    }

    Vector3 Muestra(float s)
    {
        if (camino.Count == 0) return Vector3.zero;
        s = Mathf.Clamp(s, 0f, largo);
        int lo = 0, hi = distancias.Count - 1;
        while (hi - lo > 1) { int mid = (lo + hi) / 2; if (distancias[mid] <= s) lo = mid; else hi = mid; }
        float tramo = distancias[hi] - distancias[lo];
        float u = tramo > 0.0001f ? (s - distancias[lo]) / tramo : 0f;
        return Vector3.Lerp(camino[lo], camino[hi], u);
    }

    Vector3 Tangente(float s)
    {
        Vector3 a = Muestra(Mathf.Max(0f, s - 0.8f)), b = Muestra(Mathf.Min(largo, s + 1.6f));
        Vector3 d = b - a; d.y = 0f;
        if (d.sqrMagnitude < 0.0001f) d = camJugador != null ? camJugador.transform.forward : Vector3.forward;
        return d.normalized;
    }

    void ArmarMiradas()
    {
        miradas.Clear();
        // 1. Mirar la ciudad: hacia el lado mas despejado del camino
        float sCiudad = largo * 0.27f;
        Vector3 pC = Muestra(sCiudad);
        Vector3 f = Tangente(sCiudad);
        Vector3 lado = Vector3.Cross(Vector3.up, f).normalized;
        float libreDer = Despejado(pC, lado), libreIzq = Despejado(pC, -lado);
        Vector3 haciaCiudad = (libreDer >= libreIzq ? lado : -lado) * 0.85f + f * 0.2f + Vector3.down * 0.18f;
        miradas.Add(new Mirada { desde = 0.14f, hasta = 0.36f, usarDireccion = true, direccion = haciaCiudad });

        // 2. La iglesia
        if (Medir("Iglesia", out Bounds iglesia))
            miradas.Add(new Mirada { desde = 0.44f, hasta = 0.62f, punto = iglesia.center + Vector3.up * iglesia.extents.y * 0.6f });

        // 3. La plaza con los banderines
        if (Medir("Plaza", out Bounds plaza))
            miradas.Add(new Mirada { desde = 0.72f, hasta = 0.86f, punto = plaza.center + Vector3.up * 2.5f });
    }

    static float Despejado(Vector3 desde, Vector3 dir)
    {
        return Physics.Raycast(desde, dir, out RaycastHit h, 40f, ~0, QueryTriggerInteraction.Ignore) ? h.distance : 40f;
    }

    bool Medir(string nombre, out Bounds b)
    {
        b = default;
        GameObject g = GameObject.Find(nombre);
        if (g == null) return false;
        bool hay = false;
        foreach (Renderer r in g.GetComponentsInChildren<Renderer>())
        {
            if (!hay) { b = r.bounds; hay = true; }
            else b.Encapsulate(r.bounds);
        }
        return hay;
    }

    // ---------------------------------------------------------------
    // Preparar y terminar
    // ---------------------------------------------------------------

    void Preparar()
    {
        GameObject g = new GameObject("CamaraCinematica");
        cam = g.AddComponent<Camera>();
        cam.CopyFrom(camJugador);
        PlayerWeaponsManager armas = pj.GetComponent<PlayerWeaponsManager>();
        if (armas != null) cam.cullingMask &= ~armas.FpsWeaponLayer.value;
        cam.nearClipPlane = 0.05f;
        var datosJugador = camJugador.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
        var datos = UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(cam);
        if (datosJugador != null)
        {
            datos.renderPostProcessing = datosJugador.renderPostProcessing;
            datos.antialiasing = datosJugador.antialiasing;
            datos.renderShadows = datosJugador.renderShadows;
        }
        else datos.renderPostProcessing = true;
        cam.depth = camJugador.depth + 10f;
        cam.fieldOfView = camJugador.fieldOfView;
        cam.transform.SetPositionAndRotation(Muestra(0f), Quaternion.LookRotation(Tangente(0f)));

        Apagar(camJugador);
        if (armas != null && armas.WeaponCamera != null && armas.WeaponCamera != camJugador) Apagar(armas.WeaponCamera);
        Apagar(pj);
        // El manejador de armas sigue andando (para que el arma este en la mano y se anime);
        // con el cursor suelto no se puede disparar ni cambiar de arma
        cc = pj.GetComponent<CharacterController>();
        if (cc != null) { ccEstaba = cc.enabled; cc.enabled = false; }
        // La camara de la cinematica SI ve el cuerpo completo del protagonista
        cam.cullingMask |= 1 << CuerpoProtagonista.CapaCompleto;
        CuerpoProtagonista.CamarasConCuerpo.Add(cam);
        Apagar(pj.GetComponent<Machete>());
        Apagar(pj.GetComponent<Granadas>());
        Apagar(pj.GetComponent<MovimientoAvanzado>());
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = false;

        GameObject c = new GameObject("HUD_Cinematica", typeof(Canvas), typeof(CanvasScaler));
        miCanvas = c.GetComponent<Canvas>();
        miCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        miCanvas.sortingOrder = 200;
        CanvasScaler cs = c.GetComponent<CanvasScaler>();
        cs.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        cs.referenceResolution = new Vector2(1920, 1080);
        cs.matchWidthOrHeight = 0.5f;

        franjaArriba = Barra(c.transform, true);
        franjaAbajo = Barra(c.transform, false);

        GameObject n = new GameObject("Negro", typeof(RectTransform), typeof(Image));
        n.transform.SetParent(c.transform, false);
        RectTransform rn = n.GetComponent<RectTransform>();
        rn.anchorMin = Vector2.zero; rn.anchorMax = Vector2.one; rn.offsetMin = rn.offsetMax = Vector2.zero;
        negro = n.GetComponent<Image>();
        negro.color = Color.black;
        negro.raycastTarget = false;

        titulo = Texto(c.transform, new Vector2(0f, -330f), 54, new Vector2(0.5f, 0.5f));
        subtitulo = Texto(c.transform, new Vector2(0f, -390f), 26, new Vector2(0.5f, 0.5f));
        titulo.alpha = subtitulo.alpha = 0f;
        saltar = Texto(c.transform, new Vector2(-40f, 30f), 20, new Vector2(1f, 0f));
        saltar.alignment = TextAlignmentOptions.BottomRight;
        saltar.text = "[ESPACIO] saltar";
        saltar.color = new Color(1f, 1f, 1f, 0.55f);

        viento = gameObject.AddComponent<AudioSource>();
        viento.clip = Viento();
        viento.loop = true;
        viento.spatialBlend = 0f;
        viento.volume = 0.4f;
        viento.Play();
        efectos = gameObject.AddComponent<AudioSource>();
        efectos.spatialBlend = 0f;
        efectos.playOnAwake = false;
        pasos = gameObject.AddComponent<AudioSource>();
        pasos.spatialBlend = 0f;
        pasos.playOnAwake = false;
    }

    void Apagar(Behaviour b)
    {
        if (b == null || !b.enabled) return;
        b.enabled = false;
        apagados.Add(b);
    }

    void Terminar()
    {
        if (!Corriendo) return;
        Corriendo = false;
        CuerpoProtagonista.Cinematico = false;
        CuerpoProtagonista.ArmaDescanso = 0f;
        // Devolver al jugador a su sitio, con su camara y sus controles
        if (pj != null && jugadorMovido)
        {
            pj.transform.SetPositionAndRotation(posInicio, rotInicio);
            if (camJugador != null) camJugador.transform.localRotation = camLocalInicio;
            pj.CharacterVelocity = Vector3.zero;
        }
        if (cc != null) cc.enabled = ccEstaba || cc.enabled;
        if (brazos != null) brazos.LiberarAccion();
        if (cam != null) CuerpoProtagonista.CamarasConCuerpo.Remove(cam);
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
        foreach (Behaviour b in apagados) if (b != null) b.enabled = true;
        apagados.Clear();
        foreach (Canvas c in canvasEscondidos) if (c != null) c.enabled = true;
        canvasEscondidos.Clear();
        if (cam != null) cam.enabled = false;
        if (franjaArriba != null) Franjas(0f);
        if (titulo != null) titulo.alpha = subtitulo.alpha = 0f;
        if (saltar != null) saltar.text = "";
    }

    // ---------------------------------------------------------------
    // Pantalla
    // ---------------------------------------------------------------

    RectTransform Barra(Transform padre, bool deArriba)
    {
        GameObject g = new GameObject(deArriba ? "FranjaArriba" : "FranjaAbajo", typeof(RectTransform), typeof(Image));
        g.transform.SetParent(padre, false);
        RectTransform r = g.GetComponent<RectTransform>();
        r.anchorMin = new Vector2(0f, deArriba ? 1f : 0f);
        r.anchorMax = new Vector2(1f, deArriba ? 1f : 0f);
        r.pivot = new Vector2(0.5f, deArriba ? 1f : 0f);
        r.sizeDelta = Vector2.zero;
        Image i = g.GetComponent<Image>();
        i.color = Color.black;
        i.raycastTarget = false;
        return r;
    }

    void Franjas(float k)
    {
        float alto = 100f * k;
        franjaArriba.sizeDelta = new Vector2(0f, alto);
        franjaAbajo.sizeDelta = new Vector2(0f, alto);
    }

    static TextMeshProUGUI Texto(Transform padre, Vector2 pos, float tam, Vector2 ancla)
    {
        GameObject g = new GameObject("Texto", typeof(RectTransform));
        g.transform.SetParent(padre, false);
        RectTransform r = g.GetComponent<RectTransform>();
        r.anchorMin = r.anchorMax = r.pivot = ancla;
        r.anchoredPosition = pos;
        r.sizeDelta = new Vector2(1600f, tam * 1.4f);
        TextMeshProUGUI t = g.AddComponent<TextMeshProUGUI>();
        t.fontSize = tam;
        t.fontStyle = FontStyles.Bold;
        t.alignment = TextAlignmentOptions.Center;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.outlineWidth = 0.18f;
        t.outlineColor = new Color32(0, 0, 0, 220);
        t.raycastTarget = false;
        return t;
    }

    IEnumerator Titulo(string arriba, string abajo, bool grande, float duracion)
    {
        titulo.text = arriba;
        subtitulo.text = abajo;
        titulo.fontSize = grande ? 82 : 52;
        titulo.color = grande ? new Color(1f, 0.85f, 0.25f) : Color.white;
        titulo.rectTransform.anchoredPosition = grande ? new Vector2(0f, 40f) : new Vector2(0f, -340f);
        subtitulo.rectTransform.anchoredPosition = grande ? new Vector2(0f, -30f) : new Vector2(0f, -395f);
        float inicio = Time.time;
        float espera = grande ? 0.3f : 0.4f;
        float dura = duracion - espera;
        while (Time.time - inicio < espera + dura && !saltando)
        {
            float t = Time.time - inicio - espera;
            float a = t < 0f ? 0f : Mathf.Clamp01(t / 0.7f) * Mathf.Clamp01((dura - t) / 0.7f);
            titulo.alpha = a;
            subtitulo.alpha = a * 0.85f;
            titulo.characterSpacing = (grande ? 4f : 12f) + t * 1.5f;
            yield return null;
        }
        titulo.alpha = subtitulo.alpha = 0f;
    }

    // ---------------------------------------------------------------
    // Sonidos hechos por codigo
    // ---------------------------------------------------------------

    static AudioClip[] sPasos;
    static AudioClip sViento, sCampanas, sRespiro;

    static AudioClip Paso()
    {
        if (sPasos == null)
        {
            sPasos = new AudioClip[4];
            for (int v = 0; v < sPasos.Length; v++)
            {
                const int hz = 44100;
                int n = (int)(hz * 0.18f);
                float[] d = new float[n];
                float f = 0f, g = 0f;
                float tono = Random.Range(70f, 110f);
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)hz;
                    float r = Random.value * 2f - 1f;
                    f = Mathf.Lerp(f, r, 0.25f);          // grava
                    g = Mathf.Lerp(g, r, 0.04f);          // golpe sordo
                    d[i] = (f * 0.5f * Mathf.Exp(-t * 28f) + g * 2.2f * Mathf.Exp(-t * 35f) + Mathf.Sin(t * 2f * Mathf.PI * tono) * 0.35f * Mathf.Exp(-t * 40f));
                }
                sPasos[v] = AudioClip.Create("Paso" + v, n, 1, hz, false);
                sPasos[v].SetData(d, 0);
            }
        }
        return sPasos[Random.Range(0, sPasos.Length)];
    }

    static AudioClip Respiro()
    {
        if (sRespiro != null) return sRespiro;
        const int hz = 44100;
        int n = (int)(hz * 0.9f);
        float[] d = new float[n];
        float f = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)hz;
            f = Mathf.Lerp(f, Random.value * 2f - 1f, 0.08f);
            d[i] = f * 0.5f * Mathf.Sin(Mathf.PI * t / 0.9f);
        }
        sRespiro = AudioClip.Create("Respiro", n, 1, hz, false);
        sRespiro.SetData(d, 0);
        return sRespiro;
    }

    static AudioClip Viento()
    {
        if (sViento != null) return sViento;
        const int hz = 44100;
        int n = hz * 6;
        float[] d = new float[n];
        float f = 0f, g = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)hz;
            float r = Random.value * 2f - 1f;
            f = Mathf.Lerp(f, r, 0.01f + 0.015f * (0.5f + 0.5f * Mathf.Sin(t * 0.9f)));
            g = Mathf.Lerp(g, r, 0.003f);
            d[i] = (f * 3.5f + g * 6f) * (0.6f + 0.4f * Mathf.Sin(t * 0.55f + 1f));
        }
        int cruce = hz;
        for (int i = 0; i < cruce; i++) { float t = i / (float)cruce; d[i] = d[i] * t + d[n - cruce + i] * (1f - t); }
        float[] r2 = new float[n - cruce];
        System.Array.Copy(d, 0, r2, 0, r2.Length);
        sViento = AudioClip.Create("Viento", r2.Length, 1, hz, false);
        sViento.SetData(r2, 0);
        return sViento;
    }

    static AudioClip Campanas()
    {
        if (sCampanas != null) return sCampanas;
        const int hz = 44100;
        int n = hz * 5;
        float[] d = new float[n];
        float[] parciales = { 0.5f, 1f, 1.19f, 1.5f, 2f, 2.5f, 2.67f };
        float[] pesos = { 0.5f, 1f, 0.6f, 0.45f, 0.35f, 0.2f, 0.15f };
        float baseF = 330f;
        for (int golpe = 0; golpe < 3; golpe++)
        {
            int ini = (int)(golpe * 1.3f * hz);
            for (int i = ini; i < n; i++)
            {
                float t = (i - ini) / (float)hz;
                float s = 0f;
                for (int p = 0; p < parciales.Length; p++)
                    s += Mathf.Sin(2f * Mathf.PI * baseF * parciales[p] * t) * pesos[p] * Mathf.Exp(-t * (0.9f + p * 0.5f));
                d[i] += s * 0.12f * Mathf.Clamp01(t / 0.004f);
            }
        }
        for (int i = 0; i < n; i++) d[i] = Mathf.Clamp(d[i], -1f, 1f);
        sCampanas = AudioClip.Create("Campanas", n, 1, hz, false);
        sCampanas.SetData(d, 0);
        return sCampanas;
    }
}
