using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using Unity.FPS.AI;
using Unity.FPS.Game;
using Unity.FPS.Gameplay;

// Sistema de rondas: hace aparecer oleadas de enemigos que cada ronda
// son mas y tienen mas vida. Va en un objeto vacio de la escena.
public class GestorRondas : MonoBehaviour
{
    [Header("Enemigos")]
    [Tooltip("Prefabs de los enemigos que pueden aparecer")]
    public GameObject[] prefabsEnemigos;

    [Tooltip("Objetos vacios que marcan donde aparecen los enemigos")]
    public Transform[] puntosAparicion;

    [Header("Tipos de soldado (se llenan solos)")]
    public GameObject armaEscopeta;
    public GameObject armaAmetralladora;
    public GameObject armaFrancotirador;
    [Tooltip("Cuerpos de Mixamo de Assets/Personajes (se llenan solos)")]
    public GameObject[] modelosCriollos;
    [Tooltip("Ronda desde la que aparece cada tipo")]
    public int rondaAsaltantes = 2;
    public int rondaFrancotiradores = 3;
    public int rondaPesados = 4;
    [Tooltip("Maximo vivos al tiempo de pesados y de francotiradores")]
    public int maxEspecialesVivos = 2;

    [Header("Protagonista")]
    [Tooltip("Modelo del protagonista (Assets/Protagonista). Sus brazos reemplazan los de las armas. Se llena con Herramientas > Preparar protagonista")]
    public GameObject protagonistaModelo;
    [Tooltip("Animaciones del cuerpo completo del protagonista (se llenan solas con Herramientas > Preparar protagonista)")]
    public AnimationClip protagonistaQuieto, protagonistaCaminar, protagonistaCorrer;
    [Tooltip("Caminata imponente para la cinematica (opcional). Pongan el .fbx de Mixamo en Assets/Protagonista/Animaciones y corran Herramientas > Preparar protagonista")]
    public AnimationClip protagonistaCaminarCinematica;
    [Range(0.5f, 1.6f)] public float velocidadCaminarCinematica = 1f;
    [Tooltip("El jugador usa el cuerpo completo del protagonista (piernas al mirar abajo, sombra completa)")]
    public bool cuerpoCompleto = true;

    [Header("Cinematica")]
    [Tooltip("Vuelo de camara por Monserrate antes de la ronda 1 (se salta con ESPACIO)")]
    public bool cinematicaInicial = true;

    [Header("Rondas especiales")]
    [Tooltip("Para probar: escojan una y saldra en TODAS las rondas desde la 1. Dejenlo en Ninguna para jugar normal.")]
    public TipoEspecial probarRondaEspecial = TipoEspecial.Ninguna;

    [Header("Granadas (se llenan solos)")]
    public GameObject vfxExplosion;
    public AudioClip sonidoExplosion;

    [Header("Jefe (se llena solo con Herramientas > Preparar jefe)")]
    [Tooltip("Ajuste de la cabeza del jefe. Abranlo con Herramientas > Hitbox del jefe")]
    public AjusteHitbox ajusteHitboxJefe;
    public GameObject jefeModelo;
    public AnimationClip[] jefeAnimaciones;
    public string nombreJefe = "EL COLOSO";
    [Tooltip("Cada cuantas rondas sale el jefe")]
    public int rondaJefe = 5;
    public float vidaJefe = 1500f;

    [Header("Rondas")]
    public int enemigosRonda1 = 5;
    public int enemigosExtraPorRonda = 3;
    [Tooltip("Maximo de enemigos vivos al mismo tiempo, para que el PC no se trabe")]
    public int maxEnemigosVivos = 15;
    [Tooltip("Segundos entre la aparicion de un enemigo y el siguiente")]
    public float tiempoEntreApariciones = 1.5f;
    [Tooltip("Segundos de descanso entre rondas")]
    public float tiempoDescanso = 10f;

