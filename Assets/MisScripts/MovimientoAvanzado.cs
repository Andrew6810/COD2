using UnityEngine;
using UnityEngine.InputSystem;
using Unity.FPS.Gameplay;

// Movimiento extra del jugador:
//  - BARRIDA: corriendo (Shift + W) y oprimiendo C (o Ctrl) se tira al piso deslizandose.
//    Baja la camara, va mas rapido y es mas dificil que le peguen.
//  - SALTAR MUROS: al oprimir Espacio frente a un muro bajo (jardinera, baranda, pedestal...)
//    pasa por encima de forma fluida en vez de chocar.
// Lo agrega solo el GestorRondas al jugador.
public class MovimientoAvanzado : MonoBehaviour
{
    [Header("Barrida")]
    public float velocidadBarrida = 7f;      // empuje extra al empezar
    public float duracionBarrida = 0.75f;
    public float bajadaCamara = 0.75f;
    public float esperaBarrida = 0.9f;

    [Header("Saltar muros")]
    public float alturaMinMuro = 0.4f;
    public float alturaMaxMuro = 1.6f;

    public bool Deslizando => Time.time < finBarrida;
    // 0 = normal, 1 = barrida completa (sube y baja suave). Lo usan los brazos.
    public float PesoBarrida => pesoCamara;

    // Para quitar el bamboleo de correr del arma mientras se desliza
    Unity.FPS.Gameplay.PlayerWeaponsManager armasBob;
    float bobNormal = -1f, bobApuntandoNormal;

    PlayerCharacterController pj;
    CharacterController cc;
    Camera cam;
    AudioSource fuente;
    AudioClip sBarrida, sSalto;

    float inicioBarrida = -10f, finBarrida = -10f, proximaBarrida;
    Vector3 dirBarrida;
    float yCamaraNormal;
    float pesoCamara;

    float finSalto = -10f, inicioSalto;
    Vector3 dirSalto;

    void Start()
    {
        pj = GetComponent<PlayerCharacterController>();
        cc = GetComponent<CharacterController>();
        cam = pj != null ? pj.PlayerCamera : Camera.main;
        fuente = gameObject.AddComponent<AudioSource>();
        fuente.playOnAwake = false;
        fuente.spatialBlend = 0f;
        sBarrida = Sonido("Barrida", 0.55f, t => (Random.value * 2f - 1f) * 0.35f * Mathf.Sin(Mathf.PI * t / 0.55f));
        sSalto = Sonido("Salto", 0.25f, t => (Random.value * 2f - 1f) * 0.3f * Mathf.Exp(-t * 14f) + Mathf.Sin(t * 2f * Mathf.PI * 120f) * 0.3f * Mathf.Exp(-t * 20f));
    }

    void Update()
    {
        if (pj == null || cc == null || pj.IsDead || Keyboard.current == null) return;
        if (TiendaArmas.AlgunaAbierta || Time.timeScale < 0.01f) return;

        Vector3 vel = cc.velocity; vel.y = 0f;
        bool corriendo = Keyboard.current.leftShiftKey.isPressed && vel.magnitude > 5f;

        // ---- Barrida ----
        bool tecla = Keyboard.current.cKey.wasPressedThisFrame || Keyboard.current.leftCtrlKey.wasPressedThisFrame;
        if (tecla && corriendo && pj.IsGrounded && Time.time >= proximaBarrida && !Deslizando)
        {
            inicioBarrida = Time.time;
            finBarrida = Time.time + duracionBarrida;
            proximaBarrida = finBarrida + esperaBarrida;
            dirBarrida = vel.normalized;
            if (yCamaraNormal <= 0f && cam != null) yCamaraNormal = cam.transform.localPosition.y;
            fuente.PlayOneShot(sBarrida, 0.6f);
            Sensaciones.Sacudir(0.25f);
        }
        if (Deslizando)
        {
            float t = (Time.time - inicioBarrida) / duracionBarrida;
            float empuje = velocidadBarrida * (1f - t * t);
            cc.Move(dirBarrida * empuje * Time.deltaTime);
        }

        // ---- Saltar muros ----
        if (Keyboard.current.spaceKey.wasPressedThisFrame && pj.IsGrounded && Time.time > finSalto)
        {
            Vector3 frente = vel.magnitude > 0.5f ? vel.normalized : Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            if (HayMuroBajo(frente))
            {
                dirSalto = frente;
                inicioSalto = Time.time;
                finSalto = Time.time + 0.4f;
                fuente.PlayOneShot(sSalto, 0.7f);
            }
        }
        if (Time.time < finSalto)
        {
            // Empujar hacia adelante (y un poquito hacia arriba al principio) mientras salta
            float t = (Time.time - inicioSalto) / 0.4f;
            Vector3 mov = dirSalto * 5.5f * (1f - t) + Vector3.up * (t < 0.35f ? 2.5f : 0f);
            cc.Move(mov * Time.deltaTime);
        }
    }

