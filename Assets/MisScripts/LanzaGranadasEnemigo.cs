using UnityEngine;
using Unity.FPS.Game;
using Unity.FPS.Gameplay;

// Los costenos tambien tiran granadas, sobre todo cuando el jugador esta
// escondido. Caen cerca del jugador: hay que correr... o devolverlas con la G.
// Lo agrega el GestorRondas a los soldados (no a los macheteros del apagon).
public class LanzaGranadasEnemigo : MonoBehaviour
{
    public float distanciaMin = 7f;
    public float distanciaMax = 24f;
    public float esperaPropia = 16f;      // cada cuanto puede tirar este soldado
    public static float esperaGeneral = 6f; // y entre todos (para que no llueva una granada tras otra)
    static float proximaGeneral;

    float proxima;
    float ultimaVezVisto = -100f;
    Vector3 ultimaPosJugador;
    Transform jugador;
    Health miVida;
    IASoldado ia;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reiniciar() { proximaGeneral = 0f; }

    void Start()
    {
        PlayerCharacterController pj = FindAnyObjectByType<PlayerCharacterController>();
        if (pj != null) jugador = pj.transform;
        miVida = GetComponent<Health>();
        ia = GetComponent<IASoldado>();
        proxima = Time.time + Random.Range(6f, 14f);   // no tiran apenas salen
        InvokeRepeating(nameof(Pensar), Random.Range(0.2f, 0.6f), 0.5f);
    }

    void Pensar()
    {
        if (jugador == null || miVida == null || miVida.CurrentHealth <= 0f) { CancelInvoke(); return; }
        if (ia == null || !ia.enabled) return;   // macheteros, aturdidos, etc.
        if (Granadas.Instancia == null) return;

        // Recordar donde se vio al jugador por ultima vez
        Vector3 ojos = transform.position + Vector3.up * 1.6f;
        Vector3 pecho = jugador.position + Vector3.up * 1.2f;
        bool loVeo = !Physics.Linecast(ojos, pecho, out RaycastHit h, ~0, QueryTriggerInteraction.Ignore) || h.collider.transform.IsChildOf(jugador);
        if (loVeo) { ultimaVezVisto = Time.time; ultimaPosJugador = jugador.position; }

        if (Time.time < proxima || Time.time < proximaGeneral) return;
        if (Time.time - ultimaVezVisto > 6f) return;   // no sabe donde esta

        float d = Vector3.Distance(transform.position, jugador.position);
        if (d < distanciaMin || d > distanciaMax) return;

        // Mas ganas de tirarla si el jugador esta escondido (no lo ve pero sabe donde esta)
        float ganas = loVeo ? 0.12f : 0.55f;
        if (Random.value > ganas) return;

        Tirar(loVeo ? jugador.position : ultimaPosJugador);
    }

    void Tirar(Vector3 objetivo)
    {
        proxima = Time.time + esperaPropia * Random.Range(0.8f, 1.3f);
        proximaGeneral = Time.time + esperaGeneral;

        // No es perfecto: cae cerquita
        objetivo += new Vector3(Random.Range(-1.8f, 1.8f), 0f, Random.Range(-1.8f, 1.8f));
        Vector3 origen = transform.position + Vector3.up * 1.7f + transform.forward * 0.5f;
        Vector3 hacia = objetivo - origen;
        Vector3 plano = new Vector3(hacia.x, 0f, hacia.z);
        float tiempo = Mathf.Clamp(plano.magnitude / 11f, 0.8f, 1.9f);
        Vector3 g = Physics.gravity;
        Vector3 velocidad = hacia / tiempo - 0.5f * g * tiempo;

        Granadas gr = Granadas.Instancia;
        Granadas.LanzarFisica(TipoGranada.Granada, origen, velocidad, gameObject, tiempo + Random.Range(1.4f, 2f),
                              gr.vfxExplosion, gr.sonidoExplosion);
        if (HUDRondas.Instancia != null) HUDRondas.Instancia.AvisoAmenaza("¡GRANADA!");
    }
}
