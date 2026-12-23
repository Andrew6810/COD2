using UnityEngine;

// Ajuste de la hitbox del jefe. Es un archivo (asset), asi que los cambios que
// hagan mientras juegan (en Play) NO se pierden al parar.
// Para abrirlo: Herramientas > Hitbox del jefe.
//
// La hitbox se arma sola pegada al modelo (una pieza por hueso, medida con la
// malla). Aqui solo se ajusta lo grueso de cada parte y cuanto dano recibe.
[CreateAssetMenu(fileName = "AjusteHitboxJefe", menuName = "COD2/Ajuste de hitbox")]
public class AjusteHitbox : ScriptableObject
{
    [Tooltip("Ver la hitbox en el juego. Rojo = cabeza, verde = torso, amarillo = brazos, azul = piernas. Apaguenlo cuando terminen.")]
    public bool mostrar = true;

    [Header("Grosor (1 = igual a la malla)")]
    [Range(0.5f, 1.6f)] public float grosor = 1f;
    [Range(0.5f, 1.6f)] public float grosorCabeza = 1f;
    [Range(0.5f, 1.6f)] public float grosorTorso = 1f;
    [Range(0.5f, 1.6f)] public float grosorBrazos = 1f;
    [Range(0.5f, 1.6f)] public float grosorPiernas = 1f;

    [Header("Dano de cada parte")]
    [Tooltip("Cabeza")]
    public float multiplicador = 2f;
    public float multiplicadorTorso = 1f;
    public float multiplicadorBrazos = 0.75f;
    public float multiplicadorPiernas = 0.75f;

    // ---- De la version anterior (esferas a mano). Ya no se usan. ----
    [HideInInspector] public bool ajusteManual = false;
    [HideInInspector] public Vector3 desplazamiento = new Vector3(0f, 0.12f, 0.03f);
    [HideInInspector] public float radio = 0.16f;
    [HideInInspector] public float radioTorso = 0.32f;
    [HideInInspector] public Vector3 torsoAbajo = new Vector3(0f, -0.1f, 0f);
    [HideInInspector] public Vector3 torsoArriba = new Vector3(0f, -0.08f, 0f);
    [HideInInspector] public float radioPiernas = 0.3f;
    [HideInInspector] public Vector2 piernasDesplazamiento = Vector2.zero;
}