    void LateUpdate()
    {
        QuitarBamboleo();
        if (cam == null || yCamaraNormal <= 0f) return;
        // Bajar la camara durante la barrida (y volver suave). La plantilla la devuelve sola despues.
        float objetivo = Deslizando ? 1f : 0f;
        pesoCamara = Mathf.MoveTowards(pesoCamara, objetivo, Time.deltaTime * (Deslizando ? 8f : 4f));
        if (pesoCamara <= 0.001f) return;
        Vector3 p = cam.transform.localPosition;
        p.y = Mathf.Min(p.y, yCamaraNormal - bajadaCamara * pesoCamara);
        cam.transform.localPosition = p;
        // Un poquito de inclinacion de lado
        cam.transform.localRotation = cam.transform.localRotation * Quaternion.Euler(0f, 0f, 5f * pesoCamara);
    }

    void QuitarBamboleo()
    {
        if (armasBob == null)
        {
            armasBob = GetComponent<Unity.FPS.Gameplay.PlayerWeaponsManager>();
            if (armasBob == null) return;
            bobNormal = armasBob.DefaultBobAmount;
            bobApuntandoNormal = armasBob.AimingBobAmount;
        }
        float k = 1f - pesoCamara;
        armasBob.DefaultBobAmount = bobNormal * k;
        armasBob.AimingBobAmount = bobApuntandoNormal * k;
    }

    void OnDestroy()
    {
        if (armasBob != null && bobNormal >= 0f)
        {
            armasBob.DefaultBobAmount = bobNormal;
            armasBob.AimingBobAmount = bobApuntandoNormal;
        }
    }

    // ¿Hay un muro bajo justo al frente que se pueda saltar?
    bool HayMuroBajo(Vector3 frente)
    {
        Vector3 pies = transform.position;
        Vector3 origen = pies + Vector3.up * (alturaMinMuro + 0.05f);
        if (!Physics.Raycast(origen, frente, out RaycastHit golpe, 1.3f, ~0, QueryTriggerInteraction.Ignore)) return false;
        if (golpe.collider.name == "ParedInvisible") return false;
        if (golpe.collider.GetComponentInParent<IASoldado>() != null) return false;

        // Buscar el borde de arriba del muro
        Vector3 arriba = golpe.point + frente * 0.25f + Vector3.up * (alturaMaxMuro + 0.6f);
        if (!Physics.Raycast(arriba, Vector3.down, out RaycastHit tope, alturaMaxMuro + 0.6f, ~0, QueryTriggerInteraction.Ignore)) return false;
        float altura = tope.point.y - pies.y;
        if (altura < alturaMinMuro || altura > alturaMaxMuro) return false;

        // Que haya espacio para pasar por encima
        Vector3 encima = tope.point + Vector3.up * (cc.height * 0.5f + 0.1f);
        return !Physics.CheckCapsule(encima, encima + Vector3.up * 0.3f, cc.radius * 0.9f, ~0, QueryTriggerInteraction.Ignore);
    }

    delegate float Onda(float t);

    static AudioClip Sonido(string nombre, float duracion, Onda onda)
    {
        const int hz = 44100;
        int n = Mathf.CeilToInt(duracion * hz);
        float[] d = new float[n];
        float filtro = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)hz;
            filtro = Mathf.Lerp(filtro, onda(t), 0.15f); // suavizar el ruido (que suene a "shhh" y no a estatica)
            d[i] = filtro * Mathf.Clamp01((duracion - t) / 0.02f);
        }
        AudioClip c = AudioClip.Create(nombre, n, 1, hz, false);
        c.SetData(d, 0);
        return c;
    }
}