    [Header("Dificultad")]
    [Tooltip("Cuanto sube la vida de los enemigos cada ronda (0.1 = 10%)")]
    public float aumentoVidaPorRonda = 0.1f;
    [Tooltip("Los enemigos no aparecen mas cerca que esto del jugador")]
    public float distanciaMinimaAlJugador = 15f;

    public int RondaActual { get; private set; }
    public int EnemigosRestantes => enemigosVivos + enemigosPorAparecer + (jefePendiente ? 1 : 0);
    bool jefePendiente;
    public bool EnDescanso => enDescanso;
    public float TiempoRestanteDescanso => tiempoRestanteDescanso;
    public bool Preparando => preparando;
    public int Record => record;

    int enemigosPorAparecer;
    int enemigosVivos;
    float tiempoRestanteDescanso;
    bool enDescanso;
    int record;
    bool jugadorMuerto;
    bool preparando;

    Transform jugador;
    Health vidaJugador;
    readonly Dictionary<ClaseSoldado, int> vivosPorClase = new Dictionary<ClaseSoldado, int>();
    readonly HashSet<ClaseSoldado> clasesVistas = new HashSet<ClaseSoldado>();
    PatrolPath rutaHaciaJugador;

#if UNITY_EDITOR
    // Llenar las armas solas con los modelos del paquete Low Poly Weapons
    void OnValidate() { BuscarArmas(); }
    void Reset() { BuscarArmas(); }

    void BuscarArmas()
    {
        if (ajusteHitboxJefe == null)
        {
            ajusteHitboxJefe = UnityEditor.AssetDatabase.LoadAssetAtPath<AjusteHitbox>("Assets/Jefe/AjusteHitboxJefe.asset");
            if (ajusteHitboxJefe == null)
                UnityEditor.EditorApplication.delayCall += () =>
                {
                    if (this == null || ajusteHitboxJefe != null) return;
                    ajusteHitboxJefe = UnityEditor.AssetDatabase.LoadAssetAtPath<AjusteHitbox>("Assets/Jefe/AjusteHitboxJefe.asset");
                    if (ajusteHitboxJefe == null)
                    {
                        ajusteHitboxJefe = ScriptableObject.CreateInstance<AjusteHitbox>();
                        UnityEditor.AssetDatabase.CreateAsset(ajusteHitboxJefe, "Assets/Jefe/AjusteHitboxJefe.asset");
                        UnityEditor.AssetDatabase.SaveAssets();
                    }
                    UnityEditor.EditorUtility.SetDirty(this);
                };
        }
        const string carpeta = "Assets/Low Poly Weapons VOL.1/Prefabs/";
        if (armaEscopeta == null) armaEscopeta = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(carpeta + "Bennelli_M4.prefab");
        if (armaAmetralladora == null) armaAmetralladora = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(carpeta + "M249.prefab");
        if (armaFrancotirador == null) armaFrancotirador = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(carpeta + "M107.prefab");

        // Personajes criollos: todos los .fbx humanoides de Assets/Personajes
        if (UnityEditor.AssetDatabase.IsValidFolder("Assets/Personajes"))
        {
            List<GameObject> lista = new List<GameObject>();
            foreach (string guid in UnityEditor.AssetDatabase.FindAssets("t:Model", new[] { "Assets/Personajes" }))
            {
                string ruta = UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
                if (!ruta.ToLower().EndsWith(".fbx")) continue;
                Avatar av = null;
                foreach (Object o in UnityEditor.AssetDatabase.LoadAllAssetsAtPath(ruta)) if (o is Avatar a) { av = a; break; }
                GameObject go = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(ruta);
                if (go != null && av != null && av.isHuman && av.isValid) lista.Add(go);
            }
            if (lista.Count > 0) modelosCriollos = lista.ToArray();
        }

        if (vfxExplosion == null) vfxExplosion = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/FPS/Prefabs/VFX/VFX_Explosion.prefab");
        if (sonidoExplosion == null) sonidoExplosion = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/FPS/Audio/SFX/Weapons/Launcher_Explosion.wav");

        // Jefe: Assets/Jefe/Jefe.fbx y sus animaciones
        GameObject jm = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Jefe/Jefe.fbx");
        if (jm != null)
        {
            jefeModelo = jm;
            if (UnityEditor.AssetDatabase.IsValidFolder("Assets/Jefe/Animaciones"))
            {
                List<AnimationClip> clips = new List<AnimationClip>();
                foreach (string guid in UnityEditor.AssetDatabase.FindAssets("t:Model", new[] { "Assets/Jefe/Animaciones" }))
                    foreach (Object o in UnityEditor.AssetDatabase.LoadAllAssetsAtPath(UnityEditor.AssetDatabase.GUIDToAssetPath(guid)))
                        if (o is AnimationClip c && !c.name.StartsWith("__preview__")) clips.Add(c);
                if (clips.Count > 0) jefeAnimaciones = clips.ToArray();
            }
        }
    }
#endif

