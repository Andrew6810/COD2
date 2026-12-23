using System.Collections.Generic;
using UnityEngine;
using Unity.FPS.Game;
using Unity.FPS.Gameplay;

public enum ClaseSoldado { Soldado, Asaltante, Pesado, Francotirador }

// Tipos de soldado. El GestorRondas llama a TipoSoldado.Aplicar() mientras el
// enemigo todavia esta apagado, asi todo queda listo antes de que arranque:
//  - Soldado:       AK-74, normal.
//  - Asaltante:     escopeta, rapido, poca vida, se acerca mucho.
//  - Pesado:        ametralladora, lento, mucha vida, rafagas largas, mas grande.
//  - Francotirador: rifle pesado, se queda lejos, pega duro y avisa con un laser rojo.
public class TipoSoldado : MonoBehaviour
{
    public ClaseSoldado Clase { get; private set; }
    public int PuntosPorBaja { get; private set; } = 50;
    public string NombreEnemigo { get; private set; } = "Costeño";
    public string NombreArma { get; private set; } = "AK-74";

    // Nombres para la lista de bajas (bacanos, sin burlarse de nadie)
    static readonly string[] nombresSoldado =
    {
        "Pibe_Barranquilla", "Costeño_Junior", "Ajá_Mi_Llave", "Mamadera_e_Gallo", "Arepa_e_Huevo",
        "El_Bacán", "Cumbia_Brava", "Sancocho_Trifásico", "El_Pelao_Fino", "Patacón_Pisao",
        "Brisa_Decembrina", "Bollo_e_Yuca", "Carnavalero_23", "Rey_Vallenato", "Pescao_Frito",
        "Caimán_de_Ciénaga", "Sombrero_Vueltiao", "Champeta_King", "Cole_Caliente", "Ñapa_Doble"
    };
    static readonly string[] nombresAsaltante = { "Chopo_Loco", "Corre_Corre", "Brisa_Express", "El_Torbellino", "Pa_Lante_Pa_Lante" };
    static readonly string[] nombresPesado = { "El_Picó_Humano", "Tanque_de_Malambo", "Don_Sancocho", "El_Mole", "Pesao_Pero_Bacán" };
    static readonly string[] nombresFranco = { "Ojo_e_Garza", "Mira_Fija", "El_Pájaro_Loco", "Tiro_Certero", "Fino_Fino" };
    static int contadorNombres;

    static string ElegirNombre(ClaseSoldado c)
    {
        string[] lista = c == ClaseSoldado.Asaltante ? nombresAsaltante
                       : c == ClaseSoldado.Pesado ? nombresPesado
                       : c == ClaseSoldado.Francotirador ? nombresFranco
                       : nombresSoldado;
        contadorNombres++;
        string n = lista[Random.Range(0, lista.Length)];
        // Si ya hubo muchos, ponerle numerito para que no se repitan tanto
        return contadorNombres > lista.Length && Random.value < 0.5f ? n + "_" + Random.Range(2, 99) : n;
    }

    Color tinte = Color.white;
    IASoldado ia;
    RifleEnMano rifle;
    LineRenderer laser;
    Transform pechoJugador;

    // Balas con dano distinto para cada tipo (copias de la bala original)
    static Transform plantillas;
    static readonly Dictionary<ClaseSoldado, ProjectileBase> balas = new Dictionary<ClaseSoldado, ProjectileBase>();

    // Los personajes de civil no llevan el tinte de uniforme
    public void QuitarTinte() { tinte = Color.white; }

    public static string Nombre(ClaseSoldado c)
    {
        switch (c)
        {
            case ClaseSoldado.Asaltante: return "ASALTANTE CON ESCOPETA";
            case ClaseSoldado.Pesado: return "SOLDADO PESADO";
            case ClaseSoldado.Francotirador: return "FRANCOTIRADOR";
            default: return "SOLDADO";
        }
    }

