using UnityEngine;
using Unity.FPS.Game;

// Pone un rifle en la mano derecha del soldado y hace que las balas
// salgan de la punta del canon.
// Va en el objeto raiz del prefab Enemy_Soldado.
public class RifleEnMano : MonoBehaviour
{
    [Tooltip("El prefab del arma (por ejemplo AK74)")]
    public GameObject prefabRifle;

    [Tooltip("El Animator del soldado. Si se deja vacio, se toma del AnimadorSoldado")]
    public Animator animador;

    [Tooltip("Largo del rifle en metros (un AK mide como 0.9)")]
    public float largoRifle = 0.9f;

    [Header("Ajuste en la mano (cambienlos con el juego en Play para verlo en vivo)")]
    public Vector3 posicion = new Vector3(0f, 0.1f, 0.05f);
    public Vector3 rotacion = new Vector3(0f, 0f, 0f);

    [Tooltip("Si esta marcado, al cambiar Posicion o Rotacion el rifle se mueve en vivo")]
    public bool ajustarEnVivo = true;

    [Tooltip("Marcar si las balas salen por la culata en vez de la punta")]
    public bool invertirPunta = false;

    Transform rifle;

    // Esconder/mostrar el arma (los macheteros del apagon no la usan)
    public void Esconder(bool esconder)
    {
        escondido = esconder;
        if (rifle != null) rifle.gameObject.SetActive(!esconder);
    }
    bool escondido;
    Transform puntaA;
    Transform puntaB;
    WeaponController arma;

    void Start()
    {
        if (animador == null)
        {
            AnimadorSoldado anim = GetComponent<AnimadorSoldado>();
            if (anim != null) animador = anim.animador;
        }

        if (prefabRifle == null || animador == null)
        {
            Debug.LogWarning("RifleEnMano: falta el prefab del rifle o el Animator del soldado.");
            enabled = false;
            return;
        }

        Transform mano = animador.GetBoneTransform(HumanBodyBones.RightHand);
        if (mano == null)
        {
            Debug.LogWarning("RifleEnMano: no encontre la mano derecha del soldado.");
            enabled = false;
            return;
        }

        // 1. Crear el rifle lejos de todo, derechito, para medirlo
        GameObject obj = Instantiate(prefabRifle, new Vector3(0f, -1000f, 0f), Quaternion.identity);
        obj.name = "Rifle";
        rifle = obj.transform;

        // Quitarle fisica y colisiones (es solo para verse)
        foreach (Rigidbody rb in obj.GetComponentsInChildren<Rigidbody>(true)) Destroy(rb);
        foreach (Collider c in obj.GetComponentsInChildren<Collider>(true)) Destroy(c);

        Renderer[] partes = obj.GetComponentsInChildren<Renderer>(true);
        if (partes.Length == 0)
        {
            Debug.LogWarning("RifleEnMano: el rifle no tiene partes visibles.");
            enabled = false;
            return;
        }

        Bounds medida = partes[0].bounds;
        foreach (Renderer r in partes) medida.Encapsulate(r.bounds);

        // 2. Escalarlo al largo deseado
        float largoActual = Mathf.Max(medida.size.x, Mathf.Max(medida.size.y, medida.size.z));
        if (largoActual > 0.0001f)
        {
            float factor = largoRifle / largoActual;
            rifle.localScale *= factor;
            Vector3 centro = rifle.position + (medida.center - rifle.position) * factor;
            medida = new Bounds(centro, medida.size * factor);
        }

        // 3. Marcar los dos extremos del rifle (uno es la punta del canon)
        Vector3 eje;
        if (medida.size.x >= medida.size.y && medida.size.x >= medida.size.z) eje = Vector3.right;
        else if (medida.size.y >= medida.size.z) eje = Vector3.up;
        else eje = Vector3.forward;

        float mitad = Vector3.Dot(medida.extents, eje);
        puntaA = CrearPunto("PuntaA", medida.center + eje * mitad);
        puntaB = CrearPunto("PuntaB", medida.center - eje * mitad);

        // 4. Ponerlo en la mano
        rifle.SetParent(mano, true);
        AplicarAjuste();

        arma = GetComponentInChildren<WeaponController>();
    }

    Transform CrearPunto(string nombre, Vector3 posicionMundo)
    {
        Transform p = new GameObject(nombre).transform;
        p.position = posicionMundo;
        p.SetParent(rifle, true);
        return p;
    }

    void AplicarAjuste()
    {
        rifle.localPosition = posicion;
        rifle.localRotation = Quaternion.Euler(rotacion);
    }

    // Para que el soldado apunte con el canon: de donde sale y hacia donde va
    public bool EjeCanon(out Vector3 origen, out Vector3 direccion)
    {
        origen = Vector3.zero; direccion = Vector3.forward;
        if (rifle == null || puntaA == null || puntaB == null) return false;
        Transform punta = Punta();
        Transform otra = punta == puntaA ? puntaB : puntaA;
        Vector3 eje = punta.position - otra.position;
        if (eje.sqrMagnitude < 0.0001f) return false;
        origen = punta.position;
        direccion = eje.normalized;
        return true;
    }

    Transform Punta()
    {
        // La punta del canon es el extremo mas lejos de la mano
        Transform mano = rifle.parent;
        if (mano == null) return puntaA;
        float dA = Vector3.Distance(puntaA.position, mano.position);
        float dB = Vector3.Distance(puntaB.position, mano.position);
        Transform lejos = dA >= dB ? puntaA : puntaB;
        Transform cerca = dA >= dB ? puntaB : puntaA;
        return invertirPunta ? cerca : lejos;
    }

    void LateUpdate()
    {
        if (escondido) { if (rifle != null && rifle.gameObject.activeSelf) rifle.gameObject.SetActive(false); return; }
        if (rifle == null) return;

        if (ajustarEnVivo) AplicarAjuste();

        // Mover el arma invisible del robot para que su boca coincida con
        // la punta del rifle. La punteria la sigue manejando la IA.
        if (arma != null && arma.WeaponMuzzle != null)
        {
            Vector3 diferencia = Punta().position - arma.WeaponMuzzle.position;
            arma.transform.position += diferencia;
        }
    }

    void OnDrawGizmosSelected()
    {
        if (rifle == null) return;
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(Punta().position, 0.05f);
    }
}
