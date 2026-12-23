using System.Collections.Generic;
using UnityEngine;
using Unity.FPS.Game;
using Unity.FPS.Gameplay;

public enum TipoAccesorio
{
    Mira,
    Laser,
    Linterna,
    CargadorAmpliado,
    MunicionPerforante,
    Compensador
}

// Accesorios de un arma: los que se compran en la armeria.
// Algunos se ven en el arma (mira, laser, linterna) y todos cambian como dispara.
// Va en el objeto raiz de cada arma del jugador (lo pone la herramienta
// "Herramientas > Preparar accesorios en las armas").
[DefaultExecutionOrder(100)] // despues de BrazosAnimados, para poder correr los brazos al apuntar
public class ArmaAccesorios : MonoBehaviour
{
    // El arma que el jugador tiene en la mano ahora
    public static ArmaAccesorios Activo { get; private set; }
    public static float MultiplicadorDanoActivo => Activo != null ? Activo.multiplicadorDano : 1f;

    [Header("Puntos de montaje (muevanlos en el prefab para acomodar cada accesorio)")]
    public Transform puntoMira;
    public Transform puntoLaser;
    public Transform puntoLinterna;

    [Header("Precios")]
    public int precioMira = 750;
    public int precioLaser = 500;
    public int precioLinterna = 250;
    public int precioCargador = 1000;
    public int precioMunicion = 1500;
    public int precioCompensador = 750;

    [Header("Apuntar con mira")]
    [Tooltip("Zoom extra de la mira (0.6 = 40% mas cerca)")]
    public float zoomMira = 0.6f;

    [Header("Dispersion de las balas (grados)")]
    public float dispersionCadera = 2.5f;
    public float dispersionApuntando = 0.2f;

    public WeaponController Arma => arma;
    public bool TieneMira => Tiene(TipoAccesorio.Mira);

    // True cuando se esta mirando por la mira (el HUD muestra la imagen de la mira)
    public bool VistaMira { get; private set; }

    readonly HashSet<TipoAccesorio> comprados = new HashSet<TipoAccesorio>();
    WeaponController arma;
    PlayerWeaponsManager armasJugador;
    Transform camara;

    float multiplicadorDano = 1f;
    float multiplicadorDispersionCadera = 1f;
    float multiplicadorDispersion = 1f;

    Renderer[] partesMira;
    BrazosAnimados brazos;
    float factorMira;
    Renderer[] partesBrazos;
    LineRenderer rayoLaser;
    Transform puntoRojoLaser;
    Light luz;

    void Awake()
    {
        arma = GetComponent<WeaponController>();

        // Los accesorios se ven en el prefab para poder acomodarlos,
        // pero en el juego arrancan escondidos hasta que se compren
        Mostrar(puntoMira, false);
        Mostrar(puntoLaser, false);
        Mostrar(puntoLinterna, false);
    }

    void Start()
    {
        PlayerCharacterController pj = FindAnyObjectByType<PlayerCharacterController>();
        if (pj != null)
        {
            armasJugador = pj.GetComponent<PlayerWeaponsManager>();
            Camera cam = pj.GetComponentInChildren<Camera>();
            if (cam != null) camara = cam.transform;
        }
        if (camara == null && Camera.main != null) camara = Camera.main.transform;
        brazos = GetComponent<BrazosAnimados>();
    }

    void OnDestroy()
    {
        if (Activo == this) Activo = null;
        if (puntoRojoLaser != null) Destroy(puntoRojoLaser.gameObject);
    }

    bool EnLaMano => arma != null &&
        (arma.WeaponRoot != null ? arma.WeaponRoot.activeInHierarchy : gameObject.activeInHierarchy);

    bool Apuntando => armasJugador != null && armasJugador.IsAiming;

    // ---------------------------------------------------------------
    // Compras
    // ---------------------------------------------------------------

    public bool Tiene(TipoAccesorio tipo) => comprados.Contains(tipo);