    // ---------------------------------------------------------------
    // Configurar un enemigo recien creado (todavia apagado)
    // ---------------------------------------------------------------
    public static TipoSoldado Aplicar(GameObject enemigo, ClaseSoldado clase,
        GameObject armaEscopeta, GameObject armaAmetralladora, GameObject armaFrancotirador)
    {
        TipoSoldado t = enemigo.GetComponent<TipoSoldado>();
        if (t == null) t = enemigo.AddComponent<TipoSoldado>();
        t.Clase = clase;
        t.NombreEnemigo = ElegirNombre(clase);
        t.NombreArma = clase == ClaseSoldado.Asaltante ? "ESCOPETA"
                     : clase == ClaseSoldado.Pesado ? "M249"
                     : clase == ClaseSoldado.Francotirador ? "M107" : "AK-74";

        IASoldado ia = enemigo.GetComponent<IASoldado>();
        if (ia == null) ia = enemigo.AddComponent<IASoldado>();
        Health vida = enemigo.GetComponent<Health>();
        RifleEnMano rifle = enemigo.GetComponent<RifleEnMano>();
        WeaponController arma = enemigo.GetComponentInChildren<WeaponController>(true);

        // Recarga rapida para todos (si no, se quedan sin balas en rafagas largas)
        if (arma != null)
        {
            arma.AmmoReloadRate = 25f;
            arma.AmmoReloadDelay = 0.3f;
        }

        switch (clase)
        {
            case ClaseSoldado.Asaltante:
                t.PuntosPorBaja = 60;
                t.tinte = new Color(1f, 0.88f, 0.68f);           // color desierto
                if (vida != null) vida.MaxHealth *= 0.8f;
                ia.rolFijo = true; ia.rolFijoValor = IASoldado.Rol.Asaltante;
                ia.distanciaMin = 3f; ia.distanciaMax = 6f;
                ia.velocidadCaminar = 2.8f; ia.velocidadCorrer = 6.2f;
                ia.rangoDisparo = 14f;
                ia.multRafaga = 0.6f; ia.multPausa = 0.8f;
                if (rifle != null && armaEscopeta != null) { rifle.prefabRifle = armaEscopeta; rifle.largoRifle = 1.0f; }
                if (arma != null)
                {
                    arma.DelayBetweenShots = 1.0f;
                    arma.BulletsPerShot = 7;          // perdigones
                    arma.BulletSpreadAngle = 7f;
                    PonerBala(arma, clase, 5f);
                    Tono(arma, 0.8f);
                }
                break;

            case ClaseSoldado.Pesado:
                t.PuntosPorBaja = 120;
                t.tinte = new Color(0.55f, 0.56f, 0.6f);           // uniforme oscuro
                enemigo.transform.localScale *= 1.12f;
                if (vida != null) vida.MaxHealth *= 2.5f;
                ia.rolFijo = true; ia.rolFijoValor = IASoldado.Rol.Fusilero;
                ia.distanciaMin = 9f; ia.distanciaMax = 14f;
                ia.velocidadCaminar = 1.7f; ia.velocidadCorrer = 3.4f;
                ia.multRafaga = 1.8f; ia.multPausa = 1.2f;
                if (rifle != null && armaAmetralladora != null) { rifle.prefabRifle = armaAmetralladora; rifle.largoRifle = 1.05f; }
                if (arma != null)
                {
                    arma.DelayBetweenShots = 0.11f;
                    arma.BulletsPerShot = 1;
                    arma.BulletSpreadAngle = 3.5f;
                    arma.MaxAmmo = 150;
                    PonerBala(arma, clase, 6f);
                    Tono(arma, 1.1f);
                }
                break;

            case ClaseSoldado.Francotirador:
                t.PuntosPorBaja = 100;
                t.tinte = new Color(0.72f, 0.85f, 0.62f);          // camuflado verde
                if (vida != null) vida.MaxHealth *= 0.7f;
                ia.rolFijo = true; ia.rolFijoValor = IASoldado.Rol.Tirador;
                ia.distanciaMin = 26f; ia.distanciaMax = 35f;
                ia.velocidadCaminar = 2f; ia.velocidadCorrer = 4.5f;
                ia.rangoDisparo = 45f;
                ia.multRafaga = 0.5f;   // un solo tiro por rafaga
                ia.multPausa = 3f;      // y bastante tiempo apuntando entre tiro y tiro
                if (rifle != null && armaFrancotirador != null) { rifle.prefabRifle = armaFrancotirador; rifle.largoRifle = 1.4f; }
                if (arma != null)
                {
                    arma.DelayBetweenShots = 2.8f;
                    arma.BulletsPerShot = 1;
                    arma.BulletSpreadAngle = 0.3f;
                    PonerBala(arma, clase, 40f);
                    Tono(arma, 0.65f);
                }
                break;

            default:
                t.PuntosPorBaja = 50;
                break;
        }
        return t;
    }

