using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Animations;
using UnityEngine.Playables;
using Unity.FPS.Game;
using Unity.FPS.Gameplay;

// JEFE: pelea sin armas, con supervelocidad y superfuerza.
//  - Corre muy rapido y hace DASH hacia el jugador dejando una estela.
//  - Esquiva de lado cuando el jugador lo esta apuntando.
//  - Ataques: combo de puños, patada giratoria, golpe fuerte (manda volando)
//    y pisoton (dano en area).
//  - Si recibe mucho dano seguido, o falla el golpe fuerte, queda ATURDIDO
//    unos segundos y recibe el DOBLE de dano.
// Lo crea el GestorRondas cada cierto numero de rondas (JefeColoso.Crear).
public class JefeColoso : MonoBehaviour
{
    public static JefeColoso Activo { get; private set; }

    public string Nombre { get; private set; } = "EL COLOSO";
    public Health Vida { get; private set; }
    public bool EstaAturdido => estado == Est.Aturdido;

    [Header("Movimiento")]
    public float velocidadCorrer = 9.5f;   // mas rapido que el jugador corriendo (8.1)
    public float velocidadDash = 30f;
    public float velocidadEsquive = 24f;

    [Header("Combate")]
    public float alcanceGolpe = 2.3f;
    [Tooltip("En que momento de la animacion del combo pega cada golpe (0 = inicio, 1 = final)")]
    public float[] momentosCombo = { 0.25f, 0.5f, 0.78f };
    [Tooltip("Que tan fuerte manda hacia arriba el 2do golpe del combo (15 = unos 5 metros)")]
    public float fuerzaLanzamiento = 15f;
    [Tooltip("Parte de la vida que hay que quitarle rapido para aturdirlo")]
    public float danoParaAturdir = 0.12f;
    public float duracionAturdido = 3.2f;

    enum Est { Provocar, Perseguir, Dash, Esquivar, Atacar, Aturdido, Golpeado, Muerto }
    Est estado;
    float finEstado;

    NavMeshAgent agente;
    Animator animador;
    Transform modelo;
    PlayerCharacterController pj;
    Health vidaJugador;
    Camera camaraJugador;

    float proximoDash, proximoEsquive, proximoGolpeado, proximoAturdir, proximoDestino, proximoChequeo;
    float danoReciente;
    bool aplicandoExtra;

    // Dash / esquive
    Vector3 dirMovimiento;
    float proximoFantasma;

    // Ataque en curso
    class Golpe { public float momento, dano, alcance, empuje, arriba, lanzar; public bool area; public bool hecho; }
    readonly List<Golpe> golpes = new List<Golpe>();
    float inicioAtaque, duracionAtaque;
    bool ataqueAcerto, esGolpeFuerte;

    // ---------------------------------------------------------------
    // Crear el jefe desde cero (sin prefab)
    // ---------------------------------------------------------------
    public static JefeColoso Crear(GameObject modeloFbx, AnimationClip[] animaciones, Vector3 pos, Quaternion rot, float vidaMax, string nombre)
    {
        GameObject raiz = new GameObject("Jefe_" + nombre);
        raiz.SetActive(false);
        raiz.transform.SetPositionAndRotation(pos, rot);

        CapsuleCollider col = raiz.AddComponent<CapsuleCollider>();
        col.radius = 0.45f;
        col.height = 2f;
        col.center = new Vector3(0f, 1f, 0f);

        Health h = raiz.AddComponent<Health>();
        h.MaxHealth = vidaMax;
        raiz.AddComponent<Damageable>();
        raiz.AddComponent<ZonasDano>().multiplicadorCabeza = 2f;

        NavMeshAgent ag = raiz.AddComponent<NavMeshAgent>();
        ag.radius = 0.45f;
        ag.height = 2f;
        ag.acceleration = 40f;
        ag.angularSpeed = 900f;
        ag.stoppingDistance = 1.6f;
        ag.obstacleAvoidanceType = ObstacleAvoidanceType.HighQualityObstacleAvoidance;

        // Cuerpo
        GameObject m = Instantiate(modeloFbx, raiz.transform);
        m.name = "Modelo";
        m.transform.localPosition = Vector3.zero;
        m.transform.localRotation = Quaternion.identity;
        float alto = Altura(m);
        if (alto > 0.1f) m.transform.localScale *= 2.05f / alto;   // un poco mas grande que los soldados

        Animator an = m.GetComponent<Animator>();
        if (an == null) an = m.AddComponent<Animator>();
        Animator plantilla = modeloFbx.GetComponentInChildren<Animator>(true);
        if (plantilla != null && plantilla.avatar != null) an.avatar = plantilla.avatar;
        an.runtimeAnimatorController = null;
        an.applyRootMotion = false;
        an.cullingMode = AnimatorCullingMode.AlwaysAnimate;

        JefeColoso j = raiz.AddComponent<JefeColoso>();
        j.Nombre = nombre;
        j.animaciones = animaciones;
        raiz.SetActive(true);
        if (ag.isOnNavMesh) ag.Warp(pos);
        return j;
    }

