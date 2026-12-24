using UnityEngine;
using UnityEngine.AI;
using Unity.FPS.Game;
using Unity.FPS.Gameplay;

// MACHETERO (ronda apagon): el costeno guarda el fusil, saca el machete y se le
// viene encima al jugador corriendo. Cuando esta cerca levanta el machete y tira
// el tajo. Es mas rapido que el jugador caminando, pero corriendo (Shift) se le
// puede sacar ventaja.
// Lo pone RondasEspeciales en cada enemigo que sale durante el apagon.
[DefaultExecutionOrder(200)]   // despues de PoseSoldado, para poder mover el brazo encima de la animacion
public class IAMachetero : MonoBehaviour
{
    public float velocidad = 6.6f;
    public float alcance = 1.9f;
    public float dano = 26f;
    public float carga = 0.38f;        // lo que tarda levantando el machete (para alcanzar a esquivar)
    public float recuperacion = 0.45f;
    public float espera = 0.55f;

    NavMeshAgent agente;
    Transform jugador;
    Health vidaJugador, miVida;
    Animator animador;
    Transform brazo, antebrazo, columna, macheteMano;
    float proximoDestino, proximoAtaque;
    float inicioAtaque = -10f;
    bool pego;
    AudioSource fuente;
    static AudioClip sTajo, sGrito;
    PoseSoldado pose;
    bool animacionesPuestas;
    AnimationClip clipCorrer, clipQuieto;

    void Start()
    {
        agente = GetComponent<NavMeshAgent>();
        miVida = GetComponent<Health>();
        IASoldado ia = GetComponent<IASoldado>();
        if (ia != null) ia.ModoMachetero();
        RifleEnMano rifle = GetComponent<RifleEnMano>();
        if (rifle != null) rifle.Esconder(true);
        foreach (LineRenderer l in GetComponentsInChildren<LineRenderer>()) l.enabled = false;   // laser del francotirador

        PlayerCharacterController pj = FindAnyObjectByType<PlayerCharacterController>();
        if (pj != null) { jugador = pj.transform; vidaJugador = pj.GetComponent<Health>(); }

        if (agente != null)
        {
            agente.speed = velocidad;
            agente.acceleration = 28f;
            agente.angularSpeed = 720f;
            agente.stoppingDistance = alcance * 0.6f;
            agente.autoBraking = false;
            agente.isStopped = false;
        }

        RevisarCuerpo();

        // Animaciones sin fusil: el correr con impulso y la guardia del jefe
        GestorRondas g = FindAnyObjectByType<GestorRondas>();
        if (g != null && g.jefeAnimaciones != null)
            foreach (AnimationClip c in g.jefeAnimaciones)
            {
                if (c == null) continue;
                string n = c.name.ToLower();
                if (clipCorrer == null && (n.Contains("correr") || n.Contains("charge") || n.Contains("run"))) clipCorrer = c;
                if (clipQuieto == null && (n.Contains("guardia") || n.Contains("idle"))) clipQuieto = c;
            }

        fuente = gameObject.AddComponent<AudioSource>();
        fuente.spatialBlend = 1f;
        fuente.minDistance = 2f;
        fuente.maxDistance = 25f;
        fuente.playOnAwake = false;
        if (sTajo == null) sTajo = Sonido(0.25f, t => (Random.value * 2f - 1f) * Mathf.Sin(Mathf.PI * t / 0.25f) * 0.6f, 0.3f);
        if (sGrito == null) sGrito = Sonido(0.45f, t => Mathf.Sin(t * 2f * Mathf.PI * (190f - t * 120f)) * 0.5f * Mathf.Sin(Mathf.PI * t / 0.45f) + (Random.value - 0.5f) * 0.15f, 0.6f);
        if (miVida != null) miVida.OnDie += () => { enabled = false; if (macheteMano != null) Destroy(macheteMano.gameObject, 0.1f); };
        // Un grito al salir
        if (Random.value < 0.5f) fuente.PlayOneShot(sGrito, 0.7f);
    }