    void Awake()
    {
        // Antes que cualquier arma arranque, para que usen los brazos del protagonista
        BrazosProtagonista.Modelo = protagonistaModelo;
        CuerpoProtagonista.ClipQuieto = protagonistaQuieto;
        CuerpoProtagonista.ClipCaminar = protagonistaCaminar;
        CuerpoProtagonista.ClipCorrer = protagonistaCorrer;
        CuerpoProtagonista.ClipCaminarCine = protagonistaCaminarCinematica;
        CuerpoProtagonista.VelocidadClipCine = velocidadCaminarCinematica;
        if (cuerpoCompleto && protagonistaModelo != null) CuerpoProtagonista.Crear(protagonistaModelo);
    }

    void Start()
    {
#if UNITY_EDITOR
        BuscarArmas();
#endif
        PlayerCharacterController pj = FindAnyObjectByType<PlayerCharacterController>();
        if (pj == null)
        {
            Debug.LogError("GestorRondas: no encontre al jugador en la escena.");
            enabled = false;
            return;
        }
        jugador = pj.transform;
        vidaJugador = pj.GetComponent<Health>();
        if (vidaJugador != null)
        {
            vidaJugador.OnDie += () => jugadorMuerto = true;
        }

        if (prefabsEnemigos == null || prefabsEnemigos.Length == 0 ||
            puntosAparicion == null || puntosAparicion.Length == 0)
        {
            Debug.LogError("GestorRondas: faltan prefabs de enemigos o puntos de aparicion en el Inspector.");
            enabled = false;
            return;
        }

        // Ruta de un solo punto: el jugador. Asi los robots caminan hacia el
        // aunque no lo esten viendo.
        GameObject ruta = new GameObject("RutaHaciaJugador");
        rutaHaciaJugador = ruta.AddComponent<PatrolPath>();
        rutaHaciaJugador.PathNodes = new List<Transform> { jugador };
        rutaHaciaJugador.EnemiesToAssign = new List<EnemyController>();

        record = PlayerPrefs.GetInt("RecordRonda", 0);
        Puntos.Reiniciar();

        // Agregar el HUD si no esta puesto
        if (GetComponent<HUDRondas>() == null)
        {
            gameObject.AddComponent<HUDRondas>();
        }
        // Sensaciones (sacudon, numeros de dano, sonidos), estadisticas y pantalla final
        Estadisticas.Reiniciar();
        SistemaCoberturas.Reiniciar();   // por si se volvio a cargar el nivel (Jugar de nuevo)
        if (GetComponent<Sensaciones>() == null) gameObject.AddComponent<Sensaciones>();
        if (GetComponent<PantallaFinal>() == null) gameObject.AddComponent<PantallaFinal>();
        RondasEspeciales especiales = GetComponent<RondasEspeciales>();
        if (especiales == null) especiales = gameObject.AddComponent<RondasEspeciales>();
        especiales.forzar = probarRondaEspecial;

        // Mecanicas del jugador: barrida y saltar muros, machetazo (V), granadas (G / T)
        if (pj.GetComponent<BrazosProcedurales>() == null) pj.gameObject.AddComponent<BrazosProcedurales>();
        if (pj.GetComponent<MovimientoAvanzado>() == null) pj.gameObject.AddComponent<MovimientoAvanzado>();
        if (pj.GetComponent<Machete>() == null) pj.gameObject.AddComponent<Machete>();
        Granadas gr = pj.GetComponent<Granadas>();
        if (gr == null) gr = pj.gameObject.AddComponent<Granadas>();
        gr.vfxExplosion = vfxExplosion;
        gr.sonidoExplosion = sonidoExplosion;

        if (cinematicaInicial && probarRondaEspecial == TipoEspecial.Ninguna && GetComponent<CinematicaInicial>() == null)
            gameObject.AddComponent<CinematicaInicial>();
        StartCoroutine(CicloDeRondas());
    }

