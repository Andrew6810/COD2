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
    public int EnemigosRestantes => enemigosVivos + enemigosPorAparecer;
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
    PatrolPath rutaHaciaJugador;

    void Start()
    {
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

        // Agregar el HUD si no esta puesto
        if (GetComponent<HUDRondas>() == null)
        {
            gameObject.AddComponent<HUDRondas>();
        }

        StartCoroutine(CicloDeRondas());
    }

    IEnumerator CicloDeRondas()
    {
        // Unos segundos para prepararse antes de la primera ronda
        preparando = true;
        yield return new WaitForSeconds(3f);
        preparando = false;

        while (true)
        {
            RondaActual++;
            if (RondaActual > record)
            {
                record = RondaActual;
                PlayerPrefs.SetInt("RecordRonda", record);
                PlayerPrefs.Save();
            }

            enemigosPorAparecer = enemigosRonda1 + (RondaActual - 1) * enemigosExtraPorRonda;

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
                yield return new WaitForSeconds(tiempoEntreApariciones);
            }

            // Esperar a que mueran todos
            while (enemigosVivos > 0)
            {
                if (JugadorMuerto()) yield break;
                yield return null;
            }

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
        GameObject enemigo = Instantiate(prefab, posicion, punto.rotation);

        Health vida = enemigo.GetComponent<Health>();
        if (vida == null)
        {
            Debug.LogWarning("GestorRondas: el enemigo " + prefab.name + " no tiene componente Health.");
            return true;
        }

        // Mas vida en cada ronda
        vida.MaxHealth *= 1f + aumentoVidaPorRonda * (RondaActual - 1);
        Transform cuerpo = enemigo.transform;
        vida.OnDie += () =>
        {
            enemigosVivos--;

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
