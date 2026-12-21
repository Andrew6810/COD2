using UnityEngine;
using UnityEngine.AI;
using Unity.FPS.AI;
using Unity.FPS.Game;

// Mueve las animaciones del soldado segun lo que hace la IA:
// quieto, caminar, correr, disparar y morir.
// Lo pone solo la herramienta "Herramientas > Crear soldado enemigo".
public class AnimadorSoldado : MonoBehaviour
{
    [Tooltip("El Animator del modelo del soldado")]
    public Animator animador;

    [Tooltip("Segundos que queda el cuerpo en el piso despues de morir")]
    public float tiempoCuerpo = 5f;

    NavMeshAgent agente;
    EnemyMobile movil;
    Health vida;
    bool muerto;

    void Start()
    {
        agente = GetComponent<NavMeshAgent>();
        movil = GetComponent<EnemyMobile>();
        vida = GetComponent<Health>();
        if (vida != null) vida.OnDie += AlMorir;
    }

    void Update()
    {
        if (muerto || animador == null) return;

        float velocidad = agente != null ? agente.velocity.magnitude : 0f;
        animador.SetFloat("Velocidad", velocidad, 0.1f, Time.deltaTime);

        bool atacando = movil != null && movil.AiState == EnemyMobile.AIState.Attack;
        animador.SetBool("Atacando", atacando);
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
        animador.SetBool("Atacando", false);
        // Ir directo a la animacion de morir
        animador.CrossFadeInFixedTime("Morir", 0.1f, 0);
        Destroy(cuerpo.gameObject, tiempoCuerpo);
    }
}