    static float Altura(GameObject go)
    {
        float max = 0f;
        foreach (SkinnedMeshRenderer r in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (r.sharedMesh == null) continue;
            Vector3 s = r.sharedMesh.bounds.size, e = r.transform.lossyScale;
            max = Mathf.Max(max, Mathf.Max(s.x * e.x, Mathf.Max(s.y * e.y, s.z * e.z)));
        }
        return max;
    }

    // ---------------------------------------------------------------

    void Awake()
    {
        Activo = this;
    }

    void Start()
    {
        agente = GetComponent<NavMeshAgent>();
        Vida = GetComponent<Health>();
        Vida.OnDamaged += AlRecibirDano;
        Vida.OnDie += AlMorir;
        modelo = transform.Find("Modelo");
        animador = modelo != null ? modelo.GetComponent<Animator>() : GetComponentInChildren<Animator>();

        pj = FindAnyObjectByType<PlayerCharacterController>();
        if (pj != null)
        {
            vidaJugador = pj.GetComponent<Health>();
            camaraJugador = pj.PlayerCamera;
        }

        PrepararAnimaciones();
        proximoDash = Time.time + 3f;
        proximoEsquive = Time.time + 2f;
        Entrar(Est.Provocar);
    }

    void OnDestroy()
    {
        RestaurarCaida();
        if (grafo.IsValid()) grafo.Destroy();
        foreach (Fantasma f in fantasmas) { if (f.go != null) Destroy(f.go); if (f.malla != null) Destroy(f.malla); }
        if (Activo == this) Activo = null;
    }

    bool JugadorOk => pj != null && pj.gameObject.activeInHierarchy && vidaJugador != null && vidaJugador.CurrentHealth > 0f;

    // ---------------------------------------------------------------
    // Pose T (para cuadrar la hitbox): se queda quieto, sin atacar, con los brazos abiertos
    // ---------------------------------------------------------------
    public bool EnPoseT { get; private set; }

    public void PoseT(bool activar)
    {
        if (activar == EnPoseT || estado == Est.Muerto) return;
        EnPoseT = activar;
        if (agente != null && agente.enabled && agente.isOnNavMesh) { agente.isStopped = activar; agente.velocity = Vector3.zero; }
        if (activar)
        {
            if (grafo.IsValid()) grafo.Stop();
            if (animador != null) animador.enabled = false;
            PonerPoseDeRigging();
        }
        else
        {
            if (animador != null) animador.enabled = true;
            if (grafo.IsValid()) grafo.Play();
        }
    }

    // La pose con la que se hizo el modelo (brazos abiertos), sacada de la malla
    void PonerPoseDeRigging()
    {
        foreach (SkinnedMeshRenderer smr in GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            Mesh m = smr.sharedMesh;
            if (m == null) continue;
            Matrix4x4[] bind = m.bindposes;
            Transform[] huesos = smr.bones;
            // De padres a hijos, para no desacomodar los que ya se pusieron
            System.Collections.Generic.List<int> orden = new System.Collections.Generic.List<int>();
            for (int i = 0; i < huesos.Length && i < bind.Length; i++) if (huesos[i] != null) orden.Add(i);
            orden.Sort((a, b) => Profundidad(huesos[a]).CompareTo(Profundidad(huesos[b])));
            Matrix4x4 malla = smr.transform.localToWorldMatrix;
            foreach (int i in orden)
            {
                Matrix4x4 w = malla * bind[i].inverse;
                huesos[i].SetPositionAndRotation(w.GetColumn(3), w.rotation);
            }
        }
    }

