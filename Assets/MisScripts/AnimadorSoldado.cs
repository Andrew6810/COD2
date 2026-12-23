using UnityEngine;
using UnityEngine.AI;
using Unity.FPS.AI;
using Unity.FPS.Game;
using Unity.FPS.Gameplay;

// Mueve las animaciones del soldado segun lo que hace la IA.
// Usa PoseSoldado (animacion por capas: piernas, torso, giro hacia el jugador,
// retroceso al recibir tiros). Si por algo no se puede, usa el Animator viejo.
// Lo pone solo la herramienta "Herramientas > Crear soldado enemigo".
public class AnimadorSoldado : MonoBehaviour
{
    [Tooltip("El Animator del modelo del soldado")]
    public Animator animador;

    [Tooltip("Segundos que queda el cuerpo en el piso despues de morir")]
    public float tiempoCuerpo = 6f;

    NavMeshAgent agente;
    EnemyMobile movil;
    IASoldado ia;
    Health vida;
    PoseSoldado pose;
    Transform jugador;
    Transform pechoJugador;
    bool muerto;

    void Start()
    {
        agente = GetComponent<NavMeshAgent>();
        movil = GetComponent<EnemyMobile>();
        ia = GetComponent<IASoldado>();
        vida = GetComponent<Health>();
        if (vida != null)
        {
            vida.OnDie += AlMorir;
            vida.OnDamaged += AlRecibirDano;
        }

        PlayerCharacterController pj = FindAnyObjectByType<PlayerCharacterController>();
        if (pj != null)
        {
            jugador = pj.transform;
            Actor actor = pj.GetComponent<Actor>();
            pechoJugador = actor != null && actor.AimPoint != null ? actor.AimPoint : jugador;
        }

        if (animador != null)
        {
            pose = animador.GetComponent<PoseSoldado>();
            if (pose == null) pose = animador.gameObject.AddComponent<PoseSoldado>();
            pose.raiz = transform;
        }
    }

    void OnDestroy()
    {
        if (vida != null)
        {
            vida.OnDie -= AlMorir;
            vida.OnDamaged -= AlRecibirDano;
        }
    }

    void Update()
    {
        if (muerto || animador == null) return;

        Vector3 velocidad = agente != null ? agente.velocity : Vector3.zero;
        if (ia == null) ia = GetComponent<IASoldado>();
        bool disparando = ia != null ? ia.Disparando
                                     : (movil != null && movil.enabled && movil.AiState == EnemyMobile.AIState.Attack);

        if (pose != null)
        {
            pose.velocidad = velocidad;
            pose.disparando = disparando;
            pose.apuntando = ia != null ? ia.Apuntando : disparando;
            if (pechoJugador != null) pose.objetivo = pechoJugador.position;
        }

        if (pose == null || !pose.Listo)
        {
            // Animacion vieja (por si acaso)
            animador.SetFloat("Velocidad", velocidad.magnitude, 0.1f, Time.deltaTime);
            animador.SetBool("Atacando", disparando);
        }
    }

    void AlRecibirDano(float dano, GameObject fuente)
    {
        if (pose != null) pose.Golpe();
    }

    void AlMorir()
    {
        if (muerto) return;
        muerto = true;
        if (animador == null) return;

        // El "cerebro" del enemigo se borra al morir, asi que soltamos
        // el cuerpo para que alcance a hacer la animacion de muerte.
        Transform cuerpo = animador.transform;
        cuerpo.SetParent(null, true);
        animador.enabled = true;
        animador.speed = 1f;
        animador.cullingMode = AnimatorCullingMode.AlwaysAnimate;

        if (pose != null && pose.Listo)
        {
            Vector3 desde = jugador != null ? jugador.position : cuerpo.position - cuerpo.forward;
            pose.Morir(desde, tiempoCuerpo);
        }
        else
        {
            animador.SetBool("Atacando", false);
            animador.CrossFadeInFixedTime("Morir", 0.1f, 0);
        }
        Destroy(cuerpo.gameObject, tiempoCuerpo);
    }
}
