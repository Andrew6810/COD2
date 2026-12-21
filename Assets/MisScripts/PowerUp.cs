using UnityEngine;
using Unity.FPS.Gameplay;

// Un power-up tirado en el piso: flota, gira, parpadea antes de
// desaparecer y se activa cuando el jugador lo toca.
// No hay que ponerlo a mano: el GestorPowerUps lo crea solo.
public class PowerUp : MonoBehaviour
{
    public TipoPowerUp tipo;
    public GestorPowerUps gestor;
    public float tiempoDeVida = 20f;

    float nacimiento;
    Vector3 posicionInicial;
    Renderer rend;
    Light luz;
    bool recogido;

    void Start()
    {
        nacimiento = Time.time;
        posicionInicial = transform.position;
        rend = GetComponent<Renderer>();
        luz = GetComponent<Light>();
    }

    void Update()
    {
        float t = Time.time - nacimiento;

        // Flotar y girar
        transform.position = posicionInicial + Vector3.up * Mathf.Sin(t * 2f) * 0.25f;
        transform.Rotate(0f, 90f * Time.deltaTime, 0f);

        float restante = tiempoDeVida - t;
        if (restante <= 0f)
        {
            Destroy(gameObject);
            return;
        }

        // Parpadear los ultimos 5 segundos
        if (restante < 5f)
        {
            bool visible = Mathf.Repeat(t * 6f, 1f) > 0.3f;
            if (rend != null) rend.enabled = visible;
            if (luz != null) luz.enabled = visible;
        }
    }

    void OnTriggerEnter(Collider otro)
    {
        if (recogido) return;
        if (otro.GetComponentInParent<PlayerCharacterController>() == null) return;

        recogido = true;
        if (gestor != null) gestor.Activar(tipo);
        Destroy(gameObject);
    }
}