    static int Profundidad(Transform t) { int d = 0; while (t != null) { d++; t = t.parent; } return d; }

    void Update()
    {
        if (EnPoseT) return;
        ActualizarAnimacion();
        ActualizarFantasmas();
        if (estado == Est.Muerto) return;

        danoReciente = Mathf.Max(0f, danoReciente - Vida.MaxHealth * 0.05f * Time.deltaTime);

        if (!JugadorOk)
        {
            agente.isStopped = true;
            Reproducir("Guardia");
            return;
        }

        Vector3 hacia = pj.transform.position - transform.position; hacia.y = 0f;
        float dist = hacia.magnitude;

        switch (estado)
        {
            case Est.Provocar:
                Mirar(hacia, 6f);
                if (Time.time >= finEstado) Entrar(Est.Perseguir);
                break;
            case Est.Perseguir: Perseguir(hacia, dist); break;
            case Est.Dash: Dash(dist); break;
            case Est.Esquivar: Esquivar(); break;
            case Est.Atacar: Atacar(hacia, dist); break;
            case Est.Aturdido:
            case Est.Golpeado:
                if (Time.time >= finEstado) Entrar(estado == Est.Aturdido ? Est.Provocar : Est.Perseguir);
                break;
        }
    }

    // ---------------------------------------------------------------
    // Estados
    // ---------------------------------------------------------------

    void Entrar(Est nuevo)
    {
        estado = nuevo;
        switch (nuevo)
        {
            case Est.Provocar:
                agente.isStopped = true;
                Reproducir("Provocar");
                finEstado = Time.time + Mathf.Clamp(Largo("Provocar", 1.6f), 1f, 2.2f);
                break;
            case Est.Perseguir:
                agente.isStopped = false;
                agente.speed = velocidadCorrer;
                break;
            case Est.Dash:
                agente.isStopped = true;
                Reproducir("Dash");
                finEstado = Time.time + 0.4f;
                break;
            case Est.Esquivar:
                agente.isStopped = true;
                finEstado = Time.time + 0.2f;
                break;
            case Est.Aturdido:
                agente.isStopped = true;
                Reproducir("Aturdido");
                finEstado = Time.time + duracionAturdido;
                proximoAturdir = Time.time + duracionAturdido + 7f;
                break;
            case Est.Golpeado:
                agente.isStopped = true;
                Reproducir("Golpeado");
                finEstado = Time.time + 0.35f;
                break;
        }
    }

    void Perseguir(Vector3 hacia, float dist)
    {
        if (Time.time >= proximoDestino)
        {
            proximoDestino = Time.time + 0.15f;
            agente.SetDestination(pj.transform.position);
        }
        Reproducir(agente.velocity.magnitude > 1f ? "Correr" : "Guardia");

        if (dist <= alcanceGolpe)
        {
            EmpezarAtaque(dist);
            return;
        }
        if (Time.time < proximoChequeo) return;
        proximoChequeo = Time.time + 0.25f;

        // Esquivar si lo estan apuntando
        if (Time.time >= proximoEsquive && MeApuntan() && Random.value < 0.4f)
        {
            float lado = Random.value < 0.5f ? 1f : -1f;
            Vector3 perp = Vector3.Cross(Vector3.up, hacia.normalized) * lado;
            if (!LibreHacia(perp, 4f)) { perp = -perp; lado = -lado; }
            if (LibreHacia(perp, 4f))
            {
                dirMovimiento = perp;
                Reproducir(lado > 0f ? "EsquivarDer" : "EsquivarIzq");
                proximoEsquive = Time.time + Random.Range(2f, 3.5f);
                Entrar(Est.Esquivar);
                return;
            }
        }

        // Dash hacia el jugador
        if (Time.time >= proximoDash && dist > 6f && dist < 24f && HayVista())
        {
            dirMovimiento = hacia.normalized;
            proximoDash = Time.time + Random.Range(3f, 5.5f);
            Entrar(Est.Dash);
        }
    }