    // El cuerpo se puede cambiar despues de salir (ropa criolla): volver a buscar huesos,
    // poner el machete en la mano nueva y cambiar las animaciones
    float proximaRevision;
    Transform mano, pecho;
    void RevisarCuerpo()
    {
        AnimadorSoldado anim = GetComponent<AnimadorSoldado>();
        Animator a = anim != null && anim.animador != null ? anim.animador : GetComponentInChildren<Animator>();
        if (a != null && a != animador && a.isHuman)
        {
            animador = a;
            brazo = a.GetBoneTransform(HumanBodyBones.RightUpperArm);
            antebrazo = a.GetBoneTransform(HumanBodyBones.RightLowerArm);
            mano = a.GetBoneTransform(HumanBodyBones.RightHand);
            columna = a.GetBoneTransform(HumanBodyBones.Spine);
            pecho = a.GetBoneTransform(HumanBodyBones.Chest);
            if (macheteMano != null) Destroy(macheteMano.gameObject);
            CrearMacheteEnMano();
            animacionesPuestas = false;
        }
        PoseSoldado p = animador != null ? animador.GetComponent<PoseSoldado>() : null;
        if (p != pose) { pose = p; animacionesPuestas = false; }
        if (!animacionesPuestas && pose != null && (clipCorrer != null || clipQuieto != null))
            animacionesPuestas = pose.ModoMachete(clipCorrer, clipQuieto);
    }

    void Update()
    {
        if (Time.time >= proximaRevision) { proximaRevision = Time.time + 0.4f; RevisarCuerpo(); }
        if (jugador == null || agente == null || !agente.enabled || !agente.isOnNavMesh) return;
        if (vidaJugador != null && vidaJugador.CurrentHealth <= 0f) { agente.isStopped = true; return; }

        float dist = Vector3.Distance(transform.position, jugador.position);
        bool atacando = Time.time - inicioAtaque < carga + recuperacion;

        if (atacando)
        {
            float t = Time.time - inicioAtaque;
            // Mientras carga casi se queda quieto mirando al jugador; al tirar el tajo se impulsa un poquito
            agente.speed = t < carga ? 1.2f : (t < carga + 0.12f ? velocidad * 1.2f : 1.5f);
            Mirar(jugador.position);
            if (!pego && t >= carga)
            {
                pego = true;
                fuente.PlayOneShot(sTajo, 0.9f);
                Vector3 hacia = jugador.position - transform.position; hacia.y = 0f;
                bool enFrente = Vector3.Angle(transform.forward, hacia) < 75f;
                if (dist <= alcance + 0.4f && enFrente && vidaJugador != null)
                {
                    float extra = 1f + 0.04f * Mathf.Max(0, (GestorRondasRonda() - 3));
                    vidaJugador.TakeDamage(dano * extra, gameObject);
                    Sensaciones.Sacudir(0.55f);
                }
            }
        }
        else
        {
            agente.speed = velocidad;
            if (Time.time >= proximoDestino)
            {
                proximoDestino = Time.time + 0.15f;
                agente.SetDestination(jugador.position);
            }
            if (dist <= alcance && Time.time >= proximoAtaque)
            {
                inicioAtaque = Time.time;
                proximoAtaque = Time.time + carga + recuperacion + espera;
                pego = false;
            }
        }
    }

    static int GestorRondasRonda()
    {
        GestorRondas g = FindAnyObjectByType<GestorRondas>();
        return g != null ? g.RondaActual : 1;
    }

