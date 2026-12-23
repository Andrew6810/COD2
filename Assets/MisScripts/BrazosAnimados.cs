using UnityEngine;
using UnityEngine.InputSystem;
using Unity.FPS.Game;
using Unity.FPS.Gameplay;

// Maneja los brazos en primera persona: animaciones (quieto, caminar, correr,
// apuntar, disparar, recargar, sacar el arma) y la municion con cargador
// y reserva. Se recarga con la tecla R.
// Lo pone solo la herramienta "Herramientas > Poner brazos en las armas".
public class BrazosAnimados : MonoBehaviour
{
    // El arma que el jugador tiene en la mano ahora (para el HUD)
    public static BrazosAnimados Activo { get; private set; }

    // Lo sube la mejora "Recarga rapida"
    public static float MultiplicadorRecarga = 1f;

    [Header("Brazos")]
    public Animator animador;
    public Transform brazos;

    [Header("Municion")]
    public int reservaInicial = 120;
    public int reservaMaxima = 240;
    [Tooltip("Recargar solo cuando el cargador se vacia")]
    public bool recargaAutomatica = true;

    [Header("Posicion de los brazos (ajustenlos en Play para verlo en vivo)")]
    [Tooltip("Alinear con la camara que trae el modelo (recomendado)")]
    public bool usarCamaraDelModelo = true;
    public Vector3 posicion = Vector3.zero;
    public Vector3 rotacion = Vector3.zero;
    public float escala = 1f;

    public int Reserva { get; private set; }
    public bool Recargando => recargando;
    public int EnCargador => arma != null ? Mathf.RoundToInt(arma.CurrentAmmoRatio * Capacidad) : 0;
    public int Capacidad => arma != null ? Mathf.RoundToInt((float)arma.MaxAmmo) : 0;

    WeaponController arma;
    PlayerCharacterController jugador;
    PlayerWeaponsManager armasJugador;
    Transform camara;
    Transform nodoCamara;
    Vector3 escalaBase = Vector3.one;
    bool listo;
    bool estabaActiva;
    bool apuntabaAntes;

    // Nombre "normalizado" -> nombre real del estado. Sirve porque algunos
    // modelos escriben "aim1dle" (con 1) en vez de "aimIdle".
    readonly System.Collections.Generic.Dictionary<string, string> nombres =
        new System.Collections.Generic.Dictionary<string, string>();
    readonly System.Collections.Generic.Dictionary<string, float> largos =
        new System.Collections.Generic.Dictionary<string, float>();

    // La plantilla no apaga el arma guardada, solo esconde su modelo,
    // asi que revisamos si esta en la mano mirando su WeaponRoot
    bool EstaEnLaMano => arma != null &&
        (arma.WeaponRoot != null ? arma.WeaponRoot.activeInHierarchy : gameObject.activeInHierarchy);

    string estadoActual = "";
    MovimientoAvanzado movimiento;

    float PesoBarrida()
    {
        if (movimiento == null && jugador != null) movimiento = jugador.GetComponent<MovimientoAvanzado>();
        return movimiento != null ? movimiento.PesoBarrida : 0f;
    }
    float finAccion;
    bool recargando;
    float finRecarga;
    int guardadas;

    void Awake()
    {
        arma = GetComponent<WeaponController>();
        Reserva = reservaInicial;
        if (brazos != null) escalaBase = brazos.localScale;
    }

    void Start()
    {
        jugador = FindAnyObjectByType<PlayerCharacterController>();
        if (jugador != null)
        {
            armasJugador = jugador.GetComponent<PlayerWeaponsManager>();
            Camera cam = jugador.GetComponentInChildren<Camera>();
            if (cam != null) camara = cam.transform;
        }
        if (camara == null && Camera.main != null) camara = Camera.main.transform;

        if (brazos != null)
        {
            // La camara que trae el modelo no debe dibujar nada: solo la usamos de guia
            foreach (Camera c in brazos.GetComponentsInChildren<Camera>(true))
            {
                if (nodoCamara == null) nodoCamara = c.transform;
                c.enabled = false;
            }
            if (nodoCamara == null) nodoCamara = BuscarCamaraPorNombre(brazos);
            foreach (AudioListener al in brazos.GetComponentsInChildren<AudioListener>(true)) al.enabled = false;
        }

        if (animador != null && animador.runtimeAnimatorController != null)
        {
            foreach (AnimationClip clip in animador.runtimeAnimatorController.animationClips)
            {
                string real = clip.name;
                int barra = real.LastIndexOf('|');
                if (barra >= 0) real = real.Substring(barra + 1);
                string clave = Normalizar(real);
                if (!nombres.ContainsKey(clave)) nombres[clave] = real;
                if (!largos.ContainsKey(clave)) largos[clave] = clip.length;
            }
        }

        if (arma != null) arma.OnShoot += AlDisparar;
        listo = true;
    }