    void Dash(float dist)
    {
        Vector3 hacia = pj.transform.position - transform.position; hacia.y = 0f;
        dirMovimiento = Vector3.Slerp(dirMovimiento, hacia.normalized, 6f * Time.deltaTime);
        Mirar(dirMovimiento, 30f);
        if (dist > 1.9f) agente.Move(dirMovimiento * velocidadDash * Time.deltaTime);
        Estela();
        if (Time.time >= finEstado || dist <= 1.9f)
        {
            if (dist <= alcanceGolpe + 0.3f) EmpezarAtaque(dist);
            else Entrar(Est.Perseguir);
        }
    }

    void Esquivar()
    {
        agente.Move(dirMovimiento * velocidadEsquive * Time.deltaTime);
        Estela();
        if (Time.time >= finEstado) Entrar(Est.Perseguir);
    }

    void EmpezarAtaque(float dist)
    {
        estado = Est.Atacar;
        agente.isStopped = true;
        golpes.Clear();
        ataqueAcerto = false;
        esGolpeFuerte = false;
        string clip;
        float r = Random.value;

        if (dist < 4.5f && r < 0.15f && TieneClip("Pisoton"))
        {
            clip = "Pisoton";
            golpes.Add(new Golpe { momento = 0.5f, dano = 25f, alcance = 5f, empuje = 10f, arriba = 6f, area = true });
        }
        else if (r < 0.32f && TieneClip("GolpeFuerte"))
        {
            clip = "GolpeFuerte";
            esGolpeFuerte = true;
            golpes.Add(new Golpe { momento = 0.55f, dano = 35f, alcance = 2.6f, empuje = 14f, arriba = 4f });
        }
        else if (r < 0.52f && TieneClip("Patada"))
        {
            clip = "Patada";
            golpes.Add(new Golpe { momento = 0.45f, dano = 20f, alcance = 2.6f, empuje = 9f, arriba = 2f });
        }
        else
        {
            clip = "Combo";
            golpes.Add(new Golpe { momento = momentosCombo[0], dano = 9f, alcance = 2.2f, empuje = 2f });
            // El 2do golpe es un gancho que lanza al jugador por el aire (y se hace dano al caer)
            golpes.Add(new Golpe { momento = momentosCombo[1], dano = 9f, alcance = 2.3f, empuje = 3f, lanzar = fuerzaLanzamiento });
            golpes.Add(new Golpe { momento = momentosCombo[2], dano = 14f, alcance = 2.3f, empuje = 7f, arriba = 3f });
        }

        float porDefecto = clip == "Combo" ? 1.3f : clip == "Pisoton" ? 1.4f : 1.1f;
        duracionAtaque = Largo(clip, porDefecto) / 1.15f;   // un poquito mas rapido: superfuerza
        inicioAtaque = Time.time;
        Reproducir(clip, 1.15f);
    }

    void Atacar(Vector3 hacia, float dist)
    {
        float t = (Time.time - inicioAtaque) / Mathf.Max(0.1f, duracionAtaque);
        // Solo sigue al jugador al principio (asi se le puede esquivar)
        if (t < 0.4f)
        {
            Mirar(hacia, 10f);
            if (dist > 1.4f && t < 0.25f) agente.Move(transform.forward * 3f * Time.deltaTime);
        }

        foreach (Golpe g in golpes)
        {
            if (g.hecho || t < g.momento) continue;
            g.hecho = true;
            Vector3 alJugador = pj.transform.position - transform.position; alJugador.y = 0f;
            bool alcanza = alJugador.magnitude <= g.alcance && (g.area || Vector3.Dot(transform.forward, alJugador.normalized) > 0.35f);
            if (!alcanza) continue;
            ataqueAcerto = true;
            vidaJugador.TakeDamage(g.dano, gameObject);
            Sensaciones.Sacudir(g.lanzar > 0f || g.empuje > 8f ? 1.2f : 0.6f);
            if (g.lanzar > 0f && !lanzando) StartCoroutine(Lanzar(alJugador.normalized * g.empuje, g.lanzar));
            else if (!lanzando) StartCoroutine(Empujar(alJugador.normalized * g.empuje + Vector3.up * g.arriba));
        }

        if (t >= 1f)
        {
            // Fallo el golpe fuerte: queda desbalanceado
            if (esGolpeFuerte && !ataqueAcerto && Time.time >= proximoAturdir && Random.value < 0.7f) Entrar(Est.Aturdido);
            else Entrar(Est.Perseguir);
        }
    }