    IEnumerator CicloDeRondas()
    {
        // Esperar a que termine la cinematica inicial
        while (CinematicaInicial.Corriendo) yield return null;

        // Unos segundos para prepararse antes de la primera ronda
        preparando = true;
        yield return new WaitForSeconds(3f);
        preparando = false;

        while (true)
        {
            RondaActual++;
            if (RondaActual > 1 && Granadas.Instancia != null) Granadas.Instancia.SumarRonda();
            if (RondaActual > record)
            {
                record = RondaActual;
                PlayerPrefs.SetInt("RecordRonda", record);
                PlayerPrefs.Save();
            }

            enemigosPorAparecer = enemigosRonda1 + (RondaActual - 1) * enemigosExtraPorRonda;
            bool rondaDeJefe = jefeModelo != null && rondaJefe > 0 && RondaActual % rondaJefe == 0;

            // Ronda especial (apagon, aguacero, estampida)
            if (RondasEspeciales.Instancia != null)
                enemigosPorAparecer = Mathf.RoundToInt(enemigosPorAparecer * RondasEspeciales.Instancia.EmpezarRonda(RondaActual, rondaDeJefe));

            // Ronda de jefe: sale unos segundos despues de empezar
            if (rondaDeJefe)
            {
                jefePendiente = true;
                StartCoroutine(JefeEnUnRato(4f));
            }

            // Ir sacando enemigos sin pasar del maximo de vivos
            while (enemigosPorAparecer > 0)
            {
                if (JugadorMuerto()) yield break;

                if (enemigosVivos < maxEnemigosVivos)
                {
                    if (AparecerEnemigo())
                    {
                        enemigosPorAparecer--;
                    }
                }
                yield return new WaitForSeconds(tiempoEntreApariciones * (RondasEspeciales.Actual == TipoEspecial.Estampida ? 0.55f : 1f));
            }

            // Esperar a que mueran todos (y a que salga el jefe si toca)
            while (enemigosVivos > 0 || jefePendiente)
            {
                if (JugadorMuerto()) yield break;
                yield return null;
            }

            if (RondasEspeciales.Instancia != null) RondasEspeciales.Instancia.TerminarRonda();

            // Avisar que termino la ronda (cada cierto numero de rondas sale la pantalla de mejoras)
            if (GestorMejoras.Instancia != null)
            {
                GestorMejoras.Instancia.RondaTerminada(RondaActual);
            }

            // Descanso (si se esta escogiendo mejora, el juego esta en pausa y el tiempo no corre)
            enDescanso = true;
            tiempoRestanteDescanso = tiempoDescanso;
            while (tiempoRestanteDescanso > 0f)
            {
                tiempoRestanteDescanso -= Time.deltaTime;
                yield return null;
            }
            enDescanso = false;
        }
    }

