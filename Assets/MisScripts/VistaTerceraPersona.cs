using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;
using Unity.FPS.Gameplay;

// VISTA EN TERCERA PERSONA (tecla F5)
// Una camara aparte por encima del hombro derecho que ve al protagonista completo.
// La camara de primera persona sigue mandando (disparos, apuntar): esta solo mira hacia
// el mismo punto que la mira, asi que la cruz del centro sigue siendo donde pega la bala.
// Lo agrega solo CuerpoProtagonista.
public class VistaTerceraPersona : MonoBehaviour
{
    public static VistaTerceraPersona Instancia;
    public static bool Activa => Instancia != null && Instancia.activa;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reiniciar() { Instancia = null; }

    [Header("Posicion de la camara (respecto a la cabeza)")]
    public float distancia = 2.4f;
    public float alLado = 0.6f;
    public float arriba = 0.15f;
    public float radioChoque = 0.22f;

    PlayerCharacterController jugador;
    PlayerWeaponsManager armas;
    Camera camPrimera, camTercera;
    bool activa;
    float peso;          // 0 = primera persona, 1 = tercera
    float distActual;
    readonly RaycastHit[] golpes = new RaycastHit[16];

    void Awake() { Instancia = this; }

    void Start()
    {
        jugador = GetComponent<PlayerCharacterController>();
        armas = GetComponent<PlayerWeaponsManager>();
        camPrimera = jugador != null ? jugador.PlayerCamera : Camera.main;
        distActual = distancia;
    }

    void CrearCamara()
    {
        if (camTercera != null || camPrimera == null) return;
        GameObject g = new GameObject("CamaraTerceraPersona");
        camTercera = g.AddComponent<Camera>();
        camTercera.CopyFrom(camPrimera);
        camTercera.depth = camPrimera.depth;
        int capaArma = LayerMask.NameToLayer("FirstPersonWeapon");
        int mascara = camPrimera.cullingMask | (1 << CuerpoProtagonista.CapaCompleto);
        if (capaArma >= 0) mascara &= ~(1 << capaArma);
        camTercera.cullingMask = mascara;
        camTercera.nearClipPlane = 0.05f;
        // Como la camara normal se apaga en tercera persona, esta hace de "camara principal"
        // (las barras de vida de los enemigos y otros scripts buscan Camera.main)
        g.tag = "MainCamera";
        // Mismos efectos (post-procesado) que la camara normal
        UniversalAdditionalCameraData origen = camPrimera.GetComponent<UniversalAdditionalCameraData>();
        UniversalAdditionalCameraData datos = g.AddComponent<UniversalAdditionalCameraData>();
        if (origen != null)
        {
            datos.renderPostProcessing = origen.renderPostProcessing;
            datos.antialiasing = origen.antialiasing;
            datos.renderShadows = origen.renderShadows;
            datos.volumeLayerMask = origen.volumeLayerMask;
        }
        CuerpoProtagonista.CamarasConCuerpo.Add(camTercera);
        camTercera.enabled = false;
    }

    void Update()
    {
        var kb = Keyboard.current;
        if (kb != null && kb.f5Key.wasPressedThisFrame && camPrimera != null && camPrimera.enabled | activa)
        {
            activa = !activa;
            if (activa) CrearCamara();
        }
    }

    void LateUpdate()
    {
        if (camPrimera == null) return;
        // Si algo (una cinematica, la pantalla final) apago la camara normal, no estorbar
        peso = Mathf.MoveTowards(peso, activa ? 1f : 0f, Time.unscaledDeltaTime * 4f);
        bool usar = peso > 0.001f && camTercera != null;
        if (!usar)
        {
            if (camTercera != null && camTercera.enabled) { camTercera.enabled = false; camPrimera.enabled = true; }
            return;
        }
        if (!camPrimera.enabled && !camTercera.enabled) return;

        camTercera.fieldOfView = camPrimera.fieldOfView;
        Transform ojo = camPrimera.transform;
        float w = peso * peso * (3f - 2f * peso);

        // Punto donde esta mirando la mira (lo primero que toca el rayo, sin contar al jugador)
        Vector3 punto = ojo.position + ojo.forward * 80f;
        int n = Physics.RaycastNonAlloc(ojo.position, ojo.forward, golpes, 200f, ~0, QueryTriggerInteraction.Ignore);
        float mejor = float.MaxValue;
        for (int i = 0; i < n; i++)
        {
            if (golpes[i].collider == null || golpes[i].collider.transform.IsChildOf(transform)) continue;
            if (golpes[i].distance < mejor && golpes[i].distance > 0.3f) { mejor = golpes[i].distance; punto = golpes[i].point; }
        }

        // Posicion deseada: atras y al lado del hombro derecho; sin meterse en las paredes
        Vector3 pivote = ojo.position + transform.right * (alLado * 0.5f);
        Vector3 deseada = ojo.position + ojo.rotation * new Vector3(alLado, arriba, -distancia);
        Vector3 dir = deseada - pivote;
        float largo = dir.magnitude;
        float libre = largo;
        if (largo > 0.01f)
        {
            int m = Physics.SphereCastNonAlloc(pivote, radioChoque, dir / largo, golpes, largo, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < m; i++)
            {
                if (golpes[i].collider == null || golpes[i].collider.transform.IsChildOf(transform)) continue;
                if (golpes[i].distance < libre) libre = golpes[i].distance;
            }
        }
        // Acercarse rapido si hay pared, alejarse despacio
        distActual = libre < distActual ? libre : Mathf.MoveTowards(distActual, libre, Time.deltaTime * 3f);
        Vector3 pos = largo > 0.01f ? pivote + dir / largo * distActual : deseada;

        // Mezcla suave entre la vista de los ojos y la de atras
        pos = Vector3.Lerp(ojo.position, pos, w);
        Quaternion rot = Quaternion.LookRotation(punto - pos, Vector3.up);
        rot = Quaternion.Slerp(ojo.rotation, rot, w);
        camTercera.transform.SetPositionAndRotation(pos, rot);

        if (!camTercera.enabled) { camTercera.enabled = true; camPrimera.enabled = false; }
    }

    void OnDisable()
    {
        if (camTercera != null) camTercera.enabled = false;
        if (camPrimera != null) camPrimera.enabled = true;
    }

    void OnDestroy()
    {
        if (camTercera != null) { CuerpoProtagonista.CamarasConCuerpo.Remove(camTercera); Destroy(camTercera.gameObject); }
        if (Instancia == this) Instancia = null;
    }
}