    // Mientras no haya animacion de morir: se va de espaldas al piso
    System.Collections.IEnumerator CaerSinAnimacion()
    {
        if (grafo.IsValid()) grafo.Stop();
        Quaternion inicio = transform.rotation;
        Quaternion fin = inicio * Quaternion.Euler(-85f, 0f, 0f);
        Vector3 p0 = transform.position;
        float t = 0f;
        while (t < 1f)
        {
            t += Time.deltaTime / 0.6f;
            float k = t * t;
            transform.rotation = Quaternion.Slerp(inicio, fin, k);
            transform.position = p0 + Vector3.up * 0.15f * k;
            yield return null;
        }
    }

    // Lanzar al jugador hacia arriba: usa la fisica del jugador de la plantilla,
    // asi al caer recibe dano por caida (con su sonido).
    bool lanzando;
    float minCaidaAntes, maxCaidaAntes;
    static System.Reflection.FieldInfo campoUltimoSalto;

    System.Collections.IEnumerator Lanzar(Vector3 horizontal, float fuerza)
    {
        lanzando = true;
        minCaidaAntes = pj.MinSpeedForFallDamage;
        maxCaidaAntes = pj.MaxSpeedForFallDamage;
        // Solo mientras va volando: que una caida de ~5 m ya duela
        pj.MinSpeedForFallDamage = Mathf.Min(minCaidaAntes, fuerza * 0.55f);
        pj.MaxSpeedForFallDamage = Mathf.Max(pj.MinSpeedForFallDamage + 4f, fuerza * 1.6f);

        // Que el jugador no se "pegue" al piso el primer instante (igual que cuando salta)
        if (campoUltimoSalto == null)
            campoUltimoSalto = typeof(PlayerCharacterController).GetField("m_LastTimeJumped",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        if (campoUltimoSalto != null) campoUltimoSalto.SetValue(pj, Time.time);
        pj.CharacterVelocity = horizontal + Vector3.up * fuerza;

        // Esperar a que despegue y vuelva a tocar el piso
        float limite = Time.time + 5f;
        bool despego = false;
        while (Time.time < limite && pj != null)
        {
            if (!pj.IsGrounded) despego = true;
            else if (despego) break;
            yield return null;
        }
        yield return null;   // un cuadro mas para que la plantilla aplique el dano al caer
        if (despego) Sensaciones.Sacudir(1f);
        RestaurarCaida();
    }

    void RestaurarCaida()
    {
        if (!lanzando) return;
        lanzando = false;
        if (pj != null)
        {
            pj.MinSpeedForFallDamage = minCaidaAntes;
            pj.MaxSpeedForFallDamage = maxCaidaAntes;
        }
    }

    // Mandar volando al jugador: lo movemos directo unos instantes
    // (si solo le sumamos velocidad, el control del jugador la frena al tocar el piso)
    System.Collections.IEnumerator Empujar(Vector3 fuerza)
    {
        CharacterController cc = pj != null ? pj.GetComponent<CharacterController>() : null;
        if (cc == null) yield break;
        Vector3 v = fuerza;
        float t = 0f;
        while (t < 0.45f && cc != null && cc.enabled)
        {
            t += Time.deltaTime;
            cc.Move(v * Time.deltaTime);
            v = Vector3.Lerp(v, Vector3.zero, 6f * Time.deltaTime);
            v.y -= 15f * Time.deltaTime;
            yield return null;
        }
    }

    // ---------------------------------------------------------------
    // Dano
    // ---------------------------------------------------------------

    void AlRecibirDano(float dano, GameObject fuente)
    {
        if (estado == Est.Muerto) return;

        // Aturdido: recibe el doble
        if (estado == Est.Aturdido && !aplicandoExtra && Vida.CurrentHealth > 0f)
        {
            aplicandoExtra = true;
            Vida.TakeDamage(dano, null);
            aplicandoExtra = false;
        }

        danoReciente += dano;
        if (estado != Est.Aturdido && Time.time >= proximoAturdir && danoReciente > Vida.MaxHealth * danoParaAturdir)
        {
            danoReciente = 0f;
            Entrar(Est.Aturdido);
            return;
        }

        if (estado == Est.Perseguir && Time.time >= proximoGolpeado && Random.value < 0.15f && TieneClip("Golpeado"))
        {
            proximoGolpeado = Time.time + 2f;
            Entrar(Est.Golpeado);
        }
    }

    void AlMorir()
    {
        estado = Est.Muerto;
        if (agente != null) agente.enabled = false;
        Collider c = GetComponent<Collider>();
        if (c != null) c.enabled = false;
        if (TieneClip("Morir")) Reproducir("Morir", 1f, 0.1f);
        else StartCoroutine(CaerSinAnimacion());
        if (Activo == this) Activo = null;
        Destroy(gameObject, 10f);
    }

    // ---------------------------------------------------------------
    // Utilidades
    // ---------------------------------------------------------------

    void Mirar(Vector3 dir, float rapidez)
    {
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.001f) return;
        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), rapidez * Time.deltaTime);
    }

    bool MeApuntan()
    {
        if (camaraJugador == null) return false;
        Vector3 d = (transform.position + Vector3.up * 1.2f) - camaraJugador.transform.position;
        return d.magnitude < 30f && Vector3.Dot(camaraJugador.transform.forward, d.normalized) > 0.975f;
    }

    bool LibreHacia(Vector3 dir, float dist)
    {
        return !NavMesh.Raycast(transform.position, transform.position + dir * dist, out _, NavMesh.AllAreas);
    }

    bool HayVista()
    {
        Vector3 o = transform.position + Vector3.up * 1.6f;
        Vector3 d = camaraJugador != null ? camaraJugador.transform.position - o : pj.transform.position + Vector3.up - o;
        foreach (RaycastHit h in Physics.RaycastAll(o, d.normalized, d.magnitude, ~0, QueryTriggerInteraction.Ignore))
        {
            if (h.collider.transform.IsChildOf(transform) || h.collider.transform.IsChildOf(pj.transform)) continue;
            if (h.collider.name == "ParedInvisible") continue;
            return false;
        }
        return true;
    }

    // ---------------------------------------------------------------
    // Estela de supervelocidad (copias fantasma que se desvanecen)
    // ---------------------------------------------------------------

    class Fantasma { public GameObject go; public Mesh malla; public MeshRenderer mr; public float inicio; }
    readonly List<Fantasma> fantasmas = new List<Fantasma>();
    static Material matFantasma;
    MaterialPropertyBlock bloque;

    void Estela()
    {
        if (Time.time < proximoFantasma || modelo == null) return;
        proximoFantasma = Time.time + 0.035f;
        if (matFantasma == null)
        {
            matFantasma = new Material(Shader.Find("Sprites/Default"));
            matFantasma.color = new Color(0.45f, 0.75f, 1f, 0.45f);
        }
        foreach (SkinnedMeshRenderer smr in modelo.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            Mesh m = new Mesh();
            smr.BakeMesh(m, true);
            GameObject g = new GameObject("Estela");
            g.transform.SetPositionAndRotation(smr.transform.position, smr.transform.rotation);
            g.AddComponent<MeshFilter>().sharedMesh = m;
            MeshRenderer mr = g.AddComponent<MeshRenderer>();
            Material[] mats = new Material[Mathf.Max(1, m.subMeshCount)];
            for (int i = 0; i < mats.Length; i++) mats[i] = matFantasma;
            mr.sharedMaterials = mats;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            fantasmas.Add(new Fantasma { go = g, malla = m, mr = mr, inicio = Time.time });
        }
    }

    void ActualizarFantasmas()
    {
        if (fantasmas.Count == 0) return;
        if (bloque == null) bloque = new MaterialPropertyBlock();
        for (int i = fantasmas.Count - 1; i >= 0; i--)
        {
            Fantasma f = fantasmas[i];
            float edad = (Time.time - f.inicio) / 0.3f;
            if (edad >= 1f)
            {
                Destroy(f.go);
                Destroy(f.malla);
                fantasmas.RemoveAt(i);
                continue;
            }
            bloque.SetColor("_Color", new Color(0.45f, 0.75f, 1f, 0.45f * (1f - edad)));
            f.mr.SetPropertyBlock(bloque);
        }
    }

    // ---------------------------------------------------------------
    // Animaciones (mezcla por codigo, con fundido entre una y otra)
    // ---------------------------------------------------------------

    AnimationClip[] animaciones;
    PlayableGraph grafo;
    AnimationMixerPlayable mezcla;
    readonly List<AnimationClipPlayable> reproductores = new List<AnimationClipPlayable>();
    readonly List<AnimationClip> clipsUsados = new List<AnimationClip>();
    int actual = -1;
    float velocidadFundido = 7f;

    void PrepararAnimaciones()
    {
        if (animador == null || animaciones == null || animaciones.Length == 0) return;
        foreach (AnimationClip c in animaciones) if (c != null && !clipsUsados.Contains(c)) clipsUsados.Add(c);
        if (clipsUsados.Count == 0) return;

        grafo = PlayableGraph.Create("Jefe");
        grafo.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
        mezcla = AnimationMixerPlayable.Create(grafo, clipsUsados.Count);
        for (int i = 0; i < clipsUsados.Count; i++)
        {
            AnimationClipPlayable p = AnimationClipPlayable.Create(grafo, clipsUsados[i]);
            p.SetApplyFootIK(true);
            grafo.Connect(p, 0, mezcla, i);
            mezcla.SetInputWeight(i, 0f);
            reproductores.Add(p);
        }
        AnimationPlayableOutput salida = AnimationPlayableOutput.Create(grafo, "Salida", animador);
        salida.SetSourcePlayable(mezcla);
        grafo.Play();
    }

    int Indice(string clave)
    {
        string k = clave.ToLower();
        for (int i = 0; i < clipsUsados.Count; i++)
            if (clipsUsados[i].name.ToLower().Contains(k)) return i;
        return -1;
    }

    bool TieneClip(string clave) => Indice(clave) >= 0;

    float Largo(string clave, float porDefecto)
    {
        int i = Indice(clave);
        return i >= 0 ? clipsUsados[i].length : porDefecto;
    }

    void Reproducir(string clave, float velocidad = 1f, float fundido = -1f)
    {
        if (!grafo.IsValid()) return;
        int i = Indice(clave);
        // Si falta alguna animacion, usar la mas parecida que haya
        if (i < 0 && (clave == "Dash" || clave.StartsWith("Esquivar"))) i = Indice("Correr");
        if (i < 0) i = Indice("Guardia");
        if (i < 0) return;
        if (fundido > 0f) velocidadFundido = 1f / fundido; else velocidadFundido = 7f;
        if (i == actual && clipsUsados[i].isLooping) { reproductores[i].SetSpeed(velocidad); return; }
        actual = i;
        if (!clipsUsados[i].isLooping) reproductores[i].SetTime(0);   // los ataques arrancan desde el principio
        reproductores[i].SetSpeed(velocidad);
        reproductores[i].Play();
    }

    void ActualizarAnimacion()
    {
        if (!grafo.IsValid() || actual < 0) return;
        float suma = 0f;
        for (int i = 0; i < reproductores.Count; i++)
        {
            float w = Mathf.MoveTowards(mezcla.GetInputWeight(i), i == actual ? 1f : 0f, velocidadFundido * Time.deltaTime);
            mezcla.SetInputWeight(i, w);
            suma += w;
            // Las que terminaron y ya no se ven: pausar para no gastar
            if (w <= 0f && i != actual) reproductores[i].Pause();
            // Las que no se repiten se quedan en el ultimo cuadro
            if (!clipsUsados[i].isLooping && reproductores[i].GetTime() >= clipsUsados[i].length) reproductores[i].Pause();
        }
        if (suma > 0.001f && Mathf.Abs(suma - 1f) > 0.01f)
            for (int i = 0; i < reproductores.Count; i++) mezcla.SetInputWeight(i, mezcla.GetInputWeight(i) / suma);
    }
}