    public int Precio(TipoAccesorio tipo)
    {
        switch (tipo)
        {
            case TipoAccesorio.Mira: return precioMira;
            case TipoAccesorio.Laser: return precioLaser;
            case TipoAccesorio.Linterna: return precioLinterna;
            case TipoAccesorio.CargadorAmpliado: return precioCargador;
            case TipoAccesorio.MunicionPerforante: return precioMunicion;
            default: return precioCompensador;
        }
    }

    public static string Nombre(TipoAccesorio tipo)
    {
        switch (tipo)
        {
            case TipoAccesorio.Mira: return "Mira óptica";
            case TipoAccesorio.Laser: return "Láser";
            case TipoAccesorio.Linterna: return "Linterna táctica";
            case TipoAccesorio.CargadorAmpliado: return "Cargador ampliado";
            case TipoAccesorio.MunicionPerforante: return "Munición perforante";
            default: return "Compensador";
        }
    }

    public static string Descripcion(TipoAccesorio tipo)
    {
        switch (tipo)
        {
            case TipoAccesorio.Mira: return "Mira de aumento: apunta a través de ella con más zoom.";
            case TipoAccesorio.Laser: return "Las balas se abren la mitad al disparar sin apuntar.";
            case TipoAccesorio.Linterna: return "Ilumina hacia donde apuntas.";
            case TipoAccesorio.CargadorAmpliado: return "50% más balas en el cargador.";
            case TipoAccesorio.MunicionPerforante: return "35% más daño por bala.";
            default: return "Menos retroceso y balas más precisas.";
        }
    }

    public bool Comprar(TipoAccesorio tipo)
    {
        if (comprados.Contains(tipo)) return false;
        comprados.Add(tipo);
        Aplicar(tipo);
        return true;
    }

    void Aplicar(TipoAccesorio tipo)
    {
        switch (tipo)
        {
            case TipoAccesorio.Mira:
                Mostrar(puntoMira, true);
                partesMira = puntoMira != null ? puntoMira.GetComponentsInChildren<Renderer>(true) : null;
                if (arma != null) arma.AimZoomRatio *= zoomMira;
                break;

            case TipoAccesorio.Laser:
                Mostrar(puntoLaser, true);
                multiplicadorDispersionCadera *= 0.5f;
                CrearLaser();
                break;

            case TipoAccesorio.Linterna:
                Mostrar(puntoLinterna, true);
                CrearLuz();
                break;

            case TipoAccesorio.CargadorAmpliado:
                if (arma != null)
                {
                    arma.MaxAmmo = Mathf.RoundToInt(arma.MaxAmmo * 1.5f);
                    arma.UseAmmo(-arma.MaxAmmo);
                }
                break;

            case TipoAccesorio.MunicionPerforante:
                multiplicadorDano *= 1.35f;
                break;

            case TipoAccesorio.Compensador:
                if (arma != null) arma.RecoilForce *= 0.5f;
                multiplicadorDispersion *= 0.7f;
                break;
        }
    }

    // ---------------------------------------------------------------
    // Cada cuadro
    // ---------------------------------------------------------------

    void Update()
    {
        bool enLaMano = EnLaMano;
        if (enLaMano) Activo = this;
        else if (Activo == this) Activo = null;

        if (!enLaMano || arma == null) return;

        // Las balas se abren mas sin apuntar
        float baseDispersion = Apuntando ? dispersionApuntando : dispersionCadera * multiplicadorDispersionCadera;
        arma.BulletSpreadAngle = baseDispersion * multiplicadorDispersion;
    }

    void LateUpdate()
    {
        bool enLaMano = EnLaMano;

        // Con mira: al apuntar, los brazos bajan un poco para mirar justo por encima de la mira
        AlinearMira(enLaMano);

        // Laser hacia donde apunta la camara
        if (rayoLaser != null)
        {
            bool verLaser = enLaMano && camara != null && !VistaMira;
            rayoLaser.enabled = verLaser;
            if (puntoRojoLaser != null) puntoRojoLaser.gameObject.SetActive(verLaser);

            if (verLaser)
            {
                Vector3 fin = camara.position + camara.forward * 60f;
                if (Physics.Raycast(camara.position, camara.forward, out RaycastHit hit, 60f, ~0, QueryTriggerInteraction.Ignore))
                {
                    fin = hit.point;
                }
                rayoLaser.SetPosition(0, puntoLaser.position);
                rayoLaser.SetPosition(1, fin);
                puntoRojoLaser.position = fin;
            }
        }

        // La linterna alumbra hacia donde mira la camara
        if (luz != null)
        {
            luz.enabled = enLaMano;
            if (camara != null) luz.transform.rotation = camara.rotation;
        }
    }