    // Devuelve true si logro sacar un enemigo
    bool AparecerEnemigo()
    {
        Transform punto = ElegirPunto();

        // Ajustar la posicion al piso caminable (NavMesh) mas cercano
        if (!NavMesh.SamplePosition(punto.position, out NavMeshHit hit, 10f, NavMesh.AllAreas))
        {
            Debug.LogWarning("GestorRondas: el punto '" + punto.name +
                "' esta lejos del piso azul (NavMesh). Muevalo encima del piso caminable.", punto);
            return false;
        }
        Vector3 posicion = hit.position;

        GameObject prefab = prefabsEnemigos[Random.Range(0, prefabsEnemigos.Length)];
        ClaseSoldado clase = ElegirClase();
        GameObject enemigo = CrearEnemigo(prefab, posicion, punto.rotation, clase);
        // Desde la ronda 2 los soldados tambien tiran granadas
        if (RondaActual >= 2 && (clase == ClaseSoldado.Soldado || clase == ClaseSoldado.Pesado))
            enemigo.AddComponent<LanzaGranadasEnemigo>();
        RondasEspeciales.AjustarEnemigo(enemigo);
        TipoSoldado tipo = enemigo.GetComponent<TipoSoldado>();
        int puntosBaja = tipo != null ? tipo.PuntosPorBaja : 50;
        vivosPorClase[clase] = VivosDe(clase) + 1;

        // La primera vez que sale un tipo especial, avisar en pantalla
        if (clase != ClaseSoldado.Soldado && clasesVistas.Add(clase) && HUDRondas.Instancia != null)
        {
            HUDRondas.Instancia.AvisoAmenaza("¡CUIDADO! " + TipoSoldado.Nombre(clase));
        }

        Health vida = enemigo.GetComponent<Health>();
        if (vida == null)
        {
            Debug.LogWarning("GestorRondas: el enemigo " + prefab.name + " no tiene componente Health.");
            return true;
        }

        // Mas vida en cada ronda
        vida.MaxHealth *= 1f + aumentoVidaPorRonda * (RondaActual - 1);
        Transform cuerpo = enemigo.transform;

        // Marcador de impacto en el HUD cuando las balas del jugador le pegan
        bool golpeadoPorJugador = false;
        bool ultimoGolpeDelJugador = false;
        vida.OnDamaged += (dano, fuente) =>
        {
            if (fuente != null) ultimoGolpeDelJugador = EsDelJugador(fuente);
            if (!EsDelJugador(fuente)) return;
            golpeadoPorJugador = true;
            Puntos.Agregar(10);
            if (HUDRondas.Instancia != null) HUDRondas.Instancia.MarcarImpacto(false);

            // Dano extra por la municion perforante del arma en la mano
            float extra = dano * (ArmaAccesorios.MultiplicadorDanoActivo - 1f);
            if (Sensaciones.Instancia != null) Sensaciones.Instancia.AlDanarEnemigo(vida, dano + Mathf.Max(0f, extra));
            if (extra > 0f && vida.CurrentHealth > 0f) vida.TakeDamage(extra, null);
        };

        vida.OnDie += () =>
        {
            enemigosVivos--;
            vivosPorClase[clase] = Mathf.Max(0, VivosDe(clase) - 1);

            // Lista de bajas arriba a la derecha
            if (HUDCriollo.Instancia != null)
            {
                HUDCriollo hud = HUDCriollo.Instancia;
                string arma = ultimoGolpeDelJugador ? hud.ArmaDelJugador() : "BOMBARDEO";
                string victima = tipo != null ? tipo.NombreEnemigo : "Costeño";
                hud.RegistrarBaja(hud.nombreJugador, true, arma, victima, false);
            }

            if (golpeadoPorJugador)
            {
                bool cabeza = Sensaciones.Instancia != null && Sensaciones.Instancia.UltimoFueCabeza(vida);
                Puntos.Agregar(puntosBaja + (cabeza ? 40 : 0));   // bono por tiro a la cabeza
                if (HUDRondas.Instancia != null) HUDRondas.Instancia.MarcarImpacto(true);
                Estadisticas.RegistrarBaja(false, cabeza);
                bool ultima = enemigosVivos == 0 && enemigosPorAparecer == 0 && !jefePendiente;
                if (Sensaciones.Instancia != null) Sensaciones.Instancia.AlMatar(vida, false, ultima);
            }

            if (GestorMejoras.Instancia != null)
            {
                GestorMejoras.Instancia.AlMatarEnemigo();
            }

            // Avisar para que tal vez caiga un power-up donde murio
            if (GestorPowerUps.Instancia != null && cuerpo != null)
            {
                GestorPowerUps.Instancia.IntentarSoltar(cuerpo.position);
            }
        };
        enemigosVivos++;

        EnemyController controlador = enemigo.GetComponent<EnemyController>();
        if (controlador != null)
        {
            controlador.PatrolPath = rutaHaciaJugador;
        }
        return true;
    }