    static void PonerBala(WeaponController arma, ClaseSoldado clase, float dano)
    {
        if (arma.ProjectilePrefab == null) return;

        if (plantillas == null)
        {
            // Contenedor apagado: las copias adentro no hacen nada, solo sirven de molde
            GameObject g = new GameObject("PlantillasBalasEnemigas");
            g.SetActive(false);
            plantillas = g.transform;
            balas.Clear();
        }

        if (!balas.TryGetValue(clase, out ProjectileBase bala) || bala == null)
        {
            GameObject copia = Instantiate(arma.ProjectilePrefab.gameObject, plantillas);
            copia.name = "Bala_" + clase;
            ProjectileStandard estandar = copia.GetComponent<ProjectileStandard>();
            if (estandar != null) estandar.Damage = dano;
            bala = copia.GetComponent<ProjectileBase>();
            balas[clase] = bala;
        }
        arma.ProjectilePrefab = bala;
    }

    static void Tono(WeaponController arma, float tono)
    {
        AudioSource fuente = arma.GetComponent<AudioSource>();
        if (fuente != null) fuente.pitch = tono;
    }

    // ---------------------------------------------------------------

    void Start()
    {
        ia = GetComponent<IASoldado>();
        rifle = GetComponent<RifleEnMano>();

        // Pintar el uniforme (solo el cuerpo, no el rifle)
        if (tinte != Color.white)
        {
            MaterialPropertyBlock bloque = new MaterialPropertyBlock();
            foreach (SkinnedMeshRenderer r in GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                r.GetPropertyBlock(bloque);
                bloque.SetColor("_BaseColor", tinte);
                bloque.SetColor("_Color", tinte);
                r.SetPropertyBlock(bloque);
            }
        }

        if (Clase == ClaseSoldado.Francotirador)
        {
            PlayerCharacterController pj = FindAnyObjectByType<PlayerCharacterController>();
            if (pj != null)
            {
                Actor actor = pj.GetComponent<Actor>();
                pechoJugador = actor != null && actor.AimPoint != null ? actor.AimPoint : pj.transform;
            }

            GameObject l = new GameObject("LaserFrancotirador");
            l.transform.SetParent(transform, false);
            laser = l.AddComponent<LineRenderer>();
            laser.positionCount = 2;
            laser.useWorldSpace = true;
            laser.material = new Material(Shader.Find("Sprites/Default"));
            laser.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            laser.receiveShadows = false;
            laser.numCapVertices = 2;
            laser.enabled = false;
        }
    }

    void LateUpdate()
    {
        if (laser == null) return;

        bool apuntando = ia != null && ia.Apuntando;
        if (!apuntando || rifle == null || !rifle.EjeCanon(out Vector3 origen, out Vector3 dir))
        {
            laser.enabled = false;
            return;
        }

        // El laser sale del canon y llega hasta lo primero que toque
        float largo = 60f;
        if (Physics.Raycast(origen, dir, out RaycastHit golpe, largo, ~0, QueryTriggerInteraction.Ignore))
            largo = golpe.distance;

        // Se pone mas fuerte y parpadea justo antes de disparar
        float falta = ia.TiempoParaDisparar;
        float aviso = 1f - Mathf.Clamp01(falta / 1.2f);
        float parpadeo = aviso > 0.6f ? (Mathf.Sin(Time.time * 40f) > 0f ? 1f : 0.4f) : 1f;
        float alfa = Mathf.Lerp(0.25f, 0.95f, aviso) * parpadeo;
        float ancho = Mathf.Lerp(0.012f, 0.035f, aviso);

        Color c = new Color(1f, 0.08f, 0.05f, alfa);
        laser.startColor = c;
        laser.endColor = new Color(1f, 0.08f, 0.05f, alfa * 0.6f);
        laser.startWidth = ancho;
        laser.endWidth = ancho;
        laser.SetPosition(0, origen);
        laser.SetPosition(1, origen + dir * largo);
        laser.enabled = true;
    }
}
