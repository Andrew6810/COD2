using UnityEngine;

// Destello en la boca del canon: se ve solo un instante y luego se apaga.
// Lo pone solo la herramienta "Herramientas > Crear balas realistas".
public class FogonazoCorto : MonoBehaviour
{
    [Tooltip("Segundos que se ve el destello")]
    public float duracion = 0.05f;

    float fin;
    Renderer[] partes;
    Light[] luces;

    void Awake()
    {
        partes = GetComponentsInChildren<Renderer>(true);
        luces = GetComponentsInChildren<Light>(true);
    }

    void OnEnable()
    {
        fin = Time.time + duracion;

        // Cada destello un poquito distinto
        transform.Rotate(0f, 0f, Random.Range(0f, 360f), Space.Self);
        transform.localScale = Vector3.one * Random.Range(0.8f, 1.2f);

        Mostrar(true);
    }

    void Update()
    {
        if (Time.time >= fin) Mostrar(false);
    }

    void Mostrar(bool visible)
    {
        if (partes != null) foreach (Renderer r in partes) if (r != null) r.enabled = visible;
        if (luces != null) foreach (Light l in luces) if (l != null) l.enabled = visible;
    }
}