    void OnDestroy()
    {
        if (arma != null) arma.OnShoot -= AlDisparar;
    }

    void AlSacarArma()
    {
        Activo = this;
        apuntabaAntes = false;
        estadoActual = "";
        // Animacion de sacar el arma
        if (animador != null && Existe("draw"))
        {
            Reproducir(EnCargador == 0 && Existe("drawEmpty") ? "drawEmpty" : "draw", 0f);
            finAccion = Time.time + Largo("draw") * 0.6f;
        }
    }

    void OnDisable()
    {
        if (estabaActiva) AlGuardarArma();
        estabaActiva = false;
    }

    void AlGuardarArma()
    {
        if (Activo == this) Activo = null;

        // Si cambian de arma en plena recarga, se devuelven las balas que tenia
        if (recargando)
        {
            recargando = false;
            if (arma != null) arma.UseAmmo(-guardadas);
            if (animador != null) animador.speed = 1f;
        }
    }

    void Update()
    {
        if (!listo || arma == null || animador == null) return;

        // Detectar cuando sacan o guardan esta arma
        bool enLaMano = EstaEnLaMano;
        if (enLaMano && !estabaActiva) AlSacarArma();
        else if (!enLaMano && estabaActiva) AlGuardarArma();
        estabaActiva = enLaMano;
        if (!enLaMano) return;

        // Recarga
        if (recargando)
        {
            if (Time.time >= finRecarga) TerminarRecarga();
            return;
        }
        if (Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame)
        {
            IntentarRecargar();
            return;
        }
        if (recargaAutomatica && EnCargador == 0 && Reserva > 0 && Time.time >= finAccion)
        {
            IntentarRecargar();
            return;
        }

        // Subir o bajar el arma al empezar o dejar de apuntar
        bool apuntando = armasJugador != null && armasJugador.IsAiming;
        if (apuntando != apuntabaAntes)
        {
            apuntabaAntes = apuntando;
            string transicion = apuntando ? "aimStart" : "aimEnd";
            if (EnCargador == 0 && Existe(transicion + "Empty")) transicion += "Empty";
            if (Existe(transicion))
            {
                Reproducir(transicion, 0.05f);
                finAccion = Time.time + Largo(transicion);
                return;
            }
        }

        // Animacion de base segun lo que hace el jugador
        if (Time.time < finAccion) return;
        string nuevo = ElegirBase();
        if (nuevo != estadoActual) Reproducir(nuevo, 0.15f);
    }

    string ElegirBase()
    {
        bool apuntando = armasJugador != null && armasJugador.IsAiming;

        float velocidad = 0f;
        float velocidadNormal = 5f;
        if (jugador != null)
        {
            Vector3 v = jugador.CharacterVelocity;
            v.y = 0f;
            velocidad = v.magnitude;
            velocidadNormal = jugador.MaxSpeedOnGround;
        }

        string estado;
        if (apuntando) estado = "aimIdle";
        else if (movimiento != null && movimiento.Deslizando) estado = "idle";   // deslizandose: quieto, no corriendo
        else if (velocidad > velocidadNormal * 1.05f) estado = "sprint";
        else if (velocidad > 0.5f) estado = "walk";
        else estado = "idle";

        if (EnCargador == 0 && Existe(estado + "Empty")) estado += "Empty";
        return Existe(estado) ? estado : "idle";
    }

    void AlDisparar()
    {
        if (animador == null || recargando || !EstaEnLaMano) return;

        bool apuntando = armasJugador != null && armasJugador.IsAiming;
        string estado = apuntando ? "aimShoot" : "shoot";
        if (EnCargador == 0 && Existe(estado + "Last")) estado += "Last";
        if (!Existe(estado)) estado = "shoot";
        if (!Existe(estado)) return;

        ReproducirDesdeCero(estado);
        finAccion = Time.time + Largo(estado);
    }