    void Mirar(Vector3 punto)
    {
        Vector3 d = punto - transform.position; d.y = 0f;
        if (d.sqrMagnitude < 0.01f) return;
        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(d), 600f * Time.deltaTime);
    }

    // Brazo con el machete encima de la animacion de correr
    void LateUpdate()
    {
        if (brazo == null || !enabled) return;
        float t = Time.time - inicioAtaque;
        float subir, bajar;
        Vector3 derecha = transform.right, frente = transform.forward;

        if (t < carga)
        {
            // Levanta el machete por encima del hombro
            float k = Mathf.SmoothStep(0f, 1f, t / carga);
            subir = Mathf.Lerp(0f, -150f, k);
            bajar = Mathf.Lerp(0f, -20f, k);
            if (columna != null) columna.rotation = Quaternion.AngleAxis(Mathf.Lerp(0f, -20f, k), Vector3.up) * columna.rotation;
        }
        else if (t < carga + 0.12f)
        {
            // Tajo: baja rapidisimo cruzando el cuerpo
            float k = (t - carga) / 0.12f;
            subir = Mathf.Lerp(-150f, 30f, k);
            bajar = Mathf.Lerp(-20f, -10f, k);
            if (columna != null) columna.rotation = Quaternion.AngleAxis(Mathf.Lerp(-20f, 25f, k), Vector3.up) * columna.rotation;
        }
        else if (t < carga + recuperacion)
        {
            float k = Mathf.SmoothStep(0f, 1f, (t - carga - 0.12f) / Mathf.Max(0.01f, recuperacion - 0.12f));
            subir = Mathf.Lerp(30f, 0f, k);
            bajar = Mathf.Lerp(-10f, 0f, k);
            if (columna != null) columna.rotation = Quaternion.AngleAxis(Mathf.Lerp(25f, 0f, k), Vector3.up) * columna.rotation;
        }
        else
        {
            // Corriendo o quieto: solo la pose de base con el machete listo
            subir = 0f;
            bajar = 0f;
        }

        // 1) Pose de base: siempre con el machete listo (brazo abajo al lado, antebrazo
        //    doblado hacia adelante con la hoja arriba), sin importar la animacion de abajo
        if (antebrazo != null && mano != null)
        {
            Vector3 arriba = transform.up;
            Vector3 dirBrazo = (derecha * 0.35f - arriba * 0.85f + frente * 0.2f).normalized;
            Vector3 dirAntebrazo = (frente * 0.75f + arriba * 0.45f + derecha * 0.05f).normalized;
            brazo.rotation = Quaternion.FromToRotation(antebrazo.position - brazo.position, dirBrazo) * brazo.rotation;
            antebrazo.rotation = Quaternion.FromToRotation(mano.position - antebrazo.position, dirAntebrazo) * antebrazo.rotation;
        }
        // 2) El tajo encima de la pose de base
        brazo.rotation = Quaternion.AngleAxis(subir, derecha) * brazo.rotation;
        if (antebrazo != null) antebrazo.rotation = Quaternion.AngleAxis(bajar, derecha) * antebrazo.rotation;
    }

    // ---------------------------------------------------------------

    void CrearMacheteEnMano()
    {
        Transform mano = animador.GetBoneTransform(HumanBodyBones.RightHand);
        if (mano == null) return;
        Transform indice = animador.GetBoneTransform(HumanBodyBones.RightIndexProximal);
        Transform menique = animador.GetBoneTransform(HumanBodyBones.RightLittleProximal);
        Transform medio = animador.GetBoneTransform(HumanBodyBones.RightMiddleProximal);

        // El mango pasa por dentro del puno (del menique al indice), la hoja sale por el lado del pulgar
        Vector3 centro, eje, dedos;
        if (indice != null && menique != null && medio != null)
        {
            centro = (indice.position + menique.position) * 0.5f + (medio.position - mano.position) * 0.35f;
            eje = (indice.position - menique.position).normalized;
            dedos = (medio.position - mano.position).normalized;
        }
        else
        {
            centro = mano.position;
            eje = mano.forward;
            dedos = mano.up;
        }

        GameObject raiz = new GameObject("MacheteEnemigo");
        raiz.transform.SetParent(mano, true);
        raiz.transform.position = centro;
        raiz.transform.rotation = Quaternion.LookRotation(eje, Vector3.Cross(eje, dedos));
        Vector3 s = mano.lossyScale;
        raiz.transform.localScale = new Vector3(1f / Mathf.Max(0.0001f, s.x), 1f / Mathf.Max(0.0001f, s.y), 1f / Mathf.Max(0.0001f, s.z));
        macheteMano = raiz.transform;

        Shader sh = Shader.Find("Universal Render Pipeline/Lit");
        Material metal = new Material(sh);
        metal.SetColor("_BaseColor", new Color(0.62f, 0.64f, 0.66f));
        metal.SetFloat("_Metallic", 0.85f);
        metal.SetFloat("_Smoothness", 0.55f);
        Material cacha = new Material(sh);
        cacha.SetColor("_BaseColor", new Color(0.1f, 0.07f, 0.05f));

        GameObject hoja = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Destroy(hoja.GetComponent<Collider>());
        hoja.transform.SetParent(raiz.transform, false);
        hoja.transform.localScale = new Vector3(0.006f, 0.05f, 0.5f);
        hoja.transform.localPosition = new Vector3(0f, 0.005f, 0.32f);
        hoja.GetComponent<MeshRenderer>().sharedMaterial = metal;

        GameObject mango = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Destroy(mango.GetComponent<Collider>());
        mango.transform.SetParent(raiz.transform, false);
        mango.transform.localScale = new Vector3(0.028f, 0.035f, 0.13f);
        mango.transform.localPosition = new Vector3(0f, 0f, 0.01f);
        mango.GetComponent<MeshRenderer>().sharedMaterial = cacha;
    }

    delegate float Onda(float t);

    static AudioClip Sonido(float duracion, Onda onda, float suavizado)
    {
        const int hz = 44100;
        int n = Mathf.CeilToInt(duracion * hz);
        float[] d = new float[n];
        float f = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)hz;
            f = Mathf.Lerp(f, onda(t), suavizado);
            d[i] = f;
        }
        AudioClip c = AudioClip.Create("Machetero", n, 1, hz, false);
        c.SetData(d, 0);
        return c;
    }
}