    void AlinearMira(bool enLaMano)
    {
        if (!TieneMira || !enLaMano || camara == null || brazos == null || brazos.brazos == null ||
            partesMira == null || partesMira.Length == 0)
        {
            factorMira = 0f;
            CambiarVista(false);
            return;
        }

        factorMira = Mathf.MoveTowards(factorMira, Apuntando ? 1f : 0f, Time.deltaTime * 5f);

        // Ya esta del todo en el ojo: se cambia a la imagen de la mira
        CambiarVista(Apuntando && factorMira >= 0.97f);

        if (factorMira <= 0f) return;

        // Centro de la mira visto desde la camara
        Bounds b = partesMira[0].bounds;
        foreach (Renderer r in partesMira) if (r != null) b.Encapsulate(r.bounds);
        Vector3 centro = camara.InverseTransformPoint(b.center);

        // Mover los brazos para que el centro de la mira quede en el centro de la pantalla
        Vector3 correccion = new Vector3(-centro.x, -centro.y, 0f);
        brazos.brazos.position += camara.TransformVector(correccion) * Suave(factorMira);
    }

    void CambiarVista(bool vista)
    {
        if (vista == VistaMira) return;
        VistaMira = vista;

        // Mientras se mira por la mira, el arma y los brazos no se dibujan
        if (vista && brazos != null && brazos.brazos != null)
        {
            partesBrazos = brazos.brazos.GetComponentsInChildren<Renderer>(true);
        }
        if (partesBrazos != null)
        {
            foreach (Renderer r in partesBrazos) if (r != null) r.enabled = !vista;
        }
    }

    static float Suave(float t) => t * t * (3f - 2f * t);

    // ---------------------------------------------------------------
    // Efectos visuales
    // ---------------------------------------------------------------

    void CrearLaser()
    {
        if (puntoLaser == null || rayoLaser != null) return;

        Material mat = new Material(Shader.Find("Sprites/Default"));
        mat.color = new Color(1f, 0.1f, 0.1f, 0.35f);

        GameObject obj = new GameObject("RayoLaser");
        obj.transform.SetParent(puntoLaser, false);
        rayoLaser = obj.AddComponent<LineRenderer>();
        rayoLaser.sharedMaterial = mat;
        rayoLaser.positionCount = 2;
        rayoLaser.useWorldSpace = true;
        rayoLaser.startWidth = 0.004f;
        rayoLaser.endWidth = 0.002f;
        rayoLaser.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        rayoLaser.receiveShadows = false;

        GameObject punto = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        punto.name = "PuntoLaser";
        Destroy(punto.GetComponent<Collider>());
        punto.transform.localScale = Vector3.one * 0.03f;
        Material matPunto = new Material(Shader.Find("Sprites/Default"));
        matPunto.color = new Color(1f, 0.15f, 0.15f, 1f);
        Renderer rp = punto.GetComponent<Renderer>();
        rp.sharedMaterial = matPunto;
        rp.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        puntoRojoLaser = punto.transform;
    }

    void CrearLuz()
    {
        if (puntoLinterna == null || luz != null) return;

        GameObject obj = new GameObject("LuzLinterna");
        obj.transform.SetParent(puntoLinterna, false);
        luz = obj.AddComponent<Light>();
        luz.type = LightType.Spot;
        luz.range = 30f;
        luz.spotAngle = 50f;
        luz.intensity = 4f;
        luz.color = new Color(1f, 0.95f, 0.85f);
        luz.shadows = LightShadows.None;
    }

    static void Mostrar(Transform t, bool visible)
    {
        if (t != null) t.gameObject.SetActive(visible);
    }
}
