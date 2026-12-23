using UnityEngine;
using Unity.FPS.Game;

// Chaleco antibalas del jugador: se come parte del dano de cada tiro
// mientras le quede. Se recarga con el power-up de chaleco.
// Lo agrega solo el HUDCriollo al jugador.
public class Chaleco : MonoBehaviour
{
    public static Chaleco Instancia { get; private set; }

    [Tooltip("Chaleco con el que se empieza la partida")]
    public float inicial = 50f;
    public float Maximo = 100f;
    [Tooltip("Parte del dano que se come el chaleco (0.6 = 60%)")]
    [Range(0f, 1f)] public float absorcion = 0.6f;

    public float Actual { get; private set; }

    Health vida;

    void Awake()
    {
        Instancia = this;
        Actual = inicial;
    }

    void Start()
    {
        vida = GetComponent<Health>();
        if (vida != null) vida.OnDamaged += AlRecibirDano;
    }

    void OnDestroy()
    {
        if (vida != null) vida.OnDamaged -= AlRecibirDano;
        if (Instancia == this) Instancia = null;
    }

    void AlRecibirDano(float dano, GameObject fuente)
    {
        if (Actual <= 0f || vida == null) return;

        // La plantilla ya resto el dano; devolvemos la parte que paro el chaleco
        // (esto pasa antes de revisar si el jugador murio)
        float parado = Mathf.Min(Actual, dano * absorcion);
        if (parado <= 0f) return;
        Actual -= parado;
        vida.Heal(parado);
    }

    public void Llenar()
    {
        Actual = Maximo;
    }

    public void Agregar(float cantidad)
    {
        Actual = Mathf.Clamp(Actual + cantidad, 0f, Maximo);
    }
}