    // Contenedor apagado: lo que se crea adentro no arranca todavia
    Transform almacen;

    IEnumerator JefeEnUnRato(float segundos)
    {
        yield return new WaitForSeconds(segundos);
        for (int intento = 0; intento < 20 && jefePendiente; intento++)
        {
            if (JugadorMuerto()) yield break;
            if (AparecerJefe()) break;
            yield return new WaitForSeconds(1f);
        }
        jefePendiente = false;
    }

    bool AparecerJefe()
    {
        Transform punto = ElegirPunto();
        if (!NavMesh.SamplePosition(punto.position, out NavMeshHit hit, 10f, NavMesh.AllAreas)) return false;

        int vez = Mathf.Max(1, RondaActual / Mathf.Max(1, rondaJefe));
        float vida = vidaJefe * (1f + 0.35f * (vez - 1));
        JefeColoso jefe = JefeColoso.Crear(jefeModelo, jefeAnimaciones, hit.position, punto.rotation, vida, nombreJefe);
        ZonasDano zonas = jefe.GetComponent<ZonasDano>();
        if (zonas != null) zonas.ajuste = ajusteHitboxJefe;
        Health h = jefe.GetComponent<Health>();
        Vector3 ultimaPos = hit.position;

        bool ultimoDelJugador = false;
        h.OnDamaged += (dano, fuente) =>
        {
            if (fuente != null) ultimoDelJugador = EsDelJugador(fuente);
            if (!EsDelJugador(fuente)) return;
            Puntos.Agregar(10);
            if (HUDRondas.Instancia != null) HUDRondas.Instancia.MarcarImpacto(false);
            float extra = dano * (ArmaAccesorios.MultiplicadorDanoActivo - 1f);
            if (Sensaciones.Instancia != null) Sensaciones.Instancia.AlDanarEnemigo(h, dano + Mathf.Max(0f, extra));
            if (extra > 0f && h.CurrentHealth > 0f) h.TakeDamage(extra, null);
        };
        h.OnDie += () =>
        {
            enemigosVivos--;
            bool cabeza = Sensaciones.Instancia != null && Sensaciones.Instancia.UltimoFueCabeza(h);
            Puntos.Agregar(1000);
            if (HUDRondas.Instancia != null) HUDRondas.Instancia.MarcarImpacto(true);
            Estadisticas.RegistrarBaja(true, cabeza);
            if (Sensaciones.Instancia != null) Sensaciones.Instancia.AlMatar(h, true, false);
            if (HUDCriollo.Instancia != null)
            {
                HUDCriollo hud = HUDCriollo.Instancia;
                hud.RegistrarBaja(hud.nombreJugador, true, ultimoDelJugador ? hud.ArmaDelJugador() : "?", nombreJefe, false);
            }
            if (GestorPowerUps.Instancia != null && jefe != null) GestorPowerUps.Instancia.IntentarSoltar(jefe.transform.position);
        };
        enemigosVivos++;
        if (HUDRondas.Instancia != null) HUDRondas.Instancia.AvisoAmenaza("¡CUIDADO! " + nombreJefe);
        return true;
    }

    int VivosDe(ClaseSoldado c) => vivosPorClase.TryGetValue(c, out int n) ? n : 0;