    public void IntentarRecargar()
    {
        if (recargando || Reserva <= 0 || arma == null) return;
        if (EnCargador >= Capacidad) return;

        guardadas = EnCargador;
        string estado = guardadas == 0 && Existe("reloadFull") ? "reloadFull" : "reload";

        // Mientras recarga no se puede disparar: guardamos las balas y dejamos el cargador en 0
        arma.UseAmmo(guardadas);
        recargando = true;

        float mult = Mathf.Max(0.1f, MultiplicadorRecarga);
        animador.speed = mult;
        Reproducir(estado, 0.1f);
        finRecarga = Time.time + (Existe(estado) ? Largo(estado) : 2f) / mult;
    }

    void TerminarRecarga()
    {
        recargando = false;
        animador.speed = 1f;

        int faltan = Capacidad - guardadas;
        int tomar = Mathf.Min(faltan, Reserva);
        Reserva -= tomar;
        arma.UseAmmo(-(guardadas + tomar));
        estadoActual = "";
        finAccion = 0f;
    }

    public void RellenarReserva()
    {
        Reserva = reservaMaxima;
    }

    // Lo usa el power-up de municion maxima
    public static void RellenarTodas()
    {
        foreach (BrazosAnimados b in FindObjectsByType<BrazosAnimados>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            b.RellenarReserva();
        }
    }

    void LateUpdate()
    {
        if (brazos == null || camara == null || !EstaEnLaMano) return;

        brazos.localScale = escalaBase * escala;
        Quaternion extra = Quaternion.Euler(rotacion);

        if (usarCamaraDelModelo && nodoCamara != null)
        {
            // Poner los brazos de forma que la camara del modelo quede donde esta la camara del jugador
            Quaternion relativa = Quaternion.Inverse(brazos.rotation) * nodoCamara.rotation;
            brazos.rotation = camara.rotation * extra * Quaternion.Inverse(relativa);
            brazos.position += camara.TransformPoint(posicion) - nodoCamara.position;
        }
        else
        {
            brazos.SetPositionAndRotation(camara.TransformPoint(posicion), camara.rotation * extra);
        }

        // Barrida: el arma se ladea, se recoge hacia el pecho y baja un poco
        float w = PesoBarrida();
        if (w > 0.001f)
        {
            bool apuntando = armasJugador != null && armasJugador.IsAiming;
            if (apuntando) w *= 0.25f;   // apuntando casi no se mueve, para poder disparar
            w = w * w * (3f - 2f * w);
            Quaternion giro = camara.rotation * Quaternion.Euler(-4f * w, 6f * w, -22f * w) * Quaternion.Inverse(camara.rotation);
            Vector3 pivote = camara.TransformPoint(new Vector3(0.12f, -0.18f, 0.35f));
            brazos.position = pivote + giro * (brazos.position - pivote) + camara.TransformVector(new Vector3(-0.04f, -0.035f, -0.05f) * w);
            brazos.rotation = giro * brazos.rotation;
        }
    }

    void Reproducir(string estado, float transicion)
    {
        string real = NombreReal(estado);
        if (real == null) return;
        if (transicion <= 0f) animador.Play(real, 0, 0f);
        else animador.CrossFadeInFixedTime(real, transicion, 0);
        estadoActual = estado;
    }

    void ReproducirDesdeCero(string estado)
    {
        string real = NombreReal(estado);
        if (real == null) return;
        animador.Play(real, 0, 0f);
        estadoActual = estado;
    }

    string NombreReal(string estado)
    {
        if (animador == null) return null;
        string real;
        if (nombres.TryGetValue(Normalizar(estado), out real)) return real;
        return animador.HasState(0, Animator.StringToHash(estado)) ? estado : null;
    }

    bool Existe(string estado)
    {
        return NombreReal(estado) != null;
    }

    float Largo(string estado)
    {
        float l;
        return largos.TryGetValue(Normalizar(estado), out l) ? l : 1f;
    }

    static string Normalizar(string nombre)
    {
        return nombre.ToLower().Replace('1', 'i');
    }

    static Transform BuscarCamaraPorNombre(Transform raiz)
    {
        foreach (Transform t in raiz.GetComponentsInChildren<Transform>(true))
        {
            string n = t.name.ToLower();
            if (n.Contains("camera") || n.Contains("камера")) return t;
        }
        return null;
    }
}