    // Escoge que tipo de soldado sale, segun la ronda
    ClaseSoldado ElegirClase()
    {
        // Estampida: solo asaltantes
        if (RondasEspeciales.Actual == TipoEspecial.Estampida && armaEscopeta != null) return ClaseSoldado.Asaltante;

        int r = RondaActual;
        float pSoldado = 10f;
        float pAsaltante = r >= rondaAsaltantes ? 3f + r * 0.3f : 0f;
        float pFranco = r >= rondaFrancotiradores && VivosDe(ClaseSoldado.Francotirador) < maxEspecialesVivos ? 1.5f + r * 0.15f : 0f;
        float pPesado = r >= rondaPesados && VivosDe(ClaseSoldado.Pesado) < maxEspecialesVivos ? 1f + r * 0.2f : 0f;
        if (armaEscopeta == null) pAsaltante = 0f;
        if (armaFrancotirador == null) pFranco = 0f;
        if (armaAmetralladora == null) pPesado = 0f;

        float total = pSoldado + pAsaltante + pFranco + pPesado;
        float x = Random.value * total;
        if ((x -= pSoldado) < 0f) return ClaseSoldado.Soldado;
        if ((x -= pAsaltante) < 0f) return ClaseSoldado.Asaltante;
        if ((x -= pFranco) < 0f) return ClaseSoldado.Francotirador;
        return pPesado > 0f ? ClaseSoldado.Pesado : ClaseSoldado.Soldado;
    }

    GameObject CrearEnemigo(GameObject prefab, Vector3 posicion, Quaternion rotacion, ClaseSoldado clase)
    {
        if (almacen == null)
        {
            GameObject a = new GameObject("AlmacenEnemigos");
            a.SetActive(false);
            almacen = a.transform;
        }

        // Se crea apagado para quitarle el marcador de brujula de la plantilla
        // antes de que arranque (la brujula no se usa en este juego)
        GameObject enemigo = Instantiate(prefab, posicion, rotacion, almacen);
        foreach (MonoBehaviour mb in enemigo.GetComponentsInChildren<MonoBehaviour>(true))
        {
            string tipo = mb.GetType().Name;
            if (tipo == "CompassElement" || tipo == "CompassMarker") DestroyImmediate(mb);
        }

        // Cambiar la IA de la plantilla por la IA tactica
        EnemyMobile iaVieja = enemigo.GetComponent<EnemyMobile>();
        if (iaVieja != null) iaVieja.enabled = false;
        if (enemigo.GetComponent<IASoldado>() == null) enemigo.AddComponent<IASoldado>();

        // Arma, vida, velocidad y forma de pelear segun el tipo
        TipoSoldado.Aplicar(enemigo, clase, armaEscopeta, armaAmetralladora, armaFrancotirador);

        // Cuerpo de Mixamo y accesorios criollos (sombreros, ruana, carriel...)
        AparienciaCriolla.Aplicar(enemigo, clase, modelosCriollos);

        // Tiros a la cabeza
        if (enemigo.GetComponent<ZonasDano>() == null) enemigo.AddComponent<ZonasDano>();

        enemigo.transform.SetParent(null, true);
        return enemigo;
    }

    bool EsDelJugador(GameObject fuente)
    {
        if (fuente == null || jugador == null) return false;
        return fuente.transform == jugador || fuente.transform.IsChildOf(jugador);
    }

    Transform ElegirPunto()
    {
        List<Transform> lejanos = new List<Transform>();
        foreach (Transform p in puntosAparicion)
        {
            if (p != null && Vector3.Distance(p.position, jugador.position) >= distanciaMinimaAlJugador)
            {
                lejanos.Add(p);
            }
        }

        if (lejanos.Count > 0)
        {
            return lejanos[Random.Range(0, lejanos.Count)];
        }
        return puntosAparicion[Random.Range(0, puntosAparicion.Length)];
    }

    bool JugadorMuerto()
    {
        return jugador == null || jugadorMuerto;
    }
}
